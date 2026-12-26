using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

internal static class InventoryTravel
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"inv{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        for (var i = 0; i < 3; i++)
            player.Inventory.PickUp(ItemGenerator.GenerateRandomEquip(player, player.Level, 3));
        var items = player.Inventory.GetBackPackItems().Concat(player.Inventory.GetEquippedItems()).ToList();
        var ok = Scenarios.Expect(player.Inventory.GetBackPackItems().Count >= 3,
            $"the backpack holds the new items ({player.Inventory.GetBackPackItems().Count} in the backpack, {items.Count} with equipment)");

        var act = (Act)MPQStorage.Data.Assets[SNOGroup.Act][s.Game.CurrentActSnoId].Data;
        var infos = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1).ToList();
        var from = player.World.SNO;
        var index = infos.FindIndex(w => w.SNOWorld != -1 && (WorldSno)w.SNOWorld != from);
        if (!Scenarios.Expect(index >= 0, $"the act has a waypoint outside {from}")) return false;
        var home = infos.FindIndex(w => (WorldSno)w.SNOWorld == from);
        if (!Scenarios.Expect(home >= 0, $"the hero has a return waypoint in {from}")) return false;
        return ok & Travel(index) & Travel(home) & InnAndPartyUnreveal(o);

        bool Travel(int index)
        {
            var to = (WorldSno)infos[index].SNOWorld;
            var idsBefore = items.ToDictionary(i => i, i => i.TryGetDynamicID(player, out var id) ? id : (uint?)null);
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = index });
            if (!Scenarios.Expect(s.WaitUntil(() => player.World?.SNO == to && !player.BetweenWorlds &&
                bot.Client.MessagesAfter(mark).OfType<PortedToWaypointMessage>().Any(m => m.LevelAreaSNO == infos[index].SNOLevelArea),
                TimeSpan.FromSeconds(30)),
                $"the hero travelled to {to}, area {infos[index].SNOLevelArea}")) return false;

            var invCreates = bot.Client.MessagesAfter(mark).OfType<ANNDataMessage>()
                .Count(m => m.Id == (int)Opcodes.InventoryCreateMessage);
            var noDoubleInit = Scenarios.Expect(invCreates == 0,
                $"travelling to {to} does not send InventoryCreateMessage on an existing hero ACD ({invCreates})");

            var after = player.Inventory.GetBackPackItems().Concat(player.Inventory.GetEquippedItems()).Select(i => i.GlobalID).Order();
            var expected = items.Select(i => i.GlobalID).Order();
            var kept = Scenarios.Expect(after.SequenceEqual(expected),
                $"inventory in {to}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", after)}]");

            bool Destroyed(Item i) => idsBefore[i] is { } before &&
                bot.Client.MessagesAfter(mark).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == before);
            bool Announced(Item i) => i.TryGetDynamicID(player, out var id) &&
                bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().Any(m => m.ActorID == id);
            bool Known(Item i) => idsBefore[i] != null && (!Destroyed(i) || Announced(i));
            s.WaitUntil(() => items.All(Known), TimeSpan.FromSeconds(5));
            foreach (var i in items)
                Log.Info($"   {i.ItemDefinition.Name}: id {idsBefore[i]?.ToString() ?? "none"} before, destroyed on the client {Destroyed(i)}, announced again {Announced(i)}");
            var missing = items.Where(i => !Known(i)).Select(i => i.ItemDefinition.Name).ToList();
            return Scenarios.Expect(missing.Count == 0,
                $"the client still knows all {items.Count} items in {to} (missing: {string.Join(", ", missing.DefaultIfEmpty("none"))})") && kept && noDoubleInit;
        }
    }

    // Leaving a world (e.g. entering the Slaughtered Calf Inn in Act I) or leaving another hero's view must destroy
    // the hero ACD without sending InventoryCreateMessage, which re-initialises an already-created inventory (#403).
    static bool InnAndPartyUnreveal(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"invunrev{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 42, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var mover = s.Bots[0];
        var watcher = s.Bots[1];
        if (!Scenarios.Expect(s.WaitUntil(() => mover.Player.TryGetDynamicID(watcher.Player, out _), TimeSpan.FromSeconds(15)),
            "both heroes see each other in New Tristram")) return false;

        var moverIdForWatcher = mover.Player.DynamicID(watcher.Player);
        var inn = s.Game.GetWorld(WorldSno.trout_tristram_inn);
        if (!Scenarios.Expect(inn != null && inn.StartingPoints.Count > 0, "the Slaughtered Calf Inn world is ready")) return false;

        var moverMark = mover.Client.MarkInbox();
        var watcherMark = watcher.Client.MarkInbox();
        mover.Player.ChangeWorld(inn, inn.StartingPoints.First().Position);
        if (!Scenarios.Expect(s.WaitUntil(() => mover.Player.World == inn && !mover.Player.BetweenWorlds, TimeSpan.FromSeconds(30)),
            "the hero entered the Slaughtered Calf Inn")) return false;
        if (!Scenarios.Expect(s.WaitUntil(() =>
                watcher.Client.MessagesAfter(watcherMark).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == moverIdForWatcher),
                TimeSpan.FromSeconds(15)),
            "the hero in town saw the other hero unrevealed")) return false;

        var selfCreates = mover.Client.MessagesAfter(moverMark).OfType<ANNDataMessage>()
            .Count(m => m.Id == (int)Opcodes.InventoryCreateMessage);
        var peerCreates = watcher.Client.MessagesAfter(watcherMark).OfType<ANNDataMessage>()
            .Count(m => m.Id == (int)Opcodes.InventoryCreateMessage);
        return Scenarios.Expect(selfCreates == 0,
                $"entering the Slaughtered Calf Inn sends no InventoryCreateMessage to the moving hero ({selfCreates})")
            & Scenarios.Expect(peerCreates == 0,
                $"unrevealing a party member sends no InventoryCreateMessage to the watching hero ({peerCreates})");
    }
}
