using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Logging;
using NHibernate.Cfg;
using Npgsql;

namespace DiIiS_NA.Core.Storage.AccountDataBase
{
    public static class AccountDatabaseIndexes
    {
        public readonly record struct IndexDefinition(
            string Name,
            string Table,
            string[] KeyExpressions,
            string Predicate = null)
        {
            public string CreateSql =>
                Predicate == null
                    ? $"CREATE INDEX IF NOT EXISTS {Name} ON {Table} ({string.Join(", ", KeyExpressions)})"
                    : $"CREATE INDEX IF NOT EXISTS {Name} ON {Table} ({string.Join(", ", KeyExpressions)}) WHERE {Predicate}";
        }

        public readonly record struct IndexEnsureResult(int Created, int Skipped, bool PermissionDenied);

        private sealed record ExistingIndex(
            string Table,
            string Name,
            string AccessMethod,
            bool IsValid,
            string Predicate,
            string[] KeyExpressions);

        private static readonly Logger Logger = LogManager.CreateLogger("DB");
        private static readonly object WarningLock = new();
        private static readonly HashSet<string> PermissionWarnedTargets = new(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<IndexDefinition> Definitions { get; } =
        [
            new("idx_items_dbtoon_id", "items", ["dbtoon_id"], "dbtoon_id IS NOT NULL"),
            new("idx_items_stash", "items", ["dbgameaccount_id", "ishardcore"], "dbtoon_id IS NULL"),
            new("idx_toons_dbgameaccount_id", "toons", ["dbgameaccount_id"]),
            new("idx_quests_dbtoon_quest", "quests", ["dbtoon_id", "questid"]),
            new("idx_skills_dbtoon_id", "skills", ["dbtoon_id"]),
            new("idx_hireling_data_dbtoon_class", "hireling_data", ["dbtoon_id", "class"]),
            new("idx_achievements_ga_ach", "achievements", ["dbgameaccount_id", "achievementid"]),
            new("idx_craft_data_dbgameaccount_id", "craft_data", ["dbgameaccount_id"]),
            new("idx_account_relations_listowner", "account_relations", ["listowner_id"]),
            new("idx_mail_dbtoon_claimed", "mail", ["dbtoon_id", "claimed"]),
            new("idx_accounts_lower_email", "accounts", ["lower(email)"]),
            new("idx_accounts_lower_saltedticket", "accounts", ["lower(saltedticket)"]),
            new("idx_accounts_battletag", "accounts", ["battletagname", "hashcode"]),
            new("idx_accounts_discordid", "accounts", ["discordid"], "discordid <> 0"),
            new("idx_collection_editions_dbaccount", "collection_editions", ["dbaccount_id"]),
            new("idx_collection_editions_claimedtoon", "collection_editions", ["claimedtoon_id"], "claimedtoon_id IS NOT NULL"),
            new("idx_guild_members_ga_guild", "guild_members", ["dbgameaccount_id", "dbguild_id"]),
            new("idx_guild_news_guild", "guild_news", ["dbguild_id"])
        ];

        public static IndexEnsureResult Ensure(Configuration config)
        {
            var rawConnectionString = config?.GetProperty(NHibernate.Cfg.Environment.ConnectionString)?.Trim();
            if (string.IsNullOrWhiteSpace(rawConnectionString))
                return new IndexEnsureResult(0, 0, false);

            var builder = new NpgsqlConnectionStringBuilder(rawConnectionString);
            var targetKey = $"{builder.Host}:{builder.Port}/{builder.Database}@{builder.Username}";

            lock (WarningLock)
            {
                if (PermissionWarnedTargets.Contains(targetKey))
                    return new IndexEnsureResult(0, Definitions.Count, true);
            }

            using var conn = new NpgsqlConnection(builder.ConnectionString);
            conn.Open();

            var targetTables = Definitions.Select(d => d.Table).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var existingTables = LoadExistingTables(conn, targetTables);
            var existingIndexes = LoadExistingIndexes(conn, targetTables);

            var created = 0;
            var skipped = 0;
            var analyzedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var def in Definitions)
            {
                if (!existingTables.Contains(def.Table))
                {
                    skipped++;
                    continue;
                }

                if (IsCovered(def, existingIndexes))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    using var cmd = new NpgsqlCommand(def.CreateSql, conn) { CommandTimeout = 0 };
                    cmd.ExecuteNonQuery();
                    created++;
                    analyzedTables.Add(def.Table);
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
                {
                    WarnPermissionDeniedOnce(targetKey, ex.MessageText);
                    return new IndexEnsureResult(created, skipped + (Definitions.Count - created - skipped), true);
                }
                catch (PostgresException ex)
                {
                    // Full disk, another server creating it at the same time, a customised table...
                    // The server works without the index, only slower, and the next startup tries again.
                    Logger.Warn("Cannot create account database index {0} ({1}). Server will continue without it.",
                        def.Name, ex.MessageText);
                    skipped++;
                }
            }

            foreach (var table in analyzedTables)
            {
                try
                {
                    using var analyze = new NpgsqlCommand($"ANALYZE {table}", conn) { CommandTimeout = 0 };
                    analyze.ExecuteNonQuery();
                }
                catch (PostgresException)
                {
                    // ANALYZE is optional; statistics will still be updated by autovacuum.
                }
            }

            if (created > 0)
                Logger.Info("Created {0} account database index(es).", created);

            return new IndexEnsureResult(created, skipped, false);
        }

        private static void WarnPermissionDeniedOnce(string targetKey, string detail)
        {
            bool shouldLog;
            lock (WarningLock)
                shouldLog = PermissionWarnedTargets.Add(targetKey);

            if (shouldLog)
            {
                Logger.Warn(
                    "Cannot create account database indexes (insufficient privileges: {0}). " +
                    "Server will continue without creating missing indexes; run once as the table owner to create them.",
                    detail);
            }
        }

        private static HashSet<string> LoadExistingTables(NpgsqlConnection conn, string[] tables)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var cmd = new NpgsqlCommand(@"
SELECT c.relname
FROM pg_catalog.pg_class c
WHERE c.relkind IN ('r', 'p')
  AND pg_catalog.pg_table_is_visible(c.oid)
  AND c.relname = ANY(@tables)", conn);
            cmd.Parameters.AddWithValue("tables", tables);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                result.Add(reader.GetString(0));
            return result;
        }

        private static List<ExistingIndex> LoadExistingIndexes(NpgsqlConnection conn, string[] tables)
        {
            var result = new List<ExistingIndex>();
            using var cmd = new NpgsqlCommand(@"
SELECT
    t.relname,
    idx.relname,
    am.amname,
    i.indisvalid,
    pg_catalog.pg_get_expr(i.indpred, i.indrelid),
    ARRAY(
        SELECT pg_catalog.pg_get_indexdef(i.indexrelid, k, false)
        FROM generate_series(1, i.indnkeyatts) AS k
    )
FROM pg_catalog.pg_index i
JOIN pg_catalog.pg_class idx ON idx.oid = i.indexrelid
JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
JOIN pg_catalog.pg_am am ON am.oid = idx.relam
WHERE pg_catalog.pg_table_is_visible(t.oid)
  AND t.relname = ANY(@tables)", conn);
            cmd.Parameters.AddWithValue("tables", tables);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new ExistingIndex(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetBoolean(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetFieldValue<string[]>(5)));
            }
            return result;
        }

        private static bool IsCovered(IndexDefinition desired, List<ExistingIndex> existingIndexes)
        {
            var desiredKeys = desired.KeyExpressions.Select(NormalizeExpr).ToArray();
            var desiredPred = desired.Predicate == null ? null : NormalizeExpr(desired.Predicate);

            foreach (var existing in existingIndexes)
            {
                if (!existing.IsValid)
                    continue;
                if (!string.Equals(existing.Table, desired.Table, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(existing.Name, desired.Name, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.Equals(existing.AccessMethod, "btree", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (existing.KeyExpressions.Length < desiredKeys.Length)
                    continue;

                var keysMatch = true;
                for (var i = 0; i < desiredKeys.Length; i++)
                {
                    if (!string.Equals(NormalizeExpr(existing.KeyExpressions[i]), desiredKeys[i], StringComparison.Ordinal))
                    {
                        keysMatch = false;
                        break;
                    }
                }
                if (!keysMatch)
                    continue;

                // An unpredicated index covers both unpredicated and partial definitions on the same leading keys.
                if (existing.Predicate == null)
                    return true;
                if (desiredPred != null && string.Equals(NormalizeExpr(existing.Predicate), desiredPred, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        private static string NormalizeExpr(string expr)
        {
            var s = expr.Trim().ToLowerInvariant();
            // PostgreSQL decompiles lower(email) as lower((email)::text); strip canonical casts.
            s = Regex.Replace(s, @"\(([a-z_][a-z0-9_]*)\)::(?:character varying|text|bigint|integer|smallint)\b", "$1");
            s = Regex.Replace(s, @"::(?:character varying|text|bigint|integer|smallint)\b", "");
            s = s.Replace("!=", "<>");
            s = Regex.Replace(s, @"\s+", " ");
            s = s.Replace("( ", "(").Replace(" )", ")");
            s = UnwrapOuterParens(s);
            return s;
        }

        private static string UnwrapOuterParens(string s)
        {
            while (s.Length >= 2 && s[0] == '(' && s[^1] == ')')
            {
                var depth = 0;
                var wrapsWhole = true;
                for (var i = 0; i < s.Length - 1; i++)
                {
                    if (s[i] == '(') depth++;
                    else if (s[i] == ')')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            wrapsWhole = false;
                            break;
                        }
                    }
                }
                if (!wrapsWhole) break;
                s = s[1..^1].Trim();
            }
            return s;
        }
    }
}
