using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

/// <summary>
/// What the GM command `!item &lt;name&gt;` creates (ItemGenerator.Cook): a legendary for a level-70 hero is
/// level 70 (#30), and its random main stat belongs to the hero's class (#28).
/// </summary>
internal static class ItemCommandChecks
{
    // Legendaries any class can wear, and one a class can't (a Barbarian's mighty weapon for a Wizard).
    static readonly string[] Names = { "Unique_Ring_001_x1", "Unique_Amulet_001_x1", "Unique_Helm_001_x1", "Unique_Gloves_001_x1" };
    static readonly Dictionary<ToonClass, string> MainStat = new()
    {
        [ToonClass.Barbarian] = "Str", [ToonClass.Crusader] = "Str", [ToonClass.Wizard] = "Int", [ToonClass.WitchDoctor] = "Int",
        [ToonClass.Necromancer] = "Int", [ToonClass.DemonHunter] = "Dex", [ToonClass.Monk] = "Dex",
    };

    // #34: gold above 2,147,483,647 must not wrap; the client shows the 64-bit stack quantity (Lo/Hi).
    static bool GoldPastInt32(Player player)
    {
        var inv = player.Inventory;
        var start = inv.GetGoldAmount();
        inv.AddGoldAmount(int.MaxValue);
        inv.AddGoldAmount(int.MaxValue);
        inv.RemoveGoldAmount(1000);
        var expected = start + 2L * int.MaxValue - 1000;
        return Scenarios.Expect(inv.GetGoldAmount() == expected && (long)player.Toon.GameAccount.Gold == expected,
            $"gold passes 2^32 without wrapping ({inv.GetGoldAmount()}, account {player.Toon.GameAccount.Gold}, expected {expected})");
    }

    // #18: the mystic charges the item's enchant cost, and the reroll survives the inventory reload of a world change.
    static bool MysticEnchant(Player player)
    {
        var inv = player.Inventory;
        foreach (var (get, set) in Inventory.CraftingCurrencies.Values) set(player.Toon.GameAccount, 1000);
        // A level-70 rare whose enchant cost is gold and crafting materials only (jewelry also takes a gem).
        var item = Enumerable.Range(0, 50).Select(_ => ItemGenerator.GenerateRandomEquip(player, 70, 6, 6, canBeUnidentified: false))
            .First(i => i.AffixList.Count > 0 && i.ItemDefinition.EnchantAffixCostX1 > 0 && i.ItemDefinition.EnchantAffixIngredientsX1
                .All(g => g.Count <= 0 || Inventory.CraftingCurrencies.ContainsKey(ItemGenerator.GetItemDefinition(g.ItemsGBID)?.Name ?? "")));
        inv.PickUp(item);
        var rerolled = item.AffixList.First().AffixGbid;
        var gold = inv.GetGoldAmount();
        var dust = Inventory.CraftingCurrencies.Values.Sum(c => c.Get(player.Toon.GameAccount));
        inv.Consume(player.InGameClient, new EnchantAffixMessage { Field0 = (int)item.DynamicID(player), GBIDAffixToReroll = rerolled });
        var paid = gold - inv.GetGoldAmount();
        var used = dust - Inventory.CraftingCurrencies.Values.Sum(c => c.Get(player.Toon.GameAccount));
        var after = item.AffixList.Select(a => a.AffixGbid).OrderBy(g => g).ToArray();
        Log.Info($"mystic: cost {paid} gold and {used} materials (data: {item.ItemDefinition.EnchantAffixCostX1} gold), use count {item.Attributes[GameAttributes.EnchantedAffixCount]}");
        var ok = Scenarios.Expect(paid > 0 && paid == item.ItemDefinition.EnchantAffixCostX1 && used > 0 && !after.Contains(rerolled),
            $"enchanting rerolls the affix and charges the item's enchant cost ({paid} gold, {used} materials)");
        inv.LoadFromDB();
        var reloaded = inv.GetBackPackItems().FirstOrDefault(i => i.DBInventory?.Id == item.DBInventory.Id);
        return ok & Scenarios.Expect(reloaded != null && reloaded.AffixList.Select(a => a.AffixGbid).OrderBy(g => g).SequenceEqual(after)
                && reloaded.Attributes[GameAttributes.EnchantedAffixCount] == 1,
            "the enchanted affix and use count are still there after the inventory reloads from the database");
    }

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"itm{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = GoldPastInt32(s.Bot0.Player) & MysticEnchant(s.Bot0.Player);
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            player.Attributes[GameAttributes.Level] = 70;
            var own = MainStat[player.Toon.Class];
            var names = Names.Where(ItemGenerator.IsValidItem).ToList();
            ok &= Scenarios.Expect(names.Count > 0, $"{bot.Name}: {names.Count} test legendaries exist ({string.Join(", ", names)})");
            int items = 0, lowLevel = 0, foreign = 0;
            var examples = new List<string>();
            foreach (var name in names)
                for (var roll = 0; roll < 10; roll++)
                {
                    var item = ItemGenerator.Cook(player, name);
                    items++;
                    if (item.ItemLevel < 70) { lowLevel++; if (examples.Count < 4) examples.Add($"{name} level {item.ItemLevel}"); }
                    foreach (var affix in item.AffixList.Select(a => a.Definition?.Name).Where(n => n != null))
                    {
                        var stat = new[] { "Str", "Dex", "Int" }.FirstOrDefault(st => affix.StartsWith($"1xx_{st} ") || affix.StartsWith($"{st} "));
                        if (stat == null || stat == own) continue;
                        foreign++;
                        if (examples.Count < 4) examples.Add($"{name}: {affix}");
                    }
                    item.Destroy();
                }
            ok &= Scenarios.Expect(lowLevel == 0, $"{bot.Name} ({player.Toon.Class}, level 70): all {items} items are level 70 ({lowLevel} lower)");
            ok &= Scenarios.Expect(foreign == 0,
                $"{bot.Name}: no main stat other than {own} on {items} items ({foreign} found{(examples.Count > 0 ? ", e.g. " + string.Join("; ", examples) : "")})");
        }
        return ok;
    }
}
