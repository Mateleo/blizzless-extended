using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;

using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem
{
	public static class ItemGenerator
	{
		private static readonly Logger Logger = LogManager.CreateLogger(nameof(ItemGenerator));

		public static readonly ConcurrentDictionary<int, ItemTable> Items = new();

		public static readonly ConcurrentDictionary<int, ItemTable> AllowedItems = new();

		public static readonly ConcurrentDictionary<int, ItemTable> AllowedUniqueItems = new();

		private static readonly ConcurrentDictionary<int, int> DataLevels = new();

		private static readonly ConcurrentDictionary<int, RecipeTable> Recipes = new();

		private static readonly ConcurrentDictionary<int, ItemTable> Lore = new();
		private static readonly List<SocketedEffectTable> GemEffects = new();
		private static readonly List<ParagonBonusesTable> ParagonBonuses = new();
		private static readonly List<SetItemBonusTable> ItemSetsEffects = new();
		private static readonly ConcurrentDictionary<int, Type> GBIDHandlers = new();
		private static readonly ConcurrentDictionary<int, Type> TypeHandlers = new();
		private static readonly HashSet<int> AllowedItemTypes = new();
		private static readonly HashSet<int> CraftOnlyItems = new();

		private static readonly int HashBook = StringHashHelper.HashItemName("Book");
		private static readonly int HashTreasureBag = StringHashHelper.HashItemName("TreasureBag");
		private static readonly int HashJournal = StringHashHelper.HashItemName("Journal");
		private static readonly int HashScroll = StringHashHelper.HashItemName("Scroll");
		private static readonly int HashUtility = StringHashHelper.HashItemName("Utility");
		private static readonly int HashUnknown = StringHashHelper.HashItemName("Unknown");
		private static readonly int HashDye = StringHashHelper.HashItemName("Dye");
		private static readonly int HashShard = StringHashHelper.HashItemName("Shard");
		private static readonly int HashGreaterShard = StringHashHelper.HashItemName("GreaterShard");
		private static readonly int HashHealthPotion = StringHashHelper.HashItemName("HealthPotion");
		private static readonly HashSet<int> SoulShardTypes = new() { StringHashHelper.HashItemName("PrimeSoulShard"), StringHashHelper.HashItemName("LesserSoulShard") };

		public static int TotalItems
		{
			get { return Items.Count; }
		}

		public static List<int> Tutorials = new();
		public static Dictionary<int, Quest> Bounties = new();

		static ItemGenerator()
		{
			Player.GeneratePLB();
			Parallel.ForEach(MPQStorage.Data.Assets[SNOGroup.GameBalance].Values, asset => _ = asset.Data);
			Logger.Info("Loading $[underline]$Recipes$[/]$...");
			Logger.Info("Loading $[underline]$Items$[/]$...");
			LoadRecipes();
			LoadItems();
			AddCurrentLegendaries();
			Logger.Info("Loading $[underline]$Paragons$[/]$...");
			LoadParagonBonuses();
			Logger.Info("Loading $[underline]$Tutorials$[/]$...");
			Tutorials = MPQStorage.Data.Assets[SNOGroup.Tutorial].Keys.OrderBy(i => i).ToList();
			Logger.Info("Loading $[underline]$Bonuses$[/]$...");
			LoadItemSetBonuses();
			LoadGemBonuses();
			Logger.Info("Loading $[underline]$Handlers$[/]$...");
			LoadHandlers();
			Logger.Info("Loading $[underline]$Lore$[/]$...");
			LoadLore();
			Logger.Info("Loading $[underline]$Bounties$[/]$...");
			LoadBounties();

			Logger.Info("Loading $[underline]$Worlds$[/]$...");
			Scene.PreCacheMarkers();

			SetAllowedTypes();
			StringPool.Clear();
			System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
			GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
			System.Threading.Thread.CurrentThread.Name = "ItemGenerator";
		}

		#region loading generator

		private static void LoadBounties()
		{
			Parallel.ForEach(MPQStorage.Data.Assets[SNOGroup.Quest].Values, asset => _ = asset.Data);
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.Quest].Values)
			{
				Quest data = asset.Data as Quest;
				if (data != null && data.QuestType == QuestType.Bounty)
				{
					if (data.BountyData0.ActData == BountyData.ActT.Invalid)
					{
						if (asset.Name.Contains("_A1_"))
							data.BountyData0.ActData = BountyData.ActT.A1;
						if (asset.Name.Contains("_A2_"))
							data.BountyData0.ActData = BountyData.ActT.A2;
						if (asset.Name.Contains("_A3_"))
							data.BountyData0.ActData = BountyData.ActT.A3;
						if (asset.Name.Contains("_A4_"))
							data.BountyData0.ActData = BountyData.ActT.A4;
						if (asset.Name.Contains("_A5_"))
							data.BountyData0.ActData = BountyData.ActT.A5;
					}

					if (data.BountyData0.Type != BountyData.BountyType.CompleteEvent && data.QuestSteps
						    .SelectMany(s => s.StepObjectiveSets).SelectMany(s => s.StepObjectives).Any(o =>
							    o.ObjectiveType == QuestStepObjectiveType.CompleteQuest))
						data.BountyData0.Type = BountyData.BountyType.CompleteEvent;
					if (data.BountyData0.Type == BountyData.BountyType.KillUnique && data.QuestSteps
						    .SelectMany(s => s.StepObjectiveSets).SelectMany(s => s.StepObjectives)
						    .Any(o => o.ObjectiveType == QuestStepObjectiveType.KillAll))
						data.BountyData0.Type = BountyData.BountyType.ClearDungeon;
					if (data.BountyData0.Type == BountyData.BountyType.KillUnique && !data.QuestSteps
						    .SelectMany(s => s.StepObjectiveSets).SelectMany(s => s.StepObjectives)
						    .Any(o => o.ObjectiveType == QuestStepObjectiveType.KillAny))
						continue;
					if (data.BountyData0.Type == BountyData.BountyType.KillUnique && data.QuestSteps
						    .SelectMany(s => s.StepObjectiveSets).SelectMany(s => s.StepObjectives)
						    .Where(o => o.ObjectiveType == QuestStepObjectiveType.KillMonster).Count() > 1)
						continue;

					Bounties.Add(data.Header.SNOId, data);
				}
			}
		}

		private static void LoadHandlers()
		{
			foreach (var type in Assembly.GetExecutingAssembly().GetTypes())
			{
				if (!type.IsSubclassOf(typeof(Item))) continue;

				var attributes = (HandledItemAttribute[])type.GetCustomAttributes(typeof(HandledItemAttribute), true);
				if (attributes.Length != 0)
				{
					foreach (var name in attributes.First().Names)
					{
						GBIDHandlers.TryAdd(StringHashHelper.HashItemName(name), type);
					}
				}

				var typeAttributes =
					(HandledTypeAttribute[])type.GetCustomAttributes(typeof(HandledTypeAttribute), true);
				if (typeAttributes.Length != 0)
				{
					foreach (var typeName in typeAttributes.First().Types)
					{
						TypeHandlers.TryAdd(StringHashHelper.HashItemName(typeName), type);
					}
				}
			}
		}

		private static void AddCurrentLegendaries()
		{
			int armor = 0, weapons = 0;
			var noStats = new List<string>();
			var statsByActorAndType = new Dictionary<(int SNOActor, int ItemTypesGBID), List<ItemTable>>();
			var tableOrder = new Dictionary<int, int>();
			foreach (var d in Items.Values)
				tableOrder[d.Hash] = tableOrder.Count;
			foreach (var d in Items.Values)
			{
				if (!UniqueItems.UniqueItemStats.ContainsKey(d.Hash)) continue;
				var key = (d.SNOActor, d.ItemTypesGBID);
				if (!statsByActorAndType.TryGetValue(key, out var list))
					statsByActorAndType[key] = list = new List<ItemTable>();
				list.Add(d);
			}
			foreach (var definition in Items.Values.Where(d => DropWeight(d) > 0 && !UniqueItems.UniqueItemStats.ContainsKey(d.Hash)).ToList())
			{
				var type = ItemGroup.FromHash(definition.ItemTypesGBID);
				if (type == null)
					continue;
				if (Item.IsWeapon(type))
				{
					ItemTable older = null;
					if (statsByActorAndType.TryGetValue((definition.SNOActor, definition.ItemTypesGBID), out var candidates))
					{
						older = candidates[0];
						for (int i = 0; i < candidates.Count; i++)
						{
							if (candidates[i].ItemLevel == definition.ItemLevel)
							{
								older = candidates[i];
								break;
							}
						}
					}
					if (older == null)
					{
						var src = FindBaseWeaponForEthereal(definition, Math.Max(definition.ItemLevel, 70));
						if (src != null)
						{
							UniqueItems.UniqueItemStats[definition.Hash] = new UniqueItems.UniqueItemLayout
							{
								Armor = new List<float> { 0f },
								WeaponDamageMin = new List<float> { src.WeaponDamageMin },
								WeaponDamageMax = new List<float> { src.WeaponDamageMin + src.WeaponDamageDelta },
								// UniqueItemLayout.DPS stores AttacksPerSecond in DiIiS.
								DPS = new List<float> { src.AttacksPerSecond > 0f ? src.AttacksPerSecond : 1.0f }
							};
							weapons++;
							continue;
						}
						noStats.Add(definition.Name);
						continue;
					}
					UniqueItems.UniqueItemStats[definition.Hash] = UniqueItems.UniqueItemStats[older.Hash];
					var key = (definition.SNOActor, definition.ItemTypesGBID);
					if (!statsByActorAndType.TryGetValue(key, out var list))
						statsByActorAndType[key] = list = new List<ItemTable>();
					var at = list.FindIndex(c => tableOrder[c.Hash] > tableOrder[definition.Hash]);
					list.Insert(at < 0 ? list.Count : at, definition);
					weapons++;
				}
				else if (Item.IsArmor(type) || Item.IsOffhand(type) || Item.IsAccessory(type) ||
				         (definition.Flags & SeasonThemeItemFlag) != 0 ||
				         definition.Hash == 1844495708) // Consumable_Add_Sockets_1 (Ramaladni's Gift)
				{
					UniqueItems.UniqueItemStats[definition.Hash] = new UniqueItems.UniqueItemLayout
					{
						Armor = Items.TryGetValue(definition.SNOBaseItem, out var baseItem) && baseItem.Armor > 0
							? new List<float> { baseItem.Armor, baseItem.Armor + baseItem.ArmorDelta }
							: new List<float> { 0f },
						DPS = new List<float> { 0f },
						WeaponDamageMin = new List<float> { 0f },
						WeaponDamageMax = new List<float> { 0f }
					};
					armor++;
				}
			}
			Logger.Info("Legendaries: {0} given their base item's armor, {1} weapons an older version's stats. No stats, so they don't drop: {2}.",
				armor, weapons, string.Join(", ", noStats));
		}

		private static void LoadItems()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.Items)
				{
					foreach (var itemDefinition in data.Item)
					{
						Items.TryAdd(itemDefinition.Hash, itemDefinition);
						DataLevels.TryAdd(itemDefinition.Hash, itemDefinition.ItemLevel);

						var name = itemDefinition.Name;
						var lower = name.ToLowerInvariant();

						if (name.EndsWith("_104", StringComparison.Ordinal))
						{
							int digits = 0;
							for (int c = 0; c < name.Length; c++)
								if (char.IsDigit(name[c])) digits++;
							if (digits > 4)
								ObsoleteItems.Add(itemDefinition.Hash);
						}

						if (name.EndsWith("_1xx", StringComparison.Ordinal))
						{
							ObsoleteItems.Add(itemDefinition.Hash);
						}

						bool isUnique = lower.Contains("unique", StringComparison.Ordinal);
						if (isUnique && !name.EndsWith("_x1", StringComparison.Ordinal) &&
						    !name.EndsWith("_104", StringComparison.Ordinal) && !name.EndsWith("_1xx", StringComparison.Ordinal))
						{
							ObsoleteItems.Add(itemDefinition.Hash);
						}

						if (
							itemDefinition.SNOActor != 4812
							&& !(lower.Contains("stone", StringComparison.Ordinal) &&
							     !lower.Contains("spiritstone", StringComparison.Ordinal))
							&& !lower.StartsWith("ph_", StringComparison.Ordinal)
							&& !(lower.Contains("talisman", StringComparison.Ordinal) && !lower.StartsWith("necromancertalisman", StringComparison.Ordinal))
							&& !lower.Contains("console", StringComparison.Ordinal)
							&& !lower.Contains("scroll", StringComparison.Ordinal)
							&& !lower.Contains("powerpotion", StringComparison.Ordinal)
							&& !lower.Contains("cow", StringComparison.Ordinal)
							&& !lower.Contains("wings", StringComparison.Ordinal)
							&& !lower.Contains("wodflag", StringComparison.Ordinal)
							&& !lower.Contains("ptr", StringComparison.Ordinal)
							&& !lower.Contains("crafting", StringComparison.Ordinal)
							&& !lower.Contains("nephalemcube", StringComparison.Ordinal)
							&& !lower.Contains("oftheancients", StringComparison.Ordinal)
							&& !lower.Contains("giyuasfang", StringComparison.Ordinal)
							&& !lower.Contains("thortest", StringComparison.Ordinal)
							&& !lower.Contains("promo", StringComparison.Ordinal)
							&& !lower.Contains("shadowclone", StringComparison.Ordinal)
							&& !(isUnique && CraftOnlyItems.Contains(itemDefinition.Hash))
							&& itemDefinition.ItemTypesGBID != HashBook
							&& itemDefinition.ItemTypesGBID != HashTreasureBag
							&& itemDefinition.ItemTypesGBID != HashJournal
							&& itemDefinition.ItemTypesGBID != HashScroll
							&& itemDefinition.ItemTypesGBID != HashUtility
							&& itemDefinition.ItemTypesGBID != HashUnknown
							&& itemDefinition.ItemTypesGBID != HashDye
							&& itemDefinition.ItemTypesGBID != HashShard
							&& itemDefinition.ItemTypesGBID != HashGreaterShard
							&& itemDefinition.ItemTypesGBID != HashHealthPotion
						)
						{
							if (!IsBuggedItem(itemDefinition))
							{
								if (lower.Contains("_set_", StringComparison.Ordinal) ||
								    isUnique ||
								    (lower.StartsWith("p71_ethereal_", StringComparison.Ordinal) && !lower.Contains("promo", StringComparison.Ordinal))
								   )
								{
									AllowedUniqueItems.TryAdd(itemDefinition.Hash, itemDefinition);
									AllowedItems.TryAdd(itemDefinition.Hash, itemDefinition);
								}
								else
									AllowedItems.TryAdd(itemDefinition.Hash, itemDefinition);

							}
						}

					}
				}
			}
		}

		private static bool IsBuggedItem(ItemTable definition)
		{
			switch (definition.Name)
			{
				case "Unique_Axe_1H_101_x1":
				case "Unique_Axe_1H_102_x1":
				case "Unique_Axe_2H_101_x1":
				case "Unique_Axe_2H_102_x1":
				case "Unique_Axe_2H_103_x1":
				case "Unique_Axe_2H_104_x1":
				case "Unique_BarbBelt_102_x1":
				case "Unique_BarbBelt_103_x1":
				case "Unique_BarbBelt_104_x1":
				case "Unique_BarbBelt_105_x1":
				case "Unique_Belt_103_x1":
				case "Unique_Boots_102_x1":
				case "Unique_Boots_103_x1":
				case "Unique_Bow_102_x1":
				case "Unique_Bow_103_x1":
				case "Unique_Bow_104_x1":
				case "Unique_Bracer_105_x1":
				case "Unique_Bracer_108_x1":
				case "Unique_Cloak_102_x1":
				case "Unique_CruShield_104_x1":
				case "Unique_CruShield_108_x1":
				case "Unique_Dagger_101_x1":
				case "Unique_Dagger_102_x1":
				case "Unique_Dagger_103_x1":
				case "Unique_Fist_102_x1":
				case "Unique_Gloves_103_x1":
				case "Unique_HandXBow_102_x1":
				case "Unique_Helm_103_x1":
				case "Unique_Mace_1H_101_x1":
				case "Unique_Mace_2H_104_x1":
				case "Unique_Mighty_1H_101_x1":
				case "Unique_Mighty_1H_102_x1":
				case "Unique_Mighty_1H_103_x1":
				case "Unique_Mighty_1H_104_x1":
				case "Unique_Pants_102_x1":
				case "Unique_Polearm_102_x1":
				case "Unique_Shield_103_x1":
				case "Unique_Shield_104_x1":
				case "Unique_Shield_105_x1":
				case "Unique_Shield_106_x1":
				case "Unique_Shield_107_x1":
				case "Unique_Shoulder_103_x1":
				case "Unique_Spear_102_x1":
				case "Unique_Staff_104_x1":
				case "Unique_Sword_1H_105_x1":
				case "Unique_Sword_1H_106_x1":
				case "Unique_Sword_1H_107_x1":
				case "Unique_Sword_1H_108_x1":
				case "Unique_Sword_1H_110_x1":
				case "Unique_Sword_1H_112_x1":
				case "Unique_Sword_2H_103_x1":
				case "Unique_Amulet_105_x1":
				case "Unique_Amulet_106_x1":
				case "Unique_Ring_105_x1":
				case "Unique_Ring_107_x1":
				case "Unique_Ring_108_x1":
				case "Unique_Ring_109_x1":
				case "Unique_Mojo_101_x1":
				case "Unique_Mojo_104_x1":
				case "Unique_Quiver_104_x1":
					return true;
			}

			return false;
		}

		private static void LoadQuests()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.Quest].Values)
			{
				Quest data = asset.Data as Quest;
				if (data != null)
				{
					Logger.Info("-------------");
					Logger.Info("Quest: [{0}] {1}", data.Header.SNOId, asset.Name);
					Logger.Info("Type: {0}", data.QuestType);
					Logger.Info("NumberOfSteps: {0}, NumberOfCompletionSteps: {1}", data.NumberOfSteps,
						data.NumberOfCompletionSteps);
					foreach (var step in data.QuestSteps)
					{
						int nextID = step.StepObjectiveSets.Any()
							? step.StepObjectiveSets.First().FollowUpStepID
							: -1;
						Logger.Info("Step [{0}] {1} -> {2}", step.ID, step.Name, nextID);
						foreach (var objSet in step.StepObjectiveSets)
						foreach (var obj in objSet.StepObjectives)
							Logger.Info("objective type {0}, I0 {1}, I2 {2}, Target {3}, Sno1 {4}, Sno2 {5}",
								obj.ObjectiveType, obj.I0, obj.I2, obj.CounterTarget, obj.SNOName1, obj.SNOName2);
					}
				}
			}
		}

		private static void LoadRecipes()
		{
			var recipeAssets = MPQStorage.Data.Assets[SNOGroup.Recipe];
			var recipeToLoad = new List<Asset>();
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.Recipes)
				{
					foreach (var recipeDefinition in data.Recipes)
					{
						Recipes.TryAdd(recipeDefinition.Hash, recipeDefinition);
						if (recipeDefinition.SNORecipe > 0 && recipeAssets.TryGetValue(recipeDefinition.SNORecipe, out var recAsset))
							recipeToLoad.Add(recAsset);
					}
				}
			}
			Parallel.ForEach(recipeToLoad, recAsset => _ = recAsset.Data);
			foreach (var recAsset in recipeToLoad)
			{
				var reward = (recAsset.Data as Recipe).ItemSpecifierData.ItemGBId;
				CraftOnlyItems.Add(reward);
			}
		}

		private static void LoadGemBonuses()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.SocketedEffects)
				{
					foreach (var gemBonusDefinition in data.SocketedEffects)
					{
						GemEffects.Add(gemBonusDefinition);
					}
				}
			}
		}

		private static void LoadParagonBonuses()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.ParagonBonuses)
				{
					foreach (var paragonBonusDefinition in data.ParagonBonusesTables)
					{
						ParagonBonuses.Add(paragonBonusDefinition);
					}
				}
			}
		}

		private static void LoadItemSetBonuses()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.SetItemBonuses)
				{
					foreach (var itemSetBonusDefinition in data.SetItemBonus)
					{
						ItemSetsEffects.Add(itemSetBonusDefinition);
					}
				}
			}
		}

		private static void LoadLore()
		{
			var firstItemByActor = new Dictionary<int, ItemTable>();
			foreach (var kv in Items)
			{
				firstItemByActor.TryAdd(kv.Value.SNOActor, kv.Value);
			}

			var actorAssets = MPQStorage.Data.Assets[SNOGroup.Actor];
			var candidateAssets = new List<Asset>(firstItemByActor.Count);
			foreach (var asset in actorAssets.Values)
			{
				if (firstItemByActor.ContainsKey(asset.SNOId))
					candidateAssets.Add(asset);
			}

			Parallel.ForEach(candidateAssets, asset => _ = asset.Data);

			foreach (var asset in candidateAssets)
			{
				ActorData data = asset.Data as ActorData;
				if (data != null && data.TagMap.ContainsKey(ActorKeys.Lore))
				{
					int loreId = data.TagMap[ActorKeys.Lore].Id;
					if (Lore.ContainsKey(loreId)) continue;
					if (!firstItemByActor.TryGetValue(data.Header.SNOId, out var item)) continue;
					Lore.TryAdd(loreId, item);
				}
			}
		}

		private static void LoadPowers()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.Power].Values)
			{
				Power data = asset.Data as Power;
				Logger.Info("{0} => array(\"name\" => \"{1}\", \"desc\" => \"{2}\"),", data.Header.SNOId, asset.Name,
					data.LuaName);
			}

		}

		private static void LoadAffixes()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.Heros)
				{
					Logger.Info("---------------------------------------------------------");
					Logger.Info("asset name: {0}", asset.Name);
					Logger.Info("SNOID: {0}", data.Header.SNOId);
				}
			}
		}

		private static void LoadConversations()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.Conversation].Values)
			{
				DiIiS_NA.Core.MPQ.FileFormats.Conversation data =
					asset.Data as DiIiS_NA.Core.MPQ.FileFormats.Conversation;
			}
		}

		private static void SetAllowedTypes()
		{
			foreach (int hash in ItemGroup.SubTypesToHashList("Weapon"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("Armor"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("Offhand"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("Jewelry"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("Utility"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("CraftingPlan"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in ItemGroup.SubTypesToHashList("Jewel"))
				AllowedItemTypes.Add(hash);
			foreach (int hash in TypeHandlers.Keys)
			{
				if (AllowedItemTypes.Contains(hash))
				{
					continue;
				}

				foreach (int subhash in ItemGroup.SubTypesToHashList(ItemGroup.FromHash(hash).Name))
				{
					if (AllowedItemTypes.Contains(subhash))
					{
						continue;
					}

					AllowedItemTypes.Add(subhash);
				}
			}

		}

		#endregion

		#region generating items

		public static Item GenerateRandom(ActorSystem.Actor owner)
		{
			var itemDefinition = GetRandom(Items.Values
				.Where(def => def.ItemLevel == owner.Attributes[GameAttributes.Level]).ToList());
			return CreateItem(owner, itemDefinition);
		}

		public static Item GenerateLegOrSetRandom(ActorSystem.Actor owner)
		{
			var itemDefinition = GetLegOrSetRandom(AllowedUniqueItems.Values
				.Where(def => def.ItemLevel == owner.Attributes[GameAttributes.Level]).ToList());
			return CreateItem(owner, itemDefinition);
		}

		public static List<int> ObsoleteItems = new();

		private const ItemFlags AnyClass = ItemFlags.Barbarian | ItemFlags.Wizard | ItemFlags.WitchDoctor | ItemFlags.DemonHunter |
			ItemFlags.Monk | ItemFlags.Crusader | ItemFlags.Necromancer;

		private static readonly ToonClass[] DropTableClasses =
		{
			ToonClass.DemonHunter, ToonClass.Barbarian, ToonClass.Wizard, ToonClass.WitchDoctor, ToonClass.Monk,
			ToonClass.Crusader, ToonClass.Necromancer
		};

		private const int TormentOnlyItemFlag = 0x100000;
		private const int HardcoreOnlyItemFlag = 0x40000;

		private const int SeasonThemeItemFlag = 0x4000000;

		private const int CosmeticItemFlag = 0x800000;

		internal static int DropWeight(ItemTable definition) => definition.Massive0[0];

		private static bool DropsFor(ItemTable definition, ToonClass toonClass) =>
			toonClass == ToonClass.Unknown || definition.Massive0[1 + Array.IndexOf(DropTableClasses, toonClass)] != 0;

		private static ItemTable PickByDropWeight(List<ItemTable> pool)
		{
			var roll = RandomHelper.Next(pool.Sum(DropWeight));
			return pool.FirstOrDefault(definition => (roll -= DropWeight(definition)) < 0);
		}

		public static Item GenerateRandomEquip(ActorSystem.Actor owner, int level, int minQuality = 1,
			int maxQuality = -1, ItemTypeTable type = null, ToonClass ownerClass = ToonClass.Unknown,
			bool crafted = false, bool canBeUnidentified = true, bool torment = true)
		{
			if (level < 0) level = owner.Attributes[GameAttributes.Level];
			int quality = minQuality;
			if (maxQuality > -1)
				quality = RandomHelper.Next(minQuality, maxQuality);

			if (quality > 8)
				return CreateLegendary(owner, PickByDropWeight(LegendaryPool(level, type, ownerClass, (owner as Player)?.Toon.IsHardcore ?? false, torment: torment)),
					level, ownerClass, quality, crafted, canBeUnidentified, torment);

			var minLevel = level >= 70 ? 70 : Math.Max(Math.Min(level - 3, 60), 1);
			var maxLevel = Math.Min(level + 3, 73);
			var pool = EquipPool(minLevel, maxLevel, type, quality, ownerClass);
			while (pool.Count == 0 && maxLevel < 73)
			{
				maxLevel = Math.Min(maxLevel + 3, 73);
				pool = EquipPool(minLevel, maxLevel, type, quality, ownerClass);
			}
			var itemDefinition = pool.Count == 0 ? null : pool.PickRandom();

			return CreateItemForClass(owner, itemDefinition, ownerClass, quality, crafted, canBeUnidentified);
		}

		private static List<ItemTable> EquipPool(int minLevel, int maxLevel, ItemTypeTable type, int quality, ToonClass ownerClass)
		{
			return EquipPools.GetOrAdd((minLevel, maxLevel, type?.Hash, quality > 2, ownerClass), _ => FilterRandomPool(AllowedItems.Values
					.Where(def =>
						def.ItemLevel >= minLevel
						&& def.ItemLevel <= maxLevel

						&& !ObsoleteItems.Contains(def.Hash)
						&& (type == null || ItemGroup.HierarchyToHashList(ItemGroup.FromHash(def.ItemTypesGBID)).Contains(type.Hash))
						&& (quality > 2 || !ItemGroup.HierarchyToHashList(ItemGroup.FromHash(def.ItemTypesGBID)).Contains(-740765630))
						&& (ownerClass == ToonClass.Unknown || (ownerClass switch
						{
							ToonClass.Barbarian => ItemGroup.FromHash(def.ItemTypesGBID).Usable.HasFlag(ItemFlags.Barbarian),
							ToonClass.Crusader => ItemGroup.FromHash(def.ItemTypesGBID).Usable.HasFlag(ItemFlags.Crusader),
							ToonClass.Monk => ItemGroup.FromHash(def.ItemTypesGBID).Usable.HasFlag(ItemFlags.Monk),
							ToonClass.Wizard => ItemGroup.FromHash(def.ItemTypesGBID).Usable.HasFlag(ItemFlags.Wizard),
							ToonClass.DemonHunter => ItemGroup.FromHash(def.ItemTypesGBID).Usable
								.HasFlag(ItemFlags.DemonHunter),
							ToonClass.Necromancer => ItemGroup.FromHash(def.ItemTypesGBID).Usable
								.HasFlag(ItemFlags.Necromancer),
							ToonClass.WitchDoctor => ItemGroup.FromHash(def.ItemTypesGBID).Usable
								.HasFlag(ItemFlags.WitchDoctor),
							_ => true
						}))
					).ToList()
				, false
			));
		}

		private static Item CreateLegendary(ActorSystem.Actor owner, ItemTable legaDefinition, int level, ToonClass ownerClass,
			int quality, bool crafted = false, bool canBeUnidentified = true, bool torment = true)
		{
			if (legaDefinition == null)
				return null;

			legaDefinition.ItemLevel = level;
			legaDefinition.RequiredLevel = level;
			legaDefinition.CrafterRequiredLevel = level;
			for (int i = 0; i < 6; i++)
				legaDefinition.MaxAffixLevel[i] = level;
			var oldRank = AffixGenerator.ForcedAncientRank;
			if (!torment) AffixGenerator.ForcedAncientRank = 0;
			try
			{
				return CreateItemForClass(owner, legaDefinition, ownerClass, quality, crafted, canBeUnidentified);
			}
			finally
			{
				AffixGenerator.ForcedAncientRank = oldRank;
			}
		}

		public static List<ItemTable> LegendaryPool(int level, ItemTypeTable type, ToonClass ownerClass, bool hardcore = false,
			bool gambled = false, bool torment = true) =>
			Items.Values
				.Where(def =>
					DropWeight(def) > 0
					&& DataLevels.GetValueOrDefault(def.Hash, def.ItemLevel) <= (gambled ? Math.Max(level, 16) : Math.Min(level + 2, 73))
					&& UniqueItems.UniqueItemStats.ContainsKey(def.Hash)
					&& (type == null || ItemGroup.HierarchyToHashList(ItemGroup.FromHash(def.ItemTypesGBID)).Contains(type.Hash))
					&& DropsFor(def, ownerClass)
					&& (torment || (def.Flags & TormentOnlyItemFlag) == 0)
					&& (hardcore || (def.Flags & HardcoreOnlyItemFlag) == 0)
					&& ((def.Flags & SeasonThemeItemFlag) == 0 || GameSystem.SeasonThemes.AllowsSeasonThemeItem(def.Name))
				).ToList();

		/// <summary>
		/// Resolves the level-scaled base weapon record from PC 2.8.0 GameBalance for an Ethereal item
		/// by taking its SNOBaseItem's standard weapon type (e.g. Wand for Blackhand Key, CeremonialDagger
		/// for Blackbog's Sharp) and picking the highest-level non-PvP base weapon at or below <paramref name="level"/>.
		/// </summary>
		internal static ItemTable FindBaseWeaponForEthereal(ItemTable etherealDef, int level)
		{
			if (etherealDef == null || !etherealDef.Name.StartsWith("P71_Ethereal_", StringComparison.OrdinalIgnoreCase))
				return null;

			int targetType = Items.TryGetValue(etherealDef.SNOBaseItem, out var baseRef)
				? baseRef.ItemTypesGBID
				: etherealDef.ItemTypesGBID;

			var candidate = Items.Values
				.Where(i => i.ItemTypesGBID == targetType
				            && i.WeaponDamageMin > 0f
				            && i.AttacksPerSecond > 0f
				            && i.Quality < ItemTable.ItemQuality.Legendary
				            && !i.Name.Contains("Unique", StringComparison.OrdinalIgnoreCase)
				            && !i.Name.Contains("Ethereal", StringComparison.OrdinalIgnoreCase)
				            && !i.Name.Contains("Promo", StringComparison.OrdinalIgnoreCase)
				            && !i.Name.Contains("PvP", StringComparison.OrdinalIgnoreCase)
				            && i.ItemLevel <= Math.Clamp(level, 1, 70))
				.OrderByDescending(i => i.ItemLevel)
				.ThenByDescending(i => i.WeaponDamageMin + i.WeaponDamageDelta)
				.FirstOrDefault();

			if (candidate != null)
				return candidate;

			return baseRef != null && baseRef.WeaponDamageMin > 0f ? baseRef : null;
		}

		private static readonly ToonClass[] PlayableClasses =
		{
			ToonClass.Barbarian, ToonClass.Crusader, ToonClass.DemonHunter, ToonClass.Monk, ToonClass.Necromancer,
			ToonClass.WitchDoctor, ToonClass.Wizard
		};

		public static ToonClass SmartLootClass(Player player)
		{
			if (RandomHelper.NextDouble() < 0.85)
				return player.Toon.Class;
			var others = PlayableClasses.Where(c => c != player.Toon.Class).ToList();
			return others[RandomHelper.Next(others.Count)];
		}

		public static ToonClass ClassFor(Player player, ItemTypeTable type) => ClassFor(player.Toon.Class, type);

		public static ToonClass ClassFor(ToonClass toonClass, ItemTypeTable type)
		{
			if (type == null || type.Usable.HasFlag(ClassFlag(toonClass)))
				return toonClass;
			return PlayableClasses.FirstOrDefault(c => type.Usable.HasFlag(ClassFlag(c)), toonClass);
		}

		public static ToonClass LegendaryClassFor(Player player, ItemTypeTable type, int level)
		{
			var toonClass = ClassFor(player, type);
			bool HasLegendaries(ToonClass c) => LegendaryPool(level, type, c, player.Toon.IsHardcore).Count > 0;
			if (HasLegendaries(toonClass))
				return toonClass;
			var others = PlayableClasses.Where(c => IsUsableBy(type, c) && HasLegendaries(c)).ToList();
			return others.Count > 0 ? others[RandomHelper.Next(others.Count)] : toonClass;
		}

		public static bool IsUsableBy(ItemTypeTable type, ToonClass toonClass) =>
			type != null && type.Usable.HasFlag(ClassFlag(toonClass));

		private static ItemFlags ClassFlag(ToonClass toonClass) => toonClass switch
		{
			ToonClass.Barbarian => ItemFlags.Barbarian,
			ToonClass.Crusader => ItemFlags.Crusader,
			ToonClass.DemonHunter => ItemFlags.DemonHunter,
			ToonClass.Monk => ItemFlags.Monk,
			ToonClass.Necromancer => ItemFlags.Necromancer,
			ToonClass.WitchDoctor => ItemFlags.WitchDoctor,
			ToonClass.Wizard => ItemFlags.Wizard,
			_ => AnyClass
		};

		public static Item CreateItemForClass(ActorSystem.Actor owner, ItemTable definition, ToonClass ownerClass,
			int forceQuality = -1, bool crafted = false, bool canBeUnidentified = true)
		{
			AffixGenerator.OwnerClass = ownerClass == ToonClass.Unknown ? null : ownerClass;
			try
			{
				return CreateItem(owner, definition, forceQuality, crafted, canBeUnidentified: canBeUnidentified);
			}
			finally
			{
				AffixGenerator.OwnerClass = null;
			}
		}

		private static List<ItemTable> _dyePool;

		public static Item GenerateRandomDye(ActorSystem.Actor owner)
		{
			_dyePool ??= FilterRandomPool(Items.Values
				.Where(def =>
					def.ItemTypesGBID == StringHashHelper.HashItemName("Dye") &&
					!def.Name.Contains("CE")
				).ToList(), false);
			var itemDefinition = _dyePool.Count == 0 ? null : _dyePool.PickRandom();
			return CreateItem(owner, itemDefinition);
		}

		public static Item GenerateRandomPotion(ActorSystem.Actor owner)
		{
			return Cook((owner as Player), "HealthPotionBottomless");
		}

		public static Item GenerateRandomCraftItem(ActorSystem.Actor player, int level, bool dropRecipe = false)
		{
			if (level < 0) level = player.Attributes[GameAttributes.Level];
			ItemTable itemDefinition = null;
			if (dropRecipe && FastRandom.Instance.Next(100) < 2)
				itemDefinition = GetRandom(Items.Values
					.Where(def =>
						def.ItemLevel <= (level + 3) &&
						!def.Name.Contains("StaffofCow") &&
						def.Name.Contains("CraftingPlan") &&
						!def.Name.Contains("CraftingPlan_Jeweler")
					).ToList()
				);

			if (itemDefinition == null) return null;
			return CreateItem(player, itemDefinition);
		}

		public static List<string> GemNames = new()
		{
			"x1_Topaz",
			"x1_Ruby",
			"x1_Amethyst",
			"x1_Diamond",
			"x1_Emerald"
		};

		public static Item GenerateRandomUniqueGem(Player player)
		{
			var storage = player.Inventory.GetBackPackItems().Concat(player.Inventory.GetStashItems())
				.Concat(player.Inventory.GetEquippedItems()).ToArray();
			var owned = storage.Concat(storage.SelectMany(item => item.Gems))
				.Select(item => item.ItemDefinition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
			var missing = Enumerable.Range(1, 23).Where(n => n is not (14 or 22))
				.Select(n => $"Unique_Gem_{n:000}_x1")
				.Where(name => !owned.Contains(name) && Items.ContainsKey(StringHashHelper.HashItemName(name))).ToList();
			if (missing.Count == 0) return null;
			const string baneOfThePowerful = "Unique_Gem_001_x1";
			return Cook(player, missing.Contains(baneOfThePowerful) ? baneOfThePowerful : missing.PickRandom());
		}

		public static Item GenerateRandomGem(ActorSystem.Actor player, int level, bool is_goblin)
		{
			string gemName = GemNames.PickRandom();

			int lvl = Math.Max(player.Attributes[GameAttributes.Level], 20);
			int gem_grade = ((lvl - 10) / 8) + 1;
			if (is_goblin) gem_grade += 2;
			gemName += string.Format("_{0:00}", gem_grade);

			return Cook((player as Player), gemName);
		}

		public static Item GenerateRandom(ActorSystem.Actor player, ItemTypeTable type)
		{
			var itemDefinition = GetRandom(Items.Values
				.Where(def => ItemGroup.HierarchyToHashList(ItemGroup.FromHash(def.ItemTypesGBID)).Contains(type.Hash))
				.ToList());
			return CreateItemForClass(player, itemDefinition, player is Player p ? ClassFor(p, type) : ToonClass.Unknown);
		}

		private static readonly ConcurrentDictionary<(int MinLevel, int MaxLevel, int? Type, bool Jewelry, ToonClass Class), List<ItemTable>> EquipPools = new();

		private static ItemTable GetRandom(List<ItemTable> pool, bool isUnique = false)
		{
			var filtered = FilterRandomPool(pool, isUnique);
			return filtered.Count == 0 ? null : filtered.PickRandom();
		}

		private static List<ItemTable> FilterRandomPool(List<ItemTable> pool, bool isUnique)
		{
			if (pool.Count == 0) return pool;
			return pool.Where(it =>
				it.SNOActor != -1 &&
				it.WeaponDamageMin != 100.0f &&
				(it.Flags & CosmeticItemFlag) == 0 &&
				!it.Name.ToLower().Contains("lootrun") &&
				!it.Name.ToLower().Contains("gold") &&
				!it.Name.ToLower().Contains("Retro") &&
				!it.Name.ToLower().Contains("healthglobe") &&
				!it.Name.ToLower().Contains("consumable") &&
				!it.Name.ToLower().Contains("pvp") &&
				!it.Name.ToLower().Contains("test") &&
				!it.Name.ToLower().Contains("cosmetic") &&
				!it.Name.ToLower().Contains("transmog") &&
				!it.Name.ToLower().Contains("reagent") &&
				!it.Name.ToLower().ToLower().Contains("retro") &&
				!it.Name.ToLower().Contains("pet") &&
				!it.Name.ToLower().Contains("set") &&
				!it.Name.ToLower().Contains("pvp") &&
				(isUnique ? it.Name.ToLower().Contains("unique") : !it.Name.ToLower().Contains("unique")) &&
				!it.Name.ToLower().Contains("crafted") &&
				!it.Name.ToLower().StartsWith("p71_ethereal") &&
				!it.Name.ToLower().Contains("debug") &&
				!it.Name.ToLower().Contains("promo") &&
				!it.Name.ToLower().Contains("powerpotion") &&
				!((it.ItemTypesGBID == StringHashHelper.HashItemName("Book")) &&
				  (it.Cost == 0)) &&
				!(!GBIDHandlers.ContainsKey(it.Hash) && !AllowedItemTypes.Contains(it.ItemTypesGBID)) &&
				!SoulShardTypes.Contains(it.ItemTypesGBID)
			).ToList();
		}

		private static ItemTable GetLegOrSetRandom(List<ItemTable> pool, bool isUnique = false)
		{

			if (pool.Count == 0) return null;
			List<ItemTable> pool_filtered = pool.Where(it =>
				it.SNOActor != -1 &&
				it.WeaponDamageMin != 100.0f &&
				!it.Name.ToLower().Contains("lootrun") &&
				!it.Name.ToLower().Contains("gold") &&
				!it.Name.ToLower().Contains("Retro") &&
				!it.Name.ToLower().Contains("healthglobe") &&
				!it.Name.ToLower().Contains("consumable") &&
				!it.Name.ToLower().Contains("pvp") &&
				!it.Name.ToLower().Contains("test") &&
				!it.Name.ToLower().Contains("cosmetic") &&
				!it.Name.ToLower().Contains("transmog") &&
				!it.Name.ToLower().Contains("reagent") &&
				!it.Name.ToLower().ToLower().Contains("retro") &&
				!it.Name.ToLower().Contains("pet") &&
				!it.Name.ToLower().Contains("set") &&
				!it.Name.ToLower().Contains("pvp") &&
				(it.Name.ToLower().Contains("unique") || it.Name.ToLower().Contains("set")) &&
				!it.Name.ToLower().Contains("crafted") &&
				!it.Name.ToLower().StartsWith("p71_ethereal") &&
				!it.Name.ToLower().Contains("debug") &&
				!it.Name.ToLower().Contains("promo") &&
				!it.Name.ToLower().Contains("powerpotion") &&
				!((it.ItemTypesGBID == StringHashHelper.HashItemName("Book")) &&
				  (it.Cost == 0)) &&
				!(!GBIDHandlers.ContainsKey(it.Hash) && !AllowedItemTypes.Contains(it.ItemTypesGBID))
			).ToList();
			if (pool_filtered.Count == 0) return null;

			ItemTable selected = pool_filtered.PickRandom();
			return selected;
		}

		#endregion

		#region misc

		public static Type GetItemClass(ItemTable definition)
		{
			Type type = typeof(Item);

			if (GBIDHandlers.ContainsKey(definition.Hash))
			{
				type = GBIDHandlers[definition.Hash];
			}
			else
			{
				foreach (var hash in ItemGroup.HierarchyToHashList(ItemGroup.FromHash(definition.ItemTypesGBID)))
				{
					if (TypeHandlers.ContainsKey(hash))
					{
						type = TypeHandlers[hash];
						break;
					}
				}
			}

			return type;
		}

		public static int GetItemHash(string name)
		{
			var item = Items.FirstOrDefault(i => i.Value.Name == name);
			return (item.Value == null ? -1 : item.Key);
		}

		public static Item CloneItem(Item originalItem)
		{
			Item clonedItem = CreateItem(originalItem.Owner, originalItem.ItemDefinition,
				originalItem.Attributes[GameAttributes.Item_Quality_Level],
				originalItem.Attributes[GameAttributes.IsCrafted], originalItem.Attributes[GameAttributes.Seed]);

			AffixGenerator.CloneIntoItem(originalItem, clonedItem);
			clonedItem.Attributes[GameAttributes.ItemStackQuantityLo] =
				originalItem.Attributes[GameAttributes.ItemStackQuantityLo];
			clonedItem.RareItemName = originalItem.RareItemName;
			clonedItem.Unidentified = originalItem.Unidentified;
			return clonedItem;
		}

		public static Item GetRandomItemOfType(Player player, IReadOnlyList<ItemTypeTable> itemTypes, bool canBeUnidentified = true) =>
			GetRandomItemOfType(player, itemTypes, player.Level, player.Toon.Class, canBeUnidentified);

		public static Item GetRandomItemOfType(Player player, IReadOnlyList<ItemTypeTable> itemTypes, int level, ToonClass toonClass, bool canBeUnidentified = true)
		{
			var usable = itemTypes.Where(type => IsUsableBy(type, toonClass)).ToList();
			if (usable.Count == 0)
				usable = itemTypes.ToList();
			if (usable.Count == 0)
				return null;
			Item item = null;
			if (RandomHelper.NextDouble() < 0.1)
			{
				var legaDefinition = PickByDropWeight(usable
					.SelectMany(type => LegendaryPool(level, type, ClassFor(toonClass, type), player.Toon.IsHardcore, gambled: true))
					.ToList());
				if (legaDefinition != null)
					item = CreateLegendary(player, legaDefinition, level, ClassFor(toonClass, ItemGroup.FromHash(legaDefinition.ItemTypesGBID)), 9);
			}
			if (item == null)
			{
				var type = RandomHelper.RandomItem(usable);
				item = GenerateRandomEquip(player, level, RandomHelper.Next(3, 9), type: type, ownerClass: ClassFor(toonClass, type));
			}
			if (item != null && canBeUnidentified)
				RandomSetUnidentified(item);
			return item;
		}

		public static Item CreateItem(ActorSystem.Actor owner, ItemTable definition, int forceQuality = -1,
			bool crafted = false, int seed = -1, bool canBeUnidentified = true)
		{
			if (definition == null)
			{
				Logger.Warn("No item definition to create (owner {0}).", owner?.SNO);
				return null;
			}
			Logger.Debug("Creating item: $[underline blue]${0}$[/]$ [sno:$[underline blue]${1}$[/]$, gbid $[underline blue]${2}$[/]$]", definition.Name, definition.SNOActor, StringHashHelper.HashItemName(definition.Name));

			Type type = GetItemClass(definition);

			var item = (Item)Activator.CreateInstance(type, owner.World, definition, forceQuality, crafted, seed);
			if (item == null)
			{
				Logger.Warn($"Could not create item $[red]${definition.Name}$[/]$ [sno:$[red]${definition.SNOActor}$[/]$, gbid $[red]${StringHashHelper.HashItemName(definition.Name)}]$[/]$");
				return null;
			}
			if (forceQuality == 9)
				item.Attributes[GameAttributes.Item_Quality_Level] = 9;
			if (canBeUnidentified)
				RandomSetUnidentified(item);
			return item;
		}

		private static void RandomSetUnidentified(Item item) => item.Unidentified =
			FastRandom.Instance.Chance(item.Attributes[GameAttributes.Item_Quality_Level] >= 9
			? GameModsConfig.Instance.Items.UnidentifiedDropChances.HighQuality
			: GameModsConfig.Instance.Items.UnidentifiedDropChances.NormalQuality);

		public static Item Cook(Player player, string name, int? ancientRank = null)
		{
			int hash = StringHashHelper.HashItemName(name);
			ItemTable definition = Items[hash];

			if (definition.Name.ToLower().Contains("unique") ||
			    definition.Quality is ItemTable.ItemQuality.Legendary or ItemTable.ItemQuality.Special or ItemTable.ItemQuality.Set)
			{
				definition.ItemLevel = player.Attributes[GameAttributes.Level];
				definition.RequiredLevel = player.Attributes[GameAttributes.Level];
				definition.CrafterRequiredLevel = player.Attributes[GameAttributes.Level];
				for (int i = 0; i < 6; i++)
					definition.MaxAffixLevel[i] = player.Attributes[GameAttributes.Level];
			}

			AffixGenerator.OwnerClass = ClassFor(player, ItemGroup.FromHash(definition.ItemTypesGBID));
			AffixGenerator.ForcedAncientRank = ancientRank;
			try
			{
				return CookFromDefinition(player.World, definition);
			}
			finally
			{
				AffixGenerator.OwnerClass = null;
				AffixGenerator.ForcedAncientRank = null;
			}
		}

		public static Item CookFromDefinition(World world, ItemTable definition, int forceQuality = -1,
			bool binded = false, bool crafted = false, int seed = -1)
		{
			Type type = GetItemClass(definition);

			var item = (Item)Activator.CreateInstance(type,
				new object[] { world, definition, forceQuality, crafted, seed });

			item.Attributes[GameAttributes.Item_Quality_Level] =
				Math.Min(item.Attributes[GameAttributes.Item_Quality_Level], 9);

			if (binded)
				item.Attributes[GameAttributes.Item_Binding_Level_Override] = 1;

			return item;
		}

		public static Item CookGem(World world, int gbid, int rank)
		{
			var gem = CookFromDefinition(world, GetItemDefinition(gbid), 1);
			if (gem.Attributes.Contains(GameAttributes.Jewel_Rank))
			{
				gem.Attributes[GameAttributes.Jewel_Rank] = rank;
				gem.UpdateLegendaryGemAttributes();
			}
			return gem;
		}

		public static ItemTable GetItemDefinition(int gbid)
		{
			return (Items.ContainsKey(gbid)) ? Items[gbid] : null;
		}

		public static List<ParagonBonusesTable> GetParagonBonusTable(ToonClass toonClass)
		{
			Class @class = Class.None;
			if (toonClass == ToonClass.Barbarian) @class = Class.Barbarian;
			if (toonClass == ToonClass.Crusader) @class = Class.Crusader;
			if (toonClass == ToonClass.DemonHunter) @class = Class.DemonHunter;
			if (toonClass == ToonClass.Monk) @class = Class.Monk;
			if (toonClass == ToonClass.WitchDoctor) @class = Class.Witchdoctor;
			if (toonClass == ToonClass.Wizard) @class = Class.Wizard;
			if (toonClass == ToonClass.Necromancer) @class = Class.Necromancer;
			return ParagonBonuses.Where(b => b.HeroClass == @class || b.HeroClass == Class.None).ToList();
		}

		public static RecipeTable GetRecipeDefinition(int gbid)
		{
			return (Recipes.ContainsKey(gbid)) ? Recipes[gbid] : null;
		}

		public static RecipeTable GetRecipeDefinition(string name)
		{
			var recipe = Recipes.FirstOrDefault(r => r.Value.Name == name);
			return recipe.Value;
		}

		public static SocketedEffectTable GetGemEffectDefinition(int gem_gbid, int item_type)
		{
			var effects = GemEffects.Where(ge => ge.Item == gem_gbid && ge.ItemType == item_type).ToList();
			return (effects.Count == 1) ? effects.First() : null;
		}

		public static SetItemBonusTable GetItemSetEffectDefinition(int set_gbid, int count)
		{
			var effects = ItemSetsEffects.Where(ge => ge.Set == set_gbid && ge.Count == count).ToList();
			return (effects.Count == 1) ? effects.First() : null;
		}

		public static Item CreateGold(Player player, int amount)
		{
			string item_name = "Gold1";
			if (amount > 10) item_name = "Gold2";
			if (amount > 100) item_name = "Gold3";
			if (amount > 500) item_name = "Gold4";
			if (amount > 1000) item_name = "Gold5";
			var item = Cook(player, item_name);
			item.Attributes[GameAttributes.Gold] = amount;

			return item;
		}

		public static Item CreateBloodShards(Player player, int amount)
		{
			var item = Cook(player, "HoradricRelic");
			item.Attributes[GameAttributes.ItemStackQuantityLo] = amount;

			return item;
		}

		public static Item CreateHealthGlobe(Player player, int amount)
		{
			if (amount > 10)
				amount = 10 + ((amount - 10) * 5);

			var item = Cook(player, "HealthGlobe" + amount);
			item.Attributes[GameAttributes.Health_Globe_Bonus_Health] = amount;

			return item;
		}

		public static Item CreateArcaneGlobe(Player player)
		{
			var item = Cook(player, "ArcaneGlobe");

			return item;
		}

		public static Item CreatePowerGlobe(Player player)
		{
			var item = Cook(player, "PowerGlobe_v2_x1_NoFlippy");

			return item;
		}

		public static Item CreateLore(Player player, int loreId)
		{

			var loreDefinition = Lore[loreId];
			if (loreDefinition == null) return null;
			return CookFromDefinition(player.World, loreDefinition);
		}

		public static bool IsValidItem(string name)
		{
			return Items.ContainsKey(StringHashHelper.HashItemName(name));
		}

		#endregion

		#region Database handling

		public static void SaveToDB(Item item)
		{

			var affixSer = SerializeAffixList(item.AffixList);
			var attributesSer = item.Attributes.Serialize();

			item.DBInventory.Affixes = affixSer;
			item.DBInventory.AffixValues = Affix.SerializeValues(item.AffixList);
			item.DBInventory.DyeType = item.Attributes[GameAttributes.DyeType];
			item.DBInventory.Count = item.Attributes[GameAttributes.ItemStackQuantityLo];
			item.DBInventory.Durability = item.Attributes[GameAttributes.Durability_Cur];
			item.DBInventory.Binding = item.Attributes[GameAttributes.Item_Binding_Level_Override];
			item.DBInventory.Rating = item.Rating;
			item.DBInventory.RareItemName = (item.RareItemName == null ? null : item.RareItemName.ToByteArray());
			item.DBInventory.Quality = item.Attributes[GameAttributes.Item_Quality_Level];
			item.DBInventory.Attributes = attributesSer;
			item.DBInventory.GbId = item.GBHandle.GBID;
			item.DBInventory.Version = 2;
			item.DBInventory.TransmogGBID = (int)item.Attributes[GameAttributes.TransmogGBID];

		}

		public static Item
			LoadFromDB(Player owner,
				DBInventory instance)
		{
			var table = Items[instance.GbId];
			var itm = new Item(owner.World, table, DeSerializeAffixList(instance.Affixes), instance.Attributes,
				instance.Count);
			if (itm.Attributes[GameAttributes.Durability_Max] > 0)
				itm.Attributes[GameAttributes.Durability_Cur] = instance.Durability;
			itm.Attributes[GameAttributes.DyeType] = instance.DyeType;
			itm.Attributes[GameAttributes.TransmogGBID] = instance.TransmogGBID;
			itm.DBInventory = instance;
			itm.Unidentified = instance.Unidentified;
			Affix.DeserializeValues(itm.AffixList, instance.AffixValues);

			if (instance.Version == 1)
				itm.Attributes[GameAttributes.IsCrafted] = true;

			if (!owner.World.DbItems.ContainsKey(owner.World))
				owner.World.DbItems.Add(owner.World, new List<Item>());
			if (!owner.World.DbItems[owner.World].Contains(itm))
				owner.World.DbItems[owner.World].Add(itm);

			owner.World.CachedItems[instance.Id] = itm;

			if (instance.FirstGem != -1)
				itm.Gems.Add(CookGem(owner.World, instance.FirstGem, instance.FirstGemRank));
			if (instance.SecondGem != -1)
				itm.Gems.Add(CookGem(owner.World, instance.SecondGem, instance.SecondGemRank));
			if (instance.ThirdGem != -1)
				itm.Gems.Add(CookGem(owner.World, instance.ThirdGem, instance.ThirdGemRank));

			for (int i = 0; i < itm.Gems.Count; i++)
			{
				itm.Gems[i].Owner = itm;
				itm.Gems[i].SetInventoryLocation(20, 0, i);
			}

			itm.Attributes[GameAttributes.Sockets_Filled] = itm.Gems.Count;

			if (instance.RareItemName != null)
				itm.RareItemName = D3.Items.RareItemName.ParseFrom(instance.RareItemName);

			return itm;
		}

		public static string SerializeAffixList(List<Affix> affixList)
		{
			var affixgbIdList = affixList.Select(af => af.AffixGbid);
			var affixSer = affixgbIdList.Aggregate(",", (current, affixId) => current + (affixId + ","))
				.Trim(new[] { ',' });
			return affixSer;
		}

		public static List<Affix> DeSerializeAffixList(string serializedAffixList)
		{
			var affixListStr = serializedAffixList.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
			var affixList = affixListStr.Select(int.Parse).Select(affixId => new Affix(affixId)).ToList();
			return affixList;
		}

		public static int GetSeed(string attributesList)
		{
			if (attributesList == "")
			{
				return 0;
			}

			var pairs = attributesList.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (var pair in pairs)
			{
				try
				{
					var pairParts = pair.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
					if (pairParts.Length != 2)
					{
						continue;
					}

					var keyData = pairParts[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
					var attributeId = int.Parse(keyData[0].Trim());

					if (attributeId != 394)
					{
						continue;
					}

					var values = pairParts[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

					var valueI = int.Parse(values[0].Trim());

					return valueI;

				}
				catch
				{
					return 0;
				}
			}

			return 0;
		}

		public static bool IsCrafted(string attributesList)
		{
			if (attributesList == "")
			{
				return false;
			}

			var pairs = attributesList.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (var pair in pairs)
			{
				try
				{
					var pairParts = pair.Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
					if (pairParts.Length != 2)
					{
						continue;
					}

					var keyData = pairParts[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
					var attributeId = int.Parse(keyData[0].Trim());

					if (attributeId != 395)
					{
						continue;
					}

					var values = pairParts[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

					var valueI = int.Parse(values[0].Trim());

					return (valueI == 1);

				}
				catch
				{
					return false;
				}
			}

			return false;
		}

		#endregion
	}
}
