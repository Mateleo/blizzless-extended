using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Toons;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	/// <summary>
	/// The Altar of Rites ("DarkAlchemy" in the 2.8.0 client). Its 26 seals, three potion powers and last power are
	/// thirty nodes, unlocked one by one and kept for the account (apart for Hardcore). The client keeps the same tables
	/// as these, read from its static initialisers (0x1400cd000 to 0x1400d3b40): which nodes lead to which, and what
	/// the next offering costs, which depends on how many seals are unlocked and not on which one is picked. It shows a
	/// node as paid when the Heros_Unlocked_Dark_Alchemy_Nodes attribute has its bit.
	/// </summary>
	public static class AltarOfRites
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		// The seals, by node. Each one's power is P75_ItemPassive_DarkAlchemyMinor_(node + 1).
		public const int LongerKillStreaks = 0, LastingPools = 1, NoLevelRequirement = 2, Damage = 3, MissileArmor = 4,
			MoveSpeed = 5, EliteDamage = 6, GlobeShield = 7, MoreDamage = 8, MoreDeathsBreath = 9, CritResource = 10,
			MoreCaches = 11, OrbPickup = 12, EliteArmor = 13, MeleeArmor = 14, ElementDamage = 15, EliteDamage2 = 16,
			PetDeathsBreath = 17, MoreOrbs = 18, BossDamage = 19, PetSalvage = 20, Dodge = 21, KadalaLegendaries = 22,
			MoreDamage2 = 23, ControlImmunity = 24, Passability = 25;

		public const int Seals = 26, Nodes = 30;
		private const int LastNode = 29;

		/// <summary>A node can be paid for once one of these is unlocked; the last node needs them all.</summary>
		private static readonly int[][] Neighbours =
		{
			new int[0], new[] { 0 }, new[] { 0 }, new[] { 1 }, new[] { 1 }, new[] { 2 }, new[] { 2 }, new[] { 3, 4, 5, 6 },
			new[] { 14 }, new[] { 14 }, new[] { 15 }, new[] { 15 }, new[] { 16 }, new[] { 16 }, new[] { 7 }, new[] { 7 },
			new[] { 7 }, new[] { 23 }, new[] { 23 }, new[] { 24 }, new[] { 24 }, new[] { 25 }, new[] { 25 },
			new[] { 8, 9, 24 }, new[] { 10, 11, 23, 25 }, new[] { 12, 13, 24 }, new[] { 17, 18 }, new[] { 19, 20 },
			new[] { 21, 22 }, Enumerable.Range(1, 28).ToArray()
		};

		// The client's currency numbers (GameBalance.CurrencyType, and 20/21 that it lacks).
		private const int BloodShards = 1, Parts = 3, Dust = 4, DeathsBreath = 6, Souls = 7, Keystones = 20, PrimordialAshes = 21;

		private static readonly Dictionary<int, (Func<GameAccount, int> Get, Action<GameAccount, int> Set)> Currencies = new()
		{
			[BloodShards] = (a => a.BloodShards, (a, v) => a.BloodShards = v),
			[Parts] = Inventory.CraftingCurrencies["Crafting_AssortedParts_01"],
			[Dust] = Inventory.CraftingCurrencies["Crafting_Magic_01"],
			[DeathsBreath] = Inventory.CraftingCurrencies["Crafting_Looted_Reagent_01"],
			[Souls] = Inventory.CraftingCurrencies["Crafting_Legendary_01"],
			[8] = Inventory.CraftingCurrencies["p2_ActBountyReagent_01"],
			[9] = Inventory.CraftingCurrencies["p2_ActBountyReagent_02"],
			[10] = Inventory.CraftingCurrencies["p2_ActBountyReagent_03"],
			[11] = Inventory.CraftingCurrencies["p2_ActBountyReagent_04"],
			[12] = Inventory.CraftingCurrencies["p2_ActBountyReagent_05"],
			[13] = Inventory.CraftingCurrencies["DemonOrgan_Diablo_x1"],
			[14] = Inventory.CraftingCurrencies["DemonOrgan_Ghom_x1"],
			[15] = Inventory.CraftingCurrencies["DemonOrgan_SiegeBreaker_x1"],
			[16] = Inventory.CraftingCurrencies["DemonOrgan_SkeletonKing_x1"],
			[Keystones] = (a => a.BigPortalKey, (a, v) => a.BigPortalKey = v)
			// Primordial Ashes come from salvaging primal items, which this server does not drop: without them the potion
			// powers and the last node stay locked.
		};

		private sealed record Offering((int Currency, int Count)[] Currencies, Func<Player, Item, bool>[] Items);

		private static Offering Cost(params (int, int)[] currencies) => new(currencies, Array.Empty<Func<Player, Item, bool>>());
		private static Offering With(this Offering offering, params Func<Player, Item, bool>[] items) => offering with { Items = items };
		private static (int, int)[] BountyMaterials(int count, params (int, int)[] more) =>
			Enumerable.Range(8, 5).Select(id => (id, count)).Concat(more).ToArray();

		private static Func<Player, Item, bool> Named(params string[] names)
		{
			var set = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
			return (_, item) => set.Contains(item.ItemDefinition.Name);
		}

		private static Func<Player, Item, bool> Ancient(string name) =>
			(_, item) => item.ItemDefinition.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && item.Attributes[GameAttributes.Ancient_Rank] > 0;

		private static readonly string[] ClassSetHelms =
		{
			"Unique_Helm_009_x1", "P69_Unique_Helm_Set_06", "Unique_Helm_Set_14_x1", "Unique_Helm_Set_07_x1", "Unique_Helm_Set_03_p2",
			"Unique_Helm_Set_08_x1", "Unique_Helm_Set_11_x1", "Unique_Helm_Set_01_p3", "P67_Unique_Helm_Set_02", "Unique_SpiritStone_009_x1",
			"P69_Necro_Set_5_Helm", "P6_Necro_Set_1_Helm", "P6_Necro_Set_2_Helm", "P6_Necro_Set_3_Helm", "P6_Necro_Set_4_Helm",
			"Unique_Helm_Set_06_x1", "Unique_Helm_Set_13_x1", "Unique_Helm_Set_02_p2", "P68_Unique_Helm_Set_03", "Unique_Helm_010_x1",
			"Unique_Helm_008_x1", "Unique_Helm_Set_05_x1", "Unique_Helm_Set_15_x1", "Unique_Helm_Set_01_p2", "P68_Unique_Helm_Set_05",
			"Unique_Helm_Set_10_x1", "Unique_Helm_Set_12_x1", "Unique_Helm_Set_01_p1", "Unique_Helm_Set_03_p3", "P67_Unique_Helm_Set_01",
			"Unique_VoodooMask_007_x1", "Unique_Helm_Set_09_x1", "Unique_Helm_Set_16_x1", "Unique_Helm_Set_02_p3", "P68_Unique_Helm_Set_04"
		};

		// The set dungeon pages of the hero's class, all four.
		private static readonly Dictionary<ToonClass, string[]> SetDungeonPages = new()
		{
			[ToonClass.Barbarian] = new[] { "p4_SetDung_Clue_Barb_Kings", "p4_SetDung_Clue_Barb_Might", "p4_SetDung_Clue_Barb_Raekor", "p4_SetDung_Clue_Barb_Wastes" },
			[ToonClass.Crusader] = new[] { "p4_SetDung_Clue_Cru_Akkhan", "p4_SetDung_Clue_Cru_Roland", "p4_SetDung_Clue_Cru_Seeker", "p4_SetDung_Clue_Cru_Thorns" },
			[ToonClass.DemonHunter] = new[] { "p4_SetDung_Clue_DH_Ess", "p4_SetDung_Clue_DH_Mar", "p4_SetDung_Clue_DH_Nat", "p4_SetDung_Clue_DH_Shadows" },
			[ToonClass.Monk] = new[] { "p4_SetDung_Clue_Monk_Innas", "p4_SetDung_Clue_Monk_Storms", "p4_SetDung_Clue_Monk_Sunwuko", "p4_SetDung_Clue_Monk_Uliana" },
			[ToonClass.WitchDoctor] = new[] { "p4_SetDung_Clue_WD_Haunt", "p4_SetDung_Clue_WD_Jade", "p4_SetDung_Clue_WD_Spider", "p4_SetDung_Clue_WD_Tooth" },
			[ToonClass.Wizard] = new[] { "p4_SetDung_Clue_Wiz_Firebird", "p4_SetDung_Clue_Wiz_Opus", "p4_SetDung_Clue_Wiz_Rasha", "p4_SetDung_Clue_Wiz_Vyr" },
			[ToonClass.Necromancer] = new[] { "p6_SetDung_Clue_Necro_Blood", "p6_SetDung_Clue_Necro_Bone", "p6_SetDung_Clue_Necro_Plague", "p6_SetDung_Clue_Necro_Saint" }
		};

		private static Func<Player, Item, bool> ClassPage(int index) => (player, item) =>
			SetDungeonPages.TryGetValue(player.Toon.Class, out var pages) && item.ItemDefinition.Name.Equals(pages[index], StringComparison.OrdinalIgnoreCase);

		// Whisper of Atonement: the item's name carries its rank.
		private static bool IsHighWhisper(Player player, Item item) =>
			item.ItemDefinition.Name.StartsWith("P73_Unique_Gem_", StringComparison.OrdinalIgnoreCase) &&
			int.TryParse(item.ItemDefinition.Name["P73_Unique_Gem_".Length..], out var rank) && rank >= 125;

		// A weapon augmented at Kanai's Cube (Caldesann's Despair).
		private static bool IsAugmentedWeapon(Player player, Item item) => Item.IsWeapon(item.ItemType) &&
			item.Attributes[GameAttributes.Cube_Enchanted_Strength_Item] + item.Attributes[GameAttributes.Cube_Enchanted_Dexterity_Item] +
			item.Attributes[GameAttributes.Cube_Enchanted_Intelligence_Item] + item.Attributes[GameAttributes.Cube_Enchanted_Vitality_Item] > 0;

		/// <summary>What the next seal costs, by the number of seals unlocked.</summary>
		private static readonly Offering[] SealCosts =
		{
			Cost((Parts, 10)),
			Cost((Dust, 15), (Parts, 20)).With(Named(Enumerable.Range(2, 9).Select(n => $"x1_Diamond_{n:00}").ToArray())),
			Cost((Keystones, 1), (DeathsBreath, 10)),
			Cost().With(Named(ClassSetHelms)),
			Cost(BountyMaterials(10, (Souls, 20))),
			Cost((13, 1), (14, 1), (15, 1), (16, 1)),
			Cost().With(Named("Unique_Bracer_103_x1")),
			Cost((Souls, 30)),
			Cost((BloodShards, 1100)),
			Cost((DeathsBreath, 20)).With(Named("x1_Ruby_10"), Named("unique_ring_107_x1")),
			Cost(BountyMaterials(30)).With(Named("x1_Emerald_10")),
			Cost((Keystones, 20)).With(Named("Consumable_Add_Sockets_1")),
			Cost((BloodShards, 1300)),
			Cost().With(Named("SwarmRiftKey")),
			Cost().With(Named("ChallengeRiftRewardBag")),
			Cost((Souls, 250)),
			Cost((BloodShards, 1400)),
			Cost().With(Ancient("x1_Amulet_norm_unique_25")),
			Cost().With(ClassPage(0), ClassPage(1), ClassPage(2), ClassPage(3)),
			Cost(BountyMaterials(50)).With(Ancient("Unique_Ring_004_x1")),
			Cost((Souls, 300), (DeathsBreath, 500)),
			Cost((BloodShards, 1500)),
			Cost().With(IsHighWhisper),
			Cost().With(IsAugmentedWeapon),
			Cost().With(Named("StaffOfCow")),
			Cost((BloodShards, 1600))
		};

		/// <summary>What the next potion power costs, by the number of potion powers unlocked; the last node is free.</summary>
		private static readonly Offering[] PowerCosts = { Cost((PrimordialAshes, 55)), Cost((PrimordialAshes, 110)), Cost((PrimordialAshes, 165)) };

		public static bool Has(Player player, int node) =>
			(player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes] >> node & 1) != 0;

		/// <summary>The unlocked nodes a hero plays with. The borrowed hero of a Challenge Rift has none.</summary>
		public static void Load(Player player) =>
			player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes] = player.PlaysChallengeHero ? 0 : player.Toon.GameAccount.AltarNodes;

		private static bool CanUnlock(int unlocked, int node)
		{
			bool Open(int n) => (unlocked >> n & 1) != 0;
			return node is >= 0 and < Nodes && !Open(node) && (node == 0 ||
				(node == LastNode ? Neighbours[node].All(Open) : Neighbours[node].Any(Open)));
		}

		private static Offering NextOffering(int unlocked, int node)
		{
			if (node < Seals) return SealCosts[BitOperations.PopCount((uint)unlocked & (1u << Seals) - 1)];
			return node < LastNode ? PowerCosts[BitOperations.PopCount((uint)unlocked >> Seals)] : Cost();
		}

		/// <summary>
		/// The altar window's Sacrifice button. Everything is checked before anything is taken; the items come from the
		/// backpack, the one the player picked in the window first. The client greys the button out on its own.
		/// </summary>
		public static void Unlock(Player player, ActivateNodeMessage message)
		{
			// The window waits for this answer: the node's bit in it says whether the payment went through.
			void Answer() => player.InGameClient.SendMessage(new DWordDataMessage((int)Opcodes.AltarNodesMessage)
				{ Field0 = player.Attributes[GameAttributes.Heros_Unlocked_Dark_Alchemy_Nodes] });
			void Refuse(string why)
			{
				Logger.Debug("Altar of Rites: {0} cannot unlock node {1}: {2}.", player.Toon?.Name, message.Node, why);
				Answer();
			}

			if (player.PlaysChallengeHero) { Refuse("a Challenge Rift's hero"); return; }
			if (!player.GetActorsInRange<DarkAlchemyAltar>(50f).Any()) { Refuse("no altar near"); return; }
			var account = player.Toon.GameAccount;
			var unlocked = account.AltarNodes;
			if (!CanUnlock(unlocked, message.Node)) { Refuse("not its turn"); return; }

			var offering = NextOffering(unlocked, message.Node);
			if (offering.Currencies.Any(c => !Currencies.TryGetValue(c.Currency, out var currency) || currency.Get(account) < c.Count))
			{
				Refuse("not enough materials");
				return;
			}
			var picked = message.ItemID == -1 ? null : player.Inventory.GetItemByDynId(player, (uint)message.ItemID);
			var sacrifice = new List<Item>();
			foreach (var wanted in offering.Items)
			{
				var item = player.Inventory.GetBackPackItems().Where(i => !sacrifice.Contains(i) && wanted(player, i))
					.OrderByDescending(i => i == picked).ThenBy(i => i.ItemLevel).FirstOrDefault();
				if (item == null) { Refuse("an item is missing"); return; }
				sacrifice.Add(item);
			}

			foreach (var (id, count) in offering.Currencies) Currencies[id].Set(account, Currencies[id].Get(account) - count);
			foreach (var item in sacrifice)
				if (item.Attributes[GameAttributes.ItemStackQuantityLo] > 1) player.Inventory.GrabSomeItems(item.GBHandle.GBID, 1);
				else player.Inventory.DestroyInventoryItem(item);
			account.AltarNodes = unlocked | 1 << message.Node;
			player.Inventory.UpdateCurrencies();

			Load(player);
			player.RefreshAttributes();
			Answer();
			Logger.Info("{0} unlocks node {1} of the Altar of Rites.", player.Toon.Name, message.Node);
		}

		private static int PowerOf(int node) => node == 0 ? 488006 : 488010 + node;

		/// <summary>The seals that are plain character attributes. Runs last, after gear, skills and Paragon.</summary>
		public static void Apply(Player player)
		{
			var a = player.Attributes;
			void Reduce(GameAttributeF attribute) => a[attribute] = 1f - (1f - a[attribute]) * 0.95f;

			for (var node = 0; node < Seals; node++)
				if (Has(player, node)) a[GameAttributes.Item_Power_Passive, PowerOf(node)] = 1;
			if (Has(player, Damage)) a[GameAttributes.Damage_Weapon_Min, 0] += 100;
			if (Has(player, MissileArmor)) Reduce(GameAttributes.Damage_Percent_Reduction_From_Ranged);
			if (Has(player, MeleeArmor)) Reduce(GameAttributes.Damage_Percent_Reduction_From_Melee);
			a[GameAttributes.Damage_Percent_Reduction_From_Elites] = player.Inventory.GetItemBonus(GameAttributes.Damage_Percent_Reduction_From_Elites);
			if (Has(player, EliteArmor)) Reduce(GameAttributes.Damage_Percent_Reduction_From_Elites);
			if (Has(player, Dodge)) Reduce(GameAttributes.Dodge_Chance_Bonus);
			if (Has(player, MoveSpeed)) a[GameAttributes.Movement_Scalar_Uncapped_Bonus] += 0.1f;
			if (Has(player, EliteDamage)) a[GameAttributes.Damage_Percent_Bonus_Vs_Elites] += 0.05f;
			if (Has(player, EliteDamage2)) a[GameAttributes.Damage_Percent_Bonus_Vs_Elites] += 0.05f;
			if (Has(player, ElementDamage))
			{
				var best = DamageType.AllTypes.Select(type => type.AttributeKey).MaxBy(type => a[GameAttributes.Damage_Dealt_Percent_Bonus, type]);
				a[GameAttributes.Damage_Dealt_Percent_Bonus, best] += 0.05f;
			}
			if (Has(player, ControlImmunity))
				foreach (var immunity in new[] { GameAttributes.Stun_Immune, GameAttributes.Freeze_Immune, GameAttributes.Fear_Immune, GameAttributes.Root_Immune,
					         GameAttributes.Slowdown_Immune, GameAttributes.Immune_To_Blind, GameAttributes.Immune_To_Charm, GameAttributes.Immune_To_Knockback })
					a[immunity] = true;
			RestorePassability(player);
		}

		/// <summary>Walking through monsters, also after a skill that granted it for a while ends.</summary>
		public static void RestorePassability(Player player)
		{
			if (Has(player, Passability)) player.Attributes[GameAttributes.Walk_Passability_Power_SNO] = PowerOf(Passability);
		}

		/// <summary>The seals' general and boss damage.</summary>
		public static float DamageFactor(Player player, bool boss) => 1f + 0.05f *
			((Has(player, MoreDamage) ? 1 : 0) + (Has(player, MoreDamage2) ? 1 : 0) + (boss && Has(player, BossDamage) ? 1 : 0));

		/// <summary>What a critical hit returns to the hero's primary resource.</summary>
		public static float ResourceOnCrit(Player player) => !Has(player, CritResource) ? 0 : player.Toon.Class switch
		{
			ToonClass.WitchDoctor => 15,
			ToonClass.Wizard or ToonClass.Barbarian => 3,
			_ => 5
		};

		private const float PickupRange = 60f;

		/// <summary>
		/// Adds what the seals pick up from further away than the hero's own reach: rift progress orbs, and, with a pet
		/// along, Death's Breath. The pet also salvages the common, magic and rare gear that dropped for the hero (what a
		/// player put down is in nobody's GroundItems).
		/// </summary>
		public static void AddDistantPickups(Player player, List<Item> near)
		{
			var orbs = Has(player, OrbPickup);
			var pet = (Has(player, PetDeathsBreath) || Has(player, PetSalvage)) &&
				player.Followers.Keys.Select(id => player.World.GetActorByGlobalId(id)).OfType<CosmeticPet>().Any();
			if (!orbs && !pet) return;
			foreach (var item in player.GetItemsInRange(PickupRange))
			{
				var name = item.ItemDefinition.Name;
				if (orbs && name is ("p1_normal_rifts_Orb" or "p1_tiered_rifts_Orb") ||
				    pet && Has(player, PetDeathsBreath) && name == "Crafting_Looted_Reagent_01" && player.GroundItems.ContainsKey(item.GlobalID))
				{
					if (!near.Contains(item)) near.Add(item);
				}
				else if (pet && Has(player, PetSalvage) && player.GroundItems.ContainsKey(item.GlobalID) && item.Attributes[GameAttributes.Item_Quality_Level] < 9 &&
				         (Item.IsWeapon(item.ItemType) || Item.IsArmor(item.ItemType) || Item.IsAccessory(item.ItemType)))
				{
					near.Remove(item);
					player.GroundItems.Remove(item.GlobalID);
					player.Inventory.SalvageOnGround(item);
				}
			}
		}

		/// <summary>A second bounty cache like the one the hero just earned.</summary>
		public static void GiveExtraCache(Player player, Item cache)
		{
			if (!Has(player, MoreCaches)) return;
			var second = ItemGenerator.Cook(player, cache.ItemDefinition.Name);
			second.Attributes[GameAttributes.Act] = cache.Attributes[GameAttributes.Act];
			second.Attributes[GameAttributes.Item_Quality_Level] = cache.Attributes[GameAttributes.Item_Quality_Level];
			second.Attributes[GameAttributes.IsCrafted] = true;
			player.Inventory.PickUp(second);
		}

		/// <summary>Where the altar stands in New Tristram, from the scene of the season that brought it.</summary>
		public static void Place(MapSystem.World hub)
		{
			var scene = hub.Scenes.Values.FirstOrDefault(s => s.SceneSNO.Name.Equals("trOut_Tristram_E09_S15", StringComparison.OrdinalIgnoreCase));
			if (scene == null || hub.GetActorBySNO(ActorSno._p75_darkalchemy_gizmo_altar) != null) return;
			var altar = ActorFactory.Create(hub, ActorSno._p75_darkalchemy_gizmo_altar, new Core.Types.TagMap.TagMap());
			altar.Scale = 1.0145f;
			altar.SetFacingRotation(2f * MathF.Atan2(-0.593647f, 0.8047256f));
			altar.EnterWorld(scene.Position + new Vector3D(103.333f, 184.356f, 23.7259f));
		}
	}
}
