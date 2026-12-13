using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;
using System;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.SkillsSystem
{
	public class SkillSet
	{
		public ToonClass ToonClass { get; }
		public Toon Toon { get; }
		public Player Player { get; }

		public ActiveSkillSavedData[] ActiveSkills { get; }
		public HotbarButtonData[] HotBarSkills { get; }
		public int[] PassiveSkills { get; }
		public int[] LegendaryPowers { get; }

		protected static readonly Logger Logger = LogManager.CreateLogger();

		public SkillSet(Player player, ToonClass toonClass, Toon toon)
		{
			ToonClass = toonClass;
			Player = player;
			// var dbToon = player.Toon.DBToon;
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
			//}

			HotBarSkills = new HotbarButtonData[6] {
				new() { SNOSkill = ActiveSkills[0].snoSkill, ItemAnn = ActiveSkills[0].snoRune, ItemGBId = -1, RuneType = -1 }, // left-click
				new() { SNOSkill = ActiveSkills[1].snoSkill, ItemAnn = ActiveSkills[1].snoRune, ItemGBId = -1, RuneType = -1 }, // right-click
				new() { SNOSkill = ActiveSkills[2].snoSkill, ItemAnn = ActiveSkills[2].snoRune, ItemGBId = -1, RuneType = -1 }, // bar-1
				new() { SNOSkill = ActiveSkills[3].snoSkill, ItemAnn = ActiveSkills[3].snoRune, ItemGBId = -1, RuneType = -1 }, // bar-2
				new() { SNOSkill = ActiveSkills[4].snoSkill, ItemAnn = ActiveSkills[4].snoRune, ItemGBId = -1, RuneType = -1 }, // bar-3
				new() { SNOSkill = ActiveSkills[5].snoSkill, ItemAnn = ActiveSkills[5].snoRune, ItemGBId = -1, RuneType = -1 }, // bar-4
			};
		}

		public void UpdateSkills(int hotBarIndex, int SNOSkill, int SNORune, Toon toon)
		{
			Logger.MethodTrace(string.Format("Update index {0} skill {1} rune {2}", hotBarIndex, SNOSkill, SNORune));
			if (hotBarIndex is < 0 or > 5 || Player.World.Game.PvP) return;
			Player.UpdateSavedSkills(row =>
			{
				switch (hotBarIndex)
				{
					case 0: row.Skill0 = SNOSkill; row.Rune0 = SNORune; break;
					case 1: row.Skill1 = SNOSkill; row.Rune1 = SNORune; break;
					case 2: row.Skill2 = SNOSkill; row.Rune2 = SNORune; break;
					case 3: row.Skill3 = SNOSkill; row.Rune3 = SNORune; break;
					case 4: row.Skill4 = SNOSkill; row.Rune4 = SNORune; break;
					case 5: row.Skill5 = SNOSkill; row.Rune5 = SNORune; break;
				}
			});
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

		public bool HasPassive(int passiveId) => PassiveSkills.Contains(passiveId);

		public bool HasSkill(int skillId) => ActiveSkills.Any(s => s.snoSkill == skillId);

		public bool HasSkillWithRune(int skillId, int runeId) => ActiveSkills.Any(s => s.snoSkill == skillId && s.snoRune == runeId);
		
		public bool HasItemPassiveProc(int passiveId) => (float)FastRandom.Instance.NextDouble() < Player.Attributes[GameAttributes.Item_Power_Passive, passiveId];
	}
}
