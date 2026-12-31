using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NHibernate.Cfg;
using NHibernate.Dialect;
using NHibernate.Id;
using NHibernate.Mapping;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

namespace DiIiS_NA.Core.Storage
{
    public static class SchemaProbe
    {
        private static readonly FieldInfo AuxiliaryObjectsField =
            typeof(Configuration).GetField("auxiliaryDatabaseObjects", BindingFlags.Instance | BindingFlags.NonPublic);

        private const string CatalogQuery = @"
SELECT 't' AS kind, n.nspname, c.relname, '' AS detail, pg_catalog.pg_table_is_visible(c.oid) AS visible
FROM pg_catalog.pg_class c
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind IN ('r', 'p')
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 'c', n.nspname, c.relname, a.attname, pg_catalog.pg_table_is_visible(c.oid)
FROM pg_catalog.pg_class c
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid
WHERE c.relkind IN ('r', 'p')
  AND a.attnum > 0
  AND NOT a.attisdropped
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 'f', n.nspname, c.relname, con.conname, pg_catalog.pg_table_is_visible(c.oid)
FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE con.contype = 'f'
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 'p', n.nspname, c.relname, con.conname, pg_catalog.pg_table_is_visible(c.oid)
FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE con.contype = 'p'
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 'u', n.nspname, c.relname,
  con.conname || '|' || array_to_string(ARRAY(
    SELECT a.attname
    FROM unnest(con.conkey) WITH ORDINALITY AS k(attnum, ord)
    JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid AND a.attnum = k.attnum
    ORDER BY k.ord
  ), ','),
  pg_catalog.pg_table_is_visible(c.oid)
FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE con.contype = 'u'
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 'i', n.nspname, t.relname,
  idx.relname || '|' || CASE WHEN i.indisunique THEN '1' ELSE '0' END || '|' || array_to_string(ARRAY(
    SELECT pg_catalog.pg_get_indexdef(i.indexrelid, k, false)
    FROM generate_series(1, i.indnkeyatts) AS k
  ), ','),
  pg_catalog.pg_table_is_visible(t.oid)
FROM pg_catalog.pg_index i
JOIN pg_catalog.pg_class idx ON idx.oid = i.indexrelid
JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
WHERE i.indisvalid
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'
UNION ALL
SELECT 's', n.nspname, c.relname, '', pg_catalog.pg_table_is_visible(c.oid)
FROM pg_catalog.pg_class c
JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind = 'S'
  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
  AND n.nspname NOT LIKE 'pg_toast%'";

        // Returns true if full SchemaUpdate ran, false if the single-query catalog check confirmed everything exists.
        public static bool Update(Configuration cfg, bool script = true)
        {
            if (IsComplete(cfg))
                return false;

            var update = new SchemaUpdate(cfg);
            update.Execute(script, true);
            RethrowConnectionFailure(update.Exceptions);
            return true;
        }

        public static bool IsComplete(Configuration cfg)
        {
            if (cfg == null)
                return false;

            var rawConnectionString = cfg.GetProperty(NHibernate.Cfg.Environment.ConnectionString)?.Trim();
            if (string.IsNullOrWhiteSpace(rawConnectionString))
                return false;

            var dialect = Dialect.GetDialect(cfg.Properties);
            if (dialect is not PostgreSQLDialect)
                return false;

            cfg.BuildMappings();

            if (AuxiliaryObjectsField?.GetValue(cfg) is ICollection aux && aux.Count > 0)
                return false;

            var defaultCatalog = cfg.GetProperty(NHibernate.Cfg.Environment.DefaultCatalog);
            if (!string.IsNullOrEmpty(defaultCatalog))
                return false;

            var defaultSchema = cfg.GetProperty(NHibernate.Cfg.Environment.DefaultSchema);

            var tables = CollectPhysicalTables(cfg);
            foreach (var table in tables)
            {
                if (!string.IsNullOrEmpty(table.Catalog))
                    return false;
            }

            if (!TryCollectSequences(cfg, dialect, defaultCatalog, defaultSchema, out var expectedSequences))
                return false;

            var snapshot = LoadSnapshot(rawConnectionString);

            foreach (var table in tables)
            {
                var targetSchema = string.IsNullOrEmpty(table.Schema) ? defaultSchema : table.Schema;
                var tableInfo = snapshot.FindTable(targetSchema, table.Name, table.IsQuoted);
                if (tableInfo == null)
                    return false;

                foreach (var column in table.ColumnIterator)
                {
                    if (!tableInfo.HasColumn(column.Name, column.IsQuoted))
                        return false;
                    if (column.Unique && !tableInfo.HasUnique(null, new[] { column }))
                        return false;
                }

                if (table.HasPrimaryKey && !tableInfo.HasPrimaryKey)
                    return false;

                foreach (var fk in table.ForeignKeyIterator)
                {
                    if (fk.HasPhysicalConstraint && !tableInfo.HasForeignKey(fk.Name))
                        return false;
                }

                foreach (var index in table.IndexIterator)
                {
                    if (!tableInfo.HasIndex(index.Name))
                        return false;
                }

                foreach (var uk in table.UniqueKeyIterator)
                {
                    if (!tableInfo.HasUnique(uk.Name, uk.ColumnIterator))
                        return false;
                }
            }

            foreach (var sequence in expectedSequences)
            {
                if (!snapshot.HasSequence(sequence, defaultSchema))
                    return false;
            }

            return true;
        }

        private static List<Table> CollectPhysicalTables(Configuration cfg)
        {
            var seen = new HashSet<Table>();
            var tables = new List<Table>();

            void AddIfPhysical(Table t)
            {
                if (t != null && t.IsPhysicalTable && seen.Add(t))
                    tables.Add(t);
            }

            foreach (var pc in cfg.ClassMappings)
            {
                AddIfPhysical(pc.Table);
                foreach (var join in pc.JoinIterator)
                    AddIfPhysical(join.Table);
            }

            foreach (var coll in cfg.CollectionMappings)
                AddIfPhysical(coll.CollectionTable);

            return tables;
        }

        private static bool TryCollectSequences(
            Configuration cfg,
            Dialect dialect,
            string defaultCatalog,
            string defaultSchema,
            out HashSet<string> sequences)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool CollectFrom(IKeyValue identifier, RootClass rootClass)
            {
                if (identifier == null)
                    return true;
                var generator = identifier.CreateIdentifierGenerator(dialect, defaultCatalog, defaultSchema, rootClass);
                if (generator is not IPersistentIdentifierGenerator persistent)
                    return true;
                if (persistent is not SequenceGenerator)
                    return false;

                var key = persistent.GeneratorKey()?.ToString();
                if (string.IsNullOrWhiteSpace(key))
                    return false;

                result.Add(key);
                return true;
            }

            foreach (var pc in cfg.ClassMappings)
            {
                if (!pc.IsInherited && pc is RootClass root && !CollectFrom(pc.Identifier, root))
                {
                    sequences = result;
                    return false;
                }
            }

            foreach (var coll in cfg.CollectionMappings)
            {
                if (coll.IsIdentified && coll is IdentifierCollection idColl && !CollectFrom(idColl.Identifier, null))
                {
                    sequences = result;
                    return false;
                }
            }

            sequences = result;
            return true;
        }

        private static CatalogSnapshot LoadSnapshot(string connectionString)
        {
            var snapshot = new CatalogSnapshot();
            using var conn = new NpgsqlConnection(connectionString);
            conn.Open();
            using var cmd = new NpgsqlCommand(CatalogQuery, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var kind = reader.GetString(0);
                var schema = reader.GetString(1);
                var relname = reader.GetString(2);
                var detail = reader.IsDBNull(3) ? string.Empty : reader.GetString(3);
                var visible = reader.GetBoolean(4);

                switch (kind)
                {
                    case "t":
                        snapshot.GetOrAddTable(schema, relname, visible);
                        break;
                    case "c":
                        snapshot.GetOrAddTable(schema, relname, visible).AddColumn(detail);
                        break;
                    case "f":
                        snapshot.GetOrAddTable(schema, relname, visible).ForeignKeys.Add(detail);
                        break;
                    case "p":
                        snapshot.GetOrAddTable(schema, relname, visible).HasPrimaryKey = true;
                        break;
                    case "u":
                    {
                        var sep = detail.IndexOf('|');
                        if (sep >= 0)
                        {
                            var name = detail[..sep];
                            var cols = ParseColumnList(detail[(sep + 1)..]);
                            snapshot.GetOrAddTable(schema, relname, visible).AddUniqueConstraint(name, cols);
                        }
                        break;
                    }
                    case "i":
                    {
                        var sep1 = detail.IndexOf('|');
                        var sep2 = sep1 >= 0 ? detail.IndexOf('|', sep1 + 1) : -1;
                        if (sep1 >= 0 && sep2 >= 0)
                        {
                            var name = detail[..sep1];
                            var isUnique = detail[(sep1 + 1)..sep2] == "1";
                            var cols = ParseColumnList(detail[(sep2 + 1)..]);
                            snapshot.GetOrAddTable(schema, relname, visible).AddIndex(name, isUnique, cols);
                        }
                        break;
                    }
                    case "s":
                        snapshot.AddSequence(schema, relname, visible);
                        break;
                }
            }
            return snapshot;
        }

        private static string[] ParseColumnList(string csv)
        {
            if (string.IsNullOrEmpty(csv))
                return System.Array.Empty<string>();
            return csv.Split(',').Select(UnquoteIdentifier).ToArray();
        }

        private static string UnquoteIdentifier(string identifier)
        {
            var s = identifier.Trim();
            if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '`' && s[^1] == '`')))
                return s[1..^1];
            return s;
        }

        private static void RethrowConnectionFailure(IList<Exception> exceptions)
        {
            if (exceptions == null || exceptions.Count == 0)
                return;

            foreach (var ex in exceptions)
            {
                if (IsConnectionFailure(ex))
                    ExceptionDispatchInfo.Capture(ex).Throw();
            }
        }

        private static bool IsConnectionFailure(Exception ex)
        {
            for (var cur = ex; cur != null; cur = cur.InnerException)
            {
                if (cur is PostgresException pg)
                {
                    if (pg.SqlState != null && (pg.SqlState.StartsWith("08", StringComparison.Ordinal) ||
                                                pg.SqlState.StartsWith("57P", StringComparison.Ordinal)))
                        return true;
                    return false;
                }
                if (cur is NpgsqlException or IOException or SocketException or TimeoutException)
                    return true;
            }
            return false;
        }

        private sealed class CatalogSnapshot
        {
            private readonly Dictionary<(string Schema, string Name), TableSnapshot> _tables = new();
            private readonly List<(string Schema, string Name, bool Visible)> _sequences = new();

            public TableSnapshot GetOrAddTable(string schema, string name, bool visible)
            {
                var key = (schema, name);
                if (!_tables.TryGetValue(key, out var table))
                {
                    table = new TableSnapshot(schema, name, visible);
                    _tables[key] = table;
                }
                return table;
            }

            public void AddSequence(string schema, string name, bool visible) =>
                _sequences.Add((schema, name, visible));

            public TableSnapshot FindTable(string schema, string name, bool isQuoted)
            {
                var cleanName = UnquoteIdentifier(name);
                var nameComparison = isQuoted ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var hasSchema = !string.IsNullOrEmpty(schema);
                var cleanSchema = hasSchema ? UnquoteIdentifier(schema) : null;

                foreach (var table in _tables.Values)
                {
                    if (hasSchema)
                    {
                        if (!string.Equals(table.Schema, cleanSchema, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }
                    else if (!table.Visible)
                    {
                        continue;
                    }

                    if (string.Equals(table.Name, cleanName, nameComparison))
                        return table;
                }
                return null;
            }

            public bool HasSequence(string sequenceKey, string defaultSchema)
            {
                string schema = defaultSchema;
                string name = sequenceKey.Trim();
                var dot = name.IndexOf('.');
                if (dot >= 0)
                {
                    schema = UnquoteIdentifier(name[..dot]);
                    name = name[(dot + 1)..];
                }

                var isQuoted = name.Length >= 2 && (name[0] == '"' || name[0] == '`');
                var cleanName = UnquoteIdentifier(name);
                var nameComparison = isQuoted ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var hasSchema = !string.IsNullOrEmpty(schema);
                var cleanSchema = hasSchema ? UnquoteIdentifier(schema) : null;

                foreach (var seq in _sequences)
                {
                    if (hasSchema)
                    {
                        if (!string.Equals(seq.Schema, cleanSchema, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }
                    else if (!seq.Visible)
                    {
                        continue;
                    }

                    if (string.Equals(seq.Name, cleanName, nameComparison))
                        return true;
                }
                return false;
            }
        }

        private sealed class TableSnapshot
        {
            public string Schema { get; }
            public string Name { get; }
            public bool Visible { get; }
            public bool HasPrimaryKey { get; set; }
            public HashSet<string> ForeignKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

            private readonly HashSet<string> _columnsExact = new(StringComparer.Ordinal);
            private readonly HashSet<string> _columnsFolded = new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _indexes = new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _uniqueConstraintNames = new(StringComparer.OrdinalIgnoreCase);
            private readonly List<string[]> _uniqueColumnSets = new();

            public TableSnapshot(string schema, string name, bool visible)
            {
                Schema = schema;
                Name = name;
                Visible = visible;
            }

            public void AddColumn(string name)
            {
                _columnsExact.Add(name);
                _columnsFolded.Add(name);
            }

            public bool HasColumn(string name, bool isQuoted)
            {
                var clean = UnquoteIdentifier(name);
                return isQuoted ? _columnsExact.Contains(clean) : _columnsFolded.Contains(clean);
            }

            public bool HasForeignKey(string name) => ForeignKeys.Contains(UnquoteIdentifier(name));

            public void AddIndex(string name, bool isUnique, string[] columns)
            {
                _indexes.Add(name);
                if (isUnique && columns.Length > 0)
                    _uniqueColumnSets.Add(columns);
            }

            public bool HasIndex(string name) => _indexes.Contains(UnquoteIdentifier(name));

            public void AddUniqueConstraint(string name, string[] columns)
            {
                _uniqueConstraintNames.Add(name);
                if (columns.Length > 0)
                    _uniqueColumnSets.Add(columns);
            }

            public bool HasUnique(string name, IEnumerable<Column> columns)
            {
                if (!string.IsNullOrEmpty(name) && _uniqueConstraintNames.Contains(UnquoteIdentifier(name)))
                    return true;

                var expected = columns.Select(c => UnquoteIdentifier(c.Name)).ToArray();
                if (expected.Length == 0)
                    return true;

                foreach (var actual in _uniqueColumnSets)
                {
                    if (actual.Length != expected.Length)
                        continue;
                    var match = true;
                    for (var i = 0; i < expected.Length; i++)
                    {
                        if (!string.Equals(actual[i], expected[i], StringComparison.OrdinalIgnoreCase))
                        {
                            match = false;
                            break;
                        }
                    }
                    if (match)
                        return true;
                }
                return false;
            }
        }
    }
}
