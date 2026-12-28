using System;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem;

public static class LootRules
{
    public const double AncientChance = 0.10;
    public const int LowerPowerRollIsBetter = 0x10000000;

    public static bool? PrimalMaximize(int ancientRank, bool isLegendaryPower, int itemFlags) =>
        ancientRank < 2 ? null : isLegendaryPower ? (itemFlags & LowerPowerRollIsBetter) == 0 : true;

    // Difficulty 4 is Torment I.
    public static double WorldAncientChance(int difficulty) => difficulty switch
    {
        < 4 => 0.0,
        4 => 0.01,
        5 => 0.02,
        6 => 0.03,
        7 => 0.05,
        8 => 0.07,
        _ => AncientChance
    };

    public static (int Primary, int Secondary, int Remaining) SplitAffixCounts(int affixesCount)
    {
        if (affixesCount <= 0) return (0, 0, 0);
        int secondary = affixesCount switch
        {
            <= 1 => 0,
            <= 4 => 1,
            _ => 2
        };
        int primary = Math.Min(4, affixesCount - secondary);
        return (primary, secondary, affixesCount - primary - secondary);
    }
}
