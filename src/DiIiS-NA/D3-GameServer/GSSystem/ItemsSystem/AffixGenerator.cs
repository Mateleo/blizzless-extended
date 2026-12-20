using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem
{
	static class AffixGenerator
	{
		public static readonly Logger Logger = LogManager.CreateLogger();

		public static List<AffixTable> AllAffix = new List<AffixTable>();
		public static List<AffixTable> FullAffixList = new List<AffixTable>();

		public static List<AffixTable> AffixList = new List<AffixTable>();

		private static List<AffixTable> LegendaryAffixList = new List<AffixTable>();

		[ThreadStatic] internal static ToonClass? OwnerClass;

		[ThreadStatic] internal static int? ForcedAncientRank;

		[ThreadStatic] internal static double? AncientChanceOverride;

		[ThreadStatic] internal static bool PrimalsUnlocked;

		private const double AncientChance = 0.10;

		private const double PrimalChance = 0.0025;

		// Live world drops: no ancients below Torment, a ramp across Torment I-V, then the full 10% from Torment VI.
		internal static double WorldAncientChance(int difficulty) => difficulty switch
		{
			< 4 => 0.0,
			4 => 0.01,
			5 => 0.02,
			6 => 0.03,
			7 => 0.05,
			8 => 0.07,
			_ => AncientChance
		};

		private static readonly Dictionary<int, AffixTable> AffixesByHash = new();

		private static AffixTable Upranked(AffixTable affix, int times)
		{
			for (int i = 0; i < times && AffixesByHash.TryGetValue(affix.LegendaryUprankAffix, out var higher); i++)
				affix = higher;
			return affix;
		}

		/// <summary>
		/// Upgrades an existing legendary/set item's rolled affixes to Primal Ancient quality (tier +2 from base, perfect max rolls).
		/// Uses each affix's recorded snapshot so base weapon/armor stats are never disturbed.
		/// </summary>
		internal static void UpgradeToPrimal(Item item)
		{
			if (item == null) return;
			int oldRank = item.Attributes[GameAttributes.Ancient_Rank];
			int extraUpranks = oldRank >= 1 ? 0 : 1; // Normal legendaries are already +1; ancient/primal are +2.
			item.Attributes[GameAttributes.Ancient_Rank] = 2;

			foreach (var affix in item.AffixList.ToList())
			{
				var origDef = affix.Definition;
				if (origDef == null || !affix.RemoveFrom(item))
					continue;

				var def = extraUpranks > 0 ? Upranked(origDef, extraUpranks) : origDef;
				var before = Affix.Snapshot(item, def);
				foreach (var effect in def.AttributeSpecifier)
				{
					if (effect.AttributeId <= 0 || effect.AttributeId == 369) continue;
					if (!FormulaScript.Evaluate(effect.Formula.ToArray(), item.RandomGenerator, out _, out _, out var maxValue, maximize: true))
						continue;

					float value = maxValue;
					if (effect.AttributeId == 380) // Sockets
					{
						value = Math.Max(value, 1f);
						if (def.Name.Contains("Chest")) value = 3f;
						else if (def.Name.Contains("Bracer")) value = 2f;
					}

					if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeF attrF)
					{
						if (effect.SNOParam != -1) item.Attributes[attrF, effect.SNOParam] += value;
						else item.Attributes[attrF] += value;
					}
					else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI attrI)
					{
						int Capped(int v) => attrI.EncodingType == GameAttributeEncoding.IntMinMax
							? Math.Clamp(v, attrI.MinAttributeValue.Value, attrI.MaxAttributeValue.Value) : v;
						if (effect.SNOParam != -1) item.Attributes[attrI, effect.SNOParam] = Capped(item.Attributes[attrI, effect.SNOParam] + (int)value);
						else item.Attributes[attrI] = Capped(item.Attributes[attrI] + (int)value);
					}
				}
				affix.AffixGbid = def.Hash;
				affix.Score = 1f;
				affix.Record(item, before);
			}
		}

		private static readonly (ToonClass Toon, ItemFlags Flag, Class Class)[] Classes =
		{
			(ToonClass.DemonHunter, ItemFlags.DemonHunter, Class.DemonHunter),
			(ToonClass.Barbarian, ItemFlags.Barbarian, Class.Barbarian),
			(ToonClass.Wizard, ItemFlags.Wizard, Class.Wizard),
			(ToonClass.WitchDoctor, ItemFlags.WitchDoctor, Class.Witchdoctor),
			(ToonClass.Monk, ItemFlags.Monk, Class.Monk),
			(ToonClass.Crusader, ItemFlags.Crusader, Class.Crusader),
			(ToonClass.Necromancer, ItemFlags.Necromancer, Class.Necromancer)
		};

		private static Class AffixClass(Item item)
		{
			if (OwnerClass is { } owner)
				return Classes.Where(c => c.Toon == owner).Select(c => c.Class).DefaultIfEmpty(Class.None).First();
			var users = Classes.Where(c => item.ItemType.Usable.HasFlag(c.Flag)).ToList();
			return users.Count == 1 ? users[0].Class : Class.None;
		}

		private static bool RollsFor(AffixTable affix, Class affixClass)
		{
			if (affixClass == Class.None)
				return affix.PlayerClass == Class.None;
			if (affix.PlayerClass != Class.None && affix.PlayerClass != affixClass)
				return false;
			return affixClass switch
			{
				Class.DemonHunter => affix.DemonHunterFrequency,
				Class.Barbarian => affix.BarbarianFrequency,
				Class.Wizard => affix.WizardFrequency,
				Class.Witchdoctor => affix.WitchDoctorFrequency,
				Class.Monk => affix.MonkFrequency,
				Class.Crusader => affix.CrusaderFrequency,
				_ => affix.NecromancerFrequency
			} > 0;
		}

		private static bool CoversLevel(AffixTable affix, int level) => affix.AffixLevelMin <= level && level <= affix.AffixLevelMax;

		private const int SecondaryAffixGroup = 1;

		private static List<AffixTable> Roll(IEnumerable<AffixTable> pool, int count, HashSet<int> taken)
		{
			var rolled = new List<AffixTable>();
			foreach (var affix in pool.Where(a => a.Frequency > 0)
				         .OrderByDescending(a => Math.Pow(RandomHelper.NextDouble(), 1.0 / a.Frequency)))
			{
				if (rolled.Count >= count)
					break;
				if (taken.Contains(affix.AffixFamily0) || (affix.AffixFamily1 != -1 && taken.Contains(affix.AffixFamily1)))
					continue;
				rolled.Add(affix);
				taken.Add(affix.AffixFamily0);
				if (affix.AffixFamily1 != -1)
					taken.Add(affix.AffixFamily1);
			}
			return rolled;
		}

		static AffixGenerator()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				GameBalance data = asset.Data as GameBalance;
				if (data != null && data.Type == BalanceType.AffixList)
				{
					foreach (var affixDef in data.Affixes)
					{
						FullAffixList.Add(affixDef);
						AffixesByHash.TryAdd(affixDef.Hash, affixDef);

						if (affixDef.I0 > 8)
							affixDef.I0 -= 8;
						if (affixDef.I0 > 4)
							affixDef.I0 -= 4;

						if (affixDef.AffixFamily0 == -1)
							continue;
						if (affixDef.Name.Contains("REQ"))
						{ continue; }

						if (!(affixDef.Name.StartsWith("1xx_") || affixDef.Name.StartsWith("X1_") ||
							affixDef.Name.StartsWith("CriticalD")))
							continue;

						if (affixDef.Name.Contains("DamConversionHeal")) continue;
						if (affixDef.Name.Contains("CrushingBlow")) continue;
						if (affixDef.Name.Contains("LifeS")) continue;
						if (affixDef.Name.Contains("1xx_Inferior")) continue;

						if (affixDef.AttributeSpecifier[0].AttributeId == 50) continue;

						if (affixDef.Name.Contains("CriticalD") && (affixDef.AffixLevel == 63))
							affixDef.AffixLevelMax = 73;

						if (affixDef.Name.Contains("Run") && (affixDef.AffixLevel == 71))
							affixDef.AffixLevelMax = 73;

						if (affixDef.Name.Contains("Sockets") &&
							(affixDef.AffixLevel == 53 || affixDef.AffixLevel == 60))
							affixDef.AffixLevelMax = 73;

						if (affixDef.Name.Contains("Sockets Chest"))
							affixDef.I0 = 1;

						if (affixDef.Name.Contains("Sockets Helm V"))
						{
							affixDef.ItemGroup[1] = 485534122;
						}

						if (affixDef.Name.Contains("Sockets Bracer"))
						{
							affixDef.ItemGroup[0] = 3994699;
						}

						if (affixDef.Name.Contains("Sockets Shield"))
						{
							affixDef.ItemGroup[0] = 1440677334;
						}

						if (affixDef.Name.Contains("Kings"))
							affixDef.I0 = 2;

						AllAffix.Add(affixDef);

						if (affixDef.I0 == 2 || affixDef.I0 == 3)
							LegendaryAffixList.Add(affixDef);

						if (affixDef.AffixLevel > (74) && !affixDef.Name.EndsWith("_Jewel")) continue;

						if (affixDef.I0 == 1 || affixDef.I0 == 3)
							AffixList.Add(affixDef);
					}

				}
			}
		}

		public static void Generate(Item item, int affixesCount, bool isCrafting = false)
		{
			if (!Item.IsWeapon(item.ItemType) &&
				!Item.IsArmor(item.ItemType) &&
				!Item.IsOffhand(item.ItemType) &&
				!Item.IsShard(item.ItemType) &&
				!Item.IsAccessory(item.ItemType))
				return;

			if (Item.IsAccessory(item.ItemType) && affixesCount <= 1) affixesCount = 2;

			bool isUnique = item.ItemDefinition.Name.Contains("Unique_") || item.Attributes[GameAttributes.Item_Quality_Level] >= 9;
			bool isEthereal = item.ItemDefinition.Name.ToLower().Contains("p71_ethereal");

			int primaryCount = 0, secondaryCount = 0;
			if (isUnique && !isCrafting)
			{
				primaryCount = item.ItemDefinition.BonusMajorAffixes;
				secondaryCount = item.ItemDefinition.BonusMinorAffixes;
				affixesCount = item.ItemDefinition.BonusAffixes;
			}

			// Ethereals always roll as Ancient (upranks = 2) at level 70+, Account Bound, with their fixed
			// GameBalance affixes plus 1 random class weapon legendary power and 1 random class passive.
			if (isEthereal)
			{
				isUnique = true;
				item.Attributes[GameAttributes.Item_Binding_Level_Override] = 2;
				item.Attributes[GameAttributes.Item_Indestructible] = true;
				if (item.ItemLevel >= 70)
				{
					item.Attributes[GameAttributes.Ancient_Rank] = 1;
					var ethClassForStat = OwnerClass ?? Classes
						.Where(c => item.ItemType.Usable.HasFlag(c.Flag))
						.Select(c => (ToonClass?)c.Toon)
						.FirstOrDefault() ?? ToonClass.DemonHunter;
					float bonusDmg = RandomHelper.Next(327, 401);
					item.Attributes[GameAttributes.Damage_Weapon_Bonus_Min, 0] += bonusDmg;
					item.Attributes[GameAttributes.Damage_Weapon_Bonus_Delta, 0] += Math.Max(0f, 400f - bonusDmg);
					item.Attributes[GameAttributes.Damage_Weapon_Percent_Bonus, 0] += RandomHelper.Next(75, 101) / 100f;
					float mainStat = RandomHelper.Next(825, 1001);
					switch (ethClassForStat)
					{
						case ToonClass.Barbarian:
						case ToonClass.Crusader:
							item.Attributes[GameAttributes.Strength_Item] += mainStat; break;
						case ToonClass.DemonHunter:
						case ToonClass.Monk:
							item.Attributes[GameAttributes.Dexterity_Item] += mainStat; break;
						default:
							item.Attributes[GameAttributes.Intelligence_Item] += mainStat; break;
					}
				}
				if (primaryCount == 0 && secondaryCount == 0 && affixesCount == 0)
				{
					primaryCount = 4;
					secondaryCount = 1;
				}
				var ethClass = OwnerClass ?? Classes
					.Where(c => item.ItemType.Usable.HasFlag(c.Flag))
					.Select(c => (ToonClass?)c.Toon)
					.FirstOrDefault() ?? ToonClass.DemonHunter;
				var weaponPower = PlayerSystem.KanaiCube.PickRandomWeaponPower(ethClass);
				if (weaponPower != null)
					item.Attributes[GameAttributes.Item_Power_Passive, weaponPower.PowerSno] = weaponPower.Value;
				var passives = SkillsSystem.Skills.GetPassiveSkills(ethClass);
				if (passives != null && passives.Count > 0)
					item.Attributes[GameAttributes.Item_Power_Passive, passives[RandomHelper.Next(passives.Count)]] = 1f;
				Logger.Debug("Ethereal {0} ({1}): power={2}, passive={3}",
					item.ItemDefinition.Name, ethClass, weaponPower?.PowerSno ?? -1, passives?.Count ?? 0);
			}

			if (isUnique && !isEthereal && item.ItemLevel >= 70)
			{
				if (ForcedAncientRank is { } forced)
				{
					item.Attributes[GameAttributes.Ancient_Rank] = Math.Clamp(forced, 0, 2);
				}
				else if (PrimalsUnlocked && RandomHelper.NextDouble() < PrimalChance)
				{
					item.Attributes[GameAttributes.Ancient_Rank] = 2;
				}
				else
				{
					var chance = AncientChanceOverride ?? AncientChance;
					item.Attributes[GameAttributes.Ancient_Rank] = RandomHelper.NextDouble() < chance ? 1 : 0;
				}
			}
			bool isPrimal = item.Attributes[GameAttributes.Ancient_Rank] >= 2;
			int upranks = !isUnique ? 0 : item.Attributes[GameAttributes.Ancient_Rank] > 0 ? 2 : 1;

			if (item.GBHandle.GBID == -4139386) affixesCount = 6;

			Class itemPlayerClass = AffixClass(item);

			List<int> itemTypes = ItemGroup.HierarchyToHashList(item.ItemType);
			int levelToFind = Math.Clamp(item.ItemLevel, 1, 70);
			if (item.GBHandle.GBID == -4139386) levelToFind = 10;
			if (itemTypes[0] == 828360981)
				itemTypes.Add(-1028103400);
			else if (itemTypes[0] == -947867741)
				itemTypes.Add(3851110);
			else if (itemTypes[0] == 110504)
				itemTypes.Add(395678127);
			else if (itemTypes[0] == 327487312)
			{ itemTypes.Add(140775496); itemTypes.Add(133016072); itemTypes.Add(485534122); }

			if (item.ItemDefinition.Name.ToLower().Contains("p71_ethereal"))
			{
				itemTypes.Add(133016072);
				itemTypes.Add(133016072);
			}
			IEnumerable<AffixTable> filteredList = null;

			filteredList = AllAffix.Where(a =>
				RollsFor(a, itemPlayerClass) &&
				itemTypes.ContainsAtLeastOne(a.ItemGroup) &&
				CoversLevel(a, levelToFind) &&
				(a.OverrideLevelReq <= item.ItemDefinition.RequiredLevel)
				);

			var taken = new HashSet<int>(item.AffixFamilies);
			if (isUnique)
			{
				var restrictedFamily = item.ItemDefinition.LegendaryAffixFamily.Where(af => af != -1).ToHashSet();
				for (int i = 0; i < 6; i++)
				{
					var fixedAffix = FindSuitableAffix(item, item.ItemDefinition.LegendaryAffixFamily[i], item.ItemDefinition.MaxAffixLevel[i], (item.ItemDefinition.I38[i] == 1));
					if (AffixesByHash.TryGetValue(fixedAffix, out var found))
						fixedAffix = Upranked(found, upranks).Hash;
					AddAffix(item, fixedAffix, true);
					if (AffixesByHash.TryGetValue(fixedAffix, out var added))
					{
						taken.Add(added.AffixFamily0);
						if (added.AffixFamily1 != -1)
							taken.Add(added.AffixFamily1);
					}
				}
				taken.UnionWith(restrictedFamily);

				if (restrictedFamily.Contains(1616088365) ||
				    restrictedFamily.Contains(-1461069734) ||
				    restrictedFamily.Contains(234326220) ||
				    restrictedFamily.Contains(1350281776) ||
				    restrictedFamily.Contains(-812845450) ||
				    restrictedFamily.Contains(1791554648) ||
				    restrictedFamily.Contains(125900958))
				{
					filteredList = filteredList
						.Where(a => !a.Name.Contains("FireD") &&
						            !a.Name.Contains("PoisonD") &&
						            !a.Name.Contains("HolyD") &&
						            !a.Name.Contains("ColdD") &&
						            !a.Name.Contains("LightningD") &&
						            !a.Name.Contains("ArcaneD") &&
						            !a.Name.Contains("MinMaxDam") &&
						            isCrafting ? !a.Name.ToLower().Contains("socket") : !a.Name.Contains("ASDHUIOPASDHIOU"));
				}
			}

			if (!isUnique && affixesCount <= 1)
				filteredList = filteredList.Where(
					a =>
					!a.Name.Contains("Secondary")
					);

			if (item.GBHandle.GBID == -4139386)
				filteredList = filteredList.Where(
					a =>
					!a.Name.Contains("Str") &&
					!a.Name.Contains("Dex") &&
					!a.Name.Contains("Int") &&
					!a.Name.Contains("Vit")
					);

			if (affixesCount + primaryCount + secondaryCount <= 3)
				filteredList = filteredList.Where(
					a =>
					!a.Name.Contains("Experience") &&
					!a.Name.Contains("Archon")
					);

			var pool = filteredList.ToList();
			// For Magic/Rare items, split total affixes into primary and secondary using live RoS caps
			// (max 4 primary, max 2 secondary): 1->1P/0S, 2->1P/1S, 3->2P/1S, 4->3P/1S, 5->3P/2S, 6->4P/2S.
			int remainingCount = affixesCount;
			if (!isUnique && primaryCount == 0 && secondaryCount == 0 && affixesCount > 0)
			{
				secondaryCount = affixesCount switch
				{
					<= 1 => 0,
					<= 4 => 1,
					_ => 2
				};
				primaryCount = Math.Min(4, affixesCount - secondaryCount);
				remainingCount = Math.Max(0, affixesCount - primaryCount - secondaryCount);
			}
			List<AffixTable> selectedGroups = Roll(pool.Where(a => a.AffixGroup != SecondaryAffixGroup), primaryCount, taken);
			selectedGroups.AddRange(Roll(pool.Where(a => a.AffixGroup == SecondaryAffixGroup), secondaryCount, taken));
			int shortfall = (primaryCount + secondaryCount + remainingCount) - selectedGroups.Count;
			if (shortfall > 0)
				selectedGroups.AddRange(Roll(pool, shortfall, taken));

			int n = 0;
			foreach (var def in selectedGroups.Select(rolled => rolled == null ? null : Upranked(rolled, upranks)))
			{
				if (def != null)
				{
					var before = Affix.Snapshot(item, def);
					List<float> Scores = new List<float>();
					foreach (var effect in def.AttributeSpecifier)
					{
						if (effect.AttributeId > 0)
						{
							float result;
							float minValue;
							float maxValue;
							if (FormulaScript.Evaluate(effect.Formula.ToArray(), item.RandomGenerator, out result, out minValue, out maxValue))
							{
								if (effect.AttributeId == 369) continue;
								if (isPrimal && effect.AttributeId != 380)
									result = maxValue;
								if (effect.AttributeId == 380)
								{
									result = Math.Max(result, 1f);
									if (def.Name.Contains("Chest"))
										result = isPrimal ? 3f : (float)FastRandom.Instance.Next(1, 4);
									if (def.Name.Contains("Bracer"))
										result = isPrimal ? 2f : (float)FastRandom.Instance.Next(1, 3);
								}
								float score = (minValue == maxValue ? 0.5f : ((result - minValue) / (maxValue - minValue)));
								Scores.Add(score);

								if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeF)
								{

									var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
									if (effect.SNOParam != -1)
										item.Attributes[attr, effect.SNOParam] += result;
									else
										item.Attributes[attr] += result;
								}
								else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
								{
									var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
									int Capped(int v) => attr.EncodingType == GameAttributeEncoding.IntMinMax
										? Math.Clamp(v, attr.MinAttributeValue.Value, attr.MaxAttributeValue.Value) : v;
									if (effect.SNOParam != -1)
										item.Attributes[attr, effect.SNOParam] = Capped(item.Attributes[attr, effect.SNOParam] + (int)result);
									else
										item.Attributes[attr] = Capped(item.Attributes[attr] + (int)result);
								}
							}
						}
					}
					var affix = new Affix(def.Hash);
					affix.Score = (Scores.Count == 0 ? 0 : Scores.Average());
					affix.Record(item, before);
					item.AffixList.Add(affix);

					if (affixesCount > 0 && !isUnique && !item.ItemDefinition.Name.Contains("StaffOfCow"))
					{
						item.RareItemName = GenerateItemName();
					}
				}
				n++;
			}
		}

		public static int FindSuitableAffix(Item item, int affixGroup, int affixLevel, bool extendedFilter)
		{
			if (affixGroup == -1) return -1;
			List<int> itemTypes = ItemGroup.HierarchyToHashList(item.ItemType);
			var allGroup = AllAffix
				.Where(a => (a.AffixFamily0 == affixGroup || a.AffixFamily1 == affixGroup) && (Item.Is2H(item.ItemType) ? !a.Name.EndsWith("1h") : (!a.Name.Contains("Two-Handed") && !a.Name.EndsWith("2h"))))
				.Where(a => itemTypes.ContainsAtLeastOne(a.ItemGroup) ||
				            (extendedFilter && itemTypes.ContainsAtLeastOne(a.LegendaryAllowedTypes)))
				.ToArray();
			var affixClass = AffixClass(item);
			var forClass = allGroup.Where(a => RollsFor(a, affixClass)).ToArray();
			if (forClass.Any())
				allGroup = forClass;

			if (!allGroup.Any()) return -1;

			int level = Math.Clamp(Math.Max(affixLevel, item.ItemLevel), 1, 70);
			var suitable = allGroup.Where(a => CoversLevel(a, level)).ToArray();
			if (!suitable.Any())
			{
				var below = allGroup.Where(a => a.AffixLevelMin <= level).ToArray();
				if (!below.Any()) return -1;
				int top = below.Max(a => a.AffixLevelMax);
				suitable = below.Where(a => a.AffixLevelMax == top).ToArray();
			}

			if (suitable.TryPickRandom(out var randomAffix))
				return randomAffix.Hash;

			return -1;
		}

		public static void AddAffix(Item item, int affixGbId, bool findFromTotal = false)
		{
			if (affixGbId == -1) return;
			AffixTable definition = null;

			if (findFromTotal)
			{
				definition = AffixesByHash.GetValueOrDefault(affixGbId);
			}
			else
			{
				definition = AffixList.FirstOrDefault(def => def.Hash == affixGbId);

				if (definition == null)
				{
					definition = LegendaryAffixList.FirstOrDefault(def => def.Hash == affixGbId);

				}
			}

			if (definition == null)
			{
				Logger.Warn("Affix {0} was not found!", affixGbId);
				return;
			}

			item.AffixFamilies.Add(definition.AffixFamily0);
			var before = Affix.Snapshot(item, definition);
			List<float> Scores = new List<float>();
			foreach (var effect in definition.AttributeSpecifier)
			{
				if (effect.AttributeId <= 0)
					continue;

				float result;
				float minValue;
				float maxValue;
				if (FormulaScript.Evaluate(effect.Formula.ToArray(), item.RandomGenerator, out result, out minValue, out maxValue))
				{
					var attribute = GameAttributes.Attributes[effect.AttributeId];

					if (effect.AttributeId == 369) continue;
					if (effect.AttributeId == 380)
					{
						result = Math.Max(result, 1f);
						if (definition.Name.Contains("Bracer") && item.GBHandle.GBID == 219884787)
							result = 2;
					}
					float score = (minValue == maxValue ? 0.5f : ((result - minValue) / (maxValue - minValue)));
					Scores.Add(score);
					if (attribute is GameAttributeF)
					{
						var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
						if (effect.SNOParam != -1)
							item.Attributes[attr, effect.SNOParam] += result;
						else
							item.Attributes[attr] += result;
					}
					else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
					{
						var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
						if (effect.SNOParam != -1)
							item.Attributes[attr, effect.SNOParam] += (int)result;
						else
							item.Attributes[attr] += (int)result;
					}
					else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeB)
					{
						var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeB;
						if (result == 1)
							item.Attributes[attr] = true;
						else
							item.Attributes[attr] = false;
					}
				}
			}
			var affix = new Affix(affixGbId);
			affix.Score = (Scores.Count == 0 ? 0 : Scores.Average());
			affix.Record(item, before);
			item.AffixList.Add(affix);
		}

		public static void CloneIntoItem(Item source, Item target)
		{
			target.AffixList.Clear();
			foreach (var affix in source.AffixList)
			{
				var newItemAffix = new Affix(affix.AffixGbid) { Score = affix.Score, Values = affix.Values == null ? null : new(affix.Values) };
				target.AffixList.Add(newItemAffix);
			}
			foreach (var affix in target.AffixList)
			{
				var definition = AffixesByHash[affix.AffixGbid];

				foreach (var effect in definition.AttributeSpecifier)
				{
					if (effect.AttributeId <= 0)
						continue;

					var attribute = GameAttributes.Attributes[effect.AttributeId];

					if (attribute.ScriptFunc != null && !attribute.ScriptedAndSettable)
						continue;

					if (attribute is GameAttributeF)
					{
						var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
						if (effect.SNOParam != -1)
							target.Attributes[attr, effect.SNOParam] = source.Attributes[attr, effect.SNOParam];
						else
							target.Attributes[attr] = source.Attributes[attr];
					}
					else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
					{
						var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
						if (effect.SNOParam != -1)
							target.Attributes[attr, effect.SNOParam] = source.Attributes[attr, effect.SNOParam];
						else
							target.Attributes[attr] = source.Attributes[attr];
					}

				}
			}
		}

		private static List<int> PrefixAffixLists = new List<int> { 214115, 1113787, 130726, 130727, 130761, 130748, 130729, 130730, 130731, 130735, 130734, 214211, 214213, 130737, 130749, 130739, 214091, 130742, 130744, 214093, 130745, 222658, 130740, 214136, 222661, 130746, 130733, 214215, 130752, 130753, 130755, 130756, 214120, 214102, 214088, 130758, 130759, 130760, 214189, 130762, 130763, 214108, 214106, 130764, 214202, 214206, 214209, 130765, 130766 };

		private static List<int> SuffixAffixLists = new List<int> { 214116, 213605, 213606, 213608, 213638, 213610, 213611, 213612, 213613, 213614, 213617, 214212, 214214, 213618, 213619, 213621, 214092, 213622, 213623, 214094, 213624, 222659, 213625, 214137, 222660, 213626, 213615, 214216, 213628, 213629, 213631, 213633, 214121, 214103, 214089, 213635, 213636, 213637, 214197, 213639, 213640, 214109, 214107, 213607, 214203, 214208, 214210, 213641, 213642 };

		public static D3.Items.RareItemName GenerateItemName()
		{
			bool itemIsPrefix = (FastRandom.Instance.Next(0, 2) > 0);
			var randomName = D3.Items.RareItemName.CreateBuilder()
				.SetItemNameIsPrefix(itemIsPrefix)
				.SetSnoAffixStringList(itemIsPrefix ? SuffixAffixLists.PickRandom() : PrefixAffixLists.PickRandom())
				.SetAffixStringListIndex(FastRandom.Instance.Next(0, 6))
				.SetItemStringListIndex(FastRandom.Instance.Next(0, 6));
			return randomName.Build();
		}
	}
}
