using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;

namespace HeadlessPlay;

internal static class QuestMarkerChecks
{
    const int AncientWaterway = 62752;
    static readonly HashSet<int> MarkerHashes = Enumerable.Range(0, 8)
        .Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();

    static List<Vector3D> ActiveMarkers(Bot bot, uint worldId)
    {
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (MarkerHashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).Select(m => m.Place.Position).ToList();
    }

    static bool Marked(List<Vector3D> markers, Actor actor) => markers.Any(p => MovementHelpers.GetDistance(p, actor.Position) < 1f);

    public static bool Run(Options o) => Levers(o) & BogPlace(o);

    // Act V names a place of its own when A Rescue starts, which the objective's markers must not wipe.
    static bool BogPlace(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"bog{Guid.NewGuid():N}"), act: 400, quest: 257120, step: -1, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var hub = s.Game.GetWorld(WorldSno.x1_westmarch_hub);
        var place = new Vector3D(435.1377f, 439.43f, -0.96f);
        lock (s.Game.UpdateLock)
        {
            bot.Player.Attributes[GameAttributes.Invulnerable] = true;
            bot.Player.ArriveAt(hub, new Vector3D(place.X + 20f, place.Y, place.Z));
        }
        s.WaitUntil(() => !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        lock (s.Game.UpdateLock)
        {
            s.Game.CurrentStep = -1;
            s.Game.QuestManager.Advance();
        }
        List<Vector3D> markers = null;
        return Scenarios.Expect(s.WaitUntil(() => (markers = ActiveMarkers(bot, hub.GlobalID))
                .Any(p => MovementHelpers.GetDistance(p, place) < 1f), TimeSpan.FromSeconds(10)),
            $"257120/67 marks {place} (step {s.Game.CurrentStep}, markers: {string.Join(" ", markers ?? new())})");
    }

    static bool Levers(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gate{Guid.NewGuid():N}"), act: 100, quest: 57335, step: 34, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var town = s.Game.GetWorld(WorldSno.caout_town);
        var entrance = town.Portals.FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == AncientWaterway);
        if (!Scenarios.Expect(entrance != null && s.Game.CurrentStep == 34, $"caout_town has the Ancient Waterway entrance (step {s.Game.CurrentStep})")) return false;
        player.ChangeWorld(town, new Vector3D(entrance.Position.X, entrance.Position.Y, entrance.Position.Z));
        List<Vector3D> markers = null;
        var ok = Scenarios.Expect(s.WaitUntil(() => Marked(markers = ActiveMarkers(bot, town.GlobalID), entrance), TimeSpan.FromSeconds(10)),
            $"57335/34 marks the entrance {entrance.SNO} at {entrance.Position} (markers: {string.Join(" ", markers ?? new())})");

        var grate = town.Actors.Values.OfType<Door>().FirstOrDefault(d => d.Hides(entrance));
        if (grate != null && s.WaitUntil(() => grate.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10))) bot.Use(-1, grate);
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && entrance.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10)),
                "the entrance is revealed to the hero next to it")) return false;
        bot.Use(-1, entrance);
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == WorldSno.a2dun_aqd_special_01 && s.Game.CurrentStep == 40,
                TimeSpan.FromSeconds(30)), $"the portal leads into a2dun_aqd_special_01 at step 40 (in {player.World?.SNO}, step {s.Game.CurrentStep})")) return false;
        var aqd = player.World;
        var levers = new[] { ActorSno._a2dun_aqd_act_waterwheel_lever_a_01, ActorSno._a2dun_aqd_act_waterwheel_lever_b_01 }
            .Select(sno => aqd.GetActorsBySNO(sno).FirstOrDefault()).ToList();
        if (!Scenarios.Expect(levers.All(l => l != null), "both Flow Control levers exist")) return false;
        return ok & Scenarios.Expect(s.WaitUntil(() => levers.All(l => Marked(markers = ActiveMarkers(bot, aqd.GlobalID), l)), TimeSpan.FromSeconds(10)),
            $"57335/40 marks both levers at {string.Join(" and ", levers.Select(l => l.Position))} (markers: {string.Join(" ", markers)})");
    }
}
