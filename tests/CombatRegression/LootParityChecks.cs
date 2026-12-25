using DiIiS_NA.GameServer.GSSystem.ItemsSystem;

static class LootParityChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("AffixGenerator.WorldAncientChance scales across Normal..Torment XVI", () =>
        {
            var expected = new[]
            {
                (0, 0.00), (1, 0.00), (2, 0.00), (3, 0.00),
                (4, 0.01), (5, 0.02), (6, 0.03), (7, 0.05), (8, 0.07),
                (9, 0.10), (13, 0.10), (19, 0.10)
            };
            foreach (var (diff, want) in expected)
            {
                var got = AffixGenerator.WorldAncientChance(diff);
                if (Math.Abs(got - want) > 1e-9)
                    throw new Exception($"difficulty {diff}: expected {want}, got {got}");
            }
        });

        check("AffixGenerator.SplitAffixCounts matches RoS primary/secondary caps", () =>
        {
            var expected = new[]
            {
                (0, 0, 0, 0),
                (1, 1, 0, 0),
                (2, 1, 1, 0),
                (3, 2, 1, 0),
                (4, 3, 1, 0),
                (5, 3, 2, 0),
                (6, 4, 2, 0),
                (7, 4, 2, 1)
            };
            foreach (var (total, p, s, r) in expected)
            {
                var actual = AffixGenerator.SplitAffixCounts(total);
                if (actual != (p, s, r))
                    throw new Exception($"total {total}: expected ({p},{s},{r}), got {actual}");
            }
        });
    }
}
