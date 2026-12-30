using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate;
using NHibernate.Cfg;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

static class IndexChecks
{
    public static void Run(string configPath)
    {
        var baseConfig = new Configuration().Configure(Path.GetFullPath(configPath));
        var adminConnStr = new NpgsqlConnectionStringBuilder(baseConfig.GetProperty("connection.connection_string").Trim());
        Require(adminConnStr.Host is "localhost" or "127.0.0.1" or "::1", "Database checks require a local PostgreSQL server");
        adminConnStr.Pooling = false;

        using var admin = new NpgsqlConnection(adminConnStr.ConnectionString);
        admin.Open();

        TestFreshEmptyDatabase(configPath, admin, adminConnStr);
        TestDumpSqlUpgradeAndPartialRecovery(configPath, admin, adminConnStr);
        TestExistingIndexesUnderOtherNames(configPath, admin, adminConnStr);
        TestUnprivilegedDatabaseUser(configPath, admin, adminConnStr);
        TestOneFailingIndexDoesNotStopTheRest(configPath, admin, adminConnStr);
    }

    static Configuration BuildConfig(string configPath, NpgsqlConnectionStringBuilder conn)
    {
        var cfg = new Configuration().Configure(Path.GetFullPath(configPath));
        cfg.SetProperty("connection.connection_string", conn.ConnectionString);
        cfg.AddMappingsFromAssembly(typeof(DBActiveSkills).Assembly);
        return cfg;
    }

    static void TestFreshEmptyDatabase(string configPath, NpgsqlConnection admin, NpgsqlConnectionStringBuilder baseConn)
    {
        var db = "idx_fresh_" + Guid.NewGuid().ToString("N");
        Exec(admin, $"CREATE DATABASE {db}");
        try
        {
            var conn = new NpgsqlConnectionStringBuilder(baseConn.ConnectionString) { Database = db };
            var cfg = BuildConfig(configPath, conn);
            new SchemaUpdate(cfg).Execute(false, true);

            var first = AccountDatabaseIndexes.Ensure(cfg);
            Require(!first.PermissionDenied, "Fresh database reported permission denied");
            Require(first.Created == AccountDatabaseIndexes.Definitions.Count,
                $"Expected {AccountDatabaseIndexes.Definitions.Count} indexes created on first boot, got {first.Created}");

            using var sql = new NpgsqlConnection(conn.ConnectionString);
            sql.Open();
            var actual = ListIndexes(sql);
            foreach (var def in AccountDatabaseIndexes.Definitions)
                Require(actual.Contains(def.Name), $"Expected index {def.Name} missing after startup");

            var second = AccountDatabaseIndexes.Ensure(cfg);
            Require(!second.PermissionDenied && second.Created == 0,
                $"Second startup should add no indexes, but created {second.Created}");
            Require(ListIndexes(sql).SetEquals(actual), "Second startup changed the index set");
        }
        finally { Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)"); }
    }

    static void TestDumpSqlUpgradeAndPartialRecovery(string configPath, NpgsqlConnection admin, NpgsqlConnectionStringBuilder baseConn)
    {
        var db = "idx_dump_" + Guid.NewGuid().ToString("N");
        Exec(admin, $"CREATE DATABASE {db}");
        try
        {
            var conn = new NpgsqlConnectionStringBuilder(baseConn.ConnectionString) { Database = db };
            using var sql = new NpgsqlConnection(conn.ConnectionString);
            sql.Open();

            var dump = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "dump.sql"));
            const string schemaStart = "\\connect worlds";
            Exec(sql, dump[(dump.IndexOf(schemaStart, StringComparison.Ordinal) + schemaStart.Length)..]);
            Exec(sql, "SET search_path = public");

            var cfg = BuildConfig(configPath, conn);
            new SchemaUpdate(cfg).Execute(false, true);

            var first = AccountDatabaseIndexes.Ensure(cfg);
            Require(first.Created == AccountDatabaseIndexes.Definitions.Count,
                $"Expected {AccountDatabaseIndexes.Definitions.Count} indexes created on dump.sql DB, got {first.Created}");

            // Simulate a half-finished first boot by dropping half the indexes.
            var dropped = AccountDatabaseIndexes.Definitions.Take(AccountDatabaseIndexes.Definitions.Count / 2).ToList();
            foreach (var def in dropped)
                Exec(sql, $"DROP INDEX {def.Name}");

            var recovery = AccountDatabaseIndexes.Ensure(cfg);
            Require(recovery.Created == dropped.Count,
                $"Recovery after half-finished boot should create {dropped.Count} indexes, got {recovery.Created}");
            Require(AccountDatabaseIndexes.Ensure(cfg).Created == 0, "Post-recovery boot should create 0 indexes");
        }
        finally { Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)"); }
    }

    static void TestExistingIndexesUnderOtherNames(string configPath, NpgsqlConnection admin, NpgsqlConnectionStringBuilder baseConn)
    {
        var db = "idx_alias_" + Guid.NewGuid().ToString("N");
        Exec(admin, $"CREATE DATABASE {db}");
        try
        {
            var conn = new NpgsqlConnectionStringBuilder(baseConn.ConnectionString) { Database = db };
            var cfg = BuildConfig(configPath, conn);
            new SchemaUpdate(cfg).Execute(false, true);

            using var sql = new NpgsqlConnection(conn.ConnectionString);
            sql.Open();
            Exec(sql, "CREATE INDEX custom_items_toon ON items (dbtoon_id)");
            Exec(sql, "CREATE INDEX custom_items_stash ON items (dbgameaccount_id, ishardcore) WHERE dbtoon_id IS NULL");
            Exec(sql, "CREATE INDEX custom_accounts_email ON accounts (LOWER(Email))");
            Exec(sql, "CREATE INDEX custom_accounts_discord ON accounts (discordid) WHERE discordid != 0");
            Exec(sql, "CREATE INDEX custom_quests_lookup ON quests (dbtoon_id, questid)");

            var first = AccountDatabaseIndexes.Ensure(cfg);
            Require(first.Created == AccountDatabaseIndexes.Definitions.Count - 5,
                $"Expected {AccountDatabaseIndexes.Definitions.Count - 5} indexes created when 5 equivalent custom indexes exist, got {first.Created}");

            var actual = ListIndexes(sql);
            Require(!actual.Contains("idx_items_dbtoon_id"), "Created duplicate index alongside custom_items_toon");
            Require(!actual.Contains("idx_items_stash"), "Created duplicate index alongside custom_items_stash");
            Require(!actual.Contains("idx_accounts_lower_email"), "Created duplicate index alongside custom_accounts_email");
            Require(!actual.Contains("idx_accounts_discordid"), "Created duplicate index alongside custom_accounts_discord");
            Require(!actual.Contains("idx_quests_dbtoon_quest"), "Created duplicate index alongside custom_quests_lookup");
            Require(AccountDatabaseIndexes.Ensure(cfg).Created == 0, "Second startup with custom indexes should create 0");
        }
        finally { Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)"); }
    }

    static void TestUnprivilegedDatabaseUser(string configPath, NpgsqlConnection admin, NpgsqlConnectionStringBuilder baseConn)
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var db = "idx_nopriv_" + suffix;
        var role = "idx_user_" + suffix;
        Exec(admin, $"CREATE DATABASE {db}");
        Exec(admin, $"CREATE ROLE {role} LOGIN PASSWORD 'readonly_test_pw'");
        try
        {
            var ownerConn = new NpgsqlConnectionStringBuilder(baseConn.ConnectionString) { Database = db };
            var ownerCfg = BuildConfig(configPath, ownerConn);
            new SchemaUpdate(ownerCfg).Execute(false, true);

            using (var sql = new NpgsqlConnection(ownerConn.ConnectionString))
            {
                sql.Open();
                Exec(sql, $"GRANT USAGE ON SCHEMA public TO {role}");
                Exec(sql, $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}");
                Exec(sql, $"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {role}");
            }

            var restrictedConn = new NpgsqlConnectionStringBuilder(ownerConn.ConnectionString)
            {
                Username = role,
                Password = "readonly_test_pw"
            };
            var restrictedCfg = BuildConfig(configPath, restrictedConn);

            var warnings = new List<string>();
            var target = new CaptureLogTarget(warnings);
            var prevEnabled = LogManager.Enabled;
            LogManager.Enabled = true;
            LogManager.AttachLogTarget(target);
            try
            {
                var first = AccountDatabaseIndexes.Ensure(restrictedCfg);
                Require(first.PermissionDenied && first.Created == 0,
                    $"Unprivileged user should report PermissionDenied with 0 created, got {first}");
                var second = AccountDatabaseIndexes.Ensure(restrictedCfg);
                Require(second.PermissionDenied && second.Created == 0,
                    $"Second call for unprivileged user should report PermissionDenied with 0 created, got {second}");
            }
            finally
            {
                var targets = (List<LogTarget>)typeof(LogManager)
                    .GetField("Targets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                    .GetValue(null)!;
                targets.Remove(target);
                LogManager.Enabled = prevEnabled;
            }

            Require(warnings.Count == 1, $"Expected exactly 1 permission warning across repeated startup checks, got {warnings.Count}");
        }
        finally
        {
            Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)");
            Exec(admin, $"DROP ROLE IF EXISTS {role}");
        }
    }

    // An index is only an optimisation: one that cannot be built (full disk, two servers starting
    // at once, ...) must neither stop the server from starting nor keep the others from being built.
    static void TestOneFailingIndexDoesNotStopTheRest(string configPath, NpgsqlConnection admin, NpgsqlConnectionStringBuilder baseConn)
    {
        var db = "idx_fail_" + Guid.NewGuid().ToString("N");
        Exec(admin, $"CREATE DATABASE {db}");
        try
        {
            var conn = new NpgsqlConnectionStringBuilder(baseConn.ConnectionString) { Database = db };
            var cfg = BuildConfig(configPath, conn);
            new SchemaUpdate(cfg).Execute(false, true);

            using var sql = new NpgsqlConnection(conn.ConnectionString);
            sql.Open();
            Exec(sql, "ALTER TABLE quests RENAME COLUMN questid TO questid_unavailable");

            var broken = AccountDatabaseIndexes.Ensure(cfg);
            Require(!broken.PermissionDenied && broken.Created == AccountDatabaseIndexes.Definitions.Count - 1,
                $"One failing index should leave the other {AccountDatabaseIndexes.Definitions.Count - 1} built, got {broken}");

            Exec(sql, "ALTER TABLE quests RENAME COLUMN questid_unavailable TO questid");
            Require(AccountDatabaseIndexes.Ensure(cfg).Created == 1, "The next startup should build the index that failed");
        }
        finally { Exec(admin, $"DROP DATABASE IF EXISTS {db} WITH (FORCE)"); }
    }

    static HashSet<string> ListIndexes(NpgsqlConnection sql)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = new NpgsqlCommand("SELECT indexname FROM pg_indexes WHERE schemaname = 'public'", sql);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    static void Exec(NpgsqlConnection conn, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, conn);
        cmd.ExecuteNonQuery();
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    sealed class CaptureLogTarget : LogTarget
    {
        readonly List<string> _warnings;
        public CaptureLogTarget(List<string> warnings)
        {
            _warnings = warnings;
            MinimumLevel = Logger.Level.Warn;
            MaximumLevel = Logger.Level.Fatal;
        }
        public override void LogMessage(Logger.Level level, string logger, string message)
        {
            if (level == Logger.Level.Warn && logger == "DB") _warnings.Add(message);
        }
        public override void LogException(Logger.Level level, string logger, string message, Exception exception)
        {
            if (level == Logger.Level.Warn && logger == "DB") _warnings.Add(message);
        }
    }
}
