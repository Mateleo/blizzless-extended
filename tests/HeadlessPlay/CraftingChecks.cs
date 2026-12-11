using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// The blacksmith's salvage tab and Kadala, through the messages the client sends: salvaging an item takes it
/// out of the backpack for good (it is not back after a world change) and adds crafting materials; a gamble
/// takes the item's blood shard price and puts a new item in the backpack.
/// </summary>
internal static class CraftingChecks
{
    static readonly System.Reflection.FieldInfo UpdateLock = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game).GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"crf{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var inv = player.Inventory;
        var account = player.Toon.GameAccount;
        var errors = BotLogTarget.ErrorCount;

        // Salvage
        var item = ItemGenerator.GenerateRandomEquip(player, player.Level, 3, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
        if (!Scenarios.Expect(item != null, "a magic item to salvage")) return false;
        inv.PickUp(item);
        s.WaitUntil(() => item.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
        item.TryGetDynamicID(player, out var id);
        var name = item.ItemDefinition.Name;
        int Materials() => account.CraftItem1 + account.CraftItem2 + account.CraftItem3;
        var materials = Materials();
        bot.Client.Send(new TrySalvageMessage { ActorID = id });
        var ok = Scenarios.Expect(s.WaitUntil(() => !inv.GetBackPackItems().Contains(item), TimeSpan.FromSeconds(5)),
            $"salvaging {name} takes it out of the backpack");
        ok &= Scenarios.Expect(Materials() > materials, $"salvaging adds crafting materials ({materials} -> {Materials()})");
        ok &= Scenarios.Expect(item.DBInventory == null, "the salvaged item's database row is gone");

        var town = player.World;
        void MoveTo(DiIiS_NA.GameServer.GSSystem.MapSystem.World w)
        {
            lock (UpdateLock.GetValue(s.Game)!)
                player.ChangeWorld(w, w.StartingPoints.First().Position);
            s.WaitUntil(() => player.World == w && !player.BetweenWorlds, TimeSpan.FromSeconds(15));
            Thread.Sleep(1000);
        }
        var away = s.Game.GetWorld(WorldSno.trout_town);
        MoveTo(away);
        ok &= Scenarios.Expect(player.World == away, $"the hero travelled to {away.SNO}");
        var back = inv.GetBackPackItems().Where(i => i.ItemDefinition.Name == name).ToList();
        ok &= Scenarios.Expect(back.Count == 0, $"{name} is not back in the backpack after the world change ({back.Count})");

        // Kadala, in the town hub
        MoveTo(town);
        ok &= Scenarios.Expect(player.World == town, $"the hero is back in {town.SNO}");
        var kadala = player.World.Actors.Values.OfType<Kadala>().FirstOrDefault();
        if (!Scenarios.Expect(kadala != null, "Kadala is in town")) return false;
        player.SelectedNPC = kadala;
        account.BloodShards += 500;
        var grid = (DiIiS_NA.GameServer.Core.InventoryGrid)typeof(Vendor).GetField("_vendorGrid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(kadala)!;
        var placeholder = grid.Items.Values.FirstOrDefault(i => i.ItemDefinition.CostAlt > 0);
        if (!Scenarios.Expect(placeholder != null, "Kadala sells something for blood shards")) return false;
        // Every mystery item, at every level and with every class, must give an item.
        var missing = new List<string>();
        foreach (var level in new[] { 1, 5, 10, 20, 30, 40, 50, 60, 61, 65, 70 })
        foreach (var cls in Enum.GetValues<ToonClass>().Where(c => c != ToonClass.Unknown))
        foreach (var ph in grid.Items.Values.Where(i => i.ItemDefinition.Name.StartsWith("PH_")))
        {
            var types = Inventory.GambleTypes(ph.ItemDefinition.Name);
            for (var n = 0; n < 20; n++)
                if (ItemGenerator.GetRandomItemOfType(player, types, level, cls) == null) { missing.Add($"{ph.ItemDefinition.Name}/{cls}/{level}"); break; }
        }
        foreach (var g in missing.GroupBy(m => m[(m.LastIndexOf('/') + 1)..])) Log.Info($"   no gamble result at level {g.Key}: {string.Join(", ", g.Select(m => m[..m.LastIndexOf('/')]))}");
        ok &= Scenarios.Expect(missing.Count == 0, $"every mystery item gives an item at every level and class ({missing.Count} gaps)");
        var cost = placeholder.ItemDefinition.CostAlt;
        var shards = inv.GetBloodShardsAmount();
        var before = inv.GetBackPackItems().ToHashSet();
        bot.Client.Send(new GBIDDataMessage { Id = (int)Opcodes.GambleMessage, Field0 = placeholder.GBHandle.GBID });
        ok &= Scenarios.Expect(s.WaitUntil(() => inv.GetBackPackItems().Any(i => !before.Contains(i)), TimeSpan.FromSeconds(5)),
            $"a gamble on {placeholder.ItemDefinition.Name} puts a new item in the backpack");
        ok &= Scenarios.Expect(inv.GetBloodShardsAmount() == shards - cost,
            $"the gamble costs {cost} blood shards ({shards} -> {inv.GetBloodShardsAmount()})");
        var won = inv.GetBackPackItems().FirstOrDefault(i => !before.Contains(i));
        if (won != null)
            ok &= Scenarios.Expect(won.DBInventory != null, $"the gambled {won.ItemDefinition.Name} is saved");

        account.BloodShards = 0;
        shards = inv.GetBloodShardsAmount();
        before = inv.GetBackPackItems().ToHashSet();
        bot.Client.Send(new GBIDDataMessage { Id = (int)Opcodes.GambleMessage, Field0 = placeholder.GBHandle.GBID });
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1));
        ok &= Scenarios.Expect(inv.GetBackPackItems().All(before.Contains) && inv.GetBloodShardsAmount() == shards,
            $"without enough shards a gamble gives nothing ({shards} shards)");
        var newErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
        foreach (var e in newErrors) Log.Info($"   server error: {e}");
        ok &= Scenarios.Expect(newErrors.Length == 0, $"no server errors ({newErrors.Length})");
        return ok;
    }
}
