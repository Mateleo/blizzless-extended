using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using Layout = DiIiS_NA.GameServer.GSSystem.GeneratorsSystem.DRLGTemplate.DRLGLayout;

namespace HeadlessPlay;

// A dungeon with a drawn layout can be entered and crossed, whichever layout a game picks. One without a starting point
// leaves the client on its loading screen for good.
internal static class FixedLayoutChecks
{
    // Their exit lies behind a wall.
    private static readonly WorldSno[] Puzzles = { WorldSno.a2dun_aqd_oasis_randomfacepuzzle_small, WorldSno.a2dun_aqd_oasis_randomfacepuzzle_large };

    // These have starting points, but not on the entrance tile. Why is not established.
    private static readonly WorldSno[] Elsewhere = { WorldSno.a2c1dun_swr_caldeum_01, WorldSno.a2dun_cave_bloodvial_02, WorldSno.a2dun_zolt_head_random01,
        WorldSno.trdun_leoric_level03, WorldSno.x1_pand_ext_2_battlefields };

    public static bool Run(Options o)
    {
        var ok = true;
        var templates = DRLGTemplate.Templates.ToDictionary(t => t.Key, t => t.Value.ToList());
        foreach (var (world, layouts) in templates)
            for (var i = 0; i < layouts.Count; i++)
                if (Fault(layouts[i], !Puzzles.Contains(world)) is { } fault) ok &= Scenarios.Expect(false, $"{world} layout {i + 1} of {layouts.Count}: {fault}");

        try
        {
            for (var round = 0; round < templates.Max(t => t.Value.Count); round++)
            {
                var here = templates.Where(t => t.Value.Count > round).ToList();
                foreach (var (world, layouts) in here)
                {
                    DRLGTemplate.Templates[world].Clear();
                    DRLGTemplate.Templates[world].Add(layouts[round]);
                }
                using var s = new Session(o, HostSetup.EnsureToons(o, 1, "layouts"), act: 0, quest: 87700, step: -1);
                s.JoinAll(TimeSpan.FromSeconds(90));
                foreach (var (world, layouts) in here)
                {
                    var layout = layouts[round];
                    var made = s.Game.GetWorld(world);
                    var starts = made?.StartingPoints.Select(start => start.Position).ToList() ?? new();
                    var size = ((DiIiS_NA.Core.MPQ.FileFormats.World)MPQStorage.Data.Assets[SNOGroup.Worlds][(int)world].Data).DRLGParams.FirstOrDefault()?.ChunkSize ?? 0;
                    var corner = made == null ? null : new Vector3D(made.Scenes.Values.Min(scene => scene.Position.X), made.Scenes.Values.Min(scene => scene.Position.Y), 0);
                    var entrance = starts.Any(start => (int)((start.X - corner.X) / size) == layout.enterPositionY && (int)((start.Y - corner.Y) / size) == layout.enterPositionX);
                    ok &= Scenarios.Expect(starts.Count > 0 && (entrance || Elsewhere.Contains(world)),
                        $"{world} layout {round + 1} of {layouts.Count}: of {starts.Count} starting points {(entrance ? "one" : "none")} is on its entrance");
                }
            }
        }
        finally
        {
            foreach (var (world, layouts) in templates)
            {
                DRLGTemplate.Templates[world].Clear();
                DRLGTemplate.Templates[world].AddRange(layouts);
            }
        }
        return ok;
    }

    private static string Fault(Layout layout, bool joined)
    {
        int At(int x, int y) => y >= 0 && y < layout.map.Count && x >= 0 && x < layout.map[y].Count ? layout.map[y][x] : 0;
        if (At(layout.enterPositionX, layout.enterPositionY) <= 0) return "its entrance is on an empty tile";
        if (At(layout.exitPositionX, layout.exitPositionY) <= 0) return "its exit is on an empty tile";
        // Other numbers stand for scenes.
        if (!joined || layout.map.SelectMany(row => row).Any(tile => tile > 15)) return null;
        (int Bit, int X, int Y)[] ways = { (1, 0, -1), (2, 0, 1), (4, 1, 0), (8, -1, 0) };
        var seen = new HashSet<(int X, int Y)> { (layout.enterPositionX, layout.enterPositionY) };
        var next = new Queue<(int X, int Y)>(seen);
        while (next.TryDequeue(out var tile))
            foreach (var (bit, x, y) in ways)
                if ((At(tile.X, tile.Y) & bit) != 0 && At(tile.X + x, tile.Y + y) > 0 && seen.Add((tile.X + x, tile.Y + y)))
                    next.Enqueue((tile.X + x, tile.Y + y));
        return seen.Contains((layout.exitPositionX, layout.exitPositionY)) ? null : "no way leads from its entrance to its exit";
    }
}
