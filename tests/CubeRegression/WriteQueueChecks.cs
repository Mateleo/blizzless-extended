using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate;
using NHibernate.Cfg;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

// The queue that saves what a running game changes: in order, once, and never read past.
static class WriteQueueChecks
{
    public static void Run(string configPath)
    {
        var config = new Configuration().Configure(Path.GetFullPath(configPath));
        var direct = new NpgsqlConnectionStringBuilder(config.GetProperty("connection.connection_string"));
        Require(direct.Host is "localhost" or "127.0.0.1" or "::1", "Database checks require a local PostgreSQL server");
        direct.Pooling = false;
        using var admin = new NpgsqlConnection(direct.ConnectionString);
        admin.Open();
        var database = "write_queue_" + Guid.NewGuid().ToString("N");
        new NpgsqlCommand($"CREATE DATABASE {database}", admin).ExecuteNonQuery();
        var factoryField = typeof(SessionProvider).GetField("_sessionFactory", BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            direct.Database = database;
            using var relay = new Relay(direct.Port);
            var relayed = new NpgsqlConnectionStringBuilder(direct.ConnectionString) { Host = "127.0.0.1", Port = relay.Port, SslMode = SslMode.Disable, GssEncryptionMode = GssEncryptionMode.Disable };
            config.SetProperty("connection.connection_string", relayed.ConnectionString);
            config.AddMappingsFromAssembly(typeof(DBActiveSkills).Assembly);
            new SchemaExport(config).Create(false, true);
            using var factory = config.BuildSessionFactory();
            factoryField.SetValue(null, factory);
            using var sql = new NpgsqlConnection(direct.ConnectionString);
            sql.Open();
            void Execute(string text) => new NpgsqlCommand(text, sql).ExecuteNonQuery();
            long Read(string text) => Convert.ToInt64(new NpgsqlCommand(text, sql).ExecuteScalar());

            var account = new DBGameAccount();
            DbWriteQueue.Insert(account);
            DbWriteQueue.Flush();
            Require(account.Id != 0, "A saved row has no id");
            long Gold() => Read($"SELECT gold FROM game_accounts WHERE id = {account.Id}");

            // The database stands still: what waits stays small, and nobody reads the old value meanwhile.
            Execute("BEGIN; LOCK TABLE game_accounts IN ACCESS EXCLUSIVE MODE");
            for (var i = 1; i <= 1000; i++)
            {
                account.Gold = (ulong)i;
                DbWriteQueue.Update(account);
            }
            Require(DbWriteQueue.Depth <= 1, $"1000 changes of one row left {DbWriteQueue.Depth} entries");
            Require(!DbWriteQueue.TryFlush(TimeSpan.FromMilliseconds(200)), "A blocked write counted as saved");
            var reader = Task.Run(() => DBSessions.SessionGet<DBGameAccount>(account.Id).Gold);
            Require(!reader.Wait(200), "A read did not wait for the queued write");
            Execute("COMMIT");
            Require(reader.GetAwaiter().GetResult() == 1000, $"Read {reader.Result} gold instead of the newest 1000");
            Require(Gold() == 1000, "The newest value was not saved");

            DBInventory Item(int gbid) => new() { DBGameAccount = account, GbId = gbid, Attributes = "", Affixes = "" };
            long Items(int gbid) => Read($"SELECT count(*) FROM items WHERE gbid = {gbid}");
            Execute("BEGIN; LOCK TABLE game_accounts IN ACCESS EXCLUSIVE MODE");
            DbWriteQueue.Update(account);
            DBInventory gone = Item(1), moved = Item(2), sold = Item(3);
            foreach (var item in new[] { gone, moved, sold }) DbWriteQueue.Insert(item);
            DbWriteQueue.Delete(gone);
            moved.EquipmentSlot = 15;
            DbWriteQueue.Update(moved);
            Execute("COMMIT");
            DbWriteQueue.Flush();
            DbWriteQueue.Delete(sold);
            DbWriteQueue.Flush();
            Require(Items(1) == 0 && Items(3) == 0, "A deleted item is in the database");
            Require(Read("SELECT equipmentslot FROM items WHERE gbid = 2") == 15, "An item was saved without its last move");

            // A balance below zero is refused where it happens and blocks nothing.
            account.Gold = 0;
            account.Gold--;
            var refused = false;
            try { DbWriteQueue.Update(account); }
            catch (OverflowException) { refused = true; }
            Require(refused, "A balance below zero was queued");
            account.Gold = 5;

            // One row the database refuses does not take the others with it.
            Execute("CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected failure'; END $$");
            Execute("CREATE TRIGGER refuse BEFORE INSERT ON items FOR EACH ROW WHEN (NEW.gbid = 666) EXECUTE FUNCTION refuse()");
            Execute("BEGIN; LOCK TABLE game_accounts IN ACCESS EXCLUSIVE MODE");
            DbWriteQueue.Update(account);
            var bad = Item(666);
            DbWriteQueue.Insert(Item(4));
            DbWriteQueue.Insert(bad);
            DbWriteQueue.Insert(Item(5));
            Execute("COMMIT");
            DbWriteQueue.Flush();
            DbWriteQueue.Update(bad);
            DbWriteQueue.Delete(bad);
            DbWriteQueue.Flush();
            Require(Items(4) == 1 && Items(5) == 1 && Items(666) == 0 && Gold() == 5, "A refused row took others with it");

            // The connection breaks on the way to the commit, and on the way back after it: applied once in both cases.
            var expected = Gold();
            foreach (var reached in new[] { false, true, true, false, true })
            {
                var saved = 0;
                relay.BreakNextCommit(reached);
                DbWriteQueue.Enqueue(session => session.CreateSQLQuery($"UPDATE game_accounts SET gold = gold + 10 WHERE id = {account.Id}").ExecuteUpdate(),
                    () => Interlocked.Increment(ref saved), typeof(DBGameAccount));
                DbWriteQueue.Insert(Item(7));
                expected += 10;
                DbWriteQueue.Flush();
                Require(relay.Broken, "The connection was not cut");
                Require(Gold() == expected, $"{Gold()} gold instead of {expected} after a commit that {(reached ? "reached" : "never reached")} the database");
                Require(SpinWait.SpinUntil(() => Volatile.Read(ref saved) == 1, 5000), $"A saved write was reported {saved} times");
            }
            Require(Items(7) == 5, $"{Items(7)} items instead of 5 after broken commits");
        }
        finally
        {
            factoryField.SetValue(null, null);
            new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", admin).ExecuteNonQuery();
        }
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    // Stands between the server and PostgreSQL and can lose the connection around a commit.
    sealed class Relay : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly int target;
        int mode;
        volatile bool broken;

        public Relay(int target)
        {
            this.target = target;
            listener.Start();
            _ = Accept();
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public bool Broken => broken;

        public void BreakNextCommit(bool reached)
        {
            broken = false;
            Volatile.Write(ref mode, reached ? 2 : 1);
        }

        async Task Accept()
        {
            try { while (true) _ = Serve(await listener.AcceptTcpClientAsync()); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }

        async Task Serve(TcpClient client)
        {
            using var server = new TcpClient();
            using (client)
                try
                {
                    await server.ConnectAsync(IPAddress.Loopback, target);
                    client.NoDelay = server.NoDelay = true;
                    var swallow = false;
                    async Task Up()
                    {
                        var buffer = new byte[65536];
                        for (int read; (read = await client.GetStream().ReadAsync(buffer)) > 0;)
                        {
                            // With its end: a transaction begins with "READ COMMITTED".
                            if (Volatile.Read(ref mode) != 0 && Encoding.ASCII.GetString(buffer, 0, read).Contains("COMMIT\0"))
                            {
                                broken = true;
                                if (Interlocked.Exchange(ref mode, 0) == 1) return;
                                Volatile.Write(ref swallow, true);
                            }
                            await server.GetStream().WriteAsync(buffer.AsMemory(0, read));
                        }
                    }
                    async Task Down()
                    {
                        var buffer = new byte[65536];
                        for (int read; (read = await server.GetStream().ReadAsync(buffer)) > 0;)
                        {
                            if (Volatile.Read(ref swallow)) return;
                            await client.GetStream().WriteAsync(buffer.AsMemory(0, read));
                        }
                    }
                    await Task.WhenAny(Up(), Down());
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { }
        }

        public void Dispose() => listener.Stop();
    }
}
