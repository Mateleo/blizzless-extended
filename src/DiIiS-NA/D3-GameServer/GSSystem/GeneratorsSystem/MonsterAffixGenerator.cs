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

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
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

						// Active 2.8.0 random monster affixes have AffixType.Random and positive weight (I2 > 0).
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

		/// <summary>
		/// How many random affixes an elite rolls. Since 2.0 it follows the monster's level, not the difficulty:
		/// one below level 30, two below 50, three below 60, then four.
		/// </summary>
		public static int AffixCountForLevel(int level) => level < 30 ? 1 : level < 50 ? 2 : level < 60 ? 3 : 4;

		public static int AffixCount(Actor monster) => AffixCountForLevel(monster?.Attributes[GameAttributes.Level] ?? 1);

		public static bool IsMarkerAffix(int affixGbid) => MarkerHashes.Contains(affixGbid);

		/// <summary>A defensive affix (Avenger, Health Link, Horde, Illusionist, Juggernaut, Missile Dampening, Shielding...): an elite rolls at most one.</summary>
		public static bool IsDefensive(MonsterAffixesTable def) => def.I7 == 1;

		/// <summary>A crowd-control affix (Jailer, Knockback, Nightmarish, Vortex): an elite rolls at most one.</summary>
		public static bool IsCrowdControl(MonsterAffixesTable def) => def.I8 == 1;

		/// <summary>Whether a rare's minions inherit the affix: only those with a minion power (Arcane Enchanted, Molten, Plagued...).</summary>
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

		public static List<Affix> Generate(Actor monster, int affixesCount, string requiredAffixName = null)
		{
			if (monster == null) return new List<Affix>();

			var selectedGroups = new List<MonsterAffixesTable>();
			if (!string.IsNullOrEmpty(requiredAffixName) && DefsByName.TryGetValue(requiredAffixName, out var required))
				selectedGroups.Add(required);

			// Weighted picks without repeats, at most one defensive and one crowd-control affix: the rest are offensive.
			var pool = AffixList.Where(a => !selectedGroups.Contains(a) && IsEligibleForActor(a, monster)).ToList();
			while (selectedGroups.Count < affixesCount)
			{
				pool.RemoveAll(a => IsDefensive(a) && selectedGroups.Any(IsDefensive) ||
				                    IsCrowdControl(a) && selectedGroups.Any(IsCrowdControl));
				var total = pool.Sum(a => a.I2);
				if (total <= 0) break;
				var roll = FastRandom.Instance.Next(total);
				var pick = pool.First(a => (roll -= a.I2) < 0);
				selectedGroups.Add(pick);
				pool.Remove(pick);
			}

			var markerName = MarkerNameForActor(monster);
			if (markerName != null && DefsByName.TryGetValue(markerName, out var markerDef))
				selectedGroups.Add(markerDef);

			ApplyAffixList(monster, selectedGroups, isMinion: monster is RareMinion, isIllusion: false);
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

			// If the monster was already revealed before affixes were attached (e.g. WorldGenerator.LoadActor
			// calls EnterWorld prior to Generate/CopyAffixes), push the updated RareMonsterNamesMessage now.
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
				// Cast/active affix powers
				case 90566: // Plagued
					brain?.AddPresetPower(231115);
					break;
				case 90144: // Frozen (Champion)
				case 231157: // Frozen (Rare)
					brain?.AddPresetPower(231149);
					break;
				case 155958: // Teleporter
					brain?.AddPresetPower(155959);
					break;
				case 221131: // Desecrator (Champion)
				case 156106: // Desecrator (Rare)
					brain?.AddPresetPower(156105);
					break;
				case 226293: // Waller (Champion)
					brain?.AddPresetPower(226294);
					break;
				case 231117: // Waller (Rare)
					brain?.AddPresetPower(231118);
					break;
				case 226437: // Shielding
					brain?.AddPresetPower(226438);
					break;
				case 221132: // Vortex (Champion)
				case 120306: // Vortex (Rare)
					brain?.AddPresetPower(120305);
					break;
				case 222745: // Jailer (Champion)
				case 222743: // Jailer (Rare)
					brain?.AddPresetPower(222744);
					break;
				case 221130: // Arcane Enchanted (Champion)
				case 214594: // Arcane Enchanted (Rare)
				case 221219: // Arcane Enchanted (Minion)
					brain?.AddPresetPower(214791);
					break;
				case 308319: // Poison Enchanted (Champion)
					brain?.AddPresetPower(308318);
					break;
				case 309247: // Poison Enchanted (Rare)
					brain?.AddPresetPower(309248);
					break;
				case 336178: // Thunderstorm (Champion)
				case 336177: // Thunderstorm (Rare)
					brain?.AddPresetPower(336179);
					break;
				case 215756: // Mortar
					brain?.AddPresetPower(215757);
					break;
				case 345214: // Orbiter (Champion)
					brain?.AddPresetPower(345215);
					break;
				case 343528: // Orbiter (Rare)
					brain?.AddPresetPower(343527);
					break;
				case 349751: // Frozen Pulse (Champion)
				case 328052: // Frozen Pulse (Rare)
					brain?.AddPresetPower(328053);
					break;
				case 337106: // Wormhole
					brain?.AddPresetPower(337107);
					break;
				case 71108: // Illusionist
					if (!isIllusion)
						brain?.AddPresetPower(264185);
					break;

				// Hybrid passive/cast affixes
				case 81420: // Electrified
				case 109899: // Electrified (Minion)
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixElectrified.LightningsBuff(permanent: true));
					break;
				case 230877: // Reflects Damage
					brain?.AddPresetPower(285770);
					break;

				// Permanent / reactive spawn buffs
				case 90314: // Molten
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixMolten.MoltenBuff());
					break;
				case 70650: // Extra Health
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixExtraHealth.ExtraHealthBuff(permanent: true));
					break;
				case 70849: // Fast
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixFast.FastBuff(permanent: true));
					break;
				case 70655: // Knockback
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixKnockback.KnockbackTriggerBuff(permanent: true));
					break;
				case 226289: // Avenger
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixAvenger.AvengerBuff());
					break;
				case 71239: // Health Link
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixHealthLink.HealthLinkBuff());
					break;
				case 226497: // Fire Chains (Linked)
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixFireChains.FireChainsBuff());
					break;
				case 91028: // Missile Dampening
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixMissileDampening.MissileDampeningBuff(permanent: true));
					break;
				case 455436: // Juggernaut
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixJuggernaut.JuggernautBuff());
					break;
				case 247258: // Nightmarish
					world?.BuffManager.AddBuff(monster, monster, new MonsterAffixNightmarish.NightmarishBuff());
					break;
				case 70309: // Vampiric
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
