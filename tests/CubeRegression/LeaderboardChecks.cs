using System.Collections.Concurrent;
using System.Reflection;
using D3.GameMessage;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.ServicesSystem.Services;
using DiIiS_NA.LoginServer.Toons;
using FluentNHibernate;
using NHibernate;
using NHibernate.Cfg;
using NHibernate.Tool.hbm2ddl;
using Npgsql;

// Reading a leaderboard, a hero list or a profile takes the same number of queries however many accounts and heroes there are.
static class LeaderboardChecks
{
    // The managers keep what they load for the whole process: ids no other check uses.
    const ulong First = 900001;

    public static void Run(string configPath)
    {
        var config = new Configuration().Configure(Path.GetFullPath(configPath));
        var connection = new NpgsqlConnectionStringBuilder(config.GetProperty("connection.connection_string"));
        Require(connection.Host is "localhost" or "127.0.0.1" or "::1", "Database checks require a local PostgreSQL server");
        connection.Pooling = false;
        using var admin = new NpgsqlConnection(connection.ConnectionString);
        admin.Open();
        var database = "leaderboard_" + Guid.NewGuid().ToString("N");
        new NpgsqlCommand($"CREATE DATABASE {database}", admin).ExecuteNonQuery();
        var factoryField = typeof(SessionProvider).GetField("_sessionFactory", BindingFlags.NonPublic | BindingFlags.Static)!;
        var gameData = typeof(MPQStorage).GetProperty(nameof(MPQStorage.Data))!;
        var installed = MPQStorage.Data;
        try
        {
            connection.Database = database;
            config.SetProperty("connection.connection_string", connection.ConnectionString);
            config.SetProperty("generate_statistics", "true");
            config.AddMappingsFromAssembly(typeof(DBToon).Assembly);
            new SchemaExport(config).Create(false, true);
            using var factory = config.BuildSessionFactory();
            factoryField.SetValue(null, factory);
            if (installed == null) gameData.SetValue(null, HeroTablesOnly());
            using var sql = new NpgsqlConnection(connection.ConnectionString);
            sql.Open();
            void Execute(string text) => new NpgsqlCommand(text, sql).ExecuteNonQuery();
            var utilities = new GameUtilitiesService();

            LeaderboardListResponse Board(uint limit = 1000, uint offset = 0, uint scope = 3, ulong board = 1) =>
                LeaderboardListResponse.ParseFrom(utilities.GetRating(null, LeaderboardList.CreateBuilder()
                    .SetLeaderboardId(board).SetScopeId(scope).SetLimit(limit).SetOffset(offset).Build().ToByteString()));
            string Accounts(LeaderboardListResponse answer) => string.Join(" ", answer.EntryList.Select(e => e.GameAccountId - First + 1));
            string Hero(LeaderboardListResponse answer, int entry) => answer.GetEntry(entry).Metadata.GetTeamMember(0).HeroName;
            foreach (var table in new[] { "accounts", "game_accounts", "toons" })
                Execute($"SELECT setval('{table}_seq', {First}, false)");
            var toonIds = new List<ulong>();
            void AddAccounts(int from, int count, int heroes)
            {
                foreach (var a in Enumerable.Range(from, count))
                {
                    var owner = new DBAccount { Email = $"l{a}@test", BattleTagName = $"Player{a}", HashCode = 1000, UserLevel = DiIiS_NA.LoginServer.AccountsSystem.Account.UserLevels.User };
                    Insert(factory, owner);
                    var account = new DBGameAccount { DBAccount = owner, ParagonLevel = a };
                    Insert(factory, account);
                    for (var h = 0; h < heroes; h++)
                    {
                        var toon = new DBToon
                        {
                            DBGameAccount = account, Class = h % 2 == 0 ? ToonClass.Barbarian : ToonClass.Monk, Name = $"A{a}H{h}",
                            Level = (byte)(h < 2 ? 70 : 10), isHardcore = h % 3 == 1, isSeasoned = h % 4 == 1, Stats = "", CurrentQuestId = 87700
                        };
                        Insert(factory, toon);
                        toonIds.Add(toon.Id);
                        Insert(factory, new DBInventory { DBToon = toon, DBGameAccount = account, EquipmentSlot = 2, GbId = a * 100 + h, TransmogGBID = -1, Affixes = "", Attributes = "" });
                        Insert(factory, new DBQuestHistory { DBToon = toon, QuestId = 87700, isCompleted = true, QuestStep = -1 });
                    }
                }
                AccountManager.PreLoadAccounts();
                GameAccountManager.PreLoadGameAccounts();
                ToonManager.PreLoadToons();
            }
            long Queries(Action read)
            {
                foreach (var id in toonIds) ToonManager.GetToonByLowId(id).VisualEquipmentChanged = true;
                factory.Statistics.Clear();
                read();
                return factory.Statistics.PrepareStatementCount;
            }

            AddAccounts(1, 3, 2);
            var (few, fewHardcore) = (Queries(() => Board()), Queries(() => Board(scope: 2)));
            AddAccounts(4, 40, 2);
            var (many, manyHardcore) = (Queries(() => Board()), Queries(() => Board(scope: 2)));
            Require(few == many && fewHardcore == manyHardcore, $"3 accounts took {few} and {fewHardcore} queries, 43 accounts {many} and {manyHardcore}");

            var all = string.Join(" ", Enumerable.Range(1, 43));
            var whole = Board();
            Require(Accounts(whole) == all && whole.TotalLeaderboardEntries == 43, $"Leaderboard lists {Accounts(whole)} of {whole.TotalLeaderboardEntries}");
            Require(Hero(whole, 4) == "A5H1" && whole.GetEntry(4).Score == 75, $"Of two heroes of the same level the newer one counts, got {Hero(whole, 4)} with {whole.GetEntry(4).Score}");
            Require(whole.GetEntry(4).Metadata.GetTeamMember(0).HeroVisualEquipment.GetVisualItem(1).Gbid == 501, "The hero does not wear their own armor");
            Execute($"UPDATE game_accounts SET paragonlevel = 500 WHERE id = {First}");
            var saved = Board(limit: 5);
            Require(Accounts(saved) == "1 2 3 4 5" && saved.TotalLeaderboardEntries == 43 && saved.Limit == 5, $"First page after a save: {Accounts(saved)} of {saved.TotalLeaderboardEntries}");
            Require(saved.GetEntry(0).Score == 570, $"A saved paragon level is not in the score, got {saved.GetEntry(0).Score}");
            var second = Board(limit: 5, offset: 40);
            Require(Accounts(second) == "41 42 43" && second.TotalLeaderboardEntries == 43 && second.Offset == 40, $"Last page: {Accounts(second)} of {second.TotalLeaderboardEntries}");
            Require(Board(offset: 43).EntryCount == 0 && Board(offset: uint.MaxValue).TotalLeaderboardEntries == 43, "A page past the end is not empty");

            // Heroes that do not count: deleted, archived, of another class or mode.
            foreach (var (column, account) in new[] { ("deleted", 1), ("archieved", 2) })
                Execute($"UPDATE toons SET {column} = true WHERE dbgameaccount_id = {First - 1 + (ulong)account} AND class = 'Monk'");
            Require(Hero(Board(), 0) == "A1H0" && Hero(Board(), 1) == "A2H0", "A deleted or archived hero is listed");
            Require(Accounts(Board(limit: 2, scope: 2)) == "3 4" && Board(limit: 2, scope: 2).TotalLeaderboardEntries == 41, "Wrong hardcore page");
            Require(Accounts(Board(limit: 2, scope: 4)) == "3 4" && Accounts(Board(limit: 2, scope: 5)) == "3 4", "Wrong season page");
            Require(Hero(Board(board: 2), 2) == "A3H0" && Hero(Board(board: 5), 0) == "A3H1" && Board(board: 7).EntryCount == 0, "Wrong class board");

            AddAccounts(44, 1, 2);
            AddAccounts(45, 1, 15);
            GameAccount Account(int a) => GameAccountManager.GetAccountByPersistentID(First - 1 + (ulong)a);
            HeroDigestListResponse Heroes(int a) => HeroDigestListResponse.ParseFrom(utilities.OnHeroDigestListRequest(null,
                HeroDigestListRequest.CreateBuilder().SetAccountId(D3.OnlineService.GameAccountHandle.CreateBuilder().SetId(1).SetProgram(17459).SetRegion(1)).AddRangeToonId(Account(a).Toons.Select(t => t.PersistentID)).Build().ToByteString()));
            foreach (var (name, read) in new (string, Action<int>)[] { ("hero list", a => Heroes(a)), ("profile", a => _ = Account(a).Profile) })
            {
                var (two, fifteen) = (Queries(() => read(44)), Queries(() => read(45)));
                Require(two == fifteen, $"A {name} took {two} queries for 2 heroes and {fifteen} for 15");
            }
            Require(Heroes(45).DigestListList.Select(d => d.VisualEquipment.GetVisualItem(1).Gbid).SequenceEqual(Enumerable.Range(4500, 15)), "The hero list mixes up equipment");
            Require(Heroes(45).DigestListList.Count(d => d.QuestHistoryCount == 5) == 5, "The hero list lost the campaign of the hardcore heroes");

            // Equipped while the query runs: the next read has to see it.
            var hero = Account(45).Toons[0];
            hero.VisualEquipmentChanged = true;
            Execute("BEGIN; LOCK TABLE items IN ACCESS EXCLUSIVE MODE");
            var reading = Task.Run(() => Toon.LoadVisualEquipment(new[] { hero }));
            using var blocked = new NpgsqlCommand($"SELECT count(*) FROM pg_stat_activity WHERE datname = '{database}' AND wait_event_type = 'Lock'", admin);
            Require(SpinWait.SpinUntil(() => (long)blocked.ExecuteScalar()! > 0, TimeSpan.FromSeconds(20)), "The equipment was read without a query");
            hero.VisualEquipmentChanged = true;
            Execute("COMMIT");
            reading.GetAwaiter().GetResult();
            Require(hero.VisualEquipmentChanged, "A change during the query was lost");

            Execute("DROP TABLE toons CASCADE");
            Require(utilities.GetRating(null, LeaderboardList.CreateBuilder().SetLeaderboardId(1).SetScopeId(3).SetLimit(1000).SetOffset(0).Build().ToByteString()) == null,
                "A failed read throws, so the client gets no answer");
        }
        finally
        {
            factoryField.SetValue(null, null);
            gameData.SetValue(null, installed);
            new NpgsqlCommand($"DROP DATABASE {database} WITH (FORCE)", admin).ExecuteNonQuery();
        }
    }

    static void Insert(ISessionFactory factory, object row)
    {
        using var session = factory.OpenStatelessSession();
        session.Insert(row);
    }

    // Heroes read their class table and the quest steps from the game data, which this suite runs without.
    static Data HeroTablesOnly()
    {
        var tables = (GameBalance)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(GameBalance));
        typeof(GameBalance).GetProperty(nameof(GameBalance.Heros))!.SetValue(tables, new List<GameBalance.HeroTable>());
        var data = (Data)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Data));
        data.Assets = new()
        {
            [SNOGroup.GameBalance] = new() { [19740] = new Loaded(tables) },
            [SNOGroup.Quest] = new ConcurrentDictionary<int, Asset>()
        };
        return data;
    }

    sealed class Loaded : Asset
    {
        public Loaded(FileFormat data) : base(SNOGroup.GameBalance, 19740, "Characters") => _data = data;
        protected override bool SourceAvailable => true;
        public override void RunParser() { }
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
