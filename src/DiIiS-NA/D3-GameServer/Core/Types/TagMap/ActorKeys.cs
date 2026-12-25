using System.Collections.Generic;
using System.Reflection;

namespace DiIiS_NA.GameServer.Core.Types.TagMap
{
	class ActorKeys
	{
		#region compile a dictionary to access keys from ids. If you need a readable name for a TagID, look up its key and get its name
		private static Dictionary<int, TagKey> tags = new Dictionary<int, TagKey>();

		public static TagKey GetKey(int index)
		{
			return tags.ContainsKey(index) ? tags[index] : null;
		}

		static ActorKeys()
		{
			foreach (FieldInfo field in typeof(ActorKeys).GetFields())
			{
				TagKey key = field.GetValue(null) as TagKey;
				key.Name = field.Name;
				tags.Add(key.ID, key);
			}
		}
		#endregion

		public static TagKeyFloat Scale = new TagKeyFloat(65543);
		public static TagKeyInt TeamID = new TagKeyInt(65556);
		public static TagKeySNO FlippyParticle = new TagKeySNO(65655);
		public static TagKeySNO Flippy = new TagKeySNO(65688);

		public static TagKeySNO Script = new TagKeySNO(65907);

		public static TagKeySNO SoundFootstepGrass = new TagKeySNO(66048);
		public static TagKeySNO SoundFootstepDirt1 = new TagKeySNO(66049);
		public static TagKeySNO SoundFootstepStone1 = new TagKeySNO(66050);
		public static TagKeySNO SoundFootstepMetal1 = new TagKeySNO(66051);
		public static TagKeySNO SoundFootstepWater1 = new TagKeySNO(66052);
		public static TagKeySNO SoundFootstepStone2 = new TagKeySNO(66053);
		public static TagKeySNO SoundFootstepDirt2 = new TagKeySNO(66054);
		public static TagKeySNO SoundFootstepWater2 = new TagKeySNO(66055);
		public static TagKeySNO SoundFootstepMetal2 = new TagKeySNO(66056);
		public static TagKeySNO SoundFootstepStone3 = new TagKeySNO(66057);
		public static TagKeySNO SoundFootstepWater3 = new TagKeySNO(66058);
		public static TagKeySNO SoundFootstepWood = new TagKeySNO(66059);
		public static TagKeySNO SoundFootstepDirt3 = new TagKeySNO(66060);
		public static TagKeySNO SoundFootstepBone = new TagKeySNO(66061);
		public static TagKeySNO SoundFootstepSnow = new TagKeySNO(66062);
		public static TagKeySNO SoundFootstepWater4 = new TagKeySNO(66063);

		public static TagKeySNO SoundFootstepCarpet = new TagKeySNO(69644);

		public static TagKeySNO Projectile = new TagKeySNO(66138);

		public static TagKeyGizmoGroup GizmoGroup = new TagKeyGizmoGroup(66305);
		public static TagKeyInt ClientTargetable = new TagKeyInt(66317);
		public static TagKeyInt DeathAnimationTag = new TagKeyInt(66308);
		public static TagKeySNO DeathPower = new TagKeySNO(66176);
		public static TagKeyInt TriggerOneShot = new TagKeyInt(65840);
		public static TagKeyFloat TriggerDistance = new TagKeyFloat(65817);
		public static TagKeyFloat TriggerBoxX = new TagKeyFloat(65818);
		public static TagKeyFloat TriggerBoxY = new TagKeyFloat(65819);
		public static TagKeyFloat TriggerBoxZ = new TagKeyFloat(65820);
		public static TagKeyInt TriggerShape = new TagKeyInt(65868);
		public static TagKeyInt TriggerCooldown = new TagKeyInt(65822);

		public static TagKeySNO LootTreasureClass = new TagKeySNO(66384);
		public static TagKeySNO ActivationPower = new TagKeySNO(66400);
		public static TagKeySNO WarpProxy = new TagKeySNO(66472);

		public static TagKeySNO Lore = new TagKeySNO(67331);

		public static TagKeySNO MinimapMarker = new TagKeySNO(458752);

		public static TagKeySNO FireEffectGroup = new TagKeySNO(74064);
		public static TagKeySNO ColdEffectGroup = new TagKeySNO(74065);
		public static TagKeySNO LightningEffectGroup = new TagKeySNO(74066);
		public static TagKeySNO PoisonEffectGroup = new TagKeySNO(74067);
		public static TagKeySNO ArcaneEffectGroup = new TagKeySNO(74068);

		public static TagKeySNO LifeStealEffectGroup = new TagKeySNO(74070);
		public static TagKeySNO ManaStealEffectGroup = new TagKeySNO(74071);
		public static TagKeySNO MagicFindEffectGroup = new TagKeySNO(74072);
		public static TagKeySNO GoldFindEffectGroup = new TagKeySNO(74073);
		public static TagKeySNO AttackEffectGroup = new TagKeySNO(74074);
		public static TagKeySNO CastEffectGroup = new TagKeySNO(74075);
		public static TagKeySNO HolyEffectGroup = new TagKeySNO(74076);
		public static TagKeySNO Spell1EffectGroup = new TagKeySNO(74077);
		public static TagKeySNO Spell2EffectGroup = new TagKeySNO(74078);

		public static TagKeySNO SoundImpactSword = new TagKeySNO(90112);
		public static TagKeySNO SoundImpactBlow = new TagKeySNO(90113);
		public static TagKeySNO SoundImpactHtH = new TagKeySNO(90114);
		public static TagKeySNO SoundImpactArrow = new TagKeySNO(90115);

	}

	public class TagKeyGizmoGroup : TagKey { public TagKeyGizmoGroup(int id) : base(id) { } public GizmoGroup GetValue(TagMapEntry entry) { return (GizmoGroup)entry.Int; } }

	public enum GizmoGroup
	{
		Passive = -1,
		Door = 0,
		LootContainer = 1,
		Portal = 2,
		Waypoint = 4,
		CheckPoint = 7,
		Sign = 8,
		Healthwell = 9,
		Shrine = 10,
		TownPortal = 11,
		HearthPortal = 12,
		Headstone = 18,
		ServerProp = 19,
		StartLocations = 20,
		CathedralIdol = 22,
		DestructibleLootContainer = 23,
		PlayerSharedStash = 25,
		Spawner = 28,
		Trigger = 44,
		Destructible = 48,
		Barricade = 56,
		ScriptObject = 57,
		GateGizmo = 59,
		ProximityTriggered = 60,
		ActChangeTempObject = 62,
		Unknown = 63,
		Banner = 64,
		Readable = 65,
		BossPortal = 66,
		QuestLoot = 67,
		Savepoint = 68,
		DungeonStonePortal = 70,
		NephalemAltar = 71,
		LootRunObelisk = 78,
		ExpPool = 79,
		NecroCorpse = 84,
	}
	class DRLGCommandKeys
	{
		public static class Group
		{
			public static TagKeySNO Level = new TagKeySNO(851983);
		}

		public static class AddExit
		{
			public static TagKeySNO ExitWorld = new TagKeySNO(851984);
			public static TagKeySNO CoordinateX = new TagKeySNO(852050);
			public static TagKeySNO CoordinateY = new TagKeySNO(852051);
			public static TagKeySNO TileType = new TagKeySNO(1015813);

		}
	}
}
