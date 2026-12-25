using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.SkillsSystem
{
	public readonly record struct SkillUnlockEntry(int Power, int Group, int ReqLevel);

	public class SkillSet
	{
		public ToonClass ToonClass { get; }
		public Toon Toon { get; }
		public Player Player { get; }

		public ActiveSkillSavedData[] ActiveSkills { get; }
		public HotbarButtonData[] HotBarSkills { get; }
		public int[] PassiveSkills { get; }
		private HashSet<int> _itemPassiveSkills;
		public HashSet<int> ItemPassiveSkills => _itemPassiveSkills ??= new();
		public int[] LegendaryPowers { get; }

		protected static readonly Logger Logger = LogManager.CreateLogger();

		public SkillSet(Player player, ToonClass toonClass, Toon toon)
		{
			ToonClass = toonClass;
			Player = player;
			var dbActiveSkills = player.Toon.DbActiveSkills;
			LegendaryPowers = new[] { dbActiveSkills.LegendaryPower0, dbActiveSkills.LegendaryPower1, dbActiveSkills.LegendaryPower2, -1 };
			ActiveSkills = new ActiveSkillSavedData[6]
			{
				new()
				{
					snoSkill = dbActiveSkills.Skill0,
					snoRune = dbActiveSkills.Rune0
				},
				new()
				{
					snoSkill = dbActiveSkills.Skill1,
					snoRune = dbActiveSkills.Rune1
				},
				new()
				{
					snoSkill = dbActiveSkills.Skill2,
					snoRune = dbActiveSkills.Rune2
				},
				new()
				{
					snoSkill = dbActiveSkills.Skill3,
					snoRune = dbActiveSkills.Rune3
				},
				new()
				{
					snoSkill = dbActiveSkills.Skill4,
					snoRune = dbActiveSkills.Rune4
				},
				new()
				{
					snoSkill = dbActiveSkills.Skill5,
					snoRune = dbActiveSkills.Rune5
				},
			};

			PassiveSkills = new int[4] {
				dbActiveSkills.Passive0,
				dbActiveSkills.Passive1,
				dbActiveSkills.Passive2,
				dbActiveSkills.Passive3
			};

			HotBarSkills = new HotbarButtonData[6] {
				new() { SNOSkill = ActiveSkills[0].snoSkill, ItemAnn = ActiveSkills[0].snoRune, ItemGBId = -1, RuneType = -1 },
				new() { SNOSkill = ActiveSkills[1].snoSkill, ItemAnn = ActiveSkills[1].snoRune, ItemGBId = -1, RuneType = -1 },
				new() { SNOSkill = ActiveSkills[2].snoSkill, ItemAnn = ActiveSkills[2].snoRune, ItemGBId = -1, RuneType = -1 },
				new() { SNOSkill = ActiveSkills[3].snoSkill, ItemAnn = ActiveSkills[3].snoRune, ItemGBId = -1, RuneType = -1 },
				new() { SNOSkill = ActiveSkills[4].snoSkill, ItemAnn = ActiveSkills[4].snoRune, ItemGBId = -1, RuneType = -1 },
				new() { SNOSkill = ActiveSkills[5].snoSkill, ItemAnn = ActiveSkills[5].snoRune, ItemGBId = -1, RuneType = -1 },
			};
		}

		public void UpdateSkills(int hotBarIndex, int SNOSkill, int SNORune, Toon toon)
		{
			Logger.MethodTrace(string.Format("Update index {0} skill {1} rune {2}", hotBarIndex, SNOSkill, SNORune));
			if (hotBarIndex is < 0 or > 5 || Player.World.Game.PvP) return;
			Player.UpdateSavedSkills(row => SetSavedSkill(row, hotBarIndex, SNOSkill, SNORune));
		}

		private static void SetSavedSkill(DBActiveSkills row, int hotBarIndex, int snoSkill, int snoRune)
		{
			switch (hotBarIndex)
			{
				case 0: row.Skill0 = snoSkill; row.Rune0 = snoRune; break;
				case 1: row.Skill1 = snoSkill; row.Rune1 = snoRune; break;
				case 2: row.Skill2 = snoSkill; row.Rune2 = snoRune; break;
				case 3: row.Skill3 = snoSkill; row.Rune3 = snoRune; break;
				case 4: row.Skill4 = snoSkill; row.Rune4 = snoRune; break;
				case 5: row.Skill5 = snoSkill; row.Rune5 = snoRune; break;
			}
		}

		public static Dictionary<int, int> GroupSlots(IReadOnlyList<SkillUnlockEntry> kit, int slotCount = 6)
		{
			var slots = new Dictionary<int, int>();
			if (kit == null || kit.Count == 0 || slotCount <= 0) return slots;

			var firstUnlock = new Dictionary<int, (int Level, int Order)>();
			for (var i = 0; i < kit.Count; i++)
			{
				var entry = kit[i];
				if (entry.Power <= 0 || entry.ReqLevel <= 0) continue;
				if (!firstUnlock.TryGetValue(entry.Group, out var cur) || entry.ReqLevel < cur.Level)
					firstUnlock[entry.Group] = (entry.ReqLevel, cur.Level == 0 ? i : cur.Order);
			}

			var slot = 0;
			foreach (var group in firstUnlock.OrderBy(kv => kv.Value.Level).ThenBy(kv => kv.Value.Order))
			{
				if (slot >= slotCount) break;
				slots[group.Key] = slot++;
			}

			return slots;
		}

		public static List<(int Slot, int Power)> SelectUnlockedAssignments(
			IReadOnlyList<SkillUnlockEntry> kit, int previousLevel, int newLevel, ReadOnlySpan<int> currentSlots)
		{
			var assigned = new List<(int Slot, int Power)>();
			if (kit == null || kit.Count == 0 || newLevel <= previousLevel || currentSlots.Length == 0)
				return assigned;

			var slotOfGroup = GroupSlots(kit, currentSlots.Length);
			if (slotOfGroup.Count == 0) return assigned;

			var slots = currentSlots.ToArray();
			for (var level = previousLevel + 1; level <= newLevel; level++)
			{
				for (var i = 0; i < kit.Count; i++)
				{
					var entry = kit[i];
					if (entry.ReqLevel != level || entry.Power <= 0) continue;
					if (!slotOfGroup.TryGetValue(entry.Group, out var slot)) continue;
					if (slots[slot] != -1 || Array.IndexOf(slots, entry.Power) >= 0) continue;

					slots[slot] = entry.Power;
					assigned.Add((slot, entry.Power));
				}
			}

			return assigned;
		}

		public bool AutoAssignUnlockedSkills(int previousLevel, int newLevel)
		{
			if (newLevel <= previousLevel || Player?.Toon?.HeroTable == null) return false;
			var assets = MPQStorage.Data?.Assets;
			if (assets == null ||
				!assets.TryGetValue(SNOGroup.SkillKit, out var kits) ||
				!kits.TryGetValue(Player.Toon.HeroTable.SNOSKillKit0, out var asset) ||
				asset.Data is not SkillKit kit)
				return false;

			var entries = new SkillUnlockEntry[kit.ActiveSkillEntries.Count];
			for (var i = 0; i < kit.ActiveSkillEntries.Count; i++)
			{
				var e = kit.ActiveSkillEntries[i];
				entries[i] = new SkillUnlockEntry(e.SNOPower, e.SkillGroup, e.ReqLevel);
			}

			Span<int> current = stackalloc int[ActiveSkills.Length];
			for (var i = 0; i < ActiveSkills.Length; i++)
				current[i] = ActiveSkills[i].snoSkill;

			var assignments = SelectUnlockedAssignments(entries, previousLevel, newLevel, current);
			if (assignments.Count == 0) return false;

			foreach (var (slot, power) in assignments)
			{
				ActiveSkills[slot].snoSkill = power;
				ActiveSkills[slot].snoRune = -1;
				HotBarSkills[slot].SNOSkill = power;
				HotBarSkills[slot].ItemAnn = -1;
				HotBarSkills[slot].RuneType = -1;
			}

			if (!Player.World.Game.PvP)
			{
				Player.UpdateSavedSkills(row =>
				{
					foreach (var (slot, power) in assignments)
						SetSavedSkill(row, slot, power, -1);
				});
			}

			return true;
		}

		public void SwitchUpdateSkills(int SkillIndex, int SNOSkill, int SNORune, Toon toon)
		{
			Logger.Debug("SkillSet: SwitchUpdateSkill skillindex {0} Newskill {1}", SkillIndex, SNOSkill);
			HotBarSkills[SkillIndex].SNOSkill = SNOSkill;
			UpdateSkills(SkillIndex, SNOSkill, SNORune, toon);
		}

		public void UpdatePassiveSkills(Toon toon)
		{
			Logger.Debug("Update passive to {0} {1} {2} {3}", PassiveSkills[0], PassiveSkills[1], PassiveSkills[2], PassiveSkills[3]);
			if (Player.World.Game.PvP) return;
			var (p0, p1, p2, p3) = (PassiveSkills[0], PassiveSkills[1], PassiveSkills[2], PassiveSkills[3]);
			Player.UpdateSavedSkills(row =>
			{
				row.Passive0 = p0;
				row.Passive1 = p1;
				row.Passive2 = p2;
				row.Passive3 = p3;
			});
		}

		public bool HasPassive(int passiveId) => PassiveSkills.Contains(passiveId) || (_itemPassiveSkills?.Contains(passiveId) ?? false);

		public bool HasSkill(int skillId) => ActiveSkills.Any(s => s.snoSkill == skillId);

		public bool HasSkillWithRune(int skillId, int runeId) => ActiveSkills.Any(s => s.snoSkill == skillId && s.snoRune == runeId);

		public bool HasItemPassiveProc(int passiveId) => (float)FastRandom.Instance.NextDouble() < Player.Attributes[GameAttributes.Item_Power_Passive, passiveId];
	}
}
