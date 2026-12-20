using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// The blacksmith's salvage tab and Kadala, through the messages the client sends: salvaging an item takes it
/// out of the backpack for good (it is not back after a world change) and adds crafting materials; a gamble
/// takes the item's blood shard price and puts a new item in the backpack.
/// </summary>
internal static class CraftingChecks
{
    static readonly System.Reflection.FieldInfo UpdateLock = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game).GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"crf{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var inv = player.Inventory;
        var account = player.Toon.GameAccount;
        var errors = BotLogTarget.ErrorCount;

        // Salvage
        var item = ItemGenerator.GenerateRandomEquip(player, player.Level, 3, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
        if (!Scenarios.Expect(item != null, "a magic item to salvage")) return false;
        inv.PickUp(item);
        s.WaitUntil(() => item.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
        item.TryGetDynamicID(player, out var id);
        var name = item.ItemDefinition.Name;
        int Materials() => account.CraftItem1 + account.CraftItem2 + account.CraftItem3;
        var materials = Materials();
        bot.Client.Send(new TrySalvageMessage { ActorID = id });
        var ok = Scenarios.Expect(s.WaitUntil(() => !inv.GetBackPackItems().Contains(item), TimeSpan.FromSeconds(5)),
            $"salvaging {name} takes it out of the backpack");
        ok &= Scenarios.Expect(Materials() > materials, $"salvaging adds crafting materials ({materials} -> {Materials()})");
        ok &= Scenarios.Expect(item.DBInventory == null, "the salvaged item's database row is gone");

        var town = player.World;
        void MoveTo(DiIiS_NA.GameServer.GSSystem.MapSystem.World w)
        {
            lock (UpdateLock.GetValue(s.Game)!)
                player.ChangeWorld(w, w.StartingPoints.First().Position);
            s.WaitUntil(() => player.World == w && !player.BetweenWorlds, TimeSpan.FromSeconds(15));
            Thread.Sleep(1000);
        }
        var away = s.Game.GetWorld(WorldSno.trout_town);
        MoveTo(away);
        ok &= Scenarios.Expect(player.World == away, $"the hero travelled to {away.SNO}");
        var back = inv.GetBackPackItems().Where(i => i.ItemDefinition.Name == name).ToList();
        ok &= Scenarios.Expect(back.Count == 0, $"{name} is not back in the backpack after the world change ({back.Count})");

        // Kadala, in the town hub
        MoveTo(town);
        ok &= Scenarios.Expect(player.World == town, $"the hero is back in {town.SNO}");
        var kadala = player.World.Actors.Values.OfType<Kadala>().FirstOrDefault();
        if (!Scenarios.Expect(kadala != null, "Kadala is in town")) return false;
        player.SelectedNPC = kadala;
        account.BloodShards += 500;
        var grid = (DiIiS_NA.GameServer.Core.InventoryGrid)typeof(Vendor).GetField("_vendorGrid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(kadala)!;
        var placeholder = grid.Items.Values.FirstOrDefault(i => i.ItemDefinition.CostAlt > 0);
        if (!Scenarios.Expect(placeholder != null, "Kadala sells something for blood shards")) return false;
        var soulShards = Enumerable.Range(0, 400).Select(_ => ItemGenerator.GenerateRandomEquip(player, 1, 3, 8, canBeUnidentified: false))
            .Count(i => i != null && i.ItemDefinition.Name.Contains("Soulshard", StringComparison.OrdinalIgnoreCase));
        ok &= Scenarios.Expect(soulShards == 0, $"no soul shard among 400 random level-1 items ({soulShards})");
        // Every mystery item, at every level and with every class, must give an item.
        var missing = new List<string>();
        foreach (var level in new[] { 1, 5, 10, 20, 30, 40, 50, 60, 61, 65, 70 })
        foreach (var cls in Enum.GetValues<ToonClass>().Where(c => c != ToonClass.Unknown))
        foreach (var ph in grid.Items.Values.Where(i => i.ItemDefinition.Name.StartsWith("PH_")))
        {
            var types = Inventory.GambleTypes(ph.ItemDefinition.Name);
            for (var n = 0; n < 20; n++)
                if (ItemGenerator.GetRandomItemOfType(player, types, level, cls) == null) { missing.Add($"{ph.ItemDefinition.Name}/{cls}/{level}"); break; }
        }
        foreach (var g in missing.GroupBy(m => m[(m.LastIndexOf('/') + 1)..])) Log.Info($"   no gamble result at level {g.Key}: {string.Join(", ", g.Select(m => m[..m.LastIndexOf('/')]))}");
        ok &= Scenarios.Expect(missing.Count == 0, $"every mystery item gives an item at every level and class ({missing.Count} gaps)");
        var cost = placeholder.ItemDefinition.CostAlt;
        var shards = inv.GetBloodShardsAmount();
        var before = inv.GetBackPackItems().ToHashSet();
        bot.Client.Send(new GBIDDataMessage { Id = (int)Opcodes.GambleMessage, Field0 = placeholder.GBHandle.GBID });
        ok &= Scenarios.Expect(s.WaitUntil(() => inv.GetBackPackItems().Any(i => !before.Contains(i)), TimeSpan.FromSeconds(5)),
            $"a gamble on {placeholder.ItemDefinition.Name} puts a new item in the backpack");
        ok &= Scenarios.Expect(inv.GetBloodShardsAmount() == shards - cost,
            $"the gamble costs {cost} blood shards ({shards} -> {inv.GetBloodShardsAmount()})");
        var won = inv.GetBackPackItems().FirstOrDefault(i => !before.Contains(i));
        if (won != null)
            ok &= Scenarios.Expect(won.DBInventory != null, $"the gambled {won.ItemDefinition.Name} is saved");

        account.BloodShards = 0;
        shards = inv.GetBloodShardsAmount();
        before = inv.GetBackPackItems().ToHashSet();
        bot.Client.Send(new GBIDDataMessage { Id = (int)Opcodes.GambleMessage, Field0 = placeholder.GBHandle.GBID });
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1));
        ok &= Scenarios.Expect(inv.GetBackPackItems().All(before.Contains) && inv.GetBloodShardsAmount() == shards,
            $"without enough shards a gamble gives nothing ({shards} shards)");
        ok &= Enchant(s, bot, () => { MoveTo(away); MoveTo(town); });
        ok &= Jeweler(s, bot, () => { MoveTo(away); MoveTo(town); });
        ok &= HoradricCaches(s, bot);
        ok &= Urshi(s, bot);

        var newErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
        foreach (var e in newErrors) Log.Info($"   server error: {e}");
        ok &= Scenarios.Expect(newErrors.Length == 0, $"no server errors ({newErrors.Length})");
        return ok;
    }

    /// <summary>
    /// The Mystic: an enchant offers the old property and new ones; the chosen one replaces it, taking exactly the old
    /// affix's stats off the item (nothing left over) and adding the new one's; it charges, and the item keeps the result
    /// after a world change. Keeping the old property changes nothing but the cost.
    /// </summary>
    static bool Enchant(Session s, Bot bot, Action travel)
    {
        var player = bot.Player;
        var inv = player.Inventory;
        var account = player.Toon.GameAccount;
        inv.AddGoldAmount(10_000_000);
        account.CraftItem1 += 5000; account.CraftItem2 += 5000; account.CraftItem3 += 5000; account.CraftItem4 += 500; account.CraftItem5 += 500;

        static IEnumerable<(int id, int param)> Keys(DiIiS_NA.Core.MPQ.FileFormats.GameBalance.AffixTable def) =>
            def.AttributeSpecifier.Where(e => e.AttributeId > 0 && e.AttributeId != 369).Select(e => (e.AttributeId, e.SNOParam));
        float Value(Item item, (int id, int param) k) => GameAttributes.Attributes[k.id] switch
        {
            GameAttributeF f => k.param != -1 ? item.Attributes[f, k.param] : item.Attributes[f],
            GameAttributeI i => k.param != -1 ? item.Attributes[i, k.param] : item.Attributes[i],
            _ => float.NaN,
        };

        // an affix whose stats nothing else on the item gives, so they must be 0 once it is gone; once a property was
        // enchanted, only that one can be enchanted again (#202)
        Affix Target(Item item) => item.AffixList.FirstOrDefault(a => a.Definition != null && !a.Definition.Name.ToLower().Contains("socket") && Keys(a.Definition).Any() &&
            (item.Attributes[GameAttributes.EnchantedAffixNew] == -1 || item.Attributes[GameAttributes.EnchantedAffixNew] == a.AffixGbid) &&
            Keys(a.Definition).All(k => item.AffixList.Where(o => o != a && o.Definition != null).All(o => !Keys(o.Definition).Contains(k)) && Value(item, k) != 0));
        // the affix the client names: it is told the one the item rolled in the enchanted slot (#202)
        int Named(Item item, Affix affix) => item.ClientAffixGbids()[item.AffixList.IndexOf(affix)];
        // what the client was told about the item's attributes since mark
        IEnumerable<NetAttributeKeyValue> Told(GameMessage mark, uint item) => bot.Client.MessagesAfter(mark).SelectMany(m => m switch
        {
            AttributeSetValueMessage one when one.ActorID == item => new[] { one.Attribute },
            AttributesSetValuesMessage many when many.ActorID == item => many.atKeyVals,
            _ => Array.Empty<NetAttributeKeyValue>(),
        });

        var ok = true;
        var tried = 0;
        var enchanted = new List<Item>();
        for (var n = 0; n < 400 && tried < 10; n++)
        {
            var item = n < 200 && tried < 5 ? ItemGenerator.GenerateRandomEquip(player, 60, 6, 7, ownerClass: player.Toon.Class, canBeUnidentified: false) : null;
            if (item == null)
            {
                if (tried < 5 || enchanted.Count == 0) continue;
                // the second round: the items enchanted once, after a world change reloaded them from the database
                if (tried == 5) { travel(); tried++; }
                var ids = enchanted.Select(i => i.GlobalID).ToHashSet();
                item = inv.GetBackPackItems().FirstOrDefault(i => ids.Contains(i.GlobalID) && Target(i) != null);
                if (item == null) break;
                enchanted.RemoveAll(i => i.GlobalID == item.GlobalID);
                ok &= Scenarios.Expect(item.Attributes[GameAttributes.EnchantedAffixOld] != -1 && item.AffixList.Any(a => a.AffixGbid == item.Attributes[GameAttributes.EnchantedAffixNew]),
                    $"the enchant is saved: {item.ItemDefinition.Name} reloads with old {item.Attributes[GameAttributes.EnchantedAffixOld]}, new {item.Attributes[GameAttributes.EnchantedAffixNew]}, seed {item.Attributes[GameAttributes.EnchantedAffixSeed]}");
            }
            else if (!inv.HasInventorySpace(item)) continue;
            var target = Target(item);
            if (target == null) continue;
            tried++;
            if (!inv.GetBackPackItems().Contains(item)) inv.PickUp(item);
            s.WaitUntil(() => item.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
            item.TryGetDynamicID(player, out var id);
            var keys = Keys(target.Definition).ToList();
            var before = string.Join(", ", keys.Select(k => $"{GameAttributes.Attributes[k.id].Name}={Value(item, k)}"));
            var gold = inv.GetGoldAmount();
            var slot = item.AffixList.IndexOf(target);
            var oldBefore = item.Attributes[GameAttributes.EnchantedAffixOld];
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new EnchantAffixMessage { Id = (int)Opcodes.EnchantAffixMessage, Field0 = (int)id, GBIDAffixToReroll = Named(item, target) });
            // The Mystic offers the old property (-1) and new ones; the player picks one by its index (346, #183).
            var offer = Offer(bot, mark, id);
            var count = offer?.EnchantAffixChoicesCount ?? 0;
            var offered = offer?.EnchantAffixChoices.Take(count).Select(c => c.GbId).ToArray() ?? Array.Empty<int>();
            if (offer != null)
            {
                ok &= Scenarios.Expect(count >= 2 && offered[0] == -1 && offered.Skip(1).All(g => g != -1 && g != target.AffixGbid) && offered.Distinct().Count() == count,
                    $"enchanting {target.Definition.Name} offers the old property and {count - 1} new ({string.Join(", ", offered)})");
                ok &= Scenarios.Expect(item.AffixList.Any(a => a.AffixGbid == target.AffixGbid), "the item keeps the old property until one is chosen");
            }
            var pick = count > 1 ? 1 + tried % (count - 1) : 1;
            if (offer != null)
                bot.Client.Send(new IntDataMessage(Opcodes.ServerChooseEnchantAffix) { Field0 = pick });
            if (offer == null || !s.WaitUntil(() => !item.AffixList.Any(a => a.AffixGbid == target.AffixGbid), TimeSpan.FromSeconds(5)))
            {
                var d = target.Definition;
                var types = ItemGroup.HierarchyToHashList(item.ItemType);
                var cands = AffixGenerator.AllAffix.Where(a => types.Intersect(a.ItemGroup).Any()).ToList();
                Log.Info($"   no reroll for {d.Name} lvl {d.AffixLevelMin}-{d.AffixLevelMax} fam {d.AffixFamily0}/{d.AffixFamily1} req {item.ItemDefinition.RequiredLevel}; item families [{string.Join(",", item.AffixFamilies)}]; " +
                    $"{cands.Count} for the type, {cands.Count(a => a.AffixLevelMax <= d.AffixLevelMax && a.AffixLevelMin >= d.AffixLevelMin)} in range, " +
                    $"{cands.Count(a => a.AffixLevelMax <= d.AffixLevelMax && a.AffixLevelMin >= d.AffixLevelMin && a.OverrideLevelReq <= item.ItemDefinition.RequiredLevel && !item.AffixFamilies.Contains(a.AffixFamily0) && a.Hash != d.Hash)} usable");
                ok &= Scenarios.Expect(false, $"enchanting {target.Definition.Name} on {item.ItemDefinition.Name} replaces it");
                continue;
            }
            var added = item.AffixList[Math.Min(slot, item.AffixList.Count - 1)].Definition;
            ok &= Scenarios.Expect(added.Hash == offered[pick], $"choice {pick} puts the property offered there in the old one's place {slot} ({offered[pick]} -> {added.Hash} {added.Name})");
            ok &= Scenarios.Expect(bot.Client.WaitFor<ANNDataMessage>(m => m.Id == (int)Opcodes.ClientChooseEnchantAffix && m.ActorID == id && bot.Client.MessagesAfter(mark).Contains(m), TimeSpan.FromSeconds(5)) != null,
                "the server answers the choice with the item (347), which the client reselects");
            var leftover = keys.Where(k => !Keys(added).Contains(k) && Math.Abs(Value(item, k)) > 0.0001f).ToList();
            ok &= Scenarios.Expect(leftover.Count == 0,
                $"enchanting {target.Definition.Name} -> {added.Name} on {item.ItemDefinition.Name} removes its stats ({before} -> " +
                string.Join(", ", keys.Select(k => $"{GameAttributes.Attributes[k.id].Name}={Value(item, k)}")) + ")");
            ok &= Scenarios.Expect(inv.GetGoldAmount() < gold, $"the enchant costs gold ({gold} -> {inv.GetGoldAmount()})");
            var families = item.AffixList.Where(a => a.Definition != null).Select(a => a.Definition.AffixFamily0).ToList();
            ok &= Scenarios.Expect(families.Distinct().Count() == families.Count, $"no affix family twice on {item.ItemDefinition.Name} ({string.Join(", ", item.AffixList.Select(a => a.Definition?.Name))})");
            // The tooltip rolls the enchanted property from EnchantedAffixSeed, so the client is told the chosen property
            // and the seed it was offered with, and which property the item rolled there (kept through re-enchants).
            var seed = offer.EnchantAffixChoices[pick].Seed;
            var wantOld = oldBefore == -1 ? target.AffixGbid : oldBefore;
            bool Has(GameAttributeI a, int v) => Told(mark, id).Any(kv => kv.Attribute == a && kv.Int == v);
            // (a re-enchant leaves Old as the client already has it, so it isn't sent again)
            var told = s.WaitUntil(() => (oldBefore != -1 || Has(GameAttributes.EnchantedAffixOld, wantOld)) && Has(GameAttributes.EnchantedAffixCount, item.Attributes[GameAttributes.EnchantedAffixCount]) && Has(GameAttributes.EnchantedAffixNew, offered[pick]) && Has(GameAttributes.EnchantedAffixSeed, seed), TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(told && item.Attributes[GameAttributes.EnchantedAffixOld] == wantOld && item.Attributes[GameAttributes.EnchantedAffixNew] == offered[pick]
                && item.Attributes[GameAttributes.EnchantedAffixSeed] == seed,
                $"the client is told the enchant (old {item.Attributes[GameAttributes.EnchantedAffixOld]}, want {wantOld}; new {item.Attributes[GameAttributes.EnchantedAffixNew]}, want {offered[pick]}; " +
                $"seed {item.Attributes[GameAttributes.EnchantedAffixSeed]}, want {seed}; told {told}: " +
                string.Join(" ", Told(mark, id).Where(kv => kv.Attribute.Id is >= 423 and <= 426).Select(kv => $"{kv.Attribute.Id}={kv.Int}")) + $", {Told(mark, id).Count()} values in all)");
            // The client is told the property the item rolled in the enchanted slot: it rolls it from the item's seed, then
            // replaces it with the enchant (told the new one, the tooltip added both rolls up).
            var affixMessage = bot.Client.WaitFor<AffixMessage>(m => m.ActorID == id && bot.Client.MessagesAfter(mark).Contains(m), TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(affixMessage != null && affixMessage.aAffixGBIDs.Length == item.AffixList.Count && affixMessage.aAffixGBIDs[slot] == wantOld
                && affixMessage.aAffixGBIDs.Where((g, i) => i != slot).SequenceEqual(item.AffixList.Where((a, i) => i != slot).Select(a => a.AffixGbid)),
                $"the client is told the affix list with the old property {wantOld} in slot {slot} ({(affixMessage == null ? "none" : string.Join(", ", affixMessage.aAffixGBIDs))})");
            // another property of an enchanted item can't be enchanted
            var other = item.AffixList.FirstOrDefault(a => a.Definition != null && a.AffixGbid != offered[pick]);
            if (other != null)
            {
                var otherMark = bot.Client.MarkInbox();
                bot.Client.Send(new EnchantAffixMessage { Id = (int)Opcodes.EnchantAffixMessage, Field0 = (int)id, GBIDAffixToReroll = other.AffixGbid });
                ok &= Scenarios.Expect(bot.Client.WaitFor<EnchantAffixChooseMessage>(m => m.Field0 == (int)id && bot.Client.MessagesAfter(otherMark).Contains(m), TimeSpan.FromSeconds(1)) == null,
                    $"once {added.Name} was enchanted, {other.Definition.Name} can't be");
            }
            if (tried <= 5) enchanted.Add(item);
        }
        ok &= Scenarios.Expect(tried > 0, $"{tried} enchants tried");
        // The enchant count was saved as a float (the client reads an integer): an item saved then still loads 2 uses.
        var saved = inv.GetBackPackItems().First();
        var legacy = new Item(player.World, saved.ItemDefinition, Enumerable.Empty<Affix>(),
            string.Join(";", saved.Attributes.Serialize().Split(';').Where(p => !p.StartsWith("426,"))) + $";426,:{BitConverter.SingleToInt32Bits(2f)}|2");
        ok &= Scenarios.Expect(legacy.Attributes[GameAttributes.EnchantedAffixCount] == 2, $"an enchant count saved as a float loads as {legacy.Attributes[GameAttributes.EnchantedAffixCount]}, want 2");
        legacy.Destroy();

        // Keeping the old property: the roll is paid and counted, the item doesn't change. A choice without an offer
        // changes nothing either.
        var kept = inv.GetBackPackItems().Where(i => Target(i) != null).OrderBy(i => i.Attributes[GameAttributes.EnchantedAffixNew] == -1).FirstOrDefault();
        if (Scenarios.Expect(kept != null, "an item to enchant and keep"))
        {
            kept.TryGetDynamicID(player, out var keptId);
            var keptTarget = Target(kept);
            var affixes = kept.AffixList.Select(a => a.AffixGbid).ToArray();
            var values = Keys(keptTarget.Definition).Select(k => Value(kept, k)).ToArray();
            var uses = kept.Attributes[GameAttributes.EnchantedAffixCount];
            var gold = inv.GetGoldAmount();
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new EnchantAffixMessage { Id = (int)Opcodes.EnchantAffixMessage, Field0 = (int)keptId, GBIDAffixToReroll = Named(kept, keptTarget) });
            ok &= Scenarios.Expect(Offer(bot, mark, keptId) != null, "a second item gets an offer");
            bot.Client.Send(new IntDataMessage(Opcodes.ServerChooseEnchantAffix) { Field0 = 0 });
            ok &= Scenarios.Expect(bot.Client.WaitFor<ANNDataMessage>(m => m.Id == (int)Opcodes.ClientChooseEnchantAffix && m.ActorID == keptId && bot.Client.MessagesAfter(mark).Contains(m), TimeSpan.FromSeconds(5)) != null,
                "keeping the old property is answered too");
            ok &= Scenarios.Expect(kept.AffixList.Select(a => a.AffixGbid).SequenceEqual(affixes) && Keys(keptTarget.Definition).Select(k => Value(kept, k)).SequenceEqual(values),
                $"keeping the old property leaves {kept.ItemDefinition.Name} as it was");
            ok &= Scenarios.Expect(inv.GetGoldAmount() < gold && kept.Attributes[GameAttributes.EnchantedAffixCount] == uses + 1,
                $"but the roll is paid and counted ({gold} -> {inv.GetGoldAmount()} gold, use count {uses} -> {kept.Attributes[GameAttributes.EnchantedAffixCount]})");
            gold = inv.GetGoldAmount();
            bot.Client.Send(new IntDataMessage(Opcodes.ServerChooseEnchantAffix) { Field0 = 1 });
            Thread.Sleep(500);
            ok &= Scenarios.Expect(kept.AffixList.Select(a => a.AffixGbid).SequenceEqual(affixes) && inv.GetGoldAmount() == gold,
                "a choice without an offer changes nothing");
        }
        return ok;
    }

    static EnchantAffixChooseMessage Offer(Bot bot, GameMessage mark, uint item) =>
        bot.Client.WaitFor<EnchantAffixChooseMessage>(m => m.Field0 == (int)item && bot.Client.MessagesAfter(mark).Contains(m), TimeSpan.FromSeconds(5));

    /// <summary>
    /// The Jeweler: a gem from a stack of two goes into a socket (one left in the backpack), stays after a world change
    /// reloaded the item, and comes back out with the extraction, leaving the socket empty.
    /// </summary>
    static bool Jeweler(Session s, Bot bot, Action travel)
    {
        var player = bot.Player;
        var inv = player.Inventory;
        uint Id(Item i) { s.WaitUntil(() => i.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)); i.TryGetDynamicID(player, out var id); return id; }

        Item helm = null;
        for (var n = 0; n < 300 && helm == null; n++)
        {
            var candidate = ItemGenerator.GenerateRandomEquip(player, 60, 3, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
            if (candidate != null && Item.IsHelm(candidate.ItemType)) helm = candidate;
        }
        if (!Scenarios.Expect(helm != null, "a helm")) return false;
        helm.Attributes[GameAttributes.Sockets] = 1;
        inv.PickUp(helm);
        var gem = ItemGenerator.Cook(player, "x1_Ruby_02");
        if (!Scenarios.Expect(gem != null, "a ruby")) return false;
        gem.Attributes[GameAttributes.ItemStackQuantityLo] = 2;
        inv.PickUp(gem);
        int Rubies() => inv.GetBackPackItems().Where(i => i.GBHandle.GBID == gem.GBHandle.GBID).Sum(i => i.Attributes[GameAttributes.ItemStackQuantityLo]);
        var rubies = Rubies();

        bot.Client.Send(new InventoryRequestSocketMessage { Id = (int)Opcodes.InventoryRequestSocketMessage, annGem = Id(gem), annItemToReceiveGem = Id(helm) });
        var ok = Scenarios.Expect(s.WaitUntil(() => helm.Gems.Count == 1 && helm.Attributes[GameAttributes.Sockets_Filled] == 1, TimeSpan.FromSeconds(5)),
            $"the ruby goes into the helm's socket ({helm.Gems.Count} gems)");
        ok &= Scenarios.Expect(Rubies() == rubies - 1, $"one ruby of the stack is used ({rubies} -> {Rubies()})");

        travel();
        var reloaded = inv.GetBackPackItems().FirstOrDefault(i => i.GlobalID == helm.GlobalID) ??
            inv.GetBackPackItems().FirstOrDefault(i => i.DBInventory?.Id == helm.DBInventory?.Id);
        ok &= Scenarios.Expect(reloaded != null && reloaded.Gems.Count == 1 && reloaded.Attributes[GameAttributes.Sockets_Filled] == 1,
            $"the helm keeps its ruby after a world change ({reloaded?.Gems.Count} gems)");
        ok &= Scenarios.Expect(Rubies() == rubies - 1, $"and the backpack the other one ({Rubies()})");
        if (reloaded == null) return false;

        bot.Client.Send(new InventoryGemsExtractMessage { Id = (int)Opcodes.GemsExtractMessage, ItemID = Id(reloaded) });
        ok &= Scenarios.Expect(s.WaitUntil(() => reloaded.Gems.Count == 0 && Rubies() == rubies, TimeSpan.FromSeconds(5)),
            $"extracting gives the ruby back ({Rubies()} rubies, {reloaded.Gems.Count} gems in the helm)");
        ok &= Scenarios.Expect(reloaded.Attributes[GameAttributes.Sockets_Filled] == 0 && reloaded.DBInventory.FirstGem == -1, "the socket is empty, in the database too");
        travel();
        ok &= Scenarios.Expect(Rubies() == rubies && inv.GetBackPackItems().Where(i => i.GlobalID == helm.GlobalID).All(i => i.Gems.Count == 0),
            $"after another world change: {Rubies()} rubies, no gem in the helm");
        return ok;
    }

    /// <summary>
    /// A Horadric Cache of each act, opened from the backpack: the cache is used up, Death's Breath and the act's bounty
    /// material are added, items, gold and blood shards drop, and the client is sent the new currency counts.
    /// </summary>
    static bool HoradricCaches(Session s, Bot bot)
    {
        var player = bot.Player;
        var inv = player.Inventory;
        var account = player.Toon.GameAccount;
        var ok = true;
        var materials = new Func<int>[] { () => account.HoradricA1Res, () => account.HoradricA2Res, () => account.HoradricA3Res, () => account.HoradricA4Res, () => account.HoradricA5Res };
        for (var act = 1; act <= 5; act++)
        {
            var cache = ItemGenerator.Cook(player, $"HoradricCacheA{act}");
            if (!Scenarios.Expect(cache != null, $"a Horadric Cache of act {act}")) { ok = false; continue; }
            inv.PickUp(cache);
            s.WaitUntil(() => cache.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
            cache.TryGetDynamicID(player, out var id);
            int deathsBreath = account.CraftItem4, material = materials[act - 1]();
            var ground = player.GroundItems.Count;
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new InventoryRequestUseMessage
            {
                Id = (int)Opcodes.InventoryRequestUseMessage, UsedItem = id, Type = 0, UsedOnItem = 0,
                Location = new DiIiS_NA.GameServer.MessageSystem.Message.Fields.WorldPlace { Position = player.Position, WorldID = player.World.GlobalID },
            });
            ok &= Scenarios.Expect(s.WaitUntil(() => !inv.GetBackPackItems().Contains(cache), TimeSpan.FromSeconds(5)), $"opening the act {act} cache uses it up");
            ok &= Scenarios.Expect(account.CraftItem4 > deathsBreath && materials[act - 1]() > material,
                $"it adds Death's Breath ({deathsBreath} -> {account.CraftItem4}) and the act's material ({material} -> {materials[act - 1]()})");
            ok &= Scenarios.Expect(player.GroundItems.Count >= ground + 4, $"items drop for the hero ({player.GroundItems.Count - ground} new)");
            // the last currency message the client got must carry the new Death's Breath count (currency 6)
            var blob = bot.Client.MessagesAfter(mark).OfType<GenericBlobMessage>().LastOrDefault(m => m.Id == (int)Opcodes.CurrencyDataFull);
            var sent = blob == null ? null : D3.Items.CurrencySavedData.ParseFrom(blob.Data).CurrencyList.LastOrDefault(c => c.Id == 6);
            ok &= Scenarios.Expect(sent != null && sent.Count == account.CraftItem4, $"the client is told the new Death's Breath count ({sent?.Count} sent, {account.CraftItem4})");
        }
        return ok;
    }

    /// <summary>
    /// Urshi: a legendary gem goes up one rank per attempt a Greater Rift gave (Jewel_Upgrades_Max + Bonus), and not
    /// without one.
    /// </summary>
    static bool Urshi(Session s, Bot bot)
    {
        var player = bot.Player;
        var gem = ItemGenerator.Cook(player, "Unique_Gem_002_x1");
        if (!Scenarios.Expect(gem != null && gem.Attributes.Contains(GameAttributes.Jewel_Rank), "a legendary gem")) return false;
        player.Inventory.PickUp(gem);
        s.WaitUntil(() => gem.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
        gem.TryGetDynamicID(player, out var id);
        int Rank() => gem.Attributes[GameAttributes.Jewel_Rank];
        void Upgrade() { bot.Client.Send(new JewelUpgradeMessage { ActorID = id }); s.WaitUntil(() => false, TimeSpan.FromMilliseconds(400)); }

        var rank = Rank();
        Upgrade();
        var ok = Scenarios.Expect(Rank() == rank, $"no upgrade without a Greater Rift's attempts (rank {rank} -> {Rank()})");
        s.Game.NephalemGreaterLevel = 12; // GR13 guarantees each of the first three upgrades.
        player.Attributes[GameAttributes.Jewel_Upgrades_Max] = 3;
        player.Attributes[GameAttributes.Jewel_Upgrades_Bonus] = 0;
        player.Attributes[GameAttributes.Jewel_Upgrades_Used] = 0;
        for (var n = 0; n < 4; n++) Upgrade();
        ok &= Scenarios.Expect(Rank() == rank + 3, $"three attempts, three ranks, the fourth refused (rank {rank} -> {Rank()})");
        return ok;
    }
}
