using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using Npgsql;

namespace HeadlessPlay;

// What a hero earns is saved without the game waiting for the database, and none of it is lost or doubled.
internal static class DbWriteChecks
{
    const int Ring = 1510926937;

    // One step of play at a time, as the game does it: under the update lock.
    internal sealed class Steps
    {
        readonly Player player;
        readonly Game game;
        Item ring;

        public Steps(Player player)
        {
            this.player = player;
            game = player.World.Game;
        }

        public IEnumerable<(string Name, Action Prepare, Action Run)> All()
        {
            yield return ("pick up an item", () => ring = Cook(), () => player.Inventory.PickUp(ring));
            yield return ("move it in the bag", null, () => Move(ring, 0, 9, 5));
            yield return ("put it in the stash", null, () => Move(ring, 15, 0, 0));
            yield return ("take it back", null, () => Move(ring, 0, 9, 5));
            yield return ("equip it", null, () => Move(ring, 11, 0, 0));
            yield return ("take it off", null, () => Move(ring, 0, 9, 5));
            yield return ("sell it", null, () =>
            {
                ring.TryGetDynamicID(player, out var id);
                player.Inventory.SellItem(player.World.Actors.Values.OfType<Vendor>().First(v => v is not Kadala), (int)id);
            });
            yield return ("pay gold", null, () => player.Inventory.RemoveGoldAmount(10));
            yield return ("pay blood shards", null, () => player.Inventory.RemoveBloodShardsAmount(1));
            yield return ("gain a level", () => SetLevel(30), () => player.UpdateExp(player.ExperienceNext + 1));
            yield return ("gain a paragon level", () => SetLevel(70), () => player.UpdateExp(player.ExperienceNext + 1));
            yield return ("save statistics", null, () =>
            {
                player.Toon.TimePlayed += 300;
                player.SaveStats();
            });
            yield return ("end a greater rift", () => { SetLevel(70); PrepareRift(); }, () =>
            {
                player.InGameClient.BnetClient.Account.GameAccount.Platinum += 5;
                player.UpdateExp(1000);
                player.Inventory.AddGoldAmount(50000);
                player.Toon.TotalRifts++;
                player.RecordGreaterRift();
            });
        }

        public Item Cook()
        {
            var item = ItemGenerator.CookFromDefinition(player.World, ItemGenerator.GetItemDefinition(Ring), 1);
            item.Owner = player;
            return item;
        }

        public void Move(Item item, int slot, int column, int row)
        {
            item.TryGetDynamicID(player, out var id);
            player.Inventory.Consume(player.InGameClient, new InventoryRequestMoveMessage
            {
                Id = (int)Opcodes.InventoryRequestMoveMessage,
                ItemID = id,
                Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = slot, Column = column, Row = row }
            });
        }

        void SetLevel(int level)
        {
            typeof(Player).GetProperty(nameof(Player.Level))!.SetValue(player, level);
            typeof(Player).GetProperty(nameof(Player.ExperienceNext))!.SetValue(player, 1000L);
            player.Attributes[GameAttributes.Level] = level;
        }

        void PrepareRift()
        {
            game.GreaterRiftTimed = true;
            game.NephalemGreaterLevel++;
            game.LastTieredRiftTimeout = 400;
            game.RiftHeroes[0] = (long)player.Toon.PersistentID;
        }
    }

    // Every statement a thread sends while it holds the game's update lock.
    sealed class StatementsUnderLock : IDisposable
    {
        readonly ActivityListener listener;
        readonly ConcurrentQueue<string> seen = new();

        public StatementsUnderLock(Game game)
        {
            listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == "Npgsql",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStarted = _ => { if (Monitor.IsEntered(game.UpdateLock)) seen.Enqueue(Caller()); },
            };
            ActivitySource.AddActivityListener(listener);
        }

        static string Caller() => string.Join(" < ", new StackTrace().GetFrames().Select(f => f.GetMethod())
            .Where(m => m?.DeclaringType?.Namespace is { } n && n.StartsWith("DiIiS_NA") && !n.Contains(".Core.Storage"))
            .Take(3).Select(m => $"{m.DeclaringType.Name}.{m.Name}"));

        public string[] Take()
        {
            var taken = new List<string>();
            while (seen.TryDequeue(out var one)) taken.Add(one);
            return taken.ToArray();
        }

        public void Dispose() => listener.Dispose();
    }

    public static bool OffTheGameThread(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"dbw{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        Fund(s, player);
        using var statements = new StatementsUnderLock(s.Game);

        lock (s.Game.UpdateLock) DBSessions.SessionGet<DBGameAccount>(player.Toon.GameAccount.PersistentID);
        var ok = Scenarios.Expect(statements.Take().Length > 0, "a query under the update lock is noticed");

        lock (s.Game.UpdateLock)
        {
            player.GoldCollectedTempCount += 1000;
            player.BloodShardsCollectedTempCount += 5;
            statements.Take();
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => player.GoldCollectedTempCount == 0 && player.BloodShardsCollectedTempCount == 0, TimeSpan.FromSeconds(5)),
            "gold and blood shards picked up are banked within 5 seconds");
        lock (s.Game.UpdateLock) ok &= None("bank gold and blood shards", statements.Take());

        foreach (var (name, prepare, run) in new Steps(player).All())
        {
            string[] sent;
            lock (s.Game.UpdateLock)
            {
                prepare?.Invoke();
                statements.Take();
                run();
                sent = statements.Take();
            }
            ok &= None(name, sent);
        }
        return ok;
    }

    static bool None(string name, string[] sent) => Scenarios.Expect(sent.Length == 0,
        $"{name}: {sent.Length} statement(s) under the update lock{string.Concat(sent.GroupBy(c => c).Select(g => $"\n          {g.Count()}x {g.Key}"))}");

    // The database drops every connection again and again while the hero earns and spends.
    public static bool CutConnections(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"dbc{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        Fund(s, player);
        var steps = new Steps(player);
        var kept = new Queue<Item>();
        int cuts = 0, failed = 0;
        long shards = player.Inventory.GetBloodShardsAmount(), gold = player.Inventory.GetGoldAmount();
        using (var stop = new CancellationTokenSource())
        {
            var cutter = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    cuts += Cut();
                    await Task.Delay(Random.Shared.Next(20, 400));
                }
            });
            for (var i = 0; i < 200; i++)
            {
                try
                {
                    lock (s.Game.UpdateLock)
                    {
                        player.Inventory.AddGoldAmount(100, immediately: false);
                        player.BloodShardsCollectedTempCount += 2;
                        gold += 100;
                        shards += 2;
                        var item = steps.Cook();
                        player.Inventory.PickUp(item);
                        kept.Enqueue(item);
                        if (i % 3 == 0) player.Inventory.DestroyInventoryItem(kept.Dequeue());
                        if (kept.Count > 25) player.Inventory.DestroyInventoryItem(kept.Dequeue());
                        if (i % 5 == 0)
                        {
                            player.Inventory.RemoveGoldAmount(30);
                            gold -= 30;
                            player.Inventory.RemoveBloodShardsAmount(1);
                            shards--;
                        }
                    }
                }
                catch (Exception e)
                {
                    if (failed++ == 0) Log.Info($"   first failure in the game: {e.GetBaseException().Message}");
                }
                Thread.Sleep(50);
            }
            stop.Cancel();
            cutter.GetAwaiter().GetResult();
        }
        s.WaitUntil(() => player.GoldCollectedTempCount == 0 && player.BloodShardsCollectedTempCount == 0, TimeSpan.FromSeconds(5));
        var ok = Scenarios.Expect(cuts > 20, $"{cuts} connections were cut while the hero played");
        ok &= Scenarios.Expect(failed == 0, $"{failed} of 200 steps failed in the game");
        var held = Items(player);
        string[] saved = null;
        s.WaitUntil(() => (saved = SavedItems(player)).SequenceEqual(held), TimeSpan.FromSeconds(10));
        ok &= Scenarios.Expect(saved != null && saved.SequenceEqual(held), $"the database has the {held.Length} items the hero holds ({saved?.Length})");
        var row = SavedAccount(player);
        ok &= Scenarios.Expect((long)row.Gold == gold && gold == player.Inventory.GetGoldAmount(), $"gold: {row.Gold} saved, {player.Inventory.GetGoldAmount()} shown, {gold} earned");
        ok &= Scenarios.Expect(row.BloodShards == shards, $"blood shards: {row.BloodShards} saved, {shards} earned");
        return ok;
    }

    // Leaves with everything still to be saved and joins the next game at once.
    public static bool LeaveAndRejoin(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"dbr{Guid.NewGuid():N}");
        var ok = true;
        long gold = 0;
        var shards = 0;
        string[] held = null;
        for (var round = 0; round < 4; round++)
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            s.WaitUntil(() => player.Inventory.Loaded && player.Inventory.StashLoaded, TimeSpan.FromSeconds(10));
            if (round == 0) Fund(s, player);
            else
            {
                ok &= Scenarios.Expect(player.Inventory.GetGoldAmount() == gold, $"round {round}: {player.Inventory.GetGoldAmount()} gold after rejoining, {gold} on leaving");
                ok &= Scenarios.Expect(player.Inventory.GetBloodShardsAmount() == shards, $"round {round}: {player.Inventory.GetBloodShardsAmount()} blood shards, {shards} on leaving");
                var found = Items(player);
                ok &= Scenarios.Expect(found.SequenceEqual(held), $"round {round}: {found.Length} items, {held.Length} on leaving");
            }
            var steps = new Steps(player);
            lock (s.Game.UpdateLock)
            {
                for (var i = 0; i < 6; i++) player.Inventory.PickUp(steps.Cook());
                player.Inventory.DestroyInventoryItem(player.Inventory.GetBackPackItems().First(i => i.GBHandle.GBID == Ring));
                steps.Move(player.Inventory.GetBackPackItems().First(i => i.GBHandle.GBID == Ring), 15, round, 0);
                player.Inventory.AddGoldAmount(777, immediately: false);
                player.BloodShardsCollectedTempCount += 3;
                gold = player.Inventory.GetGoldAmount();
                shards = player.Inventory.GetBloodShardsAmount();
                held = Items(player);
                s.Bot0.Leave();
            }
        }
        return ok;
    }

    internal static void Fund(Session s, Player player)
    {
        lock (s.Game.UpdateLock)
        {
            player.Inventory.AddGoldAmount(1_000_000);
            player.Toon.GameAccount.BloodShards += 200;
        }
    }

    static string[] Items(Player player)
    {
        lock (player.World.Game.UpdateLock)
            return player.Inventory.GetBackPackItems().Concat(player.Inventory.GetStashItems()).Concat(player.Inventory.GetEquippedItems())
                .Where(i => i.GBHandle.GBID == Ring).Select(i => $"{i.EquipmentSlot}:{i.InventoryLocation.X}:{i.InventoryLocation.Y}").Order().ToArray();
    }

    static string[] SavedItems(Player player) => DBSessions.SessionQueryWhere<DBInventory>(i => i.DBGameAccount.Id == player.Toon.GameAccount.PersistentID)
        .Where(i => i.GbId == Ring).Select(i => $"{i.EquipmentSlot}:{i.LocationX}:{i.LocationY}").Order().ToArray();

    static DBGameAccount SavedAccount(Player player) => DBSessions.SessionGet<DBGameAccount>(player.Toon.GameAccount.PersistentID);

    static int Cut()
    {
        using var admin = new NpgsqlConnection(SessionProvider.Config.GetProperty("connection.connection_string") + ";Pooling=false");
        admin.Open();
        using var cut = new NpgsqlCommand("select count(pg_terminate_backend(pid)) from pg_stat_activity where datname = current_database() and pid <> pg_backend_pid()", admin);
        return (int)(long)cut.ExecuteScalar()!;
    }
}
