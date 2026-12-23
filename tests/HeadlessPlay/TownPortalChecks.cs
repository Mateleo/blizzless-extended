using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

// A Town Portal cast that arrives twice still opens one portal, and that portal leads back to where it was cast.
internal static class TownPortalChecks
{
    const int TownTeleport = 191590;

    public static bool Run(Options o)
    {
        var ok = CastTwice(o, "campaign", act: 0, level: 7);
        ok &= CastTwice(o, "adventure", act: 3000, level: 70);
        return ok;
    }

    static bool CastTwice(Options o, string mode, int act, int level)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tp{Guid.NewGuid():N}"), act: act, level: level);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var gate = s.Game.UpdateLock;
        var zone = s.Game.GetWorld(WorldSno.trout_town);
        var waypoint = zone.Actors.Values.OfType<Waypoint>()
            .OrderByDescending(w => MovementHelpers.GetDistance(w.Position, zone.StartingPoints.First().Position)).First();
        var spot = new Vector3D(waypoint.Position);
        lock (gate) player.ArriveAt(zone, spot);
        bot.CompleteLoad();
        s.WaitUntil(() => player.World == zone && !player.BetweenWorlds && !player.Attributes[GameAttributes.Disabled], TimeSpan.FromSeconds(20));
        lock (gate) player.World.PowerManager.RunPower(player, TownTeleport);
        Thread.Sleep(100);
        lock (gate) player.World.PowerManager.RunPower(player, TownTeleport);

        HearthPortal portal = null;
        s.WaitUntil(() => !player.BetweenWorlds && (portal = player.World.Actors.Values.OfType<HearthPortal>()
            .FirstOrDefault(p => p.Visible && p.Owner == player)) != null, TimeSpan.FromSeconds(20));
        if (!Scenarios.Expect(portal != null, $"{mode}: the hero is in town beside the return portal (in {player.World?.SNO})")) return false;
        Thread.Sleep(1500);
        var ok = Scenarios.Expect(portal.ReturnWorld == zone.SNO && MovementHelpers.GetDistance(portal.ReturnPosition, spot) < 5f,
            $"{mode}: the portal leads back to {spot} in {zone.SNO} (to {portal.ReturnPosition} in {portal.ReturnWorld})");

        bot.Use(-1, portal);
        s.WaitUntil(() => player.World == zone && MovementHelpers.GetDistance(player.Position, spot) < 5f, TimeSpan.FromSeconds(10));
        Thread.Sleep(1500);
        return ok & Scenarios.Expect(player.World == zone && MovementHelpers.GetDistance(player.Position, spot) < 5f,
            $"{mode}: the hero is back at the spot and stays there (at {player.Position} in {player.World?.SNO})");
    }
}
