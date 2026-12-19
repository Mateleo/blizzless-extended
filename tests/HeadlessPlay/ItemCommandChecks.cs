using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.MPQ;
using System.Reflection;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.LoginServer.AccountsSystem;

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

    // #35 (upstream 38): the artisans train up to level 12, paying each level's recipe (gold, and materials from
    // the currency tab) and nothing else.
    static bool ArtisanTraining(Player player)
    {
        var account = player.Toon.GameAccount;
        var inv = player.Inventory;
        player.SetArtisanLevel(1);
        player.LoadCrafterData();
        inv.AddGoldAmount(100_000_000);
        foreach (var (get, set) in Inventory.CraftingCurrencies.Values) set(account, 1000);
        var ok = true;
        foreach (var type in new[] { ArtisanType.Blacksmith, ArtisanType.Jeweler, ArtisanType.Mystic })
        {
            long gold = 0;
            var materials = new Dictionary<string, int>();
            var missing = new List<string>();
            var template = type switch
            {
                ArtisanType.Blacksmith => "BlackSmith_Train_Level{0}",
                ArtisanType.Jeweler => "Jeweler_Train_Level{0}",
                _ => "Mystic_Train_Level{0}"
            };
            for (var level = 1; level < 12; level++)
            {
                var name = string.Format(template, level);
                var recipe = ItemGenerator.GetRecipeDefinition(name);
                if (recipe == null) { missing.Add(name); continue; }
                gold += recipe.Gold;
                foreach (var ingredient in recipe.Ingredients.Where(i => i.ItemsGBID > 0 && i.Count > 0))
                {
                    var itemName = ItemGenerator.GetItemDefinition(ingredient.ItemsGBID)?.Name ?? ingredient.ItemsGBID.ToString();
                    materials[itemName] = materials.GetValueOrDefault(itemName) + ingredient.Count;
                }
            }
            var goldBefore = inv.GetGoldAmount();
            var before = Inventory.CraftingCurrencies.ToDictionary(c => c.Key, c => c.Value.Get(account));
            player.CurrentArtisan = type;
            for (var i = 0; i < 14; i++) player.Consume(player.InGameClient, new RequestTrainArtisanMessage());
            player.CurrentArtisan = null;
            var reached = player.GetArtisanLevel(type);
            var spent = Inventory.CraftingCurrencies.Where(c => before[c.Key] != c.Value.Get(account))
                .ToDictionary(c => c.Key, c => before[c.Key] - c.Value.Get(account));
            var paid = goldBefore - inv.GetGoldAmount();
            static string Show(Dictionary<string, int> d) => string.Join(", ", d.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}"));
            Log.Info($"{type} training: level {reached}, paid {paid} gold and [{Show(spent)}]; recipes ask {gold} gold and [{Show(materials)}]; missing recipes [{string.Join(", ", missing)}]");
            ok &= Scenarios.Expect(reached == 12, $"{type} trains from 1 to 12 (reached {reached})");
            ok &= Scenarios.Expect(paid == gold && Show(spent) == Show(materials) && missing.Count == 0,
                $"{type} training costs what its recipes ask ({paid} gold and [{Show(spent)}], want {gold} gold and [{Show(materials)}])");
        }
        return ok;
    }

    // #35 (upstream 38): an item crafted for a level-35 hero from a recipe of level 35 or less can be worn: its level
    // requirement doesn't exceed the recipe item's.
    static bool CraftedItemLevels(Player player)
    {
        const int heroLevel = 35;
        var account = player.Toon.GameAccount;
        var inv = player.Inventory;
        var oldLevel = player.Attributes[GameAttributes.Level];
        player.Attributes[GameAttributes.Level] = heroLevel;
        inv.AddGoldAmount(100_000_000);
        var recipes = (System.Collections.Concurrent.ConcurrentDictionary<int, DiIiS_NA.Core.MPQ.FileFormats.GameBalance.RecipeTable>)
            typeof(ItemGenerator).GetField("Recipes", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        int crafted = 0;
        var tooHigh = new List<string>();
        foreach (var (gbid, recipe) in recipes.OrderBy(r => r.Value.Name))
        {
            if (recipe.Name.Contains("_Train_")) continue;
            if (!MPQStorage.Data.Assets[SNOGroup.Recipe].TryGetValue(recipe.SNORecipe, out var asset) || asset.Data is not Recipe data) continue;
            var reward = ItemGenerator.GetItemDefinition(data.ItemSpecifierData.ItemGBId);
            if (reward == null || reward.MaxStackSize > 1 || reward.RequiredLevel < 2 || reward.RequiredLevel > heroLevel) continue;
            foreach (var (get, set) in Inventory.CraftingCurrencies.Values) set(account, 1000);
            foreach (var old in inv.GetBackPackItems().ToList()) inv.DestroyInventoryItem(old);
            inv.Consume(player.InGameClient, new CraftItemsMessage { GBIDRecipe = gbid, Count = 1 });
            foreach (var item in inv.GetBackPackItems())
            {
                crafted++;
                var requirement = (int)item.Attributes[GameAttributes.Requirement, 57];
                if (requirement > reward.RequiredLevel || requirement > heroLevel)
                    tooHigh.Add($"{recipe.Name} ({reward.Name}, level {reward.RequiredLevel}) requires {requirement}");
            }
        }
        player.Attributes[GameAttributes.Level] = oldLevel;
        Log.Info($"crafted {crafted} items at hero level {heroLevel}; too high: {string.Join("; ", tooHigh.Take(15))}");
        return Scenarios.Expect(crafted > 0 && tooHigh.Count == 0,
            $"{crafted} items crafted from recipes up to level {heroLevel} can be worn at level {heroLevel} ({tooHigh.Count} require more)");
    }

    // #35 (upstream 38): crafting materials and bounty reagents picked up from the ground (drops, or `!item <name>`)
    // go to the currency tab with their whole stack, not to a backpack slot; gems of one kind stack in the backpack.
    static bool PickUpMaterialsAndGems(Player player)
    {
        var account = player.Toon.GameAccount;
        var inv = player.Inventory;
        foreach (var old in inv.GetBackPackItems().ToList()) inv.DestroyInventoryItem(old);
        Item Drop(string name, int stack)
        {
            var item = ItemGenerator.Cook(player, name);
            if (stack > 1) item.Attributes[GameAttributes.ItemStackQuantityLo] = stack;
            item.EnterWorld(player.Position);
            return item;
        }
        var wrong = new List<string>();
        var checkedCount = 0;
        foreach (var (name, (get, set)) in Inventory.CraftingCurrencies)
        {
            if (!ItemGenerator.IsValidItem(name)) { wrong.Add($"{name}: not an item"); continue; }
            set(account, 10);
            var item = Drop(name, 3);
            var stack = (int)item.Attributes[GameAttributes.ItemStackQuantityLo];
            item.OnTargeted(player, new TargetMessage());
            checkedCount++;
            var inBag = inv.GetBackPackItems().Any(i => i.ItemDefinition.Name == name);
            if (get(account) != 10 + stack || inBag)
                wrong.Add($"{name}: currency 10 -> {get(account)} for a stack of {stack}{(inBag ? ", and it went to the backpack" : "")}");
            foreach (var old in inv.GetBackPackItems().ToList()) inv.DestroyInventoryItem(old);
        }
        Log.Info($"pickup: {checkedCount} materials; wrong: {string.Join("; ", wrong)}");
        var ok = Scenarios.Expect(checkedCount > 0 && wrong.Count == 0,
            $"{checkedCount} materials picked up go to the currency tab with their stack ({wrong.Count} wrong: {string.Join("; ", wrong.Take(6))})");

        const string gem = "Ruby_05";
        if (ItemGenerator.IsValidItem(gem))
        {
            Drop(gem, 1).OnTargeted(player, new TargetMessage());
            Drop(gem, 1).OnTargeted(player, new TargetMessage());
            var gems = inv.GetBackPackItems().Where(i => i.ItemDefinition.Name == gem).ToList();
            ok &= Scenarios.Expect(gems.Count == 1 && gems[0].Attributes[GameAttributes.ItemStackQuantityLo] == 2,
                $"two {gem} picked up make one stack of 2 ({gems.Count} stacks: {string.Join(", ", gems.Select(g => g.Attributes[GameAttributes.ItemStackQuantityLo]))})");
            foreach (var old in inv.GetBackPackItems().ToList()) inv.DestroyInventoryItem(old);
        }
        else ok &= Scenarios.Expect(false, $"{gem} is an item");
        return ok;
    }

    // #18 (upstream 40, item 7): on every Torment level, normal monsters still drop magic and rare items. Above
    // Torment VI the quality table used to answer "common" for every drop, and elites gave no blood shards.
    static bool TormentLoot()
    {
        var ok = true;
        var worst = new List<string>();
        for (var difficulty = 0; difficulty <= 19; difficulty++)
        {
            int better = 0, rolls = 20000;
            for (var i = 0; i < rolls; i++)
                if (LootManager.GetLootQuality(0, difficulty) >= 3) better++; // 1 is common; 3-4 magic, 5-7 rare, 8+ legendary
            var share = better / (float)rolls;
            if (share < 0.3f) worst.Add($"difficulty {difficulty}: {share:P1}");
        }
        ok &= Scenarios.Expect(worst.Count == 0, $"normal monsters drop magic or better on every difficulty up to Torment XVI ({worst.Count} without: {string.Join(", ", worst)})");
        var noShards = Enumerable.Range(4, 16).Where(d => Enumerable.Range(0, 50).Sum(_ => LootManager.GetBloodShardsAmount(d)) == 0).ToList();
        ok &= Scenarios.Expect(noShards.Count == 0, $"elites give blood shards on every Torment level ({string.Join(", ", noShards.Select(d => $"difficulty {d}"))} give none)");
        return ok;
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
        inv.Consume(player.InGameClient, new IntDataMessage(Opcodes.ServerChooseEnchantAffix) { Field0 = 1 });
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

    // Broken gear gives no stats and repairing gives them back; a broken pair of dual-wielded weapons once left
    // the hero with negative damage, kept after the repair.
    static bool BrokenWeapons(Session s, Bot bot)
    {
        var player = bot.Player;
        var inv = player.Inventory;
        foreach (var slot in new[] { EquipmentSlotId.Main_Hand, EquipmentSlotId.Off_Hand })
        {
            Item weapon = null;
            for (var n = 0; n < 500 && weapon == null; n++)
            {
                var candidate = ItemGenerator.GenerateRandomEquip(player, player.Level, 1, 1, ownerClass: player.Toon.Class, canBeUnidentified: false);
                if (candidate != null && Item.IsWeapon(candidate.ItemType) && !Item.Is2H(candidate.ItemType) &&
                    candidate.Attributes[GameAttributes.Durability_Max] > 0 && candidate.Attributes[GameAttributes.Requirement, 67] <= player.Level)
                    weapon = candidate;
            }
            if (weapon == null) return Scenarios.Expect(false, $"a one-handed weapon for {slot}");
            inv.PickUp(weapon);
            if (!s.WaitUntil(() => weapon.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5))) return Scenarios.Expect(false, "weapon revealed");
            weapon.TryGetDynamicID(player, out var id);
            bot.Client.Send(new InventoryRequestMoveMessage
            {
                Id = (int)Opcodes.InventoryRequestMoveMessage,
                ItemID = id,
                Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 },
            });
            if (!s.WaitUntil(() => inv.GetEquippedItems().Contains(weapon), TimeSpan.FromSeconds(5))) return Scenarios.Expect(false, $"weapon goes on {slot}");
        }
        float Min() => player.Attributes[GameAttributes.Damage_Weapon_Min_Total_All];
        var whole = Min();
        inv.DecreaseDurability(1f);
        var broken = Min();
        inv.RepairEquipment();
        var repaired = Min();
        return Scenarios.Expect(broken >= 0 && broken < whole && repaired == whole,
            $"dual-wielded weapons: minimum damage {whole}, broken {broken} (no less than 0), repaired {repaired}");
    }

    // Real client: in a two-player game a potion from `!item HealthPotionRunic` stayed on the ground. Potions are
    // vacuumed, and in a party only from the hero's own ground items, which the command never filled.
    static bool PartyPotion(Session s)
    {
        var player = s.Bot0.Player;
        var client = s.Bot0.Bnet;
        var level = client.Account.DBAccount.UserLevel;
        client.Account.DBAccount.UserLevel = Account.UserLevels.GM;
        var before = player.GetActorsInRange<Item>(60f).Select(i => i.GlobalID).ToHashSet();
        CommandManager.TryParse("!item HealthPotionRunic", client);
        client.Account.DBAccount.UserLevel = level;
        var potion = player.GetActorsInRange<Item>(60f)
            .FirstOrDefault(i => !before.Contains(i.GlobalID) && i.ItemDefinition.Name == "HealthPotionRunic");
        if (!Scenarios.Expect(potion != null && s.Bots.Count > 1, "a GM's !item HealthPotionRunic lies on the ground in a two-player game")) return false;
        var ok = Scenarios.Expect(player.GroundItems.ContainsKey(potion.GlobalID), "it is the GM's own drop");
        potion.Position = player.Position;
        player.VacuumPickup();
        return ok & Scenarios.Expect(potion.Owner == player && player.Inventory.GetBackPackItems().Contains(potion),
            "walking over it picks it up");
    }

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"itm{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = PartyPotion(s) & GoldPastInt32(s.Bot0.Player) & MysticEnchant(s.Bot0.Player) & ArtisanTraining(s.Bot0.Player) & CraftedItemLevels(s.Bot0.Player) & PickUpMaterialsAndGems(s.Bot0.Player) & TormentLoot() & BrokenWeapons(s, s.Bot0);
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
