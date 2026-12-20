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
        }, iter: 300);

        Console.WriteLine("PASS CsCheck MonsterAffixRules production selector (300 samples)");
    }
}
