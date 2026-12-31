using System.Collections;
using System.Data;
using System.Data.Common;
using System.Reflection;
using D3.Guild;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.GuildSystem;
using FluentNHibernate;
using NHibernate.Cfg;
using NHibernate.Driver;
using NHibernate.SqlCommand;
using NHibernate.SqlTypes;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

public sealed class CountingNpgsqlDriver : NpgsqlDriver
{
    internal static readonly List<string> Statements = new();

    public override DbCommand GenerateCommand(CommandType type, SqlString sqlString, SqlType[] parameterTypes)
    {
        lock (Statements)
            Statements.Add(sqlString.ToString());
        return base.GenerateCommand(type, sqlString, parameterTypes);
    }
}

static class StartupPreloadChecks
{
    public static void Run(string configPath)
    {
        var config = new Configuration().Configure(Path.GetFullPath(configPath));
        var connection = new NpgsqlConnectionStringBuilder(config.GetProperty("connection.connection_string"));
        Require(connection.Host is "localhost" or "127.0.0.1" or "::1", "Database checks require a local PostgreSQL server");
        connection.Pooling = false;

        var gameAccountManagerType = typeof(Account).Assembly.GetType("DiIiS_NA.LoginServer.AccountsSystem.GameAccountManager")!;
        var preLoadGameAccounts = gameAccountManagerType.GetMethod("PreLoadGameAccounts", BindingFlags.Static | BindingFlags.Public)!;
        var loadedGameAccounts = (IDictionary)gameAccountManagerType.GetField("LoadedGameAccounts", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!;
        var programType = typeof(Account).Assembly.GetType("DiIiS_NA.Program")!;
        var watchdogField = programType.GetField("Watchdog", BindingFlags.Static | BindingFlags.Public)!;
        var factoryField = typeof(SessionProvider).GetField("_sessionFactory", BindingFlags.NonPublic | BindingFlags.Static)!;

        var previousWatchdog = watchdogField.GetValue(null);
        if (previousWatchdog == null)
            watchdogField.SetValue(null, new Watchdog());

        using var admin = new NpgsqlConnection(connection.ConnectionString);
        admin.Open();
        var database = "startup_preload_" + Guid.NewGuid().ToString("N");
        new NpgsqlCommand($"CREATE DATABASE {database}", admin).ExecuteNonQuery();
        try
        {
            connection.Database = database;
            config.SetProperty("connection.connection_string", connection.ConnectionString);
            config.SetProperty("connection.driver_class", typeof(CountingNpgsqlDriver).AssemblyQualifiedName);
            config.AddMappingsFromAssembly(typeof(DBAccount).Assembly);
            new SchemaExport(config).Create(false, true);

            using var factory = config.BuildSessionFactory();
            var previousFactory = factoryField.GetValue(null);
            factoryField.SetValue(null, factory);
            try
            {
                using var sql = new NpgsqlConnection(connection.ConnectionString);
                sql.Open();

                void Exec(string text)
                {
                    using var cmd = new NpgsqlCommand(text, sql);
                    cmd.ExecuteNonQuery();
                }

                void ClearLoaded()
                {
                    AccountManager.LoadedAccounts.Clear();
                    loadedGameAccounts.Clear();
                    GuildManager.Guilds.Clear();
                }

                List<string> RunStartupAndCount(out bool anyAccounts)
                {
                    ClearLoaded();
                    lock (CountingNpgsqlDriver.Statements)
                        CountingNpgsqlDriver.Statements.Clear();

                    anyAccounts = DBSessions.SessionAny<DBAccount>();
                    AccountManager.PreLoadAccounts();
                    preLoadGameAccounts.Invoke(null, null);
                    GuildManager.PreLoadGuilds();

                    lock (CountingNpgsqlDriver.Statements)
                        return CountingNpgsqlDriver.Statements.ToList();
                }

                // 1. Empty database: SessionAny is false and preloads stay empty with minimal queries.
                var emptySql = RunStartupAndCount(out var anyEmpty);
                Require(!anyEmpty, "Expected SessionAny<DBAccount>() to be false on empty database");
                Require(AccountManager.LoadedAccounts.Count == 0 && loadedGameAccounts.Count == 0 && GuildManager.Guilds.Count == 0,
                    "Expected empty managers on empty database");
                Require(emptySql.Count <= 4, $"Expected <= 4 queries on empty database, got {emptySql.Count}");

                // 2. Scaling check: query count must stay constant between 10 accounts and 80 accounts.
                SeedScale(Exec, 10, 2, 10, 10);
                var smallSql = RunStartupAndCount(out var anySmall);
                Require(anySmall, "Expected SessionAny<DBAccount>() to be true with 10 accounts");
                Require(AccountManager.LoadedAccounts.Count == 10 && loadedGameAccounts.Count == 10 && GuildManager.Guilds.Count == 2,
                    "10-account seed did not load expected counts");

                SeedScale(Exec, 80, 8, 80, 40);
                var largeSql = RunStartupAndCount(out var anyLarge);
                Require(anyLarge, "Expected SessionAny<DBAccount>() to be true with 80 accounts");
                Require(AccountManager.LoadedAccounts.Count == 80 && loadedGameAccounts.Count == 80 && GuildManager.Guilds.Count == 8,
                    "80-account seed did not load expected counts");
                Require(smallSql.Count <= 10, $"Expected <= 10 queries for 10 accounts, got {smallSql.Count}");
                Require(largeSql.Count == smallSql.Count,
                    $"Startup query count grew with accounts: 10 accounts={smallSql.Count}, 80 accounts={largeSql.Count}");
                Require(!largeSql.Any(s => s.Contains("achievements", StringComparison.OrdinalIgnoreCase)),
                    "PreLoadGameAccounts queried achievements table even though achievements are loaded lazily");
                Require(largeSql[0].Contains("limit", StringComparison.OrdinalIgnoreCase) || largeSql[0].Contains("exists", StringComparison.OrdinalIgnoreCase),
                    $"Expected SessionAny<DBAccount>() to use LIMIT or EXISTS, got: {largeSql[0]}");

                // 3. Full state verification including odd rows.
                SeedStateAndOddRows(Exec);
                RunStartupAndCount(out var anyOdd);
                Require(anyOdd, "Expected accounts to exist in odd-rows fixture");

                Require(AccountManager.LoadedAccounts.Count == 5, $"Expected 5 accounts, got {AccountManager.LoadedAccounts.Count}");
                var alice = AccountManager.LoadedAccounts[1];
                Require(alice.Email == "alice@test" && alice.BattleTagRaw == "Alice#1001", $"Unexpected Alice metadata: {alice.Email} {alice.BattleTagRaw}");
                Require(alice.FriendsIds.SequenceEqual(new ulong[] { 2, 3, 99999 }),
                    $"Unexpected Alice friends (including deleted target 99999): [{string.Join(",", alice.FriendsIds)}]");
                Require(alice.IgnoreIds.SequenceEqual(new ulong[] { 4, 99998 }),
                    $"Unexpected Alice ignores (including deleted target 99998): [{string.Join(",", alice.IgnoreIds)}]");
                Require(AccountManager.LoadedAccounts[5].GameAccount == null, "Account without game account should have null GameAccount");

                Require(loadedGameAccounts.Count == 4, $"Expected 4 game accounts, got {loadedGameAccounts.Count}");
                var ga1 = (GameAccount)loadedGameAccounts[1UL]!;
                var ga2 = (GameAccount)loadedGameAccounts[2UL]!;
                var ga3 = (GameAccount)loadedGameAccounts[3UL]!;
                Require(ga1.Owner == alice && ga1.Owner.BattleTagRaw == "Alice#1001", "GameAccount 1 owner mismatch");
                Require(ga2.BannerConfiguration.BannerShape == 189701627, "Null banner did not initialize default banner");

                // Verify lazy achievement loading when actually read.
                lock (CountingNpgsqlDriver.Statements)
                    CountingNpgsqlDriver.Statements.Clear();
                var aliceAchs = ga1.Achievements;
                Require(aliceAchs.Count == 2 && aliceAchs.Any(a => a.AchievementId == 74987243307766 && a.Completion == 1700000500),
                    "Lazy achievements read did not return expected completed achievements");

                // Verify guilds: clan, community, empty guild, null-owner guild, deleted-owner guild.
                Require(GuildManager.Guilds.Count == 5, $"Expected 5 guilds, got {GuildManager.Guilds.Count}");
                var clan = GuildManager.Guilds[1];
                Require(clan.IsClan && clan.Name == "AlphaClan" && clan.Prefix == "ALP", "Clan metadata mismatch");
                Require(clan.Owner == ga1 && clan.Owner.Owner.BattleTagRaw == "Alice#1001", "Clan owner mismatch");
                Require(clan.Ranks.Count == 3 && clan.Ranks[1].RankName == "Leader" && clan.Ranks[2].RankName == "Officer", "Clan ranks mismatch");
                Require(clan.NewsTime == 1700002500UL, $"Expected clan NewsTime 1700002500, got {clan.NewsTime}");
                Require(clan.Members.Count == 2 && clan.Members[ga1].Rank == 1 && clan.Members[ga1].Note == "Boss note" && clan.Members[ga3].Rank == 2,
                    "Clan members mismatch");
                Require(clan.ParagonRatings.Count == 2 && clan.ParagonRatings[ga1] == 123 && clan.ParagonRatings[ga3] == 777,
                    "Clan ParagonRatings mismatch");

                var community = GuildManager.Guilds[2];
                Require(!community.IsClan && community.Members.Count == 1 && community.ParagonRatings.Count == 0 && community.NewsTime == 1700003000UL,
                    "Community guild state mismatch");

                var emptyClan = GuildManager.Guilds[3];
                Require(emptyClan.Members.Count == 0 && emptyClan.ParagonRatings.Count == 0 && emptyClan.NewsTime == 1700004000UL,
                    "Empty guild state mismatch");

                var nullOwnerClan = GuildManager.Guilds[4];
                Require(nullOwnerClan.Owner == null && nullOwnerClan.Members.Count == 1 && nullOwnerClan.ParagonRatings[(GameAccount)loadedGameAccounts[4UL]!] == 99,
                    "Guild with NULL creator_id did not load cleanly");

                var deletedOwnerClan = GuildManager.Guilds[5];
                Require(deletedOwnerClan.Owner == null && deletedOwnerClan.Members.Count == 0 && deletedOwnerClan.Ranks.Count == 0,
                    "Guild with deleted creator/member and NULL ranks did not load cleanly");

                // Updating a preloaded DBGuildMember after PreLoadGuilds closes its session must work without LazyInitializationException.
                clan.Members[ga1].Note = "UpdatedNote";
                DBSessions.SessionUpdate(clan.Members[ga1]);
                var reloadedMember = DBSessions.SessionGet<DBGuildMember>(clan.Members[ga1].Id);
                Require(reloadedMember.Note == "UpdatedNote" && reloadedMember.DBGuild.Id == 1 && reloadedMember.DBGameAccount.Id == 1,
                    "Updating preloaded DBGuildMember failed after session close");
            }
            finally
            {
                AccountManager.LoadedAccounts.Clear();
                loadedGameAccounts.Clear();
                GuildManager.Guilds.Clear();
                factoryField.SetValue(null, previousFactory);
            }
        }
        finally
        {
            watchdogField.SetValue(null, previousWatchdog);
            new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", admin).ExecuteNonQuery();
        }
    }

    static void SeedScale(Action<string> exec, int accounts, int guilds, int members, int news)
    {
        exec("TRUNCATE accounts, game_accounts, toons, achievements, account_relations, guilds, guild_members, guild_news RESTART IDENTITY CASCADE;");
        exec($@"
INSERT INTO accounts (id, email, discordtag, discordid, banned, salt, passwordverifier, saltedticket, battletagname, hashcode, referralcode, inviteeaccount_id, money, userlevel, lastonline, hasrename, renamecooldown)
SELECT g, 'u' || g || '@test', '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa u' || g || '@test', 'User' || g, 1000 + g, g, NULL, 0, 'User', 1700000000, false, 0
FROM generate_series(1, {accounts}) AS g;

INSERT INTO game_accounts (
  id, dbaccount_id, lastonline, lastplayedhero_id, flags, banner, seentutorials, bossprogress, stashicons,
  paragonlevel, paragonlevelhardcore, experience, experiencehardcore, gold, hardcoregold, platinum, hardplatinum,
  rmtcurrency, hardrmtcurrency, bloodshards, hardcorebloodshards, stashsize, hardcorestashsize, seasonstashsize, hardseasonstashsize,
  eliteskilled, hardeliteskilled, totalkilled, hardtotalkilled, totalgold, hardtotalgold, totalbloodshards, hardtotalbloodshards,
  totalbounties, totalbountieshardcore, totalrifts, totalriftshardcore, challengerewardearned, challengetried, altarnodes, hardaltarnodes,
  pvptotalkilled, hardpvptotalkilled, pvptotalwins, hardpvptotalwins, pvptotalgold, hardpvptotalgold,
  craftitem1, hardcraftitem1, craftitem2, hardcraftitem2, craftitem3, hardcraftitem3, craftitem4, hardcraftitem4, craftitem5, hardcraftitem5,
  bigportalkey, hardbigportalkey, primordialashes, hardprimordialashes, leorikkey, hardleorikkey,
  vialofputridness, hardvialofputridness, idolofterror, hardidolofterror, heartoffright, hardheartoffright,
  horadrica1, hardhoradrica1, horadrica2, hardhoradrica2, horadrica3, hardhoradrica3, horadrica4, hardhoradrica4, horadrica5, hardhoradrica5
)
SELECT g, g, 1700000000, NULL, 0,
  decode('08fbbbba5a108dc2e9c805188ad0f4d40c20a98e94d90628a98e94d9063099e0accf0738bcc4bae4034082b29fc60f4801','hex'),
  decode(repeat('00',33),'hex'), decode('ffffffffff','hex'), decode('00000000','hex'),
  g * 10, 0, 7200000, 7200000, 0,0,0,0,0,0,0,0,350,350,350,350,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0
FROM generate_series(1, {accounts}) AS g;

INSERT INTO achievements (id, dbgameaccount_id, achievementid, completetime, ishardcore, quantity, criteria)
SELECT ((g - 1) * 4) + a, g, 74987243307000 + a, 1700000000, false, 0, ''::bytea
FROM generate_series(1, {accounts}) AS g, generate_series(1, 4) AS a;

INSERT INTO account_relations (id, listowner_id, listtarget_id, type)
SELECT ((g - 1) * 3) + r, g, 1 + ((g + r) % {accounts}), CASE WHEN r = 3 THEN 'IGNORE' ELSE 'FRIEND' END
FROM generate_series(1, {accounts}) AS g, generate_series(1, 3) AS r;

INSERT INTO guilds (id, name, tag, description, motd, category, language, islfm, isinviterequired, rating, creator_id, ranks, disbanded)
SELECT g, 'Clan' || g, 'C' || g, '', '', 1, 1, false, true, 0, g, ''::bytea, false
FROM generate_series(1, {guilds}) AS g;

INSERT INTO guild_members (id, dbguild_id, dbgameaccount_id, note, rank)
SELECT m, 1 + ((m - 1) % {guilds}), m, 'M' || m, CASE WHEN m <= {guilds} THEN 1 ELSE 4 END
FROM generate_series(1, {members}) AS m;

INSERT INTO guild_news (id, dbguild_id, dbgameaccount_id, type, time, data)
SELECT n, 1 + ((n - 1) % {guilds}), 1, 1, 1700000000 + n, ''::bytea
FROM generate_series(1, {news}) AS n;
");
    }

    static void SeedStateAndOddRows(Action<string> exec)
    {
        var clanRanksHex = Convert.ToHexString(RankList.CreateBuilder()
            .AddRanks(Rank.CreateBuilder().SetRankId(1).SetRankOrder(1).SetName("Leader").SetPermissions(4294967295))
            .AddRanks(Rank.CreateBuilder().SetRankId(2).SetRankOrder(2).SetName("Officer").SetPermissions(212943))
            .AddRanks(Rank.CreateBuilder().SetRankId(4).SetRankOrder(4).SetName("Member").SetPermissions(4163))
            .Build().ToByteArray());
        var commRanksHex = Convert.ToHexString(RankList.CreateBuilder()
            .AddRanks(Rank.CreateBuilder().SetRankId(1).SetRankOrder(1).SetName("Leader").SetPermissions(4294967295))
            .Build().ToByteArray());

        exec("TRUNCATE accounts, game_accounts, toons, achievements, account_relations, guilds, guild_members, guild_news RESTART IDENTITY CASCADE;");
        exec($@"
SET session_replication_role = replica;
INSERT INTO accounts (id, email, discordtag, discordid, banned, salt, passwordverifier, saltedticket, battletagname, hashcode, referralcode, inviteeaccount_id, money, userlevel, lastonline, hasrename, renamecooldown) VALUES
  (1, 'alice@test',  '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa alice@test',  'Alice', 1001, 1, NULL, 0, 'Owner', 1700000101, false, 0),
  (2, 'bob@test',    '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa bob@test',    'Bob',   2002, 2, NULL, 0, 'GM',    1700000102, false, 0),
  (3, 'carol@test',  '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa carol@test',  'Carol', 3003, 3, NULL, 0, 'User',  1700000103, false, 0),
  (4, 'dave@test',   '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa dave@test',   'Dave',  4004, 4, NULL, 0, 'User',  1700000104, false, 0),
  (5, 'nogacc@test', '', 0, false, decode(repeat('11',32),'hex'), decode(repeat('22',128),'hex'), 'pw asa nogacc@test', 'NoGa',  5005, 5, NULL, 0, 'User',  1700000105, false, 0);

INSERT INTO account_relations (id, listowner_id, listtarget_id, type) VALUES
  (1, 1, 2, 'FRIEND'), (2, 1, 3, 'FRIEND'), (3, 1, 2, 'FRIEND'), (4, 1, 99999, 'FRIEND'),
  (5, 1, 4, 'IGNORE'), (6, 1, 99998, 'IGNORE'), (7, 1, NULL, 'FRIEND'), (8, 2, 1, 'FRIEND');

INSERT INTO game_accounts (
  id, dbaccount_id, lastonline, lastplayedhero_id, flags, banner, seentutorials, bossprogress, stashicons,
  paragonlevel, paragonlevelhardcore, experience, experiencehardcore, gold, hardcoregold, platinum, hardplatinum,
  rmtcurrency, hardrmtcurrency, bloodshards, hardcorebloodshards, stashsize, hardcorestashsize, seasonstashsize, hardseasonstashsize,
  eliteskilled, hardeliteskilled, totalkilled, hardtotalkilled, totalgold, hardtotalgold, totalbloodshards, hardtotalbloodshards,
  totalbounties, totalbountieshardcore, totalrifts, totalriftshardcore, challengerewardearned, challengetried, altarnodes, hardaltarnodes,
  pvptotalkilled, hardpvptotalkilled, pvptotalwins, hardpvptotalwins, pvptotalgold, hardpvptotalgold,
  craftitem1, hardcraftitem1, craftitem2, hardcraftitem2, craftitem3, hardcraftitem3, craftitem4, hardcraftitem4, craftitem5, hardcraftitem5,
  bigportalkey, hardbigportalkey, primordialashes, hardprimordialashes, leorikkey, hardleorikkey,
  vialofputridness, hardvialofputridness, idolofterror, hardidolofterror, heartoffright, hardheartoffright,
  horadrica1, hardhoradrica1, horadrica2, hardhoradrica2, horadrica3, hardhoradrica3, horadrica4, hardhoradrica4, horadrica5, hardhoradrica5
) VALUES
  (1, 1, 1700000201, NULL, 0, decode('08fbbbba5a108dc2e9c805188ad0f4d40c20a98e94d90628a98e94d9063099e0accf0738bcc4bae4034082b29fc60f4801','hex'), decode(repeat('00',33),'hex'), decode('ffffffffff','hex'), decode('00000000','hex'), 123, 0, 7200000, 7200000, 0,0,0,0,0,0,0,0,350,350,350,350,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),
  (2, 2, 1700000202, NULL, 0, NULL, decode(repeat('00',33),'hex'), decode('ffffffffff','hex'), decode('00000000','hex'), 456, 0, 7200000, 7200000, 0,0,0,0,0,0,0,0,350,350,350,350,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),
  (3, 3, 1700000203, NULL, 0, decode('08fbbbba5a108dc2e9c805188ad0f4d40c20a98e94d90628a98e94d9063099e0accf0738bcc4bae4034082b29fc60f4801','hex'), decode(repeat('00',33),'hex'), decode('ffffffffff','hex'), decode('00000000','hex'), 777, 0, 7200000, 7200000, 0,0,0,0,0,0,0,0,350,350,350,350,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),
  (4, 4, 1700000204, NULL, 0, decode('08fbbbba5a108dc2e9c805188ad0f4d40c20a98e94d90628a98e94d9063099e0accf0738bcc4bae4034082b29fc60f4801','hex'), decode(repeat('00',33),'hex'), decode('ffffffffff','hex'), decode('00000000','hex'), 99,  0, 7200000, 7200000, 0,0,0,0,0,0,0,0,350,350,350,350,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0);

INSERT INTO achievements (id, dbgameaccount_id, achievementid, completetime, ishardcore, quantity, criteria) VALUES
  (1, 1, 74987243307766, 1700000500, false, 0, ''::bytea),
  (2, 1, 74987243307780, 1700000600, false, 0, ''::bytea);

INSERT INTO guilds (id, name, tag, description, motd, category, language, islfm, isinviterequired, rating, creator_id, ranks, disbanded) VALUES
  (1, 'AlphaClan', 'ALP', 'Alpha desc', 'Alpha motd', 1, 2, true,  true,  42, 1,     decode('{clanRanksHex}','hex'), false),
  (2, 'BetaComm',  '',    'Beta desc',  'Beta motd',  3, 1, false, false, 0,  2,     decode('{commRanksHex}','hex'), false),
  (3, 'EmptyClan', 'EMP', 'No members', '',           1, 1, false, true,  0,  3,     ''::bytea, false),
  (4, 'NoOwner',   'NOW', 'Null owner', '',           1, 1, false, true,  0,  NULL,  ''::bytea, false),
  (5, 'GhostClan', 'GHO', 'Deleted',    '',           1, 1, false, true,  0,  88888, NULL,      false);

INSERT INTO guild_members (id, dbguild_id, dbgameaccount_id, note, rank) VALUES
  (1, 1, 1, 'Boss note', 1), (2, 1, 3, 'Officer note', 2), (3, 2, 2, 'Comm leader', 1), (4, 4, 4, 'Orphan member', 4), (5, 5, 88888, 'Ghost', 4);

INSERT INTO guild_news (id, dbguild_id, dbgameaccount_id, type, time, data) VALUES
  (1, 1, 1, 1, 1700001000, ''::bytea), (2, 1, 3, 2, 1700002500, ''::bytea), (3, 2, 2, 1, 1700003000, ''::bytea), (4, 3, 3, 1, 1700004000, ''::bytea);
SET session_replication_role = origin;
");
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
