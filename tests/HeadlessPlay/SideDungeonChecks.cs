using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace HeadlessPlay;

/// <summary>
/// #99: side dungeons whose layout data the installed game lacks are built from their tileset's scenes. Each one
/// is generated, the hero can stand in it, and when the world leading in is loaded, its way back takes the hero there.
/// </summary>
internal static class SideDungeonChecks
{
    static readonly (int Act, WorldSno From, WorldSno[] Dungeons)[] Cases =
    {
        (400, WorldSno.x1_bog_01, new[] { WorldSno.x1_bogcave_random01, WorldSno.x1_bogcave_random02, WorldSno.x1_bogcave_random_connector }),
        // No world leads into these two: generated only.
        (400, WorldSno.__NONE, new[] { WorldSno.x1_bogcave_random01_b, WorldSno.x1_bogcave_random02_b }),
        (100, WorldSno.caout_town, new[] { WorldSno.a2dun_portalroulette_a, WorldSno.a2dun_zolt_random_portalroulette_02 }),
        // Cellars that list one scene, or none but have a scene of their name: in from the desert and back out (the
        // Oasis cellars' way out used to lead back into the cellar).
        (100, WorldSno.caout_town, new[] { WorldSno.caout_mine_abandoned_cellara, WorldSno.caout_oasis_cellar_d_refugeecellar,
            WorldSno.caout_oasis_randomcellar_1, WorldSno.caout_oasis_randomcellar_2, WorldSno.caout_oasis_randomcellar_3,
            WorldSno.caout_oasis_randomcellar_4, WorldSno.caout_stingingwinds_randomcellar_1 }),
        // Still without data (#99): caout_stingingwinds_randomcellar_2/_3, a2_event_priceofmercy_cellar, a3dun_keep_random_cellar_01-03.
    };

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var (act, from, dungeons) in Cases)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: act, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var source = from == WorldSno.__NONE ? null : s.Game.GetWorld(from);
            if (source != null)
                foreach (var p in source.Portals.Where(p => dungeons.Any(d => p.Destination?.WorldSNO == (int)d)))
                    Log.Info($"   {from}: {p.SNO} at {p.Position} -> {(WorldSno)p.Destination.WorldSNO} tag {p.Destination.StartingPointActorTag}");
            foreach (var sno in dungeons)
            {
                var world = s.Game.GetWorld(sno);
                if (!Scenarios.Expect(world != null && world.Scenes.Count > 0, $"{sno} is generated ({world?.Scenes.Count ?? 0} scenes)"))
                {
                    ok = false;
                    continue;
                }
                Log.Info($"   {sno}: {world.Actors.Values.OfType<DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster>().Count()} monsters");
                // Tileset-built levels: fillers off the tiles' grid covered the Portal Roulette rooms, and the client would
                // not walk there. (Fixed scene lists are as the data places them.)
                var overlaps = DiIiS_NA.GameServer.GSSystem.GeneratorsSystem.SyntheticTilesets.IsTileset(sno) ? Overlaps(world).ToList() : new List<string>();
                ok &= Scenarios.Expect(overlaps.Count == 0, $"{sno}: no two scenes overlap ({overlaps.Count}{(overlaps.Count > 0 ? ": " + overlaps[0] : "")})");
                foreach (var p in world.Portals)
                    Log.Info($"   {sno}: {p.SNO} at {p.Position} -> {(WorldSno)(p.Destination?.WorldSNO ?? -1)}/{p.Destination?.DestLevelAreaSNO} tag {p.Destination?.StartingPointActorTag}");
                if (source == null)
                {
                    var start = world.StartingPoints.FirstOrDefault();
                    if (!Scenarios.Expect(start != null, $"{sno} has a starting point")) { ok = false; continue; }
                    player.ChangeWorld(world, new Vector3D(start.Position.X, start.Position.Y, start.Position.Z));
                    ok &= Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                        $"the hero stands in {sno} at {player.Position}");
                    continue;
                }
                // In through a portal of the world outside, and back out by the nearest portal inside: the hero comes
                // out beside the portal taken in.
                var door = source.Portals.Where(p => p.Destination?.WorldSNO == (int)sno)
                    .OrderByDescending(p => p.Visible && !p.Hidden).FirstOrDefault();
                if (door == null)
                    foreach (var w in s.Game.Worlds)
                        foreach (var p in w.Portals.Where(p => p.Destination?.WorldSNO == (int)sno))
                            Log.Info($"   into {sno}: {p.SNO} in {w.SNO} at {p.Position}");
                // Caldeum's roulette portals spawn at random, one at a time: a game may have neither, or the other one.
                // The abandoned mine and refugee cellars' doors also stand at one of several spots, and some Blood
                // Marsh layouts have no way into the bog cave connector.
                var random = sno is WorldSno.a2dun_portalroulette_a or WorldSno.a2dun_zolt_random_portalroulette_02 or
                    WorldSno.caout_mine_abandoned_cellara or WorldSno.caout_oasis_cellar_d_refugeecellar;
                if ((random || sno == WorldSno.x1_bogcave_random_connector) && (door == null || !door.Visible || door.Hidden))
                {
                    Log.Info($"   no visible portal into {sno} in this {from}: generated only");
                    continue;
                }
                if (!Scenarios.Expect(door != null, $"{from} has a portal into {sno}")) { ok = false; continue; }
                // In and out again through a second door of the other kind when there is one: a door with a starting
                // point beside it (a ladder), and one without (a Blood Marsh cave mouth, whose way out once led back in).
                bool NearPoint(Portal p) => source.StartingPoints.Any(sp => Distance(sp.Position, p.Position) < 40f);
                var other = source.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)sno && p.Visible && !p.Hidden &&
                    NearPoint(p) != NearPoint(door));
                foreach (var d in other == null ? new[] { door } : new[] { door, other })
                {
                    if (!Enter(s, d, sno, $"{d.SNO} at {d.Position} in {from}", soft: random))
                    {
                        // The plain and chicken roulette portals can stand on one spot, and only one of them answers.
                        if (!random) ok = false;
                        break;
                    }
                    var exit = world.Portals.OrderBy(p => Distance(p.Position, player.Position)).FirstOrDefault();
                    if (!Scenarios.Expect(exit != null, $"{sno} has a portal near the arrival at {player.Position}")) { ok = false; break; }
                    if (!Enter(s, exit, from, $"{exit.SNO} at {exit.Position} in {sno}")) { ok = false; break; }
                    ok &= Scenarios.Expect(Distance(player.Position, d.Position) < 50f,
                        $"the way back out of {sno} lands beside the portal taken in ({Distance(player.Position, d.Position):0} from it)");
                }
            }
            ok &= Scenarios.Expect(s.Game.WorstTickMs < 100.0, $"sidedungeons act {act}: worst tick {s.Game.WorstTickMs:F1}ms < 100ms");
        }
        return ok;
    }

    /// <summary>Pairs of top-level scenes whose navmesh squares overlap.</summary>
    static IEnumerable<string> Overlaps(DiIiS_NA.GameServer.GSSystem.MapSystem.World world)
    {
        var scenes = world.Scenes.Values.Where(sc => sc.Parent == null && sc.NavMesh != null).ToList();
        for (var i = 0; i < scenes.Count; i++)
            for (var j = i + 1; j < scenes.Count; j++)
            {
                var (a, b) = (scenes[i], scenes[j]);
                var wide = Math.Min(a.NavMesh.SquaresCountX, b.NavMesh.SquaresCountX) * 2.5f - 1f;
                var deep = Math.Min(a.NavMesh.SquaresCountY, b.NavMesh.SquaresCountY) * 2.5f - 1f;
                if (Math.Abs(a.Position.X - b.Position.X) < wide && Math.Abs(a.Position.Y - b.Position.Y) < deep)
                    yield return $"{a.SceneSNO.Name} at {a.Position.X},{a.Position.Y} and {b.SceneSNO.Name} at {b.Position.X},{b.Position.Y}";
            }
    }

    static float Distance(Vector3D a, Vector3D b) => DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement.MovementHelpers.GetDistance(a, b);

    /// <summary>Stands the hero at the portal, uses it, and waits for the arrival in <paramref name="to"/>.</summary>
    static bool Enter(Session s, Portal portal, WorldSno to, string what, bool soft = false)
    {
        var player = s.Bot0.Player;
        var at = new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z);
        if (player.World == portal.World) player.Teleport(at); // ChangeWorld into the same world doesn't move the hero
        else player.ChangeWorld(portal.World, at);
        var revealed = s.WaitUntil(() => player.World == portal.World && !player.BetweenWorlds && portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(15));
        if (revealed) s.Bot0.Use(-1, portal);
        var arrived = revealed && s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == to, TimeSpan.FromSeconds(15));
        var message = $"{what} takes the hero to {to} (now in {player.World?.SNO} at {player.Position})";
        if (soft && !arrived) { Log.Info($"   not checked: {message}"); return false; }
        return Scenarios.Expect(arrived, message);
    }
}
