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

        // One catalog query for mapped objects visible on search_path. Keys use PostgreSQL's stored casing
        // (exact for quoted table names like "DRLG_Container", lowercase for unquoted identifiers).
        private const string CatalogQuery = @"
SELECT 't:' || c.relname FROM pg_catalog.pg_class c
WHERE c.relkind IN ('r', 'p') AND pg_catalog.pg_table_is_visible(c.oid)
UNION ALL
SELECT 'c:' || c.relname || '.' || a.attname FROM pg_catalog.pg_class c
JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid
WHERE c.relkind IN ('r', 'p') AND a.attnum > 0 AND NOT a.attisdropped AND pg_catalog.pg_table_is_visible(c.oid)
UNION ALL
SELECT 'p:' || c.relname FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
WHERE con.contype = 'p' AND pg_catalog.pg_table_is_visible(c.oid)
UNION ALL
SELECT 'f:' || c.relname || '.' || con.conname FROM pg_catalog.pg_constraint con
JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
WHERE con.contype = 'f' AND pg_catalog.pg_table_is_visible(c.oid)
UNION ALL
SELECT 'i:' || t.relname || '.' || idx.relname FROM pg_catalog.pg_index i
JOIN pg_catalog.pg_class idx ON idx.oid = i.indexrelid
JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
WHERE i.indisvalid AND pg_catalog.pg_table_is_visible(t.oid)
UNION ALL
SELECT 's:' || c.relname FROM pg_catalog.pg_class c
WHERE c.relkind = 'S' AND pg_catalog.pg_table_is_visible(c.oid)";

        // Returns true if full SchemaUpdate ran, false if the single-query catalog check confirmed everything exists.
        public static bool Update(Configuration cfg, bool script = true)
        {
            if (IsComplete(cfg)) return false;

            var update = new SchemaUpdate(cfg);
            update.Execute(script, true);
            foreach (var ex in update.Exceptions)
                if (IsConnectionFailure(ex))
                    ExceptionDispatchInfo.Capture(ex).Throw();
            return true;
        }

        public static bool IsComplete(Configuration cfg)
        {
            var connStr = cfg?.GetProperty(NHibernate.Cfg.Environment.ConnectionString)?.Trim();
            if (string.IsNullOrWhiteSpace(connStr)) return false;

            var dialect = Dialect.GetDialect(cfg.Properties);
            if (dialect is not PostgreSQLDialect) return false;

            cfg.BuildMappings();
            if (!TryBuildExpectedKeys(cfg, dialect, out var expected)) return false;

            var existing = new HashSet<string>(StringComparer.Ordinal);
            using var conn = new NpgsqlConnection(connStr);
            conn.Open();
            using var cmd = new NpgsqlCommand(CatalogQuery, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                existing.Add(reader.GetString(0));

            return expected.IsSubsetOf(existing);
        }

        // Fall back to full SchemaUpdate whenever mappings use features this server does not rely on
        // (schemas/catalogs, unique constraints, quoted columns/sequences, auxiliary objects, non-sequence generators).
        // Quoted table names (DRLG_Container, DRLG_Tile) are supported via exact-case keys.
        private static bool TryBuildExpectedKeys(Configuration cfg, Dialect dialect, out HashSet<string> expected)
        {
            expected = new HashSet<string>(StringComparer.Ordinal);
            if (AuxiliaryObjectsField?.GetValue(cfg) is ICollection aux && aux.Count > 0) return false;
            if (!string.IsNullOrEmpty(cfg.GetProperty(NHibernate.Cfg.Environment.DefaultCatalog)) ||
                !string.IsNullOrEmpty(cfg.GetProperty(NHibernate.Cfg.Environment.DefaultSchema)))
                return false;

            var tables = cfg.ClassMappings.Select(pc => pc.Table)
                .Concat(cfg.ClassMappings.SelectMany(pc => pc.JoinIterator.Select(j => j.Table)))
                .Concat(cfg.CollectionMappings.Select(c => c.CollectionTable))
                .Where(t => t != null && t.IsPhysicalTable)
                .Distinct();

            foreach (var table in tables)
            {
                if (!string.IsNullOrEmpty(table.Schema) || !string.IsNullOrEmpty(table.Catalog) ||
                    HasSpecialChars(table.Name) || table.UniqueKeyIterator.Any())
                    return false;

                var tKey = table.IsQuoted ? table.Name : table.Name.ToLowerInvariant();
                expected.Add("t:" + tKey);

                foreach (var col in table.ColumnIterator)
                {
                    if (col.IsQuoted || col.Unique || HasSpecialChars(col.Name)) return false;
                    expected.Add("c:" + tKey + "." + col.Name.ToLowerInvariant());
                }

                if (table.HasPrimaryKey) expected.Add("p:" + tKey);

                foreach (var fk in table.ForeignKeyIterator)
                {
                    if (!fk.HasPhysicalConstraint) continue;
                    if (HasSpecialChars(fk.Name)) return false;
                    expected.Add("f:" + tKey + "." + fk.Name.ToLowerInvariant());
                }

                foreach (var idx in table.IndexIterator)
                {
                    if (HasSpecialChars(idx.Name)) return false;
                    expected.Add("i:" + tKey + "." + idx.Name.ToLowerInvariant());
                }
            }

            foreach (var pc in cfg.ClassMappings)
                if (!pc.IsInherited && pc is RootClass root && !TryAddSequence(pc.Identifier, dialect, root, expected))
                    return false;

            foreach (var coll in cfg.CollectionMappings)
                if (coll.IsIdentified && coll is IdentifierCollection idColl && !TryAddSequence(idColl.Identifier, dialect, null, expected))
                    return false;

            return true;
        }

        private static bool TryAddSequence(IKeyValue identifier, Dialect dialect, RootClass root, HashSet<string> expected)
        {
            if (identifier == null) return true;
            var generator = identifier.CreateIdentifierGenerator(dialect, null, null, root);
            if (generator is not IPersistentIdentifierGenerator persistent) return true;
            if (persistent is not SequenceGenerator) return false;

            var key = persistent.GeneratorKey()?.ToString();
            if (string.IsNullOrWhiteSpace(key) || HasSpecialChars(key)) return false;
            expected.Add("s:" + key.ToLowerInvariant());
            return true;
        }

        private static bool HasSpecialChars(string name) =>
            string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '"', '`', '.' }) >= 0;

        private static bool IsConnectionFailure(Exception ex)
        {
            for (var cur = ex; cur != null; cur = cur.InnerException)
            {
                if (cur is PostgresException pg)
                    return pg.SqlState != null && (pg.SqlState.StartsWith("08", StringComparison.Ordinal) ||
                                                   pg.SqlState.StartsWith("57P", StringComparison.Ordinal));
                if (cur is NpgsqlException or IOException or SocketException or TimeoutException)
                    return true;
            }
            return false;
        }
    }
}
