using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// Puts items in the backpack, changes world the way a portal or a waypoint does, and checks that the
/// server kept every item and told the client about each one again in the new world (#36).
/// </summary>
internal static class InventoryTravel
{
    public static bool Run(Options o)
    {
        // A new hero each run, so the backpack does not fill up across runs.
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
        var to = (WorldSno)infos[index].SNOWorld;

        var idsBefore = items.ToDictionary(i => i, i => i.TryGetDynamicID(player, out var id) ? id : (uint?)null);
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = index });
        ok &= Scenarios.Expect(s.WaitUntil(() => player.World?.SNO == to && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
            $"the hero travelled from {from} to {to}");

        var kept = player.Inventory.GetBackPackItems().Concat(player.Inventory.GetEquippedItems()).Select(i => i.GlobalID).ToHashSet();
        var lost = items.Where(i => !kept.Contains(i.GlobalID)).ToList();
        ok &= Scenarios.Expect(lost.Count == 0, $"the server kept all {items.Count} items ({lost.Count} lost)");

        // The client keeps an item it was told about until the server destroys it. Equipment is destroyed and
        // announced again around a world change; backpack items stay known under the same dynamic ID.
        bool Destroyed(Item i) => idsBefore[i] is { } before &&
            bot.Client.MessagesAfter(mark).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == before);
        bool Announced(Item i) => i.TryGetDynamicID(player, out var id) &&
            bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().Any(m => m.ActorID == id);
        bool Known(Item i) => idsBefore[i] != null && (!Destroyed(i) || Announced(i));
        s.WaitUntil(() => items.All(Known), TimeSpan.FromSeconds(5));
        foreach (var i in items)
            Log.Info($"   {i.ItemDefinition.Name}: id {idsBefore[i]?.ToString() ?? "none"} before, destroyed on the client {Destroyed(i)}, announced again {Announced(i)}");
        var missing = items.Where(i => !Known(i)).Select(i => i.ItemDefinition.Name).ToList();
        ok &= Scenarios.Expect(missing.Count == 0,
            $"the client still knows all {items.Count} items in {to} (missing: {string.Join(", ", missing.DefaultIfEmpty("none"))})");
        return ok;
    }
}
