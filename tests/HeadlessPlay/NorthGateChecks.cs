using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

/// <summary>
/// The ladder out of the far end of the Weeping Hollow has map data pointing at the adventure-mode hub,
/// which a campaign game doesn't have; Portal redirects it to New Tristram's start point 338. Go down the
/// north-gate ladder, walk to it, use it, and keep playing instead of hanging (#14).
/// </summary>
internal static class NorthGateChecks
{
    const int WeepingHollow = 19954;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gate{Guid.NewGuid():N}"), act: 0, quest: 72221, step: 25, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = player.World;
        var portals = world.Actors.Values.OfType<Portal>().Where(p => p.Destination != null).ToList();
        var redirected = portals.FirstOrDefault(p => p.Destination.WorldSNO == (int)WorldSno.trout_town && p.Destination.StartingPointActorTag == 338);
        var stillHub = portals.Count(p => p.Destination.WorldSNO == (int)WorldSno.x1_tristram_adventure_mode_hub);
        Log.Info($"   portals to New Tristram start point 338: {portals.Count(p => p.Destination.WorldSNO == (int)WorldSno.trout_town && p.Destination.StartingPointActorTag == 338)}, " +
                 $"still aimed at the adventure hub: {stillHub}");
        if (!Scenarios.Expect(redirected != null, "trout_town has the portal from the Weeping Hollow side back into New Tristram")) return false;
        Log.Info($"   {redirected.SNO} at {redirected.Position}, level areas [{string.Join(",", Session.LevelAreasAt(world, redirected.Position))}]");

        // Down the ladder by the north gate into the Weeping Hollow, as the Crown route does.
        var down = portals.Where(p => p.SNO == ActorSno._g_portal_ladder_orange_offcenter)
            .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
        if (!Scenarios.Expect(down != null, "the north-gate ladder into the Weeping Hollow exists")) return false;
        if (!Scenarios.Expect(CampaignNavigation.ApproachWithRecovery(s, bot, down.Position, 6f, out var toLadder),
                $"the hero walked to {down.SNO} at {down.Position} ({toLadder ?? "ok"})")) return false;
        if (!Scenarios.Expect(s.WaitUntil(() => down.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)), $"{down.SNO} is revealed")) return false;
        bot.Use(-1, down);
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && Session.LevelAreasAt(player.World, player.Position).Contains(WeepingHollow),
                TimeSpan.FromSeconds(10)), $"the ladder took the hero into the Weeping Hollow (at {player.Position})")) return false;
        if (!Scenarios.Expect(CampaignNavigation.ApproachWithRecovery(s, bot, redirected.Position, 6f, out var walk),
                $"the hero walked to {redirected.SNO} at {redirected.Position} ({walk ?? "ok"})")) return false;
        if (!Scenarios.Expect(s.WaitUntil(() => redirected.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)),
                $"{redirected.SNO} is revealed to the hero")) return false;
        bot.Use(-1, redirected);
        // Start point 338 is the foot of the north-gate ladder: the hero lands back where it came down.
        var from = new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
        var arrived = s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == WorldSno.trout_town &&
            MovementHelpers.GetDistance(player.Position, from) > 50f, TimeSpan.FromSeconds(10));
        var ok = Scenarios.Expect(arrived, $"the portal moved the hero within trout_town instead of hanging (now {player.World?.SNO} at {player.Position}, " +
            $"{MovementHelpers.GetDistance(player.Position, down.Position):0.0} units from the north-gate ladder, " +
            $"level areas [{string.Join(",", Session.LevelAreasAt(player.World, player.Position))}])");
        // The client keeps working: a later move is applied.
        var next = new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(player.Position.X + 2.5f, player.Position.Y, player.Position.Z);
        bot.MoveTo(next);
        return ok & Scenarios.Expect(s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, next) < 0.5f, TimeSpan.FromSeconds(3)),
            "the hero can move after the transition");
    }
}
