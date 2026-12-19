using System.Collections.Concurrent;
using System.Drawing;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.QuadTrees;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace HeadlessPlay;

/// <summary>
/// The world's position index (QuadTree) under concurrent moves (#190). A hero is moved by client moves on the
/// server's network threads while a teleport, a power or the game tick moves it or its neighbours on others, and
/// everyone queries the same tree. <c>revealstress</c> only hits that overlap about once in dozens of runs; here
/// nothing but the index runs, so a race shows within the first second.
/// </summary>
internal static class MoveStressChecks
{
    const float Side = 2400f;
    static readonly TimeSpan StressTime = TimeSpan.FromSeconds(5);

    sealed class Probe : WorldObject
    {
        public Probe(uint id, Vector3D at, int size = 0) : base(null, id)
        {
            Size = new Size(size, size);
            Position = at;
        }
        protected override bool OnReveal(Player player) => false;
        protected override bool OnUnreveal(Player player) => false;
    }

    static Vector3D Spot(Random rnd) => new((float)rnd.NextDouble() * Side, (float)rnd.NextDouble() * Side, 0f);

    static RectangleF Around(Vector3D at) => new(at.X - 1f, at.Y - 1f, 2f, 2f);

    internal static bool Run(Options o)
    {
        var tree = new QuadTree(new Size(60, 60), 0); // as World creates it
        tree.Insert(new Probe(5000, new Vector3D(0f, 0f, 0f), (int)Side + 1)); // the world's scenes come first, and size the tree
        var setup = new Random(190);
        var still = Enumerable.Range(1, 12).Select(i => new Probe((uint)i, Spot(setup))).ToArray();
        var moving = Enumerable.Range(101, 12).Select(i => new Probe((uint)i, Spot(setup))).ToArray();
        foreach (var probe in still.Concat(moving)) tree.Insert(probe);

        var errors = new ConcurrentQueue<string>();
        int moves = 0, queries = 0, lost = 0, doubled = 0, ghosts = 0;
        var stop = DateTime.UtcNow + StressTime;
        Thread Loop(string name, int seed, Action<Random> body) => new(() =>
        {
            var rnd = new Random(seed);
            while (DateTime.UtcNow < stop)
                try { body(rnd); }
                catch (Exception ex) { if (errors.Count < 1000) errors.Enqueue($"{name}: {ex}"); }
        }) { IsBackground = true, Name = $"movestress-{name}" };

        var threads = new List<Thread>();
        // Four writers on the same few objects: short walks and jumps across the map.
        for (var i = 0; i < 4; i++)
            threads.Add(Loop("move", i, rnd =>
            {
                var probe = moving[rnd.Next(moving.Length)];
                var at = probe.Position;
                probe.Position = rnd.Next(4) == 0 ? Spot(rnd)
                    : new Vector3D(Math.Clamp(at.X + rnd.Next(-15, 16), 0f, Side), Math.Clamp(at.Y + rnd.Next(-15, 16), 0f, Side), 0f);
                Interlocked.Increment(ref moves);
            }));
        // Actors entering and leaving the world, which splits and merges the nodes the others are in.
        threads.Add(Loop("spawn", 10, rnd =>
        {
            var probe = new Probe(1000, Spot(rnd));
            tree.Insert(probe);
            tree.Remove(probe);
            if (tree.Query<Probe>(Around(probe.Position)).Contains(probe)) Interlocked.Increment(ref ghosts);
        }));
        for (var i = 0; i < 2; i++)
            threads.Add(Loop("query", 20 + i, rnd =>
            {
                var at = still[rnd.Next(still.Length)];
                var near = tree.Query<Probe>(Around(at.Position)).Count(p => p == at);
                var all = tree.Query<Probe>(new RectangleF(-100f, -100f, Side + 200f, Side + 200f)).Where(p => p.GlobalID < 1000).ToArray();
                var distinct = all.Distinct().Count();
                if (near == 0 || distinct < still.Length + moving.Length) Interlocked.Increment(ref lost);
                if (near > 1 || distinct < all.Length) Interlocked.Increment(ref doubled);
                Interlocked.Increment(ref queries);
            }));
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        foreach (var e in errors.GroupBy(e => e.Split('\n')[0]).Take(3)) Log.Info($"   {e.Count()}x {string.Join("\n", e.First().Split('\n').Take(5))}");
        var ok = Scenarios.Expect(moves > 1000 && queries > 100, $"objects moved {moves} times during {queries} queries");
        ok &= Scenarios.Expect(errors.IsEmpty, $"moving an object on two threads throws nothing ({errors.Count}{(errors.Count >= 1000 ? "+" : "")} exception(s))");
        ok &= Scenarios.Expect(lost == 0, $"a query never misses an object while others move ({lost} did)");
        ok &= Scenarios.Expect(doubled == 0, $"a query never returns an object twice ({doubled} did)");
        ok &= Scenarios.Expect(ghosts == 0, $"a removed object is not found any more ({ghosts} were)");
        // Two writers racing on one object must leave position, bounds and index agreeing on the same spot.
        var stale = still.Concat(moving).Where(p => p.Bounds.X != p.Position.X || p.Bounds.Y != p.Position.Y ||
            tree.Query<Probe>(Around(p.Position)).Count(q => q == p) != 1).ToArray();
        ok &= Scenarios.Expect(stale.Length == 0, $"every object is indexed where it stands afterwards ({stale.Length} of {still.Length + moving.Length} are not)");
        var count = tree.GetTotalObjectCount();
        ok &= Scenarios.Expect(count == still.Length + moving.Length + 1, $"the index holds {count} objects for the {still.Length + moving.Length + 1} in the world");
        return ok;
    }
}
