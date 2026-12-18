using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// #161: Adventure Mode's Gardens of Hope 2nd and 3rd tiers (a4dun_garden_of_hope_random_a/_b, waypoints 46 and 47)
/// have no layout data in the installed game and failed to generate. In several fresh games each tier is built in its
/// own level area and its waypoint lands there, and the levels chain up both ways: 1st floor, 2nd tier, 3rd tier,
/// Crystal Arch. The campaign floors keep their own level areas and portals.
/// </summary>
internal static class GardensOfHopeChecks
{
    const int Games = 3;
    const WorldSno First = WorldSno.a4dun_garden_of_hope_01, Second = WorldSno.a4dun_garden_of_hope_random_a,
        Third = WorldSno.a4dun_garden_of_hope_random_b, Arch = WorldSno.a4dun_garden3_spireentrance;

    public static bool Run(Options o)
    {
        var ok = true;
        var infos = new[] { 70015, 70016, 70017, 70018, 236915 }
            .SelectMany(a => ((Act)MPQStorage.Data.Assets[SNOGroup.Act][a].Data).WayPointInfo)
            .Where(w => w.SNOWorld != -1 && (w.Flags == 3 || w.Flags == 2)).ToList();
        for (var game = 1; game <= Games; game++)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 3000, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var g = $"game {game}:";
            var built = true;
            foreach (var (sno, area) in new[] { (Second, 409512), (Third, 409517) })
            {
                World world = null;
                try { world = s.Game.GetWorld(sno); } catch (Exception e) { Log.Info($"   {sno}: {e.Message}"); }
                if (!Scenarios.Expect(world != null && world.Scenes.Count > 0, $"{g} {sno} is generated ({world?.Scenes.Count ?? 0} scenes)"))
                {
                    built = false;
                    continue;
                }
                var areas = world.Scenes.Values.Where(sc => sc.Parent == null).Select(sc => sc.Specification.SNOLevelAreas[0]).Distinct().ToList();
                built &= Scenarios.Expect(areas.Count == 1 && areas[0] == area, $"{g} {sno} is in level area {area} ({string.Join(",", areas)})");
                var index = infos.FindIndex(w => w.SNOWorld == (int)sno && w.SNOLevelArea == area);
                var mark = bot.Client.MarkInbox();
                bot.Client.Send(new DWordDataMessage { Id = (int)Opcodes.TeleportToWaypoint, Field0 = index });
                built &= Scenarios.Expect(index >= 0 && s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PortedToWaypointMessage>().Any() &&
                        bot.Player.World?.SNO == sno && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                    $"{g} waypoint {index} takes the hero to {sno} (now in {bot.Player.World?.SNO} at {bot.Player.Position})");
            }
            ok &= built;
            if (!built) continue;

            // Up the gardens and back down: each portal lands beside the way back.
            ok &= Walk(s, g, First, Second, 172) & Walk(s, g, Second, Third, 172) & Walk(s, g, Third, Second, 171) &
                  Walk(s, g, Second, First, 171);
            // In from the Crystal Arch, beside the 3rd tier's way out: a dungeon stone, back to the Crystal Arch.
            var before = bot.Client.MarkInbox();
            ok &= Walk(s, g, Arch, Third, 171);
            var stone = s.Game.GetWorld(Third).Actors.Values.OfType<DungeonStonePortal>().FirstOrDefault();
            uint stoneId = 0;
            var told = stone != null && s.WaitUntil(() => stone.TryGetDynamicID(bot.Player, out stoneId) &&
                bot.Client.MessagesAfter(before).OfType<PortalSpecifierMessage>().Any(m => m.ActorID == stoneId), TimeSpan.FromSeconds(10));
            var to = told ? bot.Client.MessagesAfter(before).OfType<PortalSpecifierMessage>().Last(m => m.ActorID == stoneId).Destination : null;
            ok &= Scenarios.Expect(to?.WorldSNO == (int)Arch && s.Game.GetWorld(Arch).GetStartingPointById(to.StartingPointActorTag) != null,
                $"{g} {Third}'s dungeon stone{(stone == null ? " (none)" : "")} leads to {Arch} ({(WorldSno)(to?.WorldSNO ?? -1)}/{to?.DestLevelAreaSNO}/{to?.StartingPointActorTag})");
        }

        // The campaign floors the tiers share their scenes with are left as they were.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 300, level: 60))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            foreach (var (sno, area, next) in new[] { (First, 109514, WorldSno.a4dun_garden_of_hope_random), (WorldSno.a4dun_garden_of_hope_random, 109516, First) })
            {
                var world = s.Game.GetWorld(sno);
                var areas = world?.Scenes.Values.Where(sc => sc.Parent == null).Select(sc => sc.Specification.SNOLevelAreas[0]).Distinct().ToList() ?? new();
                ok &= Scenarios.Expect(areas.Count == 1 && areas[0] == area, $"campaign {sno} is in level area {area} ({string.Join(",", areas)})");
                var door = world?.Portals.FirstOrDefault(p => p.SNO == ActorSno._g_portal_heaventeal);
                ok &= Scenarios.Expect(door?.Destination?.WorldSNO == (int)next, $"campaign {sno}'s portal leads to {next} ({(WorldSno)(door?.Destination?.WorldSNO ?? -1)})");
            }
        }
        return ok;
    }

    /// <summary>Takes the portal of <paramref name="from"/> that leads to <paramref name="to"/>, and lands at the
    /// starting point tagged <paramref name="tag"/> there.</summary>
    static bool Walk(Session s, string g, WorldSno from, WorldSno to, int tag)
    {
        var player = s.Bot0.Player;
        var source = s.Game.GetWorld(from);
        var portal = source.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)to && p.Visible && !p.Hidden);
        if (!Scenarios.Expect(portal != null, $"{g} {from} has a portal to {to} ({string.Join("; ", source.Portals.Select(p => $"{p.SNO} -> {(WorldSno)(p.Destination?.WorldSNO ?? -1)}").Distinct())})"))
            return false;
        var at = new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z);
        if (player.World == source) player.Teleport(at);
        else player.ChangeWorld(source, at);
        var revealed = s.WaitUntil(() => player.World == source && !player.BetweenWorlds && portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(15));
        if (revealed) s.Bot0.Use(-1, portal);
        var point = s.Game.GetWorld(to).GetStartingPointById(tag);
        var arrived = revealed && s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == to, TimeSpan.FromSeconds(15));
        return Scenarios.Expect(arrived && point != null && Distance(player.Position, point.Position) < 30f,
            $"{g} {from}'s portal takes the hero to {to} beside point {tag} (now in {player.World?.SNO} at {player.Position}, point at {point?.Position})");
    }

    static float Distance(Vector3D a, Vector3D b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
