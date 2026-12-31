using System.Net;
using System.Net.Sockets;
using System.Reflection;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.Core.Storage.WorldSceneBase;
using FluentNHibernate;
using NHibernate.Cfg;
using Npgsql;

static class SchemaProbeChecks
{
    public static void Run(string configPath)
    {
        var baseConfig = new Configuration().Configure(Path.GetFullPath(configPath));
        var adminConn = new NpgsqlConnectionStringBuilder(baseConfig.GetProperty("connection.connection_string").Trim());
        Require(adminConn.Host is "localhost" or "127.0.0.1" or "::1", "Database checks require a local PostgreSQL server");
        adminConn.Pooling = false;

        using var admin = new NpgsqlConnection(adminConn.ConnectionString);
        admin.Open();

        var suffix = Guid.NewGuid().ToString("N")[..12];
        var db = "schema_probe_" + suffix;
        Exec(admin, $"CREATE DATABASE {db}");
        try
        {
            using var proxy = new WireCountingProxy(adminConn.Host!, adminConn.Port);
            var directConn = new NpgsqlConnectionStringBuilder(adminConn.ConnectionString) { Database = db, Pooling = false };
            var proxyConn = new NpgsqlConnectionStringBuilder(adminConn.ConnectionString)
            {
                Host = "127.0.0.1",
                Port = proxy.Port,
                Database = db,
                Pooling = false
            };

            // 1. Empty database is initialized by RebuildSchema (Account + Worlds).
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            WithWorldsConfig(configPath, proxyConn.ConnectionString, () => Provider.RebuildSchema());

            // 2. Complete database needs a fixed small number of queries (not per-table SchemaUpdate).
            proxy.Reset();
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            var accountQueries = proxy.QueryCount;
            Require(accountQueries > 0 && accountQueries <= 6,
                $"Complete account database RebuildSchema should need <= 6 queries, ran {accountQueries}");

            proxy.Reset();
            WithWorldsConfig(configPath, proxyConn.ConnectionString, () => Provider.RebuildSchema());
            var worldsQueries = proxy.QueryCount;
            Require(worldsQueries > 0 && worldsQueries <= 2,
                $"Complete worlds database RebuildSchema should need <= 2 queries, ran {worldsQueries}");

            using var sql = new NpgsqlConnection(directConn.ConnectionString);
            sql.Open();

            // 3. Missing column, foreign key, sequence, mapped index, and #486 index are each detected and repaired.
            Exec(sql, "ALTER TABLE accounts DROP COLUMN hasrename");
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(ScalarBool(sql, "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'accounts' AND column_name = 'hasrename')"),
                "Missing column accounts.hasrename was not repaired");

            Exec(sql, "ALTER TABLE game_accounts DROP CONSTRAINT fk_edbee460");
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(ScalarBool(sql, "SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_edbee460' AND contype = 'f')"),
                "Missing foreign key fk_edbee460 was not repaired");

            Exec(sql, "DROP SEQUENCE accounts_seq");
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(ScalarBool(sql, "SELECT EXISTS (SELECT 1 FROM pg_class WHERE relname = 'accounts_seq' AND relkind = 'S')"),
                "Missing sequence accounts_seq was not repaired");

            Exec(sql, "DROP INDEX friend_attributes_owner_idx");
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(ScalarBool(sql, "SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'friend_attributes_owner_idx')"),
                "Missing mapped index friend_attributes_owner_idx was not repaired");

            Exec(sql, "DROP INDEX idx_toons_dbgameaccount_id");
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(ScalarBool(sql, "SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'idx_toons_dbgameaccount_id')"),
                "Missing secondary index idx_toons_dbgameaccount_id was not repaired");

            // After repairs, complete check is fast again.
            proxy.Reset();
            WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(proxy.QueryCount <= 6, $"Post-repair RebuildSchema should need <= 6 queries, ran {proxy.QueryCount}");

            // 4. Tables in another schema on search_path stay fast when complete and repair when missing a column.
            Exec(sql, "CREATE SCHEMA altschema");
            var altProxyConn = new NpgsqlConnectionStringBuilder(proxyConn.ConnectionString) { SearchPath = "altschema,public" };
            var altDirectConn = new NpgsqlConnectionStringBuilder(directConn.ConnectionString) { SearchPath = "altschema,public" };
            WithAccountConfig(configPath, altProxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            proxy.Reset();
            WithAccountConfig(configPath, altProxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            Require(proxy.QueryCount <= 6, $"Complete altschema RebuildSchema should need <= 6 queries, ran {proxy.QueryCount}");

            // Drop a column in altschema (while public still has it) — must detect and repair altschema.
            using (var altSql = new NpgsqlConnection(altDirectConn.ConnectionString))
            {
                altSql.Open();
                if (ScalarBool(altSql, "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'altschema' AND table_name = 'accounts')"))
                {
                    Exec(altSql, "ALTER TABLE altschema.accounts DROP COLUMN hasrename");
                    WithAccountConfig(configPath, altProxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
                    Require(ScalarBool(altSql, "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'altschema' AND table_name = 'accounts' AND column_name = 'hasrename')"),
                        "Missing column in altschema.accounts was not repaired");
                }
            }

            // 5. Connection dropping during the schema check must fail rather than continue silently.
            proxy.Reset(dropAtQuery: 1);
            var threw = false;
            try
            {
                WithAccountConfig(configPath, proxyConn.ConnectionString, () => SessionProvider.RebuildSchema());
            }
            catch (Exception)
            {
                threw = true;
            }
            Require(threw, "Connection drop during schema check did not fail");
        }
        finally
        {
            Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)");
        }
    }

    static Configuration BuildConfig(string configPath, string connStr)
    {
        var cfg = new Configuration().Configure(Path.GetFullPath(configPath));
        cfg.SetProperty("connection.connection_string", connStr);
        cfg.AddMappingsFromAssembly(typeof(DBActiveSkills).Assembly);
        return cfg;
    }

    static void WithAccountConfig(string configPath, string connStr, Action action)
    {
        var field = typeof(SessionProvider).GetField("_config", BindingFlags.NonPublic | BindingFlags.Static)!;
        var prev = field.GetValue(null);
        var prevOut = Console.Out;
        field.SetValue(null, BuildConfig(configPath, connStr));
        Console.SetOut(TextWriter.Null);
        try { action(); }
        finally
        {
            Console.SetOut(prevOut);
            field.SetValue(null, prev);
        }
    }

    static void WithWorldsConfig(string configPath, string connStr, Action action)
    {
        var field = typeof(Provider).GetField("_config", BindingFlags.NonPublic | BindingFlags.Static)!;
        var prev = field.GetValue(null);
        var prevOut = Console.Out;
        field.SetValue(null, BuildConfig(configPath, connStr));
        Console.SetOut(TextWriter.Null);
        try { action(); }
        finally
        {
            Console.SetOut(prevOut);
            field.SetValue(null, prev);
        }
    }

    static void Exec(NpgsqlConnection conn, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, conn);
        cmd.ExecuteNonQuery();
    }

    static bool ScalarBool(NpgsqlConnection conn, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, conn);
        return (bool)cmd.ExecuteScalar()!;
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    // Counts PostgreSQL v3 Query ('Q') and Execute ('E') wire messages on loopback, with optional fault injection.
    sealed class WireCountingProxy : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly string _targetHost;
        private readonly int _targetPort;
        private int _queryCount;
        private int _dropAtQuery;

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public int QueryCount => Volatile.Read(ref _queryCount);

        public WireCountingProxy(string targetHost, int targetPort)
        {
            _targetHost = targetHost;
            _targetPort = targetPort;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _ = Task.Run(AcceptLoop);
        }

        public void Reset(int dropAtQuery = 0)
        {
            Interlocked.Exchange(ref _queryCount, 0);
            Interlocked.Exchange(ref _dropAtQuery, dropAtQuery);
        }

        private async Task AcceptLoop()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
                catch { break; }
                _ = Task.Run(() => Forward(client));
            }
        }

        private async Task Forward(TcpClient client)
        {
            using var c = client;
            using var s = new TcpClient();
            try { await s.ConnectAsync(_targetHost, _targetPort, _cts.Token); }
            catch { return; }

            var cs = c.GetStream();
            var ss = s.GetStream();

            var c2s = Task.Run(async () =>
            {
                var buf = new byte[16384];
                var pending = new List<byte>();
                var startupDone = false;
                try
                {
                    while (true)
                    {
                        var n = await cs.ReadAsync(buf, _cts.Token);
                        if (n <= 0) break;

                        for (var i = 0; i < n; i++) pending.Add(buf[i]);
                        var dropNow = false;
                        while (pending.Count >= 4)
                        {
                            if (!startupDone)
                            {
                                var len = (pending[0] << 24) | (pending[1] << 16) | (pending[2] << 8) | pending[3];
                                if (len < 4 || pending.Count < len) break;
                                // SSLRequest is 8 bytes with code 80877103; regular startup packet ends handshake.
                                var isSsl = len == 8 && pending[4] == 0x04 && pending[5] == 0xD2 && pending[6] == 0x16 && pending[7] == 0x2F;
                                pending.RemoveRange(0, len);
                                if (!isSsl) startupDone = true;
                            }
                            else
                            {
                                if (pending.Count < 5) break;
                                var tag = (char)pending[0];
                                var len = (pending[1] << 24) | (pending[2] << 16) | (pending[3] << 8) | pending[4];
                                if (len < 4 || pending.Count < 1 + len) break;
                                pending.RemoveRange(0, 1 + len);
                                if (tag == 'Q' || tag == 'E')
                                {
                                    var seen = Interlocked.Increment(ref _queryCount);
                                    var dropAt = Volatile.Read(ref _dropAtQuery);
                                    if (dropAt > 0 && seen >= dropAt)
                                    {
                                        dropNow = true;
                                        break;
                                    }
                                }
                            }
                        }

                        if (dropNow)
                        {
                            c.Client.LingerState = new LingerOption(true, 0);
                            s.Client.LingerState = new LingerOption(true, 0);
                            c.Close();
                            s.Close();
                            return;
                        }

                        await ss.WriteAsync(buf.AsMemory(0, n), _cts.Token);
                    }
                }
                catch { }
            });

            var s2c = Task.Run(async () =>
            {
                var buf = new byte[16384];
                try
                {
                    while (true)
                    {
                        var n = await ss.ReadAsync(buf, _cts.Token);
                        if (n <= 0) break;
                        await cs.WriteAsync(buf.AsMemory(0, n), _cts.Token);
                    }
                }
                catch { }
            });

            await Task.WhenAny(c2s, s2c);
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
        }
    }
}
