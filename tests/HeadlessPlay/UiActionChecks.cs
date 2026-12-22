using System.Reflection;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

// Client actions that had no server handler, or a wrong one (see docs/client-message-coverage.md), each sent the
// way the 2.8.0 client sends it: the potion button, dragging a skill onto another button, a paragon tab's Reset,
// cancelling a looping cast, cosmetics on and off, and the armory's loadouts.
internal static class UiActionChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    static uint Reveal(Session s, Player player, Item item)
    {
        s.WaitUntil(() => item.TryGetDynamicID(player, out _), Wait);
        item.TryGetDynamicID(player, out var id);
        return id;
    }

    static bool CanEquip(Inventory inventory, Item item, EquipmentSlotId slot) =>
        (bool)typeof(Inventory).GetMethod("IsValidEquipmentRequest", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(inventory, new object[] { item, (int)slot })!;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"uia{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Potion(s);
        ok &= SwapSkills(s);
        ok &= ParagonReset(s);
        ok &= CancelLoopingCast(s);
        ok &= Cosmetics(s);
        ok &= IdentifyAll(s);
        ok &= UnlockedDyes(s);
        ok &= DropStackPortion(s);
        ok &= LevelUpSkillUnlock(s);
        return ok;
    }

    static bool IdentifyAll(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var items = new List<Item>();
        for (var n = 0; n < 200 && items.Count < 3; n++)
        {
            var item = ItemGenerator.GenerateRandomEquip(player, 70, 9, 9, ownerClass: player.Toon.Class);
            if (item == null || !player.Inventory.HasInventorySpace(item)) continue;
            item.Unidentified = true;
            player.Inventory.PickUp(item);
            items.Add(item);
        }
        if (!Scenarios.Expect(items.Count == 3 && items.All(i => i.Unidentified), $"three unidentified legendaries in the backpack ({items.Count})")) return false;
        foreach (var item in items) Reveal(s, player, item);
        var artisan = player.World.Actors.Values.OfType<Artisan>().FirstOrDefault();
        if (!Scenarios.Expect(artisan != null, "an artisan in town")) return false;
        player.Teleport(artisan.Position);
        NPCInteraction[] Menu()
        {
            var seen = bot.Client.MarkInbox();
            artisan.OnTargeted(player, new TargetMessage());
            s.WaitUntil(() => artisan.TryGetDynamicID(player, out _), Wait);
            artisan.TryGetDynamicID(player, out var id);
            return bot.Client.WaitFor<NPCInteractOptionsMessage>(m => m.ActorID == id && bot.Client.MessagesAfter(seen).Contains(m), Wait)?.tNPCInteraction ?? Array.Empty<NPCInteraction>();
        }
        var ok = Scenarios.Expect(Menu().Any(i => i?.Type == NPCInteractionType.IdentifyAll), $"{artisan.SNO}'s menu offers Identify All");
        bot.Client.Send(new SimpleMessage(Opcodes.UseIdentifyAllItemMessagge));
        ok &= Scenarios.Expect(s.WaitUntil(() => items.All(i => !i.Unidentified), TimeSpan.FromSeconds(10)),
            $"Identify All identifies them ({items.Count(i => i.Unidentified)} left)");
        ok &= Scenarios.Expect(player.Inventory.GetBackPackItems().Any(i => i.Unidentified) || Menu().All(i => i?.Type != NPCInteractionType.IdentifyAll),
            "with nothing left to identify the menu doesn't offer it");
        ok &= Scenarios.Expect(s.WaitUntil(() => items.All(i => DBSessions.SessionQuerySingle<DBInventory>(d => d.Id == i.DBInventory.Id)?.Unidentified == false), Wait),
            "and that is saved");
        return ok;
    }

    static bool UnlockedDyes(Session s)
    {
        var bot = s.Bot0;
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new GenericBlobMessage(Opcodes.UnlockedDyesRequestMessage) { Data = D3.GameMessage.UnlockedDyesRequest.CreateBuilder().Build().ToByteArray() });
        var answer = bot.Client.WaitFor<GenericBlobMessage>(m => m.Id == (int)Opcodes.UnlockedDyesResultsMessage && bot.Client.MessagesAfter(mark).Contains(m), Wait);
        if (!Scenarios.Expect(answer != null, "the dye list request is answered")) return false;
        var gbids = D3.GameMessage.UnlockedDyesData.ParseFrom(answer.Data).DyeGbidsList;
        var dye = StringHashHelper.HashItemName("Dye");
        var dyes = ItemGenerator.Items.Values.Where(d => d.ItemTypesGBID == dye).Select(d => d.Hash).ToHashSet();
        return Scenarios.Expect(gbids.Count > 0 && dyes.SetEquals(gbids),
            $"with every dye ({gbids.Count} of {dyes.Count}, e.g. {string.Join(", ", gbids.Take(3).Select(g => ItemGenerator.GetItemDefinition(g)?.Name))})");
    }

    static bool DropStackPortion(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var gem = ItemGenerator.Cook(player, "x1_Ruby_02");
        if (!Scenarios.Expect(gem != null, "a ruby")) return false;
        gem.Attributes[GameAttributes.ItemStackQuantityLo] = 5;
        player.Inventory.PickUp(gem);
        var ann = Reveal(s, player, gem);
        int OnGround() => player.World.Actors.Values.OfType<Item>()
            .Where(i => i.GBHandle.GBID == gem.GBHandle.GBID && !player.Inventory.GetBackPackItems().Contains(i))
            .Sum(i => i.Attributes[GameAttributes.ItemStackQuantityLo]);
        var ground = OnGround();
        bot.Client.Send(new StackPortionMessage { Id = (int)Opcodes.InventoryDropStackPortion, ItemID = ann, Amount = 2 });
        var ok = Scenarios.Expect(s.WaitUntil(() => OnGround() == ground + 2, Wait), $"two rubies of five drop on the ground ({OnGround() - ground})");
        ok &= Scenarios.Expect(player.Inventory.GetBackPackItems().Contains(gem) && gem.Attributes[GameAttributes.ItemStackQuantityLo] == 3,
            $"three stay in the backpack ({gem.Attributes[GameAttributes.ItemStackQuantityLo]})");
        ok &= Scenarios.Expect(s.WaitUntil(() => DBSessions.SessionQuerySingle<DBInventory>(d => d.Id == gem.DBInventory.Id)?.Count == 3, Wait),
            "and the stack of three is saved");
        bot.Client.Send(new StackPortionMessage { Id = (int)Opcodes.InventoryDropStackPortion, ItemID = ann, Amount = 3 });
        ok &= Scenarios.Expect(s.WaitUntil(() => !player.Inventory.GetBackPackItems().Contains(gem) && OnGround() == ground + 5, Wait),
            "dropping the other three drops the stack itself");
        return ok;
    }

    static bool Potion(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var bottomless = StringHashHelper.HashItemName("HealthPotionBottomless");
        var definition = ItemGenerator.Items.Values.FirstOrDefault(d => d.Hash != bottomless &&
            ItemGroup.FromHash(d.ItemTypesGBID) is { } type && Item.IsPotion(type) && d.Name.StartsWith("HealthPotion"));
        if (!Scenarios.Expect(definition != null, "a health potion other than the bottomless one")) return false;
        var potion = ItemGenerator.CreateItem(player, definition);
        player.Inventory.PickUp(potion);
        var ann = Reveal(s, player, potion);
        bot.Client.Send(new ChangeUsableItemMessage { Id = (int)Opcodes.ChangeUsableItemMessage, ItemID = ann, Field1 = definition.Hash });
        var ok = Scenarios.Expect(s.WaitUntil(() => player.Toon.DbActiveSkills.PotionGBID == definition.Hash, Wait),
            $"the potion button saves {definition.Name} ({player.Toon.DbActiveSkills.PotionGBID})");
        var savedData = (PlayerSavedData)typeof(Player).GetMethod("GetSavedData", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(player, null)!;
        ok &= Scenarios.Expect(savedData.HotBarButton is { } button && button.ItemGBId == definition.Hash && button.ItemAnn == (int)ann,
            $"the hero's saved data shows it on the potion button ({savedData.HotBarButton.ItemGBId})");

        bot.Client.Send(new ChangeUsableItemMessage { Id = (int)Opcodes.ChangeUsableItemMessage, ItemID = ann, Field1 = bottomless });
        Thread.Sleep(500);
        ok &= Scenarios.Expect(player.Toon.DbActiveSkills.PotionGBID == definition.Hash,
            "a potion button GBID that doesn't match the item is ignored");

        // The real 2.8 client drops a potion on the button as a move to equipment slot 17, not as 119.
        var second = ItemGenerator.Items.Values.FirstOrDefault(d => d.Hash != bottomless && d.Hash != definition.Hash &&
            ItemGroup.FromHash(d.ItemTypesGBID) is { } type && Item.IsPotion(type) && d.Name.StartsWith("HealthPotion"));
        if (!Scenarios.Expect(second != null, "a second health potion")) return false;
        var other = ItemGenerator.CreateItem(player, second);
        player.Inventory.PickUp(other);
        var otherAnn = Reveal(s, player, other);
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage, ItemID = otherAnn,
            Location = new InvLoc { OwnerID = 0, EquipmentSlot = Inventory.PotionButtonSlot },
        });
        ok &= Scenarios.Expect(s.WaitUntil(() => player.Toon.DbActiveSkills.PotionGBID == second.Hash, Wait),
            $"dropping {second.Name} on the button (move to slot 17) saves it ({player.Toon.DbActiveSkills.PotionGBID})");
        ok &= Scenarios.Expect(bot.Client.WaitFor<HeroStateMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) &&
                m.State.PlayerSavedData.HotBarButton.ItemGBId == second.Hash && m.State.PlayerSavedData.HotBarButton.ItemAnn == (int)otherAnn, Wait) != null,
            "and the client is shown it on the button");
        ok &= Scenarios.Expect(player.Inventory.GetButtonPotion() == other && !player.Inventory.GetBackPackItems().Contains(other) &&
                other.EquipmentSlot == Inventory.PotionButtonSlot,
            "it leaves the bag for the potion button's slot 17, as the client shows it");
        ok &= Scenarios.Expect(s.WaitUntil(() => DBSessions.SessionQuerySingle<DBInventory>(i => i.Id == other.DBInventory.Id)?.EquipmentSlot == Inventory.PotionButtonSlot, Wait),
            "and it is saved in slot 17");

        var firstOnButton = player.Inventory.GetBackPackItems().First(i => i.GBHandle.GBID == definition.Hash);
        bot.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage, ItemID = ann,
            Location = new InvLoc { OwnerID = 0, EquipmentSlot = Inventory.PotionButtonSlot },
        });
        ok &= Scenarios.Expect(s.WaitUntil(() => player.Inventory.GetButtonPotion() == firstOnButton && player.Inventory.GetBackPackItems().Contains(other), Wait),
            "a second potion on the button swaps the first one back into the bag");
        var (col, row) = Enumerable.Range(0, 60).Select(i => (i % 10, i / 10))
            .First(p => player.Inventory.GetBag().GetItem(p.Item2, p.Item1) == null);
        bot.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage, ItemID = ann,
            Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = 0, Column = col, Row = row },
        });
        return ok & Scenarios.Expect(s.WaitUntil(() => player.Inventory.GetButtonPotion() == null && player.Inventory.GetBackPackItems().Contains(firstOnButton) &&
                player.Toon.DbActiveSkills.PotionGBID == -1, Wait),
            $"dragging it off the button puts it in the bag and the button back to the bottomless potion ({player.Toon.DbActiveSkills.PotionGBID})");
    }

    static bool SwapSkills(Session s)
    {
        var player = s.Bot0.Player;
        var skills = player.SkillSet.ActiveSkills;
        var (a, b) = ((skills[0].snoSkill, skills[0].snoRune), (skills[1].snoSkill, skills[1].snoRune));
        if (!Scenarios.Expect(a.snoSkill != -1, $"the hero has a skill on button 0 ({a.snoSkill})")) return false;
        s.Bot0.Client.Send(new SwapSkillsMessage { Id = (int)Opcodes.SwapSkillsMessage, SkillIndex = 0, SkillIndex1 = 1 });
        var ok = Scenarios.Expect(s.WaitUntil(() => skills[0].snoSkill == b.snoSkill && skills[1].snoSkill == a.snoSkill &&
                skills[1].snoRune == a.snoRune, Wait),
            $"buttons 0 and 1 swapped ({skills[0].snoSkill}/{skills[1].snoSkill}, was {a.snoSkill}/{b.snoSkill})");
        DBActiveSkills db = null;
        ok &= Scenarios.Expect(s.WaitUntil(() => (db = player.Toon.DbActiveSkills).Skill0 == b.snoSkill && db.Skill1 == a.snoSkill && db.Rune1 == a.snoRune, Wait),
            $"the swap is saved (Skill0 {db.Skill0}, Skill1 {db.Skill1}, Rune1 {db.Rune1})");
        s.Bot0.Client.Send(new SwapSkillsMessage { Id = (int)Opcodes.SwapSkillsMessage, SkillIndex = 1, SkillIndex1 = 0 });
        ok &= Scenarios.Expect(s.WaitUntil(() => skills[0].snoSkill == a.snoSkill && skills[1].snoSkill == b.snoSkill, Wait),
            "swapping back restores the buttons");

        // Elective Mode picker: choosing button 0's skill for button 1 sends one AssignSkill (110), for button 1 only.
        // The real client then shows button 1's old skill (here none) on button 0; a skill is never on two buttons.
        s.Bot0.Client.Send(new AssignSkillMessage { Id = (int)Opcodes.AssignSkillMessage, SNOSkill = a.snoSkill, RuneIndex = a.snoRune, SkillIndex = 1 });
        ok &= Scenarios.Expect(s.WaitUntil(() => skills[1].snoSkill == a.snoSkill && skills[0].snoSkill == b.snoSkill, Wait),
            $"picking button 0's skill for button 1 swaps them ({skills[0].snoSkill}/{skills[1].snoSkill}, was {a.snoSkill}/{b.snoSkill})");
        ok &= Scenarios.Expect(s.WaitUntil(() => (db = player.Toon.DbActiveSkills).Skill1 == a.snoSkill && db.Skill0 == b.snoSkill, Wait),
            $"and the swap is saved, no skill twice (Skill0 {db.Skill0}, Skill1 {db.Skill1})");
        ok &= Scenarios.Expect(player.Attributes[GameAttributes.Skill, a.snoSkill] == 1, "the picked skill stays learned");
        s.Bot0.Client.Send(new AssignSkillMessage { Id = (int)Opcodes.AssignSkillMessage, SNOSkill = a.snoSkill, RuneIndex = a.snoRune, SkillIndex = 0 });
        return ok & Scenarios.Expect(s.WaitUntil(() => skills[0].snoSkill == a.snoSkill && skills[1].snoSkill == b.snoSkill &&
                player.Toon.DbActiveSkills.Skill0 == a.snoSkill && player.Toon.DbActiveSkills.Skill1 == b.snoSkill, Wait),
            "picking it back for button 0 restores the buttons");
    }

    static bool ParagonReset(Session s)
    {
        var player = s.Bot0.Player;
        var field = typeof(Player).GetField("ParagonBonuses", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var bonuses = (ushort[])field.GetValue(player)!;
        bonuses[0] = 5;
        bonuses[4] = 7;
        bonuses[8] = 3;
        s.Bot0.Client.Send(new ResetParagonPointsMessage { Field0 = 1 });
        var id = player.Toon.PersistentID;
        var ok = Scenarios.Expect(s.WaitUntil(() => bonuses[4] == 0, Wait) && bonuses[0] == 5 && bonuses[8] == 3,
            $"Reset on the Offense tab clears only Offense (Core {bonuses[0]}, Offense {bonuses[4]}, Defense {bonuses[8]})");
        var saved = DBSessions.SessionGet<DBToon>(id)?.ParagonBonuses;
        return ok & Scenarios.Expect(saved != null && saved[0] == 5 && saved[4] == 0 && saved[8] == 3,
            $"and the hero's saved points match ({(saved == null ? "none" : string.Join(",", saved.Take(12)))})");
    }

    static bool CancelLoopingCast(Session s)
    {
        var player = s.Bot0.Player;
        var finished = false;
        player.StartCasting(60 * 5, () => finished = true);
        s.Bot0.Client.Send(new DWordDataMessage { Id = (int)Opcodes.CancelLoopingSkillMessage, Field0 = -1 });
        var ok = Scenarios.Expect(s.WaitUntil(() => !player.IsCasting, Wait), "the cast stops");
        Thread.Sleep(6000);
        return ok & Scenarios.Expect(!finished, "and its result never runs");
    }

    static bool Cosmetics(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var id = player.Toon.PersistentID;
        var ok = true;
        int[] Saved() { var t = DBSessions.SessionGet<DBToon>(id); return new[] { t.Cosmetic1, t.Cosmetic2, t.Cosmetic3, t.Cosmetic4 }; }

        var owned = bot.Client.Inbox.OfType<GenericBlobMessage>().Where(m => m.Id == (int)Opcodes.CosmeticItemsBlobMessage)
            .Select(m => D3.CosmeticItems.CosmeticItems.ParseFrom(m.Data).CosmeticItems_Count).FirstOrDefault();
        ok &= Scenarios.Expect(owned > 0, $"joining sends the cosmetics the hero can wear ({owned})");

        bool FrameTrickle(GameMessage mark, int frame) => bot.Client.MessagesAfter(mark).OfType<TrickleMessage>()
            .Any(m => m.PlayerIndex == player.PlayerIndex && m.gbidPortraitFrame == frame);
        var initialFrame = Saved()[3];
        ok &= Scenarios.Expect(bot.Client.Inbox.OfType<NewPlayerMessage>().Any(m => m.PlayerIndex == player.PlayerIndex) &&
                bot.Client.Inbox.OfType<NewPlayerMessage>().Where(m => m.PlayerIndex == player.PlayerIndex).All(m => m.snoActorPortrait == -1),
            "NewPlayerMessage leaves snoActorPortrait at -1 (the client's default face)");
        ok &= Scenarios.Expect(FrameTrickle(null, initialFrame), $"the hero's reveal trickle carries its portrait frame {initialFrame}");

        for (var slot = 1; slot <= 4; slot++)
        {
            var gbid = ItemGenerator.Items.Keys.FirstOrDefault(g => Player.CosmeticSlot(g) == slot && (slot != 3 || Player.CosmeticPetActor(g) != 0));
            if (!(ok &= Scenarios.Expect(gbid != 0, $"a cosmetic for slot {slot}"))) continue;
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new SwitchCosmeticMessage { Id = (int)Opcodes.SwitchCosmeticMessage, Field0 = gbid });
            ok &= Scenarios.Expect(s.WaitUntil(() => Saved()[slot - 1] == gbid, Wait),
                $"slot {slot}: {ItemGenerator.GetItemDefinition(gbid).Name} is worn and saved ({string.Join(",", Saved())})");
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<VisualInventoryMessage>()
                    .Any(m => m.EquipmentList.CosmeticEquipment[slot - 1].GbId == gbid), Wait),
                $"slot {slot}: the hero's visual inventory shows it");
            ok &= Scenarios.Expect(player.Toon.HeroVisualEquipmentField.Value.CosmeticItemList.Any(c => c.Gbid == gbid),
                $"slot {slot}: the hero's battle.net appearance shows it");
            if (slot == 3)
            {
                var petActor = (int)Player.CosmeticPetActor(gbid);
                ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>()
                        .Any(m => m.ActorSNOId == petActor && m.WorldLocation?.Scale > 0), Wait) && CosmeticPets(player).Count() == 1,
                    $"slot 3: the pet {petActor} follows the hero, drawn at a size above 0 ({CosmeticPets(player).Count()} pet)");
            }
            if (slot >= 3)
            {
                var attribute = slot == 3 ? GameAttributes.Current_Cosmetic_Pet : GameAttributes.Cosmetic_Portrait_Frame;
                ok &= Scenarios.Expect(attribute.EncodingType == GameAttributeEncoding.Int && s.WaitUntil(() => PlayerAttribute(bot, mark, attribute, gbid), Wait),
                    $"slot {slot}: the hero's {attribute.Name} is sent as the int {gbid}");
            }
            if (slot == 4)
                ok &= Scenarios.Expect(s.WaitUntil(() => FrameTrickle(mark, gbid), Wait),
                    $"slot 4: a trickle gives the HUD portrait the frame {gbid}");
        }

        var before = Saved();
        var frameOff = bot.Client.MarkInbox();
        bot.Client.Send(new IntDataMessage(Opcodes.RemoveCosmeticMessage) { Field0 = 1 });
        bot.Client.Send(new IntDataMessage(Opcodes.RemoveCosmeticMessage) { Field0 = 4 });
        ok &= Scenarios.Expect(s.WaitUntil(() => Saved() is var c && c[0] == -1 && c[3] == -1 && c[1] == before[1] && c[2] == before[2], Wait),
            $"removing the wings and the frame takes off only those ({string.Join(",", Saved())})");
        ok &= Scenarios.Expect(s.WaitUntil(() => FrameTrickle(frameOff, -1), Wait), "removing the frame sends a trickle with frame -1");
        var off = bot.Client.MarkInbox();
        bot.Client.Send(new IntDataMessage(Opcodes.RemoveCosmeticMessage) { Field0 = 3 });
        return ok & Scenarios.Expect(s.WaitUntil(() => Saved()[2] == -1 && !CosmeticPets(player).Any() && PlayerAttribute(bot, off, GameAttributes.Current_Cosmetic_Pet, -1), Wait),
            $"taking the pet off removes it ({CosmeticPets(player).Count()} pet left)");
    }

    static IEnumerable<CosmeticPet> CosmeticPets(Player player) =>
        player.Followers.Keys.Select(player.World.GetActorByGlobalId).OfType<CosmeticPet>();

    static bool PlayerAttribute(Bot bot, GameMessage mark, GameAttribute attribute, int value)
    {
        var id = bot.Player.DynamicID(bot.Player);
        return bot.Client.MessagesAfter(mark).SelectMany(m => m switch
        {
            AttributeSetValueMessage one when one.ActorID == id => new[] { one.Attribute },
            AttributesSetValuesMessage many when many.ActorID == id => many.atKeyVals,
            _ => Array.Empty<NetAttributeKeyValue>(),
        }).Any(kv => kv.Attribute == attribute && kv.Int == value);
    }

    public static bool Armory(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"arm{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var inv = player.Inventory;
        var id = player.Toon.PersistentID;

        var ok = Scenarios.Expect(bot.Client.Inbox.OfType<PlayerLoadoutTabIconMessage>()
                .Where(m => m.Id == (int)Opcodes.PlayerLoadoutTabIconMessage1).Select(m => m.Field0).Distinct().Count() == 10,
            "joining sends the ten loadout tabs");

        D3.Hero.Loadout SavedLoadout(int index)
        {
            var bytes = DBSessions.SessionGet<DBToon>(id)?.EquipmentManager;
            if (bytes == null) return null;
            var data = D3.Hero.EquipmentManagerData.ParseFrom(bytes);
            return index < data.LoadoutsCount ? data.GetLoadouts(index) : null;
        }

        var weapon = inv.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == (int)EquipmentSlotId.Main_Hand);
        if (!Scenarios.Expect(weapon?.DBInventory != null, $"the hero wears a saved main-hand weapon ({weapon?.ItemDefinition.Name})")) return false;
        var skills = player.SkillSet.ActiveSkills;
        var skill0 = skills[0].snoSkill;

        var bottomless = StringHashHelper.HashItemName("HealthPotionBottomless");
        var bottomlessItem = inv.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == bottomless);
        if (bottomlessItem == null)
        {
            bottomlessItem = ItemGenerator.CreateItem(player, ItemGenerator.GetItemDefinition(bottomless));
            inv.PickUp(bottomlessItem);
        }
        var bottomlessAnn = (int)Reveal(s, player, bottomlessItem);

        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new PlayerLoadoutSaveMessage { Id = (int)Opcodes.PlayerLoadoutSaveMessage, Field0 = 2, Name = "Alpha" });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2)?.Name == "Alpha", Wait), "Save stores loadout 2 \"Alpha\" on the hero");
        var saved = SavedLoadout(2);
        ok &= Scenarios.Expect(saved != null && saved.EquippedItemsCount == 13 &&
                saved.GetEquippedItems((int)EquipmentSlotId.Main_Hand - 1).ItemIdLow == (long)weapon.DBInventory.Id &&
                saved.GetActiveSkills(0).SnoSkill == skill0 && saved.SnoTraitsCount == 4,
            $"with the worn weapon (item {weapon.DBInventory.Id}) and skill {skill0}");
        var data = bot.Client.WaitFor<PlayerLoadoutDataMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) && m.LoadoutIndex == 2, Wait);
        var weaponAnn = Reveal(s, player, weapon);
        ok &= Scenarios.Expect(data is { Name: "Alpha" } && data.Equipment[(int)EquipmentSlotId.Main_Hand - 1].annItem == (int)weaponAnn &&
                data.ActiveSkills[0].Field0 == skill0,
            $"and the client gets the loadout with the weapon's ANN {weaponAnn:X} ({data?.Equipment[3].annItem:X})");
        // With no potion of its own on the button the hero uses the bottomless one, a real backpack item. The client
        // draws the loadout's Potion slot from the item's ANN: ANN -1 showed its magenta "I need an icon" placeholder
        // (real client, whatever the GBID).
        ok &= Scenarios.Expect(player.Toon.DbActiveSkills.PotionGBID != -1 ||
                (saved?.EquippedPotion.GbidPotion == bottomless && (bottomlessItem.DBInventory == null || saved.EquippedPotion.ItemIdLow == (long)bottomlessItem.DBInventory.Id) &&
                 data?.EqippedPotion.Field1 == bottomless && data.EqippedPotion.Field0 == bottomlessAnn && bottomlessAnn != -1),
            $"the loadout's potion is the hero's bottomless health potion (saved {saved?.EquippedPotion.ItemIdLow}/{saved?.EquippedPotion.GbidPotion}, " +
            $"sent ANN {data?.EqippedPotion.Field0:X}/{data?.EqippedPotion.Field1}, item ANN {bottomlessAnn:X})");
        var savedData = (PlayerSavedData)typeof(Player).GetMethod("GetSavedData", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(player, null)!;
        ok &= Scenarios.Expect(player.Toon.DbActiveSkills.PotionGBID != -1 ||
                (savedData.HotBarButton.ItemAnn == bottomlessAnn && savedData.HotBarButton.ItemGBId == bottomless),
            $"the potion button is the same bottomless potion (ANN {savedData.HotBarButton.ItemAnn:X})");

        // Rename, tab icon. A name of 53 bytes or more fails the client's decode of the whole loadout (sent on every
        // join), so a longer one (30 two-byte UTF-8 letters, 60 bytes) is cut to 52 bytes at a character boundary.
        var longName = new string('\u00E9', 30);
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new PlayerLoadoutSaveMessage { Id = (int)Opcodes.PlayerLoadoutRenameMessage, Field0 = 2, Name = longName });
        var renamed = bot.Client.WaitFor<PlayerLoadoutDataMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) && m.LoadoutIndex == 2, Wait);
        ok &= Scenarios.Expect(renamed?.Name == longName.Substring(0, 26) && SavedLoadout(2)?.Name == longName.Substring(0, 26),
            $"a 60-byte name is cut to 52 bytes ({System.Text.Encoding.UTF8.GetByteCount(renamed?.Name ?? "")})");
        bot.Client.Send(new PlayerLoadoutSaveMessage { Id = (int)Opcodes.PlayerLoadoutRenameMessage, Field0 = 2, Name = "Gamma" });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2)?.Name == "Gamma", Wait), "Rename saves the new name");
        bot.Client.Send(new PlayerLoadoutTabIconMessage(Opcodes.PlayerLoadoutTabIconMessage) { Field0 = 2, TabIcon = 7 });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2)?.TabIcon == 7, Wait), "the tab icon is saved");

        var other = Enumerable.Range(0, 500).Select(_ => ItemGenerator.GenerateRandomEquip(player, 10, 3, 4, ownerClass: player.Toon.Class, canBeUnidentified: false))
            .FirstOrDefault(i => i != null && Item.IsWeapon(i.ItemType) && !Item.Is2H(i.ItemType) && !Item.IsOffhand(i.ItemType) &&
                CanEquip(inv, i, EquipmentSlotId.Main_Hand));
        if (!Scenarios.Expect(other != null, "a second one-handed weapon")) return false;
        inv.PickUp(other);
        var otherAnn = Reveal(s, player, other);
        bot.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage, ItemID = otherAnn,
            Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)EquipmentSlotId.Main_Hand },
        });
        ok &= Scenarios.Expect(s.WaitUntil(() => other.EquipmentSlot == (int)EquipmentSlotId.Main_Hand, Wait), "another weapon is equipped");
        bot.Client.Send(new SwapSkillsMessage { Id = (int)Opcodes.SwapSkillsMessage, SkillIndex = 0, SkillIndex1 = 1 });
        ok &= Scenarios.Expect(s.WaitUntil(() => skills[0].snoSkill != skill0, Wait), "and skill 0 moved away");

        mark = bot.Client.MarkInbox();
        bot.Client.Send(new IntDataMessage(Opcodes.PlayerLoadoutEquipMessage) { Field0 = 2 });
        ok &= Scenarios.Expect(s.WaitUntil(() => weapon.EquipmentSlot == (int)EquipmentSlotId.Main_Hand, Wait) &&
                inv.GetBackPackItems().Contains(other),
            $"Equip puts the saved weapon back on (worn: {inv.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == 4)?.ItemDefinition.Name})");
        ok &= Scenarios.Expect(s.WaitUntil(() => skills[0].snoSkill == skill0 && player.Toon.DbActiveSkills.Skill0 == skill0, Wait),
            $"and skill {skill0} on button 0 ({skills[0].snoSkill})");
        var result = bot.Client.WaitFor<PlayerLoadoutEquipResultsMessage>(m => bot.Client.MessagesAfter(mark).Contains(m), Wait);
        otherAnn = Reveal(s, player, other);
        ok &= Scenarios.Expect(result != null && result.RemovedItemANNs.Contains((int)otherAnn),
            $"the equip result lists the weapon taken off ({(result == null ? "none" : string.Join(",", result.RemovedItemANNs.Select(a => a.ToString("X"))))})");

        mark = bot.Client.MarkInbox();
        bot.Client.Send(new IntDataMessage(Opcodes.PlayerLoadoutClearMessage) { Field0 = 2 });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2) is { HasName: false, TabIcon: 7 }, Wait), "Clear empties the loadout and keeps its icon");
        ok &= Scenarios.Expect(bot.Client.WaitFor<PlayerLoadoutTabIconMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) &&
                m.Id == (int)Opcodes.PlayerLoadoutTabIconMessage1 && m.Field0 == 2 && m.TabIcon == 7, Wait) != null,
            "and the client is told the loadout is empty");

        bot.Client.Send(new IntDataMessage(Opcodes.PlayerLoadoutEquipMessage) { Field0 = 2 });
        bot.Client.Send(new SimpleMessage(Opcodes.EquipmentManagerClosedMessage));
        Thread.Sleep(500);
        ok &= Scenarios.Expect(weapon.EquipmentSlot == (int)EquipmentSlotId.Main_Hand && bot.Client.Connected, "equipping an empty loadout changes nothing");
        return ok;
    }

    static bool LevelUpSkillUnlock(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var kit = (SkillKit)MPQStorage.Data.Assets[SNOGroup.SkillKit][player.Toon.HeroTable.SNOSKillKit0].Data;
        var lvl2Skill = kit.ActiveSkillEntries.Single(e => e.ReqLevel == 2).SNOPower;
        var lvl4Skill = kit.ActiveSkillEntries.Single(e => e.ReqLevel == 4).SNOPower;
        var slot0Before = player.SkillSet.ActiveSkills[0].snoSkill;

        var mark = bot.Client.MarkInbox();
        player.UpdateExp(player.ExperienceNext);
        var ok = Scenarios.Expect(player.Level == 2 &&
                player.SkillSet.ActiveSkills[1].snoSkill == lvl2Skill &&
                player.SkillSet.HotBarSkills[1].SNOSkill == lvl2Skill &&
                player.Attributes[GameAttributes.Skill, lvl2Skill] == 1,
            $"level 2 auto-assigns {lvl2Skill} to slot 1 ({player.SkillSet.ActiveSkills[1].snoSkill})");
        ok &= Scenarios.Expect(bot.Client.WaitFor<HeroStateMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) &&
                m.State.PlayerSavedData.ActiveSkills[1].snoSkill == lvl2Skill &&
                m.State.PlayerSavedData.HotBarButtons[1].SNOSkill == lvl2Skill, Wait) != null,
            "and sends the updated bar in HeroStateMessage");
        ok &= Scenarios.Expect(s.WaitUntil(() => player.Toon.DbActiveSkills.Skill1 == lvl2Skill, Wait),
            $"and persists slot 1 ({player.Toon.DbActiveSkills.Skill1})");

        // Level 3 unlocks a second Primary skill; slot 0 must stay untouched.
        player.UpdateExp(player.ExperienceNext);
        ok &= Scenarios.Expect(player.Level == 3 && player.SkillSet.ActiveSkills[0].snoSkill == slot0Before,
            $"level 3 keeps slot 0 as {slot0Before} ({player.SkillSet.ActiveSkills[0].snoSkill})");

        // Level 4 unlocks slot 2 (key 1).
        mark = bot.Client.MarkInbox();
        player.UpdateExp(player.ExperienceNext);
        ok &= Scenarios.Expect(player.Level == 4 &&
                player.SkillSet.ActiveSkills[2].snoSkill == lvl4Skill &&
                player.SkillSet.HotBarSkills[2].SNOSkill == lvl4Skill &&
                player.SkillSet.ActiveSkills[1].snoSkill == lvl2Skill,
            $"level 4 auto-assigns {lvl4Skill} to slot 2 without touching slot 1 ({player.SkillSet.ActiveSkills[2].snoSkill})");
        ok &= Scenarios.Expect(bot.Client.WaitFor<HeroStateMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) &&
                m.State.PlayerSavedData.ActiveSkills[2].snoSkill == lvl4Skill, Wait) != null,
            "and sends HeroStateMessage for slot 2");
        ok &= Scenarios.Expect(s.WaitUntil(() => player.Toon.DbActiveSkills.Skill2 == lvl4Skill, Wait),
            $"and persists slot 2 ({player.Toon.DbActiveSkills.Skill2})");
        return ok;
    }
}
