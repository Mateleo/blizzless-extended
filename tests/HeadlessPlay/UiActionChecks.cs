using System.Reflection;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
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

/// <summary>
/// Client actions that had no server handler, or a wrong one (see docs/client-message-coverage.md), each sent the
/// way the 2.8.0 client sends it: the potion button, dragging a skill onto another button, a paragon tab's Reset,
/// cancelling a looping cast, cosmetics on and off, and the armory's loadouts.
/// </summary>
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
        return ok;
    }

    /// <summary>An artisan menu's Identify All (374) identifies every unidentified item in the backpack after the cast (#183).</summary>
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
        // The client sends 374 only from an NPC menu's Identify All option, which the artisans offer while there is
        // something to identify.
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

    /// <summary>The Mystic's dye list asks which dyes are unlocked (357); the answer (358) lists every dye (#183).</summary>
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

    /// <summary>
    /// Dropping part of a stack (99: the item's ANN and an amount): that many land on the ground, the rest stays in the
    /// backpack and is saved; dropping the whole remainder takes the stack out of the backpack (#183).
    /// </summary>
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

    /// <summary>Dragging a potion onto the potion button (119: its ANN and GBID) keeps it there across games.</summary>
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

        // A potion the hero doesn't carry is refused.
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

        // Another potion on the button sends the first back to the bag; dragging it off leaves the bottomless one.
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

    /// <summary>Skills panel: dragging skill 0 onto button 1 (542) swaps them, runes included, and saves it.</summary>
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

    /// <summary>Paragon panel -> Reset (461) refunds only the tab it is sent for.</summary>
    static bool ParagonReset(Session s)
    {
        var player = s.Bot0.Player;
        var field = typeof(Player).GetField("ParagonBonuses", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var bonuses = (ushort[])field.GetValue(player)!;
        bonuses[0] = 5;  // Core
        bonuses[4] = 7;  // Offense
        bonuses[8] = 3;  // Defense
        s.Bot0.Client.Send(new ResetParagonPointsMessage { Field0 = 1 });
        var id = player.Toon.PersistentID;
        var ok = Scenarios.Expect(s.WaitUntil(() => bonuses[4] == 0, Wait) && bonuses[0] == 5 && bonuses[8] == 3,
            $"Reset on the Offense tab clears only Offense (Core {bonuses[0]}, Offense {bonuses[4]}, Defense {bonuses[8]})");
        var saved = DBSessions.SessionGet<DBToon>(id)?.ParagonBonuses;
        return ok & Scenarios.Expect(saved != null && saved[0] == 5 && saved[4] == 0 && saved[8] == 3,
            $"and the hero's saved points match ({(saved == null ? "none" : string.Join(",", saved.Take(12)))})");
    }

    /// <summary>Clicking away during a looping cast (89, e.g. the town portal) stops it: the cast's result never runs.</summary>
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

    /// <summary>Appearance: wings, pennant, pet and frame (518, the cosmetic's GBID), then off again (519, the slot).</summary>
    static bool Cosmetics(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var id = player.Toon.PersistentID;
        var ok = true;
        int[] Saved() { var t = DBSessions.SessionGet<DBToon>(id); return new[] { t.Cosmetic1, t.Cosmetic2, t.Cosmetic3, t.Cosmetic4 }; }

        // Real client: in a game, Appearance / the Collection listed nothing until the game sent the collection.
        var owned = bot.Client.Inbox.OfType<GenericBlobMessage>().Where(m => m.Id == (int)Opcodes.CosmeticItemsBlobMessage)
            .Select(m => D3.CosmeticItems.CosmeticItems.ParseFrom(m.Data).CosmeticItems_Count).FirstOrDefault();
        ok &= Scenarios.Expect(owned > 0, $"joining sends the cosmetics the hero can wear ({owned})");

        // Real client: the HUD portrait drew the frame GBID sent as snoActorPortrait as its face (a barrel), and took
        // the frame only from the player's trickle (gbidPortraitFrame, -1 when omitted).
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
                // The client draws no pet from the visual inventory: the server's pet actor follows the hero.
                var petActor = (int)Player.CosmeticPetActor(gbid);
                ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>()
                        .Any(m => m.ActorSNOId == petActor && m.WorldLocation?.Scale > 0), Wait) && CosmeticPets(player).Count() == 1,
                    $"slot 3: the pet {petActor} follows the hero, drawn at a size above 0 ({CosmeticPets(player).Count()} pet)");
            }
            if (slot >= 3)
            {
                // Real client: the frame and the pet are ints there; sent as floats it drew the default frame.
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

    /// <summary>Whether the bot was told, after <paramref name="mark"/>, that its hero's <paramref name="attribute"/> is <paramref name="value"/>.</summary>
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

    /// <summary>
    /// The armory: Save the current gear, skills and passives (531), Rename (535), change the tab icon (534), Equip
    /// (530) after changing gear and skills, Clear (532), each saved on the hero and answered with the loadout (537),
    /// the tab icon of an empty one (539) or the equip result (541).
    /// </summary>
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

        // The bottomless health potion is a backpack item (a monster drops it once to a hero without one).
        var bottomless = StringHashHelper.HashItemName("HealthPotionBottomless");
        var bottomlessItem = inv.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == bottomless);
        if (bottomlessItem == null)
        {
            bottomlessItem = ItemGenerator.CreateItem(player, ItemGenerator.GetItemDefinition(bottomless));
            inv.PickUp(bottomlessItem);
        }
        var bottomlessAnn = (int)Reveal(s, player, bottomlessItem);

        // Save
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
        // and the potion button points at the same item, or the client lights Equip on a loadout that matches the hero
        var savedData = (PlayerSavedData)typeof(Player).GetMethod("GetSavedData", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(player, null)!;
        ok &= Scenarios.Expect(player.Toon.DbActiveSkills.PotionGBID != -1 ||
                (savedData.HotBarButton.ItemAnn == bottomlessAnn && savedData.HotBarButton.ItemGBId == bottomless),
            $"the potion button is the same bottomless potion (ANN {savedData.HotBarButton.ItemAnn:X})");

        // Rename, tab icon. A name of 53 bytes or more fails the client's decode of the whole loadout (sent on every
        // join), so a longer one (30 Cyrillic letters, 60 bytes) is cut to 52 bytes at a character boundary.
        var longName = new string('Ж', 30);
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new PlayerLoadoutSaveMessage { Id = (int)Opcodes.PlayerLoadoutRenameMessage, Field0 = 2, Name = longName });
        var renamed = bot.Client.WaitFor<PlayerLoadoutDataMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) && m.LoadoutIndex == 2, Wait);
        ok &= Scenarios.Expect(renamed?.Name == longName.Substring(0, 26) && SavedLoadout(2)?.Name == longName.Substring(0, 26),
            $"a 60-byte name is cut to 52 bytes ({System.Text.Encoding.UTF8.GetByteCount(renamed?.Name ?? "")})");
        bot.Client.Send(new PlayerLoadoutSaveMessage { Id = (int)Opcodes.PlayerLoadoutRenameMessage, Field0 = 2, Name = "Gamma" });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2)?.Name == "Gamma", Wait), "Rename saves the new name");
        bot.Client.Send(new PlayerLoadoutTabIconMessage(Opcodes.PlayerLoadoutTabIconMessage) { Field0 = 2, TabIcon = 7 });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2)?.TabIcon == 7, Wait), "the tab icon is saved");

        // Change the weapon and skill 0, then Equip puts the loadout's back.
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

        // Clear keeps the tab icon and tells the client the loadout is empty.
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new IntDataMessage(Opcodes.PlayerLoadoutClearMessage) { Field0 = 2 });
        ok &= Scenarios.Expect(s.WaitUntil(() => SavedLoadout(2) is { HasName: false, TabIcon: 7 }, Wait), "Clear empties the loadout and keeps its icon");
        ok &= Scenarios.Expect(bot.Client.WaitFor<PlayerLoadoutTabIconMessage>(m => bot.Client.MessagesAfter(mark).Contains(m) &&
                m.Id == (int)Opcodes.PlayerLoadoutTabIconMessage1 && m.Field0 == 2 && m.TabIcon == 7, Wait) != null,
            "and the client is told the loadout is empty");

        // An empty loadout equips nothing; the window-closed message is accepted.
        bot.Client.Send(new IntDataMessage(Opcodes.PlayerLoadoutEquipMessage) { Field0 = 2 });
        bot.Client.Send(new SimpleMessage(Opcodes.EquipmentManagerClosedMessage));
        Thread.Sleep(500);
        ok &= Scenarios.Expect(weapon.EquipmentSlot == (int)EquipmentSlotId.Main_Hand && bot.Client.Connected, "equipping an empty loadout changes nothing");
        return ok;
    }
}
