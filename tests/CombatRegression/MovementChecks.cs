using System;
using System.Linq;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

static class MovementChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("a walk across an open room is one straight leg", () =>
        {
            var grid = Grid(
                "..........",
                "..........",
                "..........");
            var path = grid.Plan(At(0, 1), At(9, 1), 1f, 1);
            Assert(path.Complete && path.Corners.Length == 1 && Near(path.Corners[0], At(9, 1)), $"It took {Describe(path)}");
        });

        check("a walk goes around a wall through its gap, never through it", () =>
        {
            var grid = Grid(
                "..........",
                "....#.....",
                "....#.....",
                "....#.....",
                "....#.....");
            var from = At(1, 3);
            var path = grid.Plan(from, At(8, 3), 1f, 1);
            Assert(path.Complete && path.Corners.Length is >= 2 and <= 3, $"It took {Describe(path)}");
            AssertClear(grid, from, path);
        });

        check("a walker keeps its radius from walls where the way is wide", () =>
        {
            var grid = Grid(
                "##########",
                "..........",
                "..........",
                "..........",
                "..........",
                "..........",
                "##########");
            var path = grid.Plan(At(0, 1), At(9, 1), 2.5f, 1);
            Assert(path.Complete, $"It found no way: {Describe(path)}");
            foreach (var corner in path.Corners.SkipLast(1))
                Assert(grid.Clearance(corner) >= 2f, $"A corner at ({corner.X}, {corner.Y}) hugs the wall");
        });

        check("a narrow door is taken when it is the only way", () =>
        {
            var grid = Grid(
                "....#.....",
                "....#.....",
                ".........",
                "....#.....",
                "....#.....");
            var from = At(1, 0);
            var path = grid.Plan(from, At(8, 4), 3f, 1);
            Assert(path.Complete, $"A big walker found no way through the door: {Describe(path)}");
            AssertClear(grid, from, path);
        });

        check("a shot that only touches a wall's corner is not clear (an archer fired every arrow into it)", () =>
        {
            // From 17.4 to 17.7 units along it the line is in the wall's cell, between two whole units.
            bool Free(float x, float y) => NavGrid.ToCell(x) != 4 || NavGrid.ToCell(y) != 0;
            Vector3D from = new(0, 14.8f, 0), to = new(24.6f, -9.8f, 0);
            Assert(Enumerable.Range(1, 33).All(d => Free(d * 0.70711f, 14.8f - d * 0.70711f)), "A look once a unit sees the corner: not the case meant here");
            Assert(!NavGrid.EveryCell(from, to, 1f, Free), "It saw a clear shot through the corner");
            Assert(NavGrid.EveryCell(to, from, 1f, (_, _) => true) && !NavGrid.EveryCell(to, from, 1f, Free), "It saw a clear shot from the other side");
            Assert(NavGrid.EveryCell(new Vector3D(0, 15.2f, 0), new Vector3D(24.6f, -9.4f, 0), 1f, Free), "A line just past the corner was not clear");
            Assert(NavGrid.EveryCell(new Vector3D(0, 5f, 0), new Vector3D(20f, 5f, 0), 1f, Free), "A line along the edge of the wall was not clear");
        });

        check("a walk to a closed room ends as near as it gets, marked incomplete", () =>
        {
            var grid = Grid(
                "..........",
                "......###.",
                "......#.#.",
                "......###.");
            var path = grid.Plan(At(0, 2), At(7, 2), 1f, 1);
            Assert(!path.Complete && path.Corners.Length > 0 && PowerMath.Distance2D(path.Corners[^1], At(7, 2)) < 6f, $"It took {Describe(path)}");
        });

        check("a monster on a ledge off the floor stays there, and one pushed just off the floor walks back", () =>
        {
            var grid = Grid("....######", "....######", "....######");
            Vector3D ledge = At(6, 1), hero = At(1, 1);
            ledge.Z = 20f;
            Assert(grid.Plan(ledge, hero, 1f, 1, keepsLedge: true).Corners.Length == 0, "It went down the cliff");
            Assert(grid.Plan(ledge, hero, 1f, 1).Corners.Length > 0, "A scripted walk down was refused");
            Vector3D far = At(9, 1);
            far.Z = 20f;
            Assert(grid.Plan(far, hero, 1f, 1, keepsLedge: true).Corners.Length == 0, "It went down the cliff from farther away");
            Assert(grid.Plan(At(6, 1), hero, 1f, 1, keepsLedge: true).Corners.Length > 0, "One beside the floor was stuck");
        });

        check("a long wall is walked around, as a monster does to reach a hero behind it", () =>
        {
            var rows = Enumerable.Range(0, 30).Select(y => y == 15 ? new string('#', 28) + ".." : new string('.', 30)).ToArray();
            var grid = Grid(rows);
            var from = At(2, 10);
            var path = grid.Plan(from, At(2, 20), 1f, 1);
            Assert(path.Complete && path.Corners.Length <= 4, $"It took {Describe(path)}");
            AssertClear(grid, from, path);
        });

        check("a big monster with a short blow stops at the hero's side, not inside him (#522)", () =>
        {
            // A Savage Beast (radius 5, blow 3) after a Wizard (radius 1.8).
            var stop = MonsterBrain.StopDistance(5f + 1.8f, 5f + 3f + 1.8f);
            Assert(stop >= 6.8f && stop < 9.8f, $"It stopped {stop} units from the hero's middle");
            var zombie = MonsterBrain.StopDistance(1.3f + 1.8f, 1.3f + 3f + 1.8f);
            Assert(zombie >= 3.1f && zombie <= 4.1f, $"A zombie stopped {zombie} units from the hero's middle");
            var tiny = MonsterBrain.StopDistance(6f, 3f);
            Assert(tiny >= 6f, $"A monster whose reach is shorter than the bodies stopped {tiny} units away, inside the hero");
        });

        check("a ranged ally runs off from a monster that closes in, well out of its reach", () =>
        {
            var here = new Vector3D(0, 0, 0);
            var threat = new Vector3D(4, 0, 0);
            var path = AggressiveNPCBrain.PickRetreat(here, new[] { threat }, 10f, to => new[] { to });
            Assert(path != null && PowerMath.Distance2D(path[^1], threat) >= 18f, $"It went to {path?[^1].X}, {path?[^1].Y}");
        });

        check("a cornered ranged ally breaks out past the monsters (#437)", () =>
        {
            // A wall along x = -3 behind it, three monsters in front, the open room beyond them.
            var here = new Vector3D(0, 0, 0);
            var threats = new[] { new Vector3D(4, 4, 0), new Vector3D(5, 0, 0), new Vector3D(4, -5, 0) };
            var path = AggressiveNPCBrain.PickRetreat(here, threats, 10f,
                to => to.X > -3f && to.X < 40f && MathF.Abs(to.Y) < 12f ? new[] { to } : null);
            Assert(path != null && threats.All(t => PowerMath.Distance2D(path[^1], t) >= 10f), $"It stayed put or went to {path?[^1].X}, {path?[^1].Y}");
        });

        check("a ranged ally holds its ground when nothing is near, or there is nowhere better", () =>
        {
            var here = new Vector3D(0, 0, 0);
            Assert(AggressiveNPCBrain.PickRetreat(here, new[] { new Vector3D(12, 0, 0) }, 10f, to => new[] { to }) == null,
                "It ran from a monster far enough off");
            Assert(AggressiveNPCBrain.PickRetreat(here, new[] { new Vector3D(3, 0, 0) }, 10f, _ => null) == null,
                "It ran through a wall");
        });
    }

    // One character a 2.5-unit cell: '#' is a wall, anything else floor. Outside the drawing is wall.
    static NavGrid Grid(params string[] rows) => new(_ => (float x, float y, out float z) =>
    {
        z = 0f;
        int cx = NavGrid.ToCell(x), cy = NavGrid.ToCell(y);
        return cy >= 0 && cy < rows.Length && cx >= 0 && cx < rows[cy].Length && rows[cy][cx] != '#';
    });

    static Vector3D At(int x, int y) => new(NavGrid.Center(x), NavGrid.Center(y), 0);

    static bool Near(Vector3D a, Vector3D b) => PowerMath.Distance2D(a, b) < 0.01f;

    static string Describe(NavPath path) =>
        $"{(path.Complete ? "complete" : "incomplete")}: " + string.Join(" -> ", path.Corners.Select(c => $"({c.X:0.#}, {c.Y:0.#})"));

    static void AssertClear(NavGrid grid, Vector3D from, NavPath path)
    {
        foreach (var corner in path.Corners)
        {
            Assert(grid.LineClear(from, corner, 0f), $"The leg ({from.X:0.#}, {from.Y:0.#}) -> ({corner.X:0.#}, {corner.Y:0.#}) crosses a wall");
            from = corner;
        }
    }

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
