using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace HeadlessPlay;

internal static class SideDungeonChecks
{
    static readonly (int Act, WorldSno From, WorldSno[] Dungeons)[] Cases =
    {
        (400, WorldSno.x1_bog_01, new[] { WorldSno.x1_bogcave_random01, WorldSno.x1_bogcave_random02, WorldSno.x1_bogcave_random_connector }),
        (400, WorldSno.__NONE, new[] { WorldSno.x1_bogcave_random01_b, WorldSno.x1_bogcave_random02_b }),
        (100, WorldSno.caout_town, new[] { WorldSno.a2dun_portalroulette_a, WorldSno.a2dun_zolt_random_portalroulette_02 }),
        (100, WorldSno.caout_town, new[] { WorldSno.caout_mine_abandoned_cellara, WorldSno.caout_oasis_cellar_d_refugeecellar,
            WorldSno.caout_oasis_randomcellar_1, WorldSno.caout_oasis_randomcellar_2, WorldSno.caout_oasis_randomcellar_3,
            WorldSno.caout_oasis_randomcellar_4, WorldSno.caout_stingingwinds_randomcellar_1 }),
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
                var door = source.Portals.Where(p => p.Destination?.WorldSNO == (int)sno)
                    .OrderByDescending(p => p.Visible && !p.Hidden).FirstOrDefault();
                if (door == null)
                    foreach (var w in s.Game.Worlds)
                        foreach (var p in w.Portals.Where(p => p.Destination?.WorldSNO == (int)sno))
                            Log.Info($"   into {sno}: {p.SNO} in {w.SNO} at {p.Position}");
                var random = sno is WorldSno.a2dun_portalroulette_a or WorldSno.a2dun_zolt_random_portalroulette_02 or
                    WorldSno.caout_mine_abandoned_cellara or WorldSno.caout_oasis_cellar_d_refugeecellar;
                if ((random || sno == WorldSno.x1_bogcave_random_connector) && (door == null || !door.Visible || door.Hidden))
                {
                    Log.Info($"   no visible portal into {sno} in this {from}: generated only");
                    continue;
                }
                if (!Scenarios.Expect(door != null, $"{from} has a portal into {sno}")) { ok = false; continue; }
                bool NearPoint(Portal p) => source.StartingPoints.Any(sp => Distance(sp.Position, p.Position) < 40f);
                var other = source.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)sno && p.Visible && !p.Hidden &&
                    NearPoint(p) != NearPoint(door));
                foreach (var d in other == null ? new[] { door } : new[] { door, other })
                {
                    if (!Enter(s, d, sno, $"{d.SNO} at {d.Position} in {from}", soft: random))
                    {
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
        }
        return ok;
    }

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

    static bool Enter(Session s, Portal portal, WorldSno to, string what, bool soft = false)
    {
        var player = s.Bot0.Player;
        var at = new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z);
        if (player.World == portal.World) player.Teleport(at);
        else player.ChangeWorld(portal.World, at);
        var revealed = s.WaitUntil(() => player.World == portal.World && !player.BetweenWorlds && portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(15));
        if (revealed) s.Bot0.Use(-1, portal);
        var arrived = revealed && s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == to, TimeSpan.FromSeconds(15));
        var message = $"{what} takes the hero to {to} (now in {player.World?.SNO} at {player.Position})";
        if (soft && !arrived) { Log.Info($"   not checked: {message}"); return false; }
        return Scenarios.Expect(arrived, message);
    }
}
