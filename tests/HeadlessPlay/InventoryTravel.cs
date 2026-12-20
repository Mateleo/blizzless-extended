using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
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
        return ok && Travel(index) && Travel(home);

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
                $"the client still knows all {items.Count} items in {to} (missing: {string.Join(", ", missing.DefaultIfEmpty("none"))})") && kept;
        }
    }
}
