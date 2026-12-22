using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;

static class SkillUnlockChecks
{
    // Wizard skill kit subset in non-level order, matching the 2.8.0 SkillKit asset.
    static readonly SkillUnlockEntry[] WizardKit =
    {
        new(71548, 3, 11),   // Spectral Blade (Primary)
        new(30783, 3, 3),    // Shock Pulse (Primary)
        new(73223, 19, 14),  // Ice Armor (Conjuration)
        new(30796, 18, 9),   // Wave of Force (Force)
        new(30718, 5, 4),    // Frost Nova (Defensive)
        new(30668, 4, 5),    // Arcane Orb (Secondary)
        new(77113, 18, 13),  // Energy Twister (Force)
        new(87525, 20, 19),  // Explosive Blast (Mastery)
        new(75599, 5, 8),    // Diamond Skin (Defensive)
        new(74499, 19, 17),  // Storm Armor (Conjuration)
        new(30744, 3, 1),    // Magic Missile (Primary)
        new(76108, 19, 20),  // Magic Weapon (Conjuration)
        new(93395, 4, 2),    // Ray of Frost (Secondary)
    };

    public static void Run(Action<string, Action> check)
    {
        check("skill unlock: kit groups map to bar slots 0..5 by first unlock level", () =>
        {
            var slots = SkillSet.GroupSlots(WizardKit);
            var expected = new Dictionary<int, int>
            {
                [3] = 0, [4] = 1, [5] = 2, [18] = 3, [19] = 4, [20] = 5,
            };
            if (slots.Count != expected.Count || expected.Any(kv => !slots.TryGetValue(kv.Key, out var s) || s != kv.Value))
                throw new Exception($"unexpected mapping: {string.Join(", ", slots.Select(kv => $"{kv.Key}->{kv.Value}"))}");
        });

        check("skill unlock: leveling fills empty category slots and never overwrites filled ones", () =>
        {
            var bar = new[] { 30744, -1, -1, -1, -1, -1 };

            var lvl2 = SkillSet.SelectUnlockedAssignments(WizardKit, 1, 2, bar);
            Expect(lvl2, (1, 93395));
            Apply(bar, lvl2);

            var lvl3 = SkillSet.SelectUnlockedAssignments(WizardKit, 2, 3, bar);
            Expect(lvl3);

            var lvl4 = SkillSet.SelectUnlockedAssignments(WizardKit, 3, 4, bar);
            Expect(lvl4, (2, 30718));
            Apply(bar, lvl4);

            var lvl5 = SkillSet.SelectUnlockedAssignments(WizardKit, 4, 5, bar);
            Expect(lvl5);
        });

        check("skill unlock: a multi-level jump fills each empty slot with its category's first skill", () =>
        {
            var bar = new[] { 30744, -1, -1, -1, -1, -1 };
            var assigned = SkillSet.SelectUnlockedAssignments(WizardKit, 1, 20, bar);
            Expect(assigned, (1, 93395), (2, 30718), (3, 30796), (4, 73223), (5, 87525));
        });

        check("skill unlock: player-chosen slot and elective-mode placement are respected without duplicates", () =>
        {
            // Player put Shock Pulse in slot 2 and Frost Nova in slot 1 (leaving slot 2 occupied and Frost Nova on bar).
            var occupied = new[] { 30744, 93395, 30783, -1, -1, -1 };
            Expect(SkillSet.SelectUnlockedAssignments(WizardKit, 3, 4, occupied));

            var elsewhere = new[] { 30744, 30718, -1, -1, -1, -1 };
            Expect(SkillSet.SelectUnlockedAssignments(WizardKit, 3, 4, elsewhere));
        });

        check("skill unlock: cleared slot is not refilled by unrelated levels, only when its category unlocks", () =>
        {
            var bar = new[] { 30744, -1, -1, -1, -1, -1 };
            Expect(SkillSet.SelectUnlockedAssignments(WizardKit, 2, 3, bar));
            var lvl5 = SkillSet.SelectUnlockedAssignments(WizardKit, 4, 5, bar);
            Expect(lvl5, (1, 30668));
        });

        check("skill unlock: non-increasing levels (e.g. paragon) assign nothing", () =>
        {
            var bar = new[] { 30744, -1, -1, -1, -1, -1 };
            Expect(SkillSet.SelectUnlockedAssignments(WizardKit, 70, 70, bar));
            Expect(SkillSet.SelectUnlockedAssignments(WizardKit, 20, 10, bar));
        });
    }

    static void Apply(int[] bar, List<(int Slot, int Power)> assignments)
    {
        foreach (var (slot, power) in assignments)
            bar[slot] = power;
    }

    static void Expect(List<(int Slot, int Power)> got, params (int Slot, int Power)[] want)
    {
        if (got.Count != want.Length || !got.SequenceEqual(want))
            throw new Exception($"got [{string.Join(", ", got)}], expected [{string.Join(", ", want)}]");
    }
}
