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
        var wrong = new SortedSet<string>();
        var budgeted = 0;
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
                // Where mpqdata.db has the retail population of an area, the world gets exactly its elite packs (#222).
                // By the area a pack was laid for: its members scatter and may stand just across the border.
                foreach (var area in world.QuadTree.Query<DiIiS_NA.GameServer.GSSystem.MapSystem.Scene>(world.QuadTree.RootNode.Bounds)
                             .Select(scene => scene.Specification.SNOLevelAreas[0]).Distinct())
                {
                    var budgets = RetailElitePacks(area);
                    if (budgets.Count == 0 || !SpawnGenerator.Spawns.ContainsKey(area)) continue;
                    var laid = world.Actors.Values.OfType<Monster>().Where(m => m.PackLevelArea == area).ToList();
                    if (!world.Actors.Values.OfType<Monster>().Any(m => m.CurrentScene?.Specification.SNOLevelAreas[0] == area)) continue;
                    budgeted++;
                    var got = (laid.OfType<Champion>().Select(m => m.GroupId).Distinct().Count(), laid.OfType<Rare>().Count());
                    if (!budgets.Contains(got))
                        wrong.Add($"{sno} area {area}: {got.Item1}c/{got.Item2}r, data {string.Join(" or ", budgets.Select(b => $"{b.Champions}c/{b.Rares}r"))}");
                }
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
        foreach (var line in wrong) Console.WriteLine($"DENSITY elite budget {line}");
        var ok = Scenarios.Expect(budgeted > 20 && wrong.Count == 0, $"Act I areas get the elite packs of their population data ({wrong.Count} of {budgeted} differ)");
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

    // Read on its own, not through the server's loader.
    private static List<(int Champions, int Rares)> RetailElitePacks(int levelArea)
    {
        var rows = new List<(int, int)>();
        using var command = DiIiS_NA.Core.Storage.DBManager.MPQMirror.CreateCommand();
        command.CommandText = "SELECT p.I1_1, p.I1_2 FROM LevelArea_LevelAreaSpawnPopulation_SpawnPopulation j " +
            "JOIN LevelAreaSpawnPopulation p ON p.Id = j.LevelAreaSpawnPopulationId " +
            $"WHERE j.LevelAreaId = {levelArea} AND p.SpawnGroupsCount > 0";
        using var reader = command.ExecuteReader();
        while (reader.Read()) rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        return rows;
    }
}
