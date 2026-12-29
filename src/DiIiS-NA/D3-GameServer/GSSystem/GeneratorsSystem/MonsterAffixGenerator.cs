using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using MonsterFF = DiIiS_NA.Core.MPQ.FileFormats.Monster;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	internal static class MonsterAffixRules
	{
		public static int AffixCountForLevel(int level) => level < 30 ? 1 : level < 50 ? 2 : level < 60 ? 3 : 4;

		// MonsterAffixes.gam stores a 70-entry per-level mask in BS[0..69] (levels 1..70); BS[70..98] are zero.
		public static bool IsAllowedAtLevel(byte[] levelMask, int level)
		{
			if (levelMask == null || levelMask.Length == 0) return true;
			int idx = Math.Clamp(level - 1, 0, Math.Min(69, levelMask.Length - 1));
			return levelMask[idx] != 0;
		}

		public static List<T> Select<T>(
			IEnumerable<T> pool,
			int targetCount,
			Func<T, int> weight,
			Func<T, bool> isDefensive,
			Func<T, bool> isCrowdControl,
			Func<T, int> hash,
			Func<int, int> nextInt,
			ICollection<T> seed = null)
		{
			var selected = seed != null ? new List<T>(seed) : new List<T>();
			var selectedHashes = new HashSet<int>(selected.Select(hash));
			var remaining = pool.Where(a => !selectedHashes.Contains(hash(a)) && weight(a) > 0).ToList();

			while (selected.Count < targetCount)
			{
				bool hasDef = selected.Any(isDefensive);
				bool hasCc = selected.Any(isCrowdControl);
				remaining.RemoveAll(a => (isDefensive(a) && hasDef) || (isCrowdControl(a) && hasCc));
				int total = remaining.Sum(weight);
				if (total <= 0) break;
				int roll = nextInt(total);
				var pick = remaining.First(a => (roll -= weight(a)) < 0);
				selected.Add(pick);
				remaining.Remove(pick);
			}

			return selected;
		}
	}

	static class MonsterAffixGenerator
	{
		public static readonly Logger Logger = LogManager.CreateLogger();

		private static readonly List<MonsterAffixesTable> AffixList = new();
		private static readonly Dictionary<int, MonsterAffixesTable> DefsByHash = new();
		private static readonly Dictionary<string, MonsterAffixesTable> DefsByName = new(StringComparer.OrdinalIgnoreCase);
		private static readonly HashSet<int> MarkerHashes = new();
		private static readonly List<MonsterNamesTable> NamesList = new();

		private static readonly string[] MarkerNames = { "ChampionBase", "Unique", "Rare", "Minion" };

		static MonsterAffixGenerator()
		{
			foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
			{
				if (asset.Data is not GameBalance data) continue;

				if (data.Type == BalanceType.MonsterAffixes && data.MonsterAffixes != null)
				{
					foreach (var affixDef in data.MonsterAffixes)
					{
						DefsByHash[affixDef.Hash] = affixDef;
						if (!string.IsNullOrEmpty(affixDef.Name))
							DefsByName[affixDef.Name] = affixDef;

						if (MarkerNames.Contains(affixDef.Name))
						{
							MarkerHashes.Add(affixDef.Hash);
							continue;
						}

						if (affixDef.AffixType == AffixType.Random && affixDef.I2 > 0)
							AffixList.Add(affixDef);
					}
				}

				if (data.Type == BalanceType.MonsterNames && data.RareMonsterNames != null)
				{
					foreach (var nameDef in data.RareMonsterNames)
					{
						if (nameDef.Name.Contains("Prefix004")) continue;
						if (nameDef.Name.Contains("Suffix004")) continue;
						if (nameDef.Name == "MultishotPrefix001") continue;
						if (nameDef.Name == "PowerfulPrefix001") continue;
						if (nameDef.Name == "PowerfulPrefix002") continue;
						if (nameDef.Name == "DamageAuraPrefix002") continue;
						if (nameDef.Name == "MultishotPrefix003") continue;
						if (nameDef.Name == "MultishotSuffix") continue;
						if (nameDef.Name == "DamageAuraPrefix003") continue;
						if (nameDef.Name.Contains("LifeLinkPrefix")) continue;
						if (nameDef.Name.Contains("StoneskinPrefix")) continue;
						if (nameDef.Name.Contains("ManaLeech")) continue;
						if (nameDef.Name.Contains("Shaman")) continue;
						if (nameDef.Name.Contains("BallistaSuffix")) continue;
						NamesList.Add(nameDef);
					}
				}
			}
		}

		public static IReadOnlyList<MonsterAffixesTable> AllRandomAffixes => AffixList;

		public static int AffixCountForLevel(int level) => MonsterAffixRules.AffixCountForLevel(level);

		public static int AffixCount(Actor monster) => AffixCountForLevel(monster?.Attributes[GameAttributes.Level] ?? 1);

		public static bool IsMarkerAffix(int affixGbid) => MarkerHashes.Contains(affixGbid);

		public static bool IsDefensive(MonsterAffixesTable def) => def.I7 == 1;

		public static bool IsCrowdControl(MonsterAffixesTable def) => def.I8 == 1;

		public static bool IsAllowedAtLevel(MonsterAffixesTable def, int level) =>
			def != null && MonsterAffixRules.IsAllowedAtLevel(def.BS, level);

		public static bool MinionsInherit(MonsterAffixesTable def) => def.SNOOnSpawnPowerMinion > 0;

		public static MonsterAffixesTable FindAffix(string name) =>
			!string.IsNullOrEmpty(name) && DefsByName.TryGetValue(name, out var def) ? def : null;

		public static MonsterAffixesTable FindAffix(int hash) =>
			DefsByHash.TryGetValue(hash, out var def) ? def : null;

		public static int[] BuildRareMonsterAffixesArray(Actor monster)
		{
			var affixGbids = new int[8] { -1, -1, -1, -1, -1, -1, -1, -1 };
			if (monster?.AffixList == null) return affixGbids;
			int idx = 0;
			foreach (var affix in monster.AffixList)
			{
				if (IsMarkerAffix(affix.AffixGbid)) continue;
				if (idx >= affixGbids.Length) break;
				affixGbids[idx++] = affix.AffixGbid;
			}
			return affixGbids;
		}

		private static bool IsEligibleForActor(MonsterAffixesTable def, Actor monster)
		{
			if (def.MonsterAffix == MonsterAffix.All) return true;
			if (def.MonsterAffix == MonsterAffix.Champions) return monster is Champion;
			if (def.MonsterAffix == MonsterAffix.Rares) return monster is Rare;
			return false;
		}

		private static string MarkerNameForActor(Actor monster) => monster switch
		{
			Champion => "ChampionBase",
			Unique => "Unique",
			Rare => "Rare",
			RareMinion => "Minion",
			_ => null
		};

		private static MonsterFF GetMonsterData(Actor monster) =>
			monster is Living living && living.Monster.IsValid ? living.Monster.Target as MonsterFF : null;

		private static bool IsDisallowedForMonster(MonsterAffixesTable def, MonsterFF monsterData)
		{
			var disallowed = monsterData?.GBIdDisallowedAffixes;
			if (disallowed == null) return false;
			for (int i = 0; i < disallowed.Length; i++)
				if (disallowed[i] != -1 && disallowed[i] != 0 && disallowed[i] == def.Hash)
					return true;
			return false;
		}

		public static List<MonsterAffixesTable> FixedAffixes(Actor monster)
		{
			var fixedDefs = new List<MonsterAffixesTable>();
			var monsterData = GetMonsterData(monster);
			if (monsterData?.GBIdAffixes == null) return fixedDefs;

			var seen = new HashSet<int>();
			foreach (int hash in monsterData.GBIdAffixes)
			{
				if (hash == -1 || hash == 0) continue;
				if (IsMarkerAffix(hash) || !seen.Add(hash)) continue;
				if (DefsByHash.TryGetValue(hash, out var def))
					fixedDefs.Add(def);
			}
			return fixedDefs;
		}

		public static List<Affix> Generate(Actor monster, int affixesCount, string requiredAffixName = null)
		{
			if (monster == null) return new List<Affix>();

			var monsterData = GetMonsterData(monster);
			int level = monster.Attributes[GameAttributes.Level];
			if (level <= 0) level = 1;

			var seed = new List<MonsterAffixesTable>();
			if (!string.IsNullOrEmpty(requiredAffixName) && DefsByName.TryGetValue(requiredAffixName, out var required))
				seed.Add(required);

			var selectedGroups = MonsterAffixRules.Select(
				AffixList.Where(a => IsEligibleForActor(a, monster) && IsAllowedAtLevel(a, level) && !IsDisallowedForMonster(a, monsterData)),
				affixesCount,
				a => a.I2,
				IsDefensive,
				IsCrowdControl,
				a => a.Hash,
				total => FastRandom.Instance.Next(total),
				seed);

			var markerName = MarkerNameForActor(monster);
			if (markerName != null && DefsByName.TryGetValue(markerName, out var markerDef))
				selectedGroups.Add(markerDef);

			ApplyAffixList(monster, selectedGroups, isMinion: monster is RareMinion, isIllusion: false);
			return monster.AffixList;
		}

		// Uniques take their authored Monster.GBIdAffixes plus Monster.RandomAffixes random rolls (usually 0).
		public static List<Affix> GenerateForUnique(Actor monster)
		{
			if (monster == null) return new List<Affix>();

			var monsterData = GetMonsterData(monster);
			var fixedDefs = FixedAffixes(monster);
			int randomCount = Math.Max(0, monsterData?.RandomAffixes ?? 0);

			List<MonsterAffixesTable> selectedGroups;
			if (randomCount > 0)
			{
				int level = monster.Attributes[GameAttributes.Level];
				if (level <= 0) level = 1;
				selectedGroups = MonsterAffixRules.Select(
					AffixList.Where(a => IsEligibleForActor(a, monster) && IsAllowedAtLevel(a, level) && !IsDisallowedForMonster(a, monsterData)),
					fixedDefs.Count + randomCount,
					a => a.I2,
					IsDefensive,
					IsCrowdControl,
					a => a.Hash,
					total => FastRandom.Instance.Next(total),
					fixedDefs);
			}
			else
			{
				selectedGroups = fixedDefs;
			}

			var markerName = MarkerNameForActor(monster);
			if (markerName != null && DefsByName.TryGetValue(markerName, out var markerDef))
				selectedGroups.Add(markerDef);

			ApplyAffixList(monster, selectedGroups, isMinion: false, isIllusion: false);
			return monster.AffixList;
		}

		public static void CopyAffixes(Actor monster, List<Affix> affixList, bool isIllusion = false)
		{
			if (monster == null || affixList == null) return;

			var defs = new List<MonsterAffixesTable>();
			foreach (var affix in affixList)
			{
				if (IsMarkerAffix(affix.AffixGbid)) continue;
				if (!DefsByHash.TryGetValue(affix.AffixGbid, out var def)) continue;
				if (isIllusion && (def.Name == "Illusionist" || def.Name == "Horde")) continue;
				if (monster is RareMinion && !MinionsInherit(def)) continue;
				defs.Add(def);
			}

			var markerName = MarkerNameForActor(monster);
			if (markerName != null && DefsByName.TryGetValue(markerName, out var markerDef))
				defs.Add(markerDef);

			ApplyAffixList(monster, defs, isMinion: monster is RareMinion, isIllusion: isIllusion);
		}

		private static void ApplyAffixList(Actor monster, IEnumerable<MonsterAffixesTable> defs, bool isMinion, bool isIllusion)
		{
			monster.AffixList.Clear();
			foreach (var def in defs)
			{
				if (def == null) continue;
				monster.AffixList.Add(new Affix(def.Hash));

				var attrList = isMinion && def.MinionAttributes.Any(e => e.AttributeId > 0)
					? def.MinionAttributes
					: def.Attributes;
				ApplyAttributes(monster, attrList);

				int spawnPower = isMinion
					? def.SNOOnSpawnPowerMinion
					: (monster is Rare
						? (def.SNOOnSpawnPowerRare > 0 ? def.SNOOnSpawnPowerRare : def.SNOOnSpawnPowerChampion)
						: (def.SNOOnSpawnPowerChampion > 0 ? def.SNOOnSpawnPowerChampion : def.SNOOnSpawnPowerRare));

				if (spawnPower > 0)
					ActivateAffixPower(monster, spawnPower, isIllusion);
			}

			if (monster is Monster mob && (mob is Champion or Rare or RareMinion or Unique) && mob.World != null && BuildRareMonsterAffixesArray(mob)[0] != -1)
			{
				mob.World.BroadcastIfRevealed(plr => mob.CreateRareNamesMessage(plr), mob);
			}
		}

		private static void ApplyAttributes(Actor monster, AttributeSpecifier[] effects)
		{
			if (effects == null) return;
			foreach (var effect in effects)
			{
				if (effect.AttributeId <= 0) continue;
				if (!FormulaScript.Evaluate(effect.Formula.ToArray(), new ItemRandomHelper(FastRandom.Instance.Next()), out float result))
					continue;

				var attrBase = GameAttributes.Attributes[effect.AttributeId];
				if (attrBase is GameAttributeF attrF)
				{
					if (effect.SNOParam != -1) monster.Attributes[attrF, effect.SNOParam] += result;
					else monster.Attributes[attrF] += result;
				}
				else if (attrBase is GameAttributeI attrI)
				{
					if (effect.SNOParam != -1) monster.Attributes[attrI, effect.SNOParam] += (int)result;
					else monster.Attributes[attrI] += (int)result;
				}
			}
		}

		private static void ActivateAffixPower(Actor monster, int spawnPower, bool isIllusion)
		{
			var brain = (monster as Monster)?.Brain as MonsterBrain;
			var world = monster.World;

			switch (spawnPower)
			{
				case 90566:
					brain?.AddPresetPower(231115);
					break;
				case 90144:
				case 231157:
					brain?.AddPresetPower(231149);
					break;
				case 155958:
					brain?.AddPresetPower(155959);
					break;
				case 221131:
				case 156106:
					brain?.AddPresetPower(156105);
					break;
				case 226293:
					brain?.AddPresetPower(226294);
					break;
				case 231117:
					brain?.AddPresetPower(231118);
					break;
				case 226437:
					brain?.AddPresetPower(226438);
					break;
				case 221132:
				case 120306:
					brain?.AddPresetPower(120305);
					break;
				case 222745:
				case 222743:
					brain?.AddPresetPower(222744);
					break;
				case 221130:
				case 214594:
				case 221219:
					brain?.AddPresetPower(214791);
					break;
				case 308319:
					brain?.AddPresetPower(308318);
					break;
				case 309247:
					brain?.AddPresetPower(309248);
					break;
				case 336178:
				case 336177:
					brain?.AddPresetPower(336179);
					break;
				case 215756:
					brain?.AddPresetPower(215757);
					break;
				case 345214:
					brain?.AddPresetPower(345215);
					break;
				case 343528:
					brain?.AddPresetPower(343527);
					break;
				case 349751:
				case 328052:
					brain?.AddPresetPower(328053);
					break;
				case 337106:
					brain?.AddPresetPower(337107);
					break;
				case 71108:
					if (!isIllusion)
						brain?.AddPresetPower(264185);
					break;

				case 81420:
				case 109899:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixElectrified.LightningsBuff(permanent: true));
					break;
				case 230877:
					brain?.AddPresetPower(285770);
					break;

				case 90314:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixMolten.MoltenBuff());
					break;
				case 70650:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixExtraHealth.ExtraHealthBuff(permanent: true));
					break;
				case 70849:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixFast.FastBuff(permanent: true));
					break;
				case 70655:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixKnockback.KnockbackTriggerBuff(permanent: true));
					break;
				case 226289:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixAvenger.AvengerBuff());
					break;
				case 71239:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixHealthLink.HealthLinkBuff());
					break;
				case 226497:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixFireChains.FireChainsBuff());
					break;
				case 91028:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixMissileDampening.MissileDampeningBuff(permanent: true));
					break;
				case 455436:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixJuggernaut.JuggernautBuff());
					break;
				case 247258:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixNightmarish.NightmarishBuff());
					break;
				case 70309:
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixVampiric.VampiricBuff());
					break;
			}
		}

		public static int GeneratePrefixName()
		{
			var randomPrefix = NamesList.Where(n => n.AffixType == AffixType.Prefix).PickRandom();
			return randomPrefix.Hash;
		}

		public static int GenerateSuffixName()
		{
			var randomPrefix = NamesList.Where(n => n.AffixType == AffixType.Suffix).PickRandom();
			return randomPrefix.Hash;
		}
	}
}
