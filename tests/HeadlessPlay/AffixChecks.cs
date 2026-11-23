using DiIiS_NA.GameServer.GSSystem.ItemsSystem;

namespace HeadlessPlay;

/// <summary>
/// A legendary whose fixed affixes include weapon or elemental damage must not roll another damage affix
/// at random (AffixGenerator's filter for those families, #23).
/// </summary>
internal static class AffixChecks
{
    static readonly int[] DamageFamilies = { 1616088365, -1461069734, 234326220, 1350281776, -812845450, 1791554648, 125900958 };
    static readonly string[] DamageNames = { "FireD", "PoisonD", "HolyD", "ColdD", "LightningD", "ArcaneD", "MinMaxDam" };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var world = s.Bot0.Player.World;
        var definitions = ItemGenerator.AllowedUniqueItems.Values
            .Where(d => d.LegendaryAffixFamily.Any(f => DamageFamilies.Contains(f)))
            .OrderBy(d => d.Name).ToList();
        if (!Scenarios.Expect(definitions.Count > 0, $"{definitions.Count} legendaries have a fixed damage affix")) return false;

        int items = 0, extra = 0;
        var examples = new List<string>();
        foreach (var definition in definitions)
            for (var roll = 0; roll < 5; roll++)
            {
                var item = ItemGenerator.CookFromDefinition(world, definition);
                items++;
                var fixedFamilies = definition.LegendaryAffixFamily.Where(f => f != -1).ToHashSet();
                foreach (var affix in item.AffixList.Select(a => a.Definition).Where(a => a != null))
                {
                    if (fixedFamilies.Contains(affix.AffixFamily0) || fixedFamilies.Contains(affix.AffixFamily1) ||
                        !DamageNames.Any(affix.Name.Contains)) continue;
                    extra++;
                    if (examples.Count < 5) examples.Add($"{definition.Name}: {affix.Name}");
                }
                item.Destroy();
            }
        return Scenarios.Expect(extra == 0,
            $"{items} rolls of {definitions.Count} legendaries with a fixed damage affix added no random damage affix " +
            $"({extra} added{(examples.Count > 0 ? ", e.g. " + string.Join("; ", examples) : "")})");
    }
}
