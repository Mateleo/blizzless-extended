using CsCheck;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace FormalProofs.Properties;

public static class CharacterSheetFormulaProofs
{
    public static void Run()
    {
        Gen.Select(
            Gen.Float[1f, 5000f],
            Gen.Float[0.5f, 5f],
            Gen.Float[0f, 5000f],
            Gen.Float[0f, 5f],
            Gen.Float[0f, 20000f],
            Gen.Float[0f, 1f],
            Gen.Float[0f, 1f]).Sample((mh, mhAps, oh, ohAps, primary, crit, cd) =>
        {
            float dmg = CharacterSheet.Damage(mh, mhAps, oh, ohAps, primary, 0f, 0f, crit, cd, 0f);
            float dmgMore = CharacterSheet.Damage(mh, mhAps, oh, ohAps, primary + 100f, 0f, 0f, crit, cd, 0f);
            if (!float.IsFinite(dmg) || dmg < 0f || dmgMore < dmg - 1e-3f)
                throw new InvalidOperationException($"Damage violated finiteness/monotonicity: {dmg} -> {dmgMore}");
        }, iter: 300);

        Gen.Select(
            Gen.Float[100f, 1_000_000f],
            Gen.Float[0f, 715f],
            Gen.Int[1, 70],
            Gen.Float[0f, 72f],
            Gen.Float[0f, 0.5f],
            Gen.Float[0f, 0.5f]).Sample((life, armorPerLevel, level, resistPerLevel, melee, dodge) =>
        {
            // Like the client's, the formula gives 0 once less than 1e-6 of the damage gets through: only a low-level hero
            // with level 70 gear gets there.
            float armor = armorPerLevel * level, resist = resistPerLevel * level;
            float t1 = CharacterSheet.Toughness(life, armor, level, resist, 0f, dodge, melee, melee, melee);
            float t2 = CharacterSheet.Toughness(life, armor + 500f, level, resist, 0f, dodge, melee, melee, melee);
            float r1 = CharacterSheet.Recovery(life, t1, 1000f, 500f, 200f, 1.5f, 1000f, 0.1f, 0f);
            if (!float.IsFinite(t1) || t1 <= 0f || t2 < t1 - 1e-2f || !float.IsFinite(r1) || r1 < 0f)
                throw new InvalidOperationException($"Toughness/Recovery violated invariant: t1={t1} t2={t2} r1={r1}");
        }, iter: 300);

        Console.WriteLine("PASS CsCheck CharacterSheet (600 samples)");
    }
}
