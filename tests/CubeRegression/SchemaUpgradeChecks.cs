using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate;
using NHibernate.Cfg;
using NHibernate.Mapping;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

static class SchemaUpgradeChecks
{
    public static void Run(string configPath)
    {
        var config = new Configuration().Configure(Path.GetFullPath(configPath));
        var connection = new NpgsqlConnectionStringBuilder(config.GetProperty("connection.connection_string"));
        if (connection.Host is not ("localhost" or "127.0.0.1" or "::1")) throw new Exception("Database checks require a local PostgreSQL server");
        connection.Pooling = false;
        using var admin = new NpgsqlConnection(connection.ConnectionString);
        admin.Open();
        var database = "schema_upgrade_" + Guid.NewGuid().ToString("N");
        new NpgsqlCommand($"CREATE DATABASE {database}", admin).ExecuteNonQuery();
        try
        {
            connection.Database = database;
            config.SetProperty("connection.connection_string", connection.ConnectionString);
            config.AddMappingsFromAssembly(typeof(DBActiveSkills).Assembly);
            using var sql = new NpgsqlConnection(connection.ConnectionString);
            sql.Open();
            var dump = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "dump.sql"));
            const string schemaStart = "\\connect worlds";
            new NpgsqlCommand(dump[(dump.IndexOf(schemaStart, StringComparison.Ordinal) + schemaStart.Length)..], sql).ExecuteNonQuery();
            new NpgsqlCommand("SET search_path = public", sql).ExecuteNonQuery();

            var upgraded = config.ClassMappings.Where(c => TableExists(sql, c.Table.Name)).ToList();
            if (upgraded.Count < 10) throw new Exception($"Only {upgraded.Count} mapped tables found in db/initdb/dump.sql");
            // Rows reference each other by id 1; skip foreign keys rather than order the inserts.
            new NpgsqlCommand("SET session_replication_role = replica", sql).ExecuteNonQuery();
            var originalColumns = upgraded.ToDictionary(c => c, c => InsertRow(sql, c));

            var migration = new SchemaUpdate(config);
            migration.Execute(false, true);
            var problems = migration.Exceptions.Select(e => $"SchemaUpdate: {e.Message}").ToList();
            using var factory = config.BuildSessionFactory();
            foreach (var entity in upgraded)
            {
                using var session = factory.OpenSession();
                try
                {
                    var row = session.CreateCriteria(entity.MappedClass).List().Cast<object>().Single();
                    var fresh = Activator.CreateInstance(entity.MappedClass)!;
                    foreach (var property in entity.PropertyIterator.Where(p => p.Type.ReturnedClass.IsValueType))
                    {
                        var column = (Column)property.ColumnIterator.First();
                        if (column.DefaultValue != null || originalColumns[entity].Contains(column.Name.ToLowerInvariant())) continue;
                        var member = entity.MappedClass.GetProperty(property.Name)!;
                        var (actual, expected) = (member.GetValue(row), member.GetValue(fresh));
                        if (!Equals(actual, expected)) problems.Add($"{entity.MappedClass.Name}.{property.Name}: existing row reads {actual}, a new one {expected}");
                    }
                }
                catch (Exception e) { problems.Add($"{entity.MappedClass.Name}: {(e.InnerException ?? e).Message}"); }
            }
            if (problems.Count > 0)
                throw new Exception("Existing players do not survive the schema upgrade. Map each new column with "
                    + ".Not.Nullable().Default(\"...\"), using the entity's initial value:\n  " + string.Join("\n  ", problems));
        }
        finally { new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", admin).ExecuteNonQuery(); }
    }

    static bool TableExists(NpgsqlConnection sql, string table)
    {
        using var command = new NpgsqlCommand("SELECT to_regclass(@name) IS NOT NULL", sql);
        command.Parameters.AddWithValue("name", $"public.{table}");
        return (bool)command.ExecuteScalar()!;
    }

    static HashSet<string> InsertRow(NpgsqlConnection sql, PersistentClass entity)
    {
        var table = entity.Table.Name;
        var enums = entity.PropertyIterator.Where(p => p.Type.ReturnedClass.IsEnum)
            .ToDictionary(p => p.ColumnIterator.First().Text.ToLowerInvariant(), p => Enum.GetNames(p.Type.ReturnedClass)[0]);
        var columns = new List<string>();
        var values = new List<string>();
        using (var command = new NpgsqlCommand("SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @table", sql))
        {
            command.Parameters.AddWithValue("table", table);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var (name, type) = (reader.GetString(0), reader.GetString(1));
                columns.Add(name);
                values.Add(type switch
                {
                    "bigint" or "integer" or "smallint" => name == "id" || name.EndsWith("_id") ? "1" : "0",
                    "real" or "double precision" or "numeric" => "0",
                    "boolean" => "false",
                    "bytea" => "''::bytea",
                    "text" or "character varying" => $"'{enums.GetValueOrDefault(name, "")}'",
                    _ when type.StartsWith("timestamp") => "now()",
                    _ => throw new Exception($"{table}.{name}: no sample value for {type}")
                });
            }
        }
        new NpgsqlCommand($"INSERT INTO public.{table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)})", sql).ExecuteNonQuery();
        return columns.ToHashSet();
    }
}
