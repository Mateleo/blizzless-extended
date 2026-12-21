using System;
using System.Linq;
using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	// The character sheet's Damage, Toughness and Recovery, computed the way the 2.8.0 client computes them for the
	// inventory panel (Diablo III64.exe: damage 0x140738cd0, toughness 0x140739100 / 0x140738f20, recovery
	// 0x1407391f0). The hero profile shows these numbers, and the client only gets them from the server.
	public static class CharacterSheet
	{
		public const int ResistTypes = 6;

		public static float Damage(float mainHand, float mainAps, float offHand, float offAps, float primaryStat,
			float skillBonus, float classBonus, float critChance, float critDamage, float uiDamageIncrease)
		{
			float scale = (1f + skillBonus) * (1f + primaryStat / 100f) * (1f + classBonus) * (1f + critChance * critDamage);
			float dps;
			if (offAps > 1e-6f && mainAps > 1e-6f)
				dps = (mainHand + offHand) * scale / (1f / mainAps + 1f / offAps);
			else
				dps = mainHand * scale * mainAps;
			return dps * (1f + uiDamageIncrease);
		}

		public static float Toughness(float life, float armor, int level, float averageResist, float averageTypeReduction,
			float dodge, float melee, float ranged, float elites)
		{
			float taken = (1f - Ratio(armor, level * 50f)) * (1f - Ratio(averageResist, level * 5f)) * (1f - averageTypeReduction)
				* (1f - dodge) * (1f - (melee + ranged + elites) / 3f);
			return taken > 1e-6f ? life / taken : 0f;
		}

		public static float Recovery(float life, float toughness, float regen, float lifeOnHit, float lifeOnKill, float aps,
			float globeHealthBonus, float globeHealingPercent, float lifeStealDamage)
		{
			if (life <= 1e-6f) return 0f;
			float healing = regen + lifeOnHit * aps + lifeOnKill * 0.16f
				+ toughness * 0.008f * globeHealingPercent + globeHealthBonus * (1f + globeHealingPercent) * 0.08f
				+ lifeStealDamage;
			return healing / life * toughness;
		}

		static float Ratio(float value, float against)
		{
			value = Math.Max(0f, value);
			return value + against > 1e-6f ? value / (value + against) : 0f;
		}

		public static (float Damage, float Toughness, float Recovery) For(Player player)
		{
			var a = player.Attributes;
			int level = Math.Max(1, a[GameAttributes.Effective_Level] > 0 ? a[GameAttributes.Effective_Level] : player.Level);

			float life = a[GameAttributes.Hitpoints_Max_Total];
			float resist = Enumerable.Range(0, ResistTypes).Average(t => a[GameAttributes.Resistance_Total, t]);
			float typeReduction = Enumerable.Range(0, ResistTypes).Average(t => a[GameAttributes.Damage_Percent_Reduction_From_Type, t]);
			float dodge = 0f;
			if (!a[GameAttributes.Cannot_Dodge])
				dodge = Math.Min(1f, 1f - (1f - a[GameAttributes.Dodge_Chance_Bonus_Melee]) * (1f - a[GameAttributes.Dodge_Chance_Bonus])
					+ a[GameAttributes.Dodge_Chance_Bonus_Additive]);
			float toughness = Toughness(life, a[GameAttributes.Armor_Total], level, resist, typeReduction, dodge,
				a[GameAttributes.Damage_Percent_Reduction_From_Melee], a[GameAttributes.Damage_Percent_Reduction_From_Ranged],
				a[GameAttributes.Damage_Percent_Reduction_From_Elites]);

			float total = a[GameAttributes.Damage_Weapon_Min_Total_All] + a[GameAttributes.Damage_Weapon_Delta_Total_All] / 2f;
			float aps = a[GameAttributes.Attacks_Per_Second_Total];
			float mainHand = total, offHand = 0f, offAps = 0f;
			var mh = player.Inventory?.GetEquippedWeapon();
			var oh = player.Inventory?.GetEquippedOffHand();
			if (mh != null && oh != null && !Item.IsOffhand(oh.ItemType) && !Item.IsShield(oh.ItemType) && !Item.IsQuiver(oh.ItemType))
			{
				float mhAps = mh.Attributes[GameAttributes.Attacks_Per_Second_Item], ohAps = oh.Attributes[GameAttributes.Attacks_Per_Second_Item];
				if (mhAps > 0f && ohAps > 0f)
				{
					float mhAttr = Enumerable.Range(0, 7).Sum(t =>
						a[GameAttributes.Damage_Weapon_Min_Total_MainHand, t] + a[GameAttributes.Damage_Weapon_Delta_Total_MainHand, t] / 2f);
					mainHand = mhAttr > 0f ? mhAttr : WeaponAverage(mh);
					offHand = Math.Max(0f, total - mainHand);
					float speed = a[GameAttributes.Attacks_Per_Second_Percent_Subtotal];
					offAps = ohAps * 1.15f * (speed > 0f ? speed : 1f);
				}
			}

			float primary = player.Toon.HeroTable.CoreAttribute switch
			{
				GameBalance.PrimaryAttribute.Strength => a[GameAttributes.Strength_Total],
				GameBalance.PrimaryAttribute.Dexterity => a[GameAttributes.Dexterity_Total],
				GameBalance.PrimaryAttribute.Intelligence => a[GameAttributes.Intelligence_Total],
				_ => 0f,
			};
			float classBonus = player.Toon.Class switch
			{
				DiIiS_NA.LoginServer.Toons.ToonClass.Barbarian => a[GameAttributes.Damage_Percent_Bonus_Barbarian],
				DiIiS_NA.LoginServer.Toons.ToonClass.Crusader => a[GameAttributes.Damage_Percent_Bonus_Crusader],
				DiIiS_NA.LoginServer.Toons.ToonClass.DemonHunter => a[GameAttributes.Damage_Percent_Bonus_Demonhunter],
				DiIiS_NA.LoginServer.Toons.ToonClass.Monk => a[GameAttributes.Damage_Percent_Bonus_Monk],
				DiIiS_NA.LoginServer.Toons.ToonClass.Necromancer => a[GameAttributes.Damage_Percent_Bonus_Necromancer],
				DiIiS_NA.LoginServer.Toons.ToonClass.WitchDoctor => a[GameAttributes.Damage_Percent_Bonus_Witchdoctor],
				DiIiS_NA.LoginServer.Toons.ToonClass.Wizard => a[GameAttributes.Damage_Percent_Bonus_Wizard],
				_ => 0f,
			};
			float capped = a[GameAttributes.Crit_Percent_Base] + a[GameAttributes.Crit_Percent_Bonus_Capped] + a[GameAttributes.Weapon_Crit_Chance_CurrentHand];
			float critChance = Math.Clamp(Math.Min(capped, a[GameAttributes.Crit_Percent_Cap]) + a[GameAttributes.Crit_Percent_Bonus_Uncapped], 0f, 1f);
			float critDamage = 0.5f + a[GameAttributes.Crit_Damage_Percent];
			if (a[GameAttributes.Crit_Damage_Cap] > 1e-6f) critDamage = Math.Min(critDamage, a[GameAttributes.Crit_Damage_Cap]);

			float damage = Damage(mainHand, aps, offHand, offAps, primary, a[GameAttributes.Damage_Percent_All_From_Skills], classBonus,
				critChance, critDamage, a[GameAttributes.UI_Only_Percent_Damage_Increase]);

			float recovery = Recovery(life, toughness, a[GameAttributes.Hitpoints_Regen_Per_Second_Total], a[GameAttributes.Hitpoints_On_Hit],
				a[GameAttributes.Hitpoints_On_Kill_Total], offAps > 0f ? aps / offAps : aps, a[GameAttributes.Health_Globe_Bonus_Health],
				a[GameAttributes.Increased_Health_From_Globes_Percent_Total], damage * a[GameAttributes.Steal_Health_Percent]);
			return (damage, toughness, recovery);
		}

		static float WeaponAverage(Item weapon) => Enumerable.Range(0, 7).Sum(t =>
			weapon.Attributes[GameAttributes.Damage_Weapon_Min_Total, t] + weapon.Attributes[GameAttributes.Damage_Weapon_Delta_Total, t] / 2f);
	}
}
