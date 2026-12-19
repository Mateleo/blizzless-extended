using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.LoginServer.AccountsSystem;

namespace HeadlessPlay;

/// <summary>
/// The Altar of Rites (#187): a click opens its window (558), and the window's Sacrifice button (556) pays for a seal and is answered (557). Buys all
/// 26 in an order the client's graph allows, each with exactly what it costs, and checks what they do and that they stay.
/// </summary>
internal static class AltarChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    static readonly int[] Order = { 0, 1, 2, 3, 4, 5, 6, 7, 14, 15, 16, 8, 9, 10, 11, 12, 13, 23, 24, 25, 17, 18, 19, 20, 21, 22 };

    static void Bounty(GameAccount a, int n) => a.HoradricA1Res = a.HoradricA2Res = a.HoradricA3Res = a.HoradricA4Res = a.HoradricA5Res = n;

    // What seal n costs, as the 2.8.0 client shows it: the materials, then the items.
    static readonly (Action<GameAccount> Give, string[] Items)[] Costs =
    {
        (a => a.CraftItem1 = 10, new string[0]),
        (a => { a.CraftItem2 = 15; a.CraftItem1 = 20; }, new[] { "x1_Diamond_02" }),
        (a => { a.BigPortalKey = 1; a.CraftItem4 = 10; }, new string[0]),
        (_ => { }, new[] { "Unique_Helm_009_x1" }),
        (a => { Bounty(a, 10); a.CraftItem5 = 20; }, new string[0]),
        (a => a.LeorikKey = a.VialofPutridness = a.IdolofTerror = a.HeartofFright = 1, new string[0]),
        (_ => { }, new[] { "Unique_Bracer_103_x1" }),
        (a => a.CraftItem5 = 30, new string[0]),
        (a => a.BloodShards = 1100, new string[0]),
        (a => a.CraftItem4 = 20, new[] { "x1_Ruby_10", "Unique_Ring_107_x1" }),
        (a => Bounty(a, 30), new[] { "x1_Emerald_10" }),
        (a => a.BigPortalKey = 20, new[] { "Consumable_Add_Sockets_1" }),
        (a => a.BloodShards = 1300, new string[0]),
        (_ => { }, new[] { "SwarmRiftKey" }),
        (_ => { }, new[] { "ChallengeRiftRewardBag" }),
        (a => a.CraftItem5 = 250, new string[0]),
        (a => a.BloodShards = 1400, new string[0]),
        (_ => { }, new[] { "x1_Amulet_norm_unique_25" }),
        (_ => { }, new[] { "p4_SetDung_Clue_Barb_Kings", "p4_SetDung_Clue_Barb_Might", "p4_SetDung_Clue_Barb_Raekor", "p4_SetDung_Clue_Barb_Wastes" }),
        (a => Bounty(a, 50), new[] { "Unique_Ring_004_x1" }),
        (a => { a.CraftItem5 = 300; a.CraftItem4 = 500; }, new string[0]),
        (a => a.BloodShards = 1500, new string[0]),
        (_ => { }, new[] { "P73_Unique_Gem_125" }),
        (_ => { }, new[] { "Unique_Sword_1H_018_x1" }),
        (_ => { }, new[] { "StaffOfCow" }),
        (a => a.BloodShards = 1600, new string[0])
    };

    static int[] Materials(GameAccount a) => new[]
    {
        a.CraftItem1, a.CraftItem2, a.CraftItem3, a.CraftItem4, a.CraftItem5, a.HoradricA1Res, a.HoradricA2Res, a.HoradricA3Res, a.HoradricA4Res,
        a.HoradricA5Res, a.LeorikKey, a.VialofPutridness, a.IdolofTerror, a.HeartofFright, a.BigPortalKey, a.BloodShards
    };

    public static bool Run(Options o)
    {
        var account = $"alt{Guid.NewGuid():N}";
        var toon = HostSetup.EnsureToon(o, 0, "Barbarian", account);
        var ok = true;
        int nodes;
        using (var s = new Session(o, new[] { toon }, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Buy(s);
            nodes = toon.GameAccount.AltarNodes;
        }
        using (var s = new Session(o, new[] { toon }, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(nodes == (1 << AltarOfRites.Seals) - 1 && s.Bot0.Player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes] == nodes &&
                s.Bot0.Player.Attributes[GameAttributes.Damage_Percent_Bonus_Vs_Elites] >= 0.0999f, "a new game has the same seals, and they work from the start");
        }
        var hardcore = HostSetup.EnsureToon(o, 0, "Barbarian", account, hardcore: true);
        using (var s = new Session(o, new[] { hardcore }, act: 3000, hardcore: true))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(s.Bot0.Player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes] == 0, "a hardcore hero of the account has an altar of their own");
        }
        return ok;
    }

    static bool Buy(Session s)
    {
        var (bot, player, game) = (s.Bot0, s.Bot0.Player, s.Game);
        var account = player.Toon.GameAccount;
        var gate = RiftPartyChecks.UpdateLock.GetValue(game)!;
        var errors = BotLogTarget.ErrorCount;
        EndgameChecks.LevelTo(player, 70);
        var altar = player.World.GetActorBySNO(ActorSno._p75_darkalchemy_gizmo_altar);
        if (!Scenarios.Expect(altar != null, "the altar stands in New Tristram")) return false;
        var ok = true;
        var mark = bot.Client.MarkInbox();

        int Nodes() => player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes];
        void Send(int node, Item item = null) => bot.Client.Send(new ActivateNodeMessage { Node = node, ItemID = item == null ? -1 : (int)item.DynamicID(player) });
        bool Answered(int nodes) => s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<DWordDataMessage>().Any(m =>
            m.Id == (int)Opcodes.AltarNodesMessage && m.Field0 == nodes), Wait);
        bool Refused(int node)
        {
            var before = Nodes();
            mark = bot.Client.MarkInbox();
            Send(node);
            // The window waits for an answer, also to a refusal.
            return Answered(before) && Nodes() == before;
        }
        void Clear() => Zero(account);
        Item Give(string name)
        {
            lock (gate)
            {
                var item = ItemGenerator.Cook(player, name, 1);
                if (name == "Unique_Sword_1H_018_x1") item.Attributes[GameAttributes.Cube_Enchanted_Strength_Item] = 500;
                player.Inventory.PickUp(item);
                return item;
            }
        }

        // 558: the window opens on the altar, named as this client knows it.
        lock (gate) player.Teleport(altar.Position + new Vector3D(8, 0, 0));
        s.WaitUntil(() => altar.TryGetDynamicID(player, out _), Wait);
        mark = bot.Client.MarkInbox();
        bot.Use(-1, altar);
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<GizmoInteractMessage>().Any(m =>
            m.GizmoID == altar.DynamicID(player)), Wait), "a click on it opens its window");

        // Refusals.
        Clear();
        account.CraftItem1 = 9;
        ok &= Scenarios.Expect(Refused(0) && account.CraftItem1 == 9, "a part short: no seal, nothing taken");
        account.CraftItem1 = 1000;
        ok &= Scenarios.Expect(Refused(3) && Refused(26) && Refused(-1) && Refused(30) && Refused(31) && account.CraftItem1 == 1000, "no seal out of turn");
        var place = player.Position;
        lock (gate) player.Teleport(altar.Position + new Vector3D(-120, -60, 0));
        ok &= Scenarios.Expect(Refused(0), "nor from afar");
        lock (gate) player.Teleport(place);

        // Every seal, for exactly its price.
        var missing = Costs.SelectMany(c => c.Items).Where(n => ItemGenerator.Items.Values.All(i => !i.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (!Scenarios.Expect(missing.Length == 0, $"every item it asks for exists ({string.Join(", ", missing)})")) return false;
        var damage = player.Attributes[GameAttributes.Damage_Weapon_Min, 0];
        for (var i = 0; i < Order.Length; i++)
        {
            var (give, names) = Costs[i];
            Clear();
            give(account);
            // Without the last item, if it takes any: not for sale.
            var items = names.SkipLast(1).Select(Give).ToList();
            if (names.Length > 0)
            {
                var before = Materials(account);
                if (!Scenarios.Expect(Refused(Order[i]) && Materials(account).SequenceEqual(before) && items.All(player.Inventory.GetBackPackItems().Contains),
                        $"seal {i + 1}: an item short, nothing taken")) return false;
                items.Add(Give(names[^1]));
            }
            // The one picked in the window goes, not its double.
            var twin = i == 3 ? Give(names[0]) : null;
            mark = bot.Client.MarkInbox();
            Send(Order[i], items.LastOrDefault());
            var bit = 1 << Order[i];
            var paid = s.WaitUntil(() => (Nodes() & bit) != 0, Wait);
            ok &= Scenarios.Expect(paid && Materials(account).All(n => n == 0) && !player.Inventory.GetBackPackItems().Intersect(items).Any() &&
                (twin == null || player.Inventory.GetBackPackItems().Contains(twin)), $"seal {i + 1} (node {Order[i]}) is paid for{(names.Length > 0 ? " with " + string.Join(", ", names) : "")}");
            if (!paid) return false;
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).SelectMany(m => m switch
            {
                AttributeSetValueMessage one => new[] { one.Attribute },
                AttributesSetValuesMessage many => many.atKeyVals,
                _ => Array.Empty<DiIiS_NA.GameServer.MessageSystem.Message.Fields.NetAttributeKeyValue>()
            }).Any(v => v.Attribute == GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes && v.Int == Nodes()), Wait) && Answered(Nodes()), $"seal {i + 1}: the client is told");
        }
        ok &= Scenarios.Expect(Refused(0) && Refused(26), "the potion powers want Primordial Ashes, and a seal is bought once");

        // What they do, and that working it out again adds nothing.
        var a = player.Attributes;
        float[] Values() => new[]
        {
            a[GameAttributes.Damage_Weapon_Min, 0], a[GameAttributes.Damage_Percent_Reduction_From_Ranged], a[GameAttributes.Damage_Percent_Reduction_From_Melee],
            a[GameAttributes.Damage_Percent_Reduction_From_Elites], a[GameAttributes.Dodge_Chance_Bonus], a[GameAttributes.Movement_Scalar_Uncapped_Bonus],
            a[GameAttributes.Damage_Percent_Bonus_Vs_Elites], DamageTypes().Max(t => a[GameAttributes.Damage_Dealt_Percent_Bonus, t])
        };
        var first = Values();
        lock (gate) { player.RefreshAttributes(); player.RefreshAttributes(); }
        ok &= Scenarios.Expect(first.Zip(Values()).All(p => Math.Abs(p.First - p.Second) < 0.001f), $"the bonuses do not pile up ({string.Join(" ", first)} / {string.Join(" ", Values())})");
        ok &= Scenarios.Expect(Math.Abs(first[0] - damage - 100) < 0.01f && first[1] >= 0.0499f && first[2] >= 0.0499f && first[3] >= 0.0499f && first[4] >= 0.0499f &&
            first[5] >= 0.0999f && first[6] >= 0.0999f && first[7] >= 0.0499f, "damage, armor, dodge, speed, elite and element bonuses are there");
        ok &= Scenarios.Expect(a[GameAttributes.Stun_Immune] && a[GameAttributes.Walk_Passability_Power_SNO] > 0 &&
            Math.Abs(AltarOfRites.DamageFactor(player, false) - 1.1f) < 0.001f && Math.Abs(AltarOfRites.DamageFactor(player, true) - 1.15f) < 0.001f,
            "control immunity, walking through monsters, damage");

        // The pet's seals: Death's Breath and loot that the hero does not reach.
        Item Drop(Item item)
        {
            lock (gate)
            {
                player.World.DropItem(player, player, item);
                item.Position = player.Position + new Vector3D(30, 0, 0);
            }
            return item;
        }
        Zero(account);
        lock (gate) new DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions.CosmeticPet(player.World, player, Player.CosmeticPetActor(
            ItemGenerator.Items.Values.First(i => Player.CosmeticPetActor(i.Hash) != 0).Hash)).EnterWorld(player.Position);
        Item Rare() => ItemGenerator.GenerateRandomEquip(player, 70, 6, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
        var put = Drop(Rare()); // put down by a player: in nobody's GroundItems
        var loot = Rare();
        lock (gate) player.GroundItems[loot.GlobalID] = loot;
        Drop(loot);
        s.WaitUntil(() => player.World.Actors.ContainsKey(loot.GlobalID) && player.World.Actors.ContainsKey(put.GlobalID), Wait); // they land
        lock (gate) player.VacuumPickup(); // as every step does
        ok &= Scenarios.Expect(!player.World.Actors.ContainsKey(loot.GlobalID) && account.CraftItem3 > 0 && !player.GroundItems.ContainsKey(loot.GlobalID),
            $"a pet salvages rare loot ({loot.ItemDefinition.Name})");
        ok &= Scenarios.Expect(player.World.Actors.ContainsKey(put.GlobalID), "but not what a player put down");
        var bad = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
        ok &= Scenarios.Expect(bad.Length == 0, $"no errors ({string.Join(" | ", bad.Take(3))})");
        return ok;
    }

    static IEnumerable<int> DamageTypes() => DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.AllTypes.Select(t => t.AttributeKey);

    static void Zero(GameAccount a)
    {
        Bounty(a, 0);
        a.CraftItem1 = a.CraftItem2 = a.CraftItem3 = a.CraftItem4 = a.CraftItem5 = 0;
        a.LeorikKey = a.VialofPutridness = a.IdolofTerror = a.HeartofFright = a.BigPortalKey = a.BloodShards = 0;
    }
}
