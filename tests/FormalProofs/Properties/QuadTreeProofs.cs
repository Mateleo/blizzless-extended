using System.Drawing;
using CsCheck;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.QuadTrees;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace FormalProofs.Properties;

public static class QuadTreeProofs
{
    private sealed class TestObj : WorldObject
    {
        public TestObj(uint id, float x, float y) : base(null, id)
        {
            Size = new System.Drawing.Size(10, 10);
            Position = new Vector3D(x, y, 0);
        }

        protected override bool OnReveal(Player player) => false;
        protected override bool OnUnreveal(Player player) => false;
    }

    public static void Run()
    {
        var opGen = Gen.Select(
            Gen.Int[0, 2],         // 0=insert, 1=move, 2=remove
            Gen.Int[0, 19],        // object index
            Gen.Float[-500f, 500f],
            Gen.Float[-500f, 500f]);

        opGen.Array[5, 40].Sample(ops =>
        {
            var tree = new QuadTree(new System.Drawing.Size(64, 64), 4);
            var objects = new Dictionary<int, TestObj>();
            uint nextId = 1;

            foreach (var (op, idx, x, y) in ops)
            {
                if (op == 0 && !objects.ContainsKey(idx))
                {
                    var obj = new TestObj(nextId++, x, y);
                    objects[idx] = obj;
                    tree.Insert(obj);
                }
                else if (op == 1 && objects.TryGetValue(idx, out var existing))
                {
                    existing.Position = new Vector3D(x, y, 0);
                }
                else if (op == 2 && objects.Remove(idx, out var removed))
                {
                    tree.Remove(removed);
                }

                var query = new RectangleF(-120f, -120f, 240f, 240f);
                var expected = objects.Values.Where(o => o.Bounds.IntersectsWith(query)).Select(o => o.GlobalID).OrderBy(id => id).ToArray();
                var got = tree.Query<TestObj>(query).Select(o => o.GlobalID).OrderBy(id => id).ToArray();
                if (!expected.SequenceEqual(got))
                    throw new InvalidOperationException($"QuadTree query mismatch: expected [{string.Join(",", expected)}] got [{string.Join(",", got)}]");
            }
        }, iter: 80);

        Console.WriteLine("PASS CsCheck QuadTree (80 randomized sequences vs brute-force scan)");
    }
}
