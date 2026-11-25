using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;

namespace HeadlessPlay;

/// <summary>
/// Quest map markers for steps with an enter-area trigger or several triggers (#84): Blood and Sand 57335/34 marks the
/// Ancient Waterway entrance in caout_town, and after entering it 57335/40 marks both Flow Control levers.
/// </summary>
internal static class QuestMarkerChecks
{
    const int AncientWaterway = 62752;
    static readonly HashSet<int> MarkerHashes = Enumerable.Range(0, 8)
        .Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();

    /// <summary>The latest state of each quest marker the bot was sent in <paramref name="worldId"/>, active ones only.</summary>
    static List<Vector3D> ActiveMarkers(Bot bot, uint worldId)
    {
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (MarkerHashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).Select(m => m.Place.Position).ToList();
    }

    static bool Marked(List<Vector3D> markers, Actor actor) => markers.Any(p => MovementHelpers.GetDistance(p, actor.Position) < 1f);

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gate{Guid.NewGuid():N}"), act: 100, quest: 57335, step: 34, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        // The hero starts in the Hidden Camp: entering caout_town sends that world's markers.
        var town = s.Game.GetWorld(WorldSno.caout_town);
        var entrance = town.Portals.FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == AncientWaterway);
        if (!Scenarios.Expect(entrance != null && s.Game.CurrentStep == 34, $"caout_town has the Ancient Waterway entrance (step {s.Game.CurrentStep})")) return false;
        player.ChangeWorld(town, new Vector3D(entrance.Position.X, entrance.Position.Y, entrance.Position.Z));
        List<Vector3D> markers = null;
        var ok = Scenarios.Expect(s.WaitUntil(() => Marked(markers = ActiveMarkers(bot, town.GlobalID), entrance), TimeSpan.FromSeconds(10)),
            $"57335/34 marks the entrance {entrance.SNO} at {entrance.Position} (markers: {string.Join(" ", markers ?? new())})");

        // Open the grate in front of it, then into the Ancient Waterway; entering the area advances to the levers.
        var grate = town.Actors.Values.OfType<Door>().FirstOrDefault(d => d.NearestPortal == entrance);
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
