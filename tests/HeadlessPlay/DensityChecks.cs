using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;

namespace HeadlessPlay;

internal static class DensityChecks
{
    public static bool Run(Options o)
    {
        var worlds = Enum.GetValues<WorldSno>().Where(w => w.ToString().StartsWith("trout_") || w.ToString().StartsWith("a1") ||
            w.ToString().StartsWith("trdun_") || w.ToString().StartsWith("fields_")).ToList();
        var areas = new SortedDictionary<int, List<(int Monsters, int Champions, int Rares)>>();
        for (var seed = 0; seed < 3; seed++)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1));
            s.JoinAll(TimeSpan.FromSeconds(90));
            var found = new Dictionary<int, List<Monster>>();
            foreach (var sno in worlds)
            {
                if (s.Game.GetWorld(sno) is not { } world) continue;
                foreach (var area in world.Actors.Values.Concat<object>(world.QuadTree.Query<DiIiS_NA.GameServer.GSSystem.MapSystem.Scene>(world.QuadTree.RootNode.Bounds))
                             .OfType<DiIiS_NA.GameServer.GSSystem.MapSystem.Scene>().Select(scene => scene.Specification.SNOLevelAreas[0]).Distinct())
                    s.Game.WorldGenerator.CheckLevelArea(world, area);
                s.Game.WorldGenerator.PopulatePendingLayouts(TimeSpan.FromMinutes(2));
                foreach (var monster in world.Actors.Values.OfType<Monster>())
                {
                    if (monster.CurrentScene == null) continue;
                    var area = monster.CurrentScene.Specification.SNOLevelAreas[0];
                    if (!SpawnGenerator.Spawns.ContainsKey(area)) continue;
                    if (!found.TryGetValue(area, out var list)) found[area] = list = new();
                    list.Add(monster);
                }
            }
            foreach (var (area, list) in found)
            {
                if (!areas.TryGetValue(area, out var rows)) areas[area] = rows = new();
                rows.Add((list.Count, list.OfType<Champion>().Select(m => m.GroupId).Distinct().Count(), list.OfType<Rare>().Count()));
            }
        }
        var ok = true;
        foreach (var (area, rows) in areas)
        {
            var line = string.Join(" ", rows.Select(r => $"{r.Monsters}m/{r.Champions}c/{r.Rares}r"));
            Console.WriteLine($"DENSITY area {area}: {line}");
            // One more than the budget for a level area that two worlds share.
            ok &= rows.All(r => r.Champions + r.Rares <= 4) || Scenarios.Expect(false, $"level area {area} has at most a few elite packs ({line})");
        }
        var packs = areas.Values.Sum(rows => rows.Sum(r => r.Champions + r.Rares));
        var monsters = areas.Values.Sum(rows => rows.Sum(r => r.Monsters));
        var perThousand = 1000f * packs / Math.Max(1, monsters);
        return Scenarios.Expect(perThousand is > 4f and < 16f, $"Act I has {perThousand:0.0} elite packs per thousand monsters ({packs}/{monsters})") && ok;
    }
}
