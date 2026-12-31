using CsCheck;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;

namespace FormalProofs.Properties;

public static class MonsterAffixProofs
{
    private readonly record struct SyntheticAffix(int Hash, string Name, int Weight, int Defensive, int CrowdControl);

    public static void Run()
    {
        var pool = Enumerable.Range(1, 16).Select(i => new SyntheticAffix(
            Hash: i * 100,
            Name: $"Affix{i}",
            Weight: i % 5 + 1,
            Defensive: i <= 3 ? 1 : 0,
            CrowdControl: i is >= 4 and <= 6 ? 1 : 0)).ToArray();

        Gen.Select(Gen.Int[1, 70], Gen.Int).Sample((level, seed) =>
        {
            int count = MonsterAffixRules.AffixCountForLevel(level);
            var rng = new Random(seed);
            var picked = MonsterAffixRules.Select(
                pool,
                count,
                a => a.Weight,
                a => a.Defensive == 1,
                a => a.CrowdControl == 1,
                a => a.Hash,
                total => rng.Next(total));
            if (picked.Count > count)
                throw new InvalidOperationException($"Selected {picked.Count} affixes for level {level} (cap {count})");
            if (picked.Select(p => p.Hash).Distinct().Count() != picked.Count)
                throw new InvalidOperationException("Duplicate affix hash selected");
            if (picked.Count(p => p.Defensive == 1) > 1)
                throw new InvalidOperationException("More than one defensive affix selected");
            if (picked.Count(p => p.CrowdControl == 1) > 1)
                throw new InvalidOperationException("More than one crowd-control affix selected");

            var seeded = MonsterAffixRules.Select(
                pool,
                2,
                a => a.Weight,
                a => a.Defensive == 1,
                a => a.CrowdControl == 1,
                a => a.Hash,
                total => rng.Next(total),
                new[] { pool[0] });
            if (seeded.Count != 2 || seeded[0].Hash != pool[0].Hash || seeded[0].Hash == seeded[1].Hash)
                throw new InvalidOperationException("Seeded selection did not preserve fixed affix without duplicates");
        }, iter: 300);

        var mask = new byte[99];
        mask[0] = 1;
        mask[69] = 1;
        if (!MonsterAffixRules.IsAllowedAtLevel(mask, 0) ||
            !MonsterAffixRules.IsAllowedAtLevel(mask, 1) ||
            MonsterAffixRules.IsAllowedAtLevel(mask, 2) ||
            !MonsterAffixRules.IsAllowedAtLevel(mask, 70) ||
            !MonsterAffixRules.IsAllowedAtLevel(mask, 73))
            throw new InvalidOperationException("IsAllowedAtLevel did not map and clamp levels 1..70 to BS[0..69]");

        Console.WriteLine("PASS CsCheck MonsterAffixRules production selector (300 samples)");
    }
}
