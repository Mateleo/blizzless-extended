using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;
using static DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// One Challenge Rift build: the hero everyone plays that week (class, worn items, skills, passives, Kanai's Cube
	/// powers) and the fixed Greater Rift it runs (tileset, tier) with the time to beat.
	/// </summary>
	public sealed record ChallengeBuild(
		ToonClass Class,
		bool Female,
		string HeroName,
		(EquipmentSlotId Slot, string Item)[] Items,
		(int Skill, int Rune)[] Skills,
		int[] Passives,
		string[] CubePowers,
		WorldSno Floor,
		int Tier,
		int TargetMs)
	{
		public int ItemGbid(EquipmentSlotId slot) =>
			Items.Where(i => i.Slot == slot).Select(i => StringHashHelper.HashItemName(i.Item)).DefaultIfEmpty(-1).First();
	}

	/// <summary>
	/// The challenge of one week. Challenges change every Tuesday 00:00 UTC; challenge 1 started on
	/// <see cref="Epoch"/>, and the builds rotate in order. The rift is generated from <see cref="Seed"/>, so every
	/// attempt and every player that week meets the same layout, monsters and guardian.
	/// </summary>
	public sealed class ChallengeRiftWeek
	{
		public static readonly DateTime Epoch = new(2026, 1, 6, 0, 0, 0, DateTimeKind.Utc); // a Tuesday

		public int Number { get; }
		public DateTime StartUtc => Epoch.AddDays(7 * (Number - 1));
		public DateTime EndUtc => StartUtc.AddDays(7);
		public ChallengeBuild Build => ChallengeRifts.Builds[(Number - 1) % ChallengeRifts.Builds.Length];
		public int Seed => unchecked(Number * 1000003 + 7919);

		private ChallengeRiftWeek(int number) => Number = Math.Max(1, number);

		public static ChallengeRiftWeek At(DateTime utc) => new((int)Math.Floor((utc - Epoch).TotalDays / 7) + 1);
		public static ChallengeRiftWeek ForNumber(int number) => new(number);
		public static ChallengeRiftWeek Current => At(UtcNow());
		/// <summary>The clock that picks the week (the checks move it to play every build).</summary>
		public static Func<DateTime> UtcNow = () => DateTime.UtcNow;
	}

	/// <summary>One run of a Challenge Rift game: started at the obelisk, timed from the first step into the rift.</summary>
	public sealed class ChallengeRun
	{
		public WorldSno Floor;
		/// <summary>The game tick of the first step into the rift, null before it.</summary>
		public int? StartTick;
		public bool Finished;
		public int CompletionMs;
		public bool BeatTarget;
		/// <summary>What a kill's rift progress is multiplied by (see ChallengeRifts.ShareToKill).</summary>
		public float ProgressScale = 1;
		public HashSet<ulong> Rewarded = new();
	}

	/// <summary>
	/// Challenge Rifts (#186). The client's Challenge Rifts mode creates a game of type 6 (Game.Mode.ChallengeRift)
	/// that starts in the Challenge Hub. Each player there plays the week's build on the account's hidden challenge
	/// hero (DBToon.ChallengeHero, never listed or saved into the real hero), rebuilt at every join. The obelisk opens
	/// the week's seeded Greater Rift; killing its guardian stops the clock, shows the Challenge Rift victory screen
	/// against the time to beat and, the first time a player beats it that week, mails the Challenge Rift cache
	/// (ChallengeRiftRewardBag) to the hero they came in with. Challenge rifts give no experience and no loot.
	/// </summary>
	public static class ChallengeRifts
	{
		private static readonly Logger Logger = LogManager.CreateLogger(nameof(ChallengeRifts));

		/// <summary>The weekly quest: 1 kill monsters, 3 kill the guardian, 10 talk (End or EndFail), 5 done.</summary>
		public const int QuestSno = 416175;
		private const float ShareToKill = 0.5f;
		private const int TimedEvent = 0x0005D6EA; // the rift clock
		public const int RiftLevelArea = 288482;
		public const int HubLevelArea = 415369; // Weekly_Challenge_Hub
		public const int ConversationEnd = 470872, ConversationEndFail = 473881, ConversationBossAlert = 472123,
			ConversationStartBanter = 472131;
		public static readonly int RewardBagGbid = StringHashHelper.HashItemName("ChallengeRiftRewardBag");

		private static readonly (EquipmentSlotId, string)[] Jewelry =
		{
			(EquipmentSlotId.Neck, "Unique_Amulet_007_x1"), (EquipmentSlotId.Ring_left, "P4_Unique_Ring_001"),
			(EquipmentSlotId.Ring_right, "P4_Unique_Ring_002"), (EquipmentSlotId.Belt, "Unique_Belt_006_x1"),
			(EquipmentSlotId.Bracers, "Unique_Bracer_010_x1"),
		};

		private static (EquipmentSlotId, string)[] Gear(string helm, string shoulders, string chest, string gloves,
			string pants, string boots, string mainHand, string offHand) =>
			new[]
			{
				(EquipmentSlotId.Helm, helm), (EquipmentSlotId.Shoulders, shoulders), (EquipmentSlotId.Chest, chest),
				(EquipmentSlotId.Hands, gloves), (EquipmentSlotId.Legs, pants), (EquipmentSlotId.Feet, boots),
				(EquipmentSlotId.Main_Hand, mainHand), (EquipmentSlotId.Off_Hand, offHand),
			}.Where(i => i.Item2 != null).Concat(Jewelry).ToArray();

		private static (EquipmentSlotId, string)[] SetGear(string set, string mainHand, string offHand) =>
			Gear($"{set}Helm", $"{set}Shoulders", $"{set}Chest", $"{set}Gloves", $"{set}Pants", $"{set}Boots", mainHand, offHand);

		/// <summary>The builds, one per week in turn. Every item name is checked against the game data (`challengerift`).</summary>
		public static readonly ChallengeBuild[] Builds =
		{
			// The witch doctor a real 2.8.0 challenge served (its skills and items, 5:18 to beat).
			new(ToonClass.WitchDoctor, false, "Zunimassa",
				Gear("P68_Unique_Helm_Set_04", "P68_Unique_Shoulder_Set_04", "P68_Unique_Chest_Set_04", "P68_Unique_Gloves_Set_04",
					"P68_Unique_Pants_Set_04", "P68_Unique_Boots_Set_04", "Unique_Sword_1H_112_x1", "P68_Unique_Mojo_003"),
				new[] { (108506, 4), (69867, 1), (67668, 4), (106237, 0), (117402, 4), (67616, 1) },
				new[] { 208628, 208639, 208594, 218191 }, Array.Empty<string>(),
				WorldSno.x1_lr_tileset_westmarch, 5, 318566),
			new(ToonClass.Barbarian, false, "Korlic",
				Gear("P68_Unique_Helm_Set_05", "P68_Unique_Shoulder_Set_05", "P68_Unique_Chest_Set_05", "P68_Unique_Gloves_Set_05",
					"P68_Unique_Pants_Set_05", "P68_Unique_Boots_Set_05", "Unique_Mighty_2H_010_x1", null),
				new[] { (Barbarian.FuryGenerators.Frenzy, 0), (Barbarian.FurySpenders.Whirlwind, 2), (Barbarian.FurySpenders.Sprint, 1),
					(Barbarian.FurySpenders.BattleRage, 0), (Barbarian.Situational.WrathOfTheBerserker, 1), (Barbarian.Situational.IgnorePain, 0) },
				new[] { Barbarian.Passives.Ruthless, Barbarian.Passives.WeaponsMaster, Barbarian.Passives.BerserkerRage, Barbarian.Passives.Animosity },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_fortress_large, 10, 330000),
			new(ToonClass.Wizard, true, "Tal Rasha",
				Gear("P68_Unique_Helm_Set_03", "P68_Unique_Shoulder_Set_03", "P68_Unique_Chest_Set_03", "P68_Unique_Gloves_Set_03",
					"P68_Unique_Pants_Set_03", "P68_Unique_Boots_Set_03", "Unique_Wand_012_x1", "Unique_Orb_011_x1"),
				new[] { (Wizard.Signature.MagicMissile, 0), (Wizard.Offensive.ArcaneOrb, 1), (Wizard.Offensive.Meteor, 0),
					(Wizard.Utility.FrostNova, 0), (Wizard.Utility.DiamondSkin, 0), (Wizard.Utility.Teleport, 0) },
				new[] { Wizard.Passives.GlassCannon, Wizard.Passives.Evocation, Wizard.Passives.AstralPresence, Wizard.Passives.Blur },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_zoltruins, 12, 330000),
			new(ToonClass.Crusader, false, "Akkhan",
				Gear("P67_Unique_Helm_Set_01", "P67_Unique_Shoulder_Set_01", "P67_Unique_Chest_Set_01", "P67_Unique_Gloves_Set_01",
					"P67_Unique_Pants_Set_01", "P67_Unique_Boots_Set_01", "Unique_Flail_1H_101_x1", "Unique_Shield_012_x1"),
				new[] { (Crusader.FaithGenerators.Punish, 0), (Crusader.FaithSpenders.BlessedHammer, 0), (Crusader.FaithSpenders.FallingSword, 0),
					(Crusader.Situational.IronSkin, 0), (Crusader.Situational.LawsOfValor, 0), (Crusader.Situational.Consecration, 0) },
				new[] { Crusader.Passives.HeavenlyStrength, Crusader.Passives.Fervor, Crusader.Passives.HolyCause, Crusader.Passives.Wrathful },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_icecave, 7, 330000),
			new(ToonClass.Monk, true, "Inna",
				Gear("P67_Unique_Helm_Set_02", "P67_Unique_Shoulder_Set_02", "P67_Unique_Chest_Set_02", "P67_Unique_Gloves_Set_02",
					"P67_Unique_Pants_Set_02", "P67_Unique_Boots_Set_02", "P4_Unique_Fist_102", "P4_Unique_Fist_102"),
				new[] { (Monk.SpiritGenerator.FistsOfThunder, 0), (Monk.SpiritSpenders.WaveOfLight, 0), (Monk.SpiritSpenders.DashingStrike, 0),
					(Monk.SpiritSpenders.BlindingFlash, 0), (Monk.SpiritSpenders.Serenity, 0), (Monk.Mantras.MantraOfConviction, 0) },
				new[] { Monk.Passives.Resolve, Monk.Passives.SeizeTheInitiative, Monk.Passives.ExaltedSoul, Monk.Passives.FleetFooted },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_hexmaze, 10, 330000),
			new(ToonClass.DemonHunter, false, "Natalya",
				Gear("P69_Unique_Helm_Set_06", "P69_Unique_Shoulder_Set_06", "P69_Unique_Chest_Set_06", "P69_Unique_Gloves_Set_06",
					"P69_Unique_Pants_Set_06", "P69_Unique_Boots_Set_06", "Unique_HandXBow_001_x1", "Unique_Quiver_101_x1"),
				new[] { (DemonHunter.HatredGenerators.HungeringArrow, 0), (DemonHunter.HatredSpenders.Multishot, 0),
					(DemonHunter.HatredSpenders.Chakram, 0), (DemonHunter.Discipline.Vault, 0), (DemonHunter.Discipline.Companion, 0),
					(DemonHunter.Discipline.ShadowPower, 0) },
				new[] { DemonHunter.Passives.SteadyAim, DemonHunter.Passives.Archery, DemonHunter.Passives.CullTheWeak, DemonHunter.Passives.Awareness },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_crypt, 12, 330000),
			new(ToonClass.Necromancer, true, "Rathma",
				Gear("P69_Necro_Set_5_Helm", "P69_Necro_Set_5_Shoulders", "P69_Necro_Set_5_Chest", "P69_Necro_Set_5_Gloves",
					"P69_Necro_Set_5_Pants", "P69_Necro_Set_5_Boots", "P61_Unique_Scythe2H_04", null),
				new[] { (Necromancer.MainSkills.BoneSpikes, 0), (Necromancer.SecondrySkills.BoneSpear, 0), (Necromancer.ExtraSkills.CommandSkeleton, 0),
					(Necromancer.ExtraSkills.BoneArmor, 0), (Necromancer.ExtraSkills.BloodRush, 0), (Necromancer.ExtraSkills.Simulacrum, 0) },
				new[] { Necromancer.Passives.SwiftHarvesting, Necromancer.Passives.BloodIsPower, Necromancer.Passives.StandAlone,
					Necromancer.Passives.DarkReaping },
				Array.Empty<string>(), WorldSno.x1_lr_tileset_corruptspire, 5, 330000),
		};

		#region Hero

		/// <summary>
		/// The account's challenge hero, rebuilt for the week's build: level 70, no item, the build's skills and passives.
		/// Its gear is cooked by <see cref="Outfit"/> once the player exists. One hidden hero per account and class.
		/// </summary>
		public static Toon PrepareHero(Toon entering, ChallengeRiftWeek week)
		{
			var build = week.Build;
			var account = entering.GameAccount.DBGameAccount;
			var dbToon = DBSessions.SessionQueryWhere<DBToon>(t =>
					t.DBGameAccount.Id == account.Id && t.ChallengeHero && t.Class == build.Class)
				.OrderBy(t => t.Id).FirstOrDefault();
			if (dbToon == null)
			{
				dbToon = new DBToon
				{
					Class = build.Class,
					Name = build.HeroName,
					Flags = build.Female ? ToonFlags.Female : ToonFlags.Male,
					CurrentQuestId = -1,
					CurrentQuestStepId = -1,
					CurrentAct = 3000,
					Lore = Array.Empty<byte>(),
					Stats = "0;0;0;0;0;0",
					DBGameAccount = account,
					Cosmetic1 = -1, Cosmetic2 = -1, Cosmetic3 = -1, Cosmetic4 = -1,
					WingsActive = -1,
				};
				ResetRow(dbToon, build);
				DBSessions.SessionSave(dbToon);
				DBSessions.SessionSave(new DBActiveSkills { DBToon = dbToon });
				for (int hireling = 1; hireling <= 3; hireling++)
					DBSessions.SessionSave(new DBHireling
					{
						Class = hireling, DBToon = dbToon, Skill1SNOId = -1, Skill2SNOId = -1, Skill3SNOId = -1, Skill4SNOId = -1
					});
			}
			else
			{
				ResetRow(dbToon, build);
				DBSessions.SessionUpdate(dbToon);
			}

			// Last time's gear and whatever it picked up go; the build's gear is cooked again (Outfit).
			foreach (var item in DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon != null && i.DBToon.Id == dbToon.Id))
				DBSessions.SessionDelete(item);

			var skills = DBSessions.SessionQuerySingle<DBActiveSkills>(s => s.DBToon.Id == dbToon.Id)
			             ?? new DBActiveSkills { DBToon = dbToon };
			int Skill(int i) => i < build.Skills.Length ? build.Skills[i].Skill : -1;
			int Rune(int i) => i < build.Skills.Length ? build.Skills[i].Rune : -1;
			int Passive(int i) => i < build.Passives.Length ? build.Passives[i] : -1;
			int Cube(int i) => i < build.CubePowers.Length ? StringHashHelper.HashItemName(build.CubePowers[i]) : -1;
			skills.Skill0 = Skill(0); skills.Rune0 = Rune(0);
			skills.Skill1 = Skill(1); skills.Rune1 = Rune(1);
			skills.Skill2 = Skill(2); skills.Rune2 = Rune(2);
			skills.Skill3 = Skill(3); skills.Rune3 = Rune(3);
			skills.Skill4 = Skill(4); skills.Rune4 = Rune(4);
			skills.Skill5 = Skill(5); skills.Rune5 = Rune(5);
			skills.Passive0 = Passive(0); skills.Passive1 = Passive(1);
			skills.Passive2 = Passive(2); skills.Passive3 = Passive(3);
			skills.LegendaryPower0 = Cube(0); skills.LegendaryPower1 = Cube(1); skills.LegendaryPower2 = Cube(2);
			skills.PotionGBID = -1;
			if (skills.Id == 0) DBSessions.SessionSave(skills);
			else DBSessions.SessionUpdate(skills);

			var toon = ToonManager.GetToonByLowId(dbToon.Id);
			toon.VisualEquipmentChanged = true;
			return toon;
		}

		private static void ResetRow(DBToon dbToon, ChallengeBuild build)
		{
			dbToon.ChallengeHero = true;
			// Deleted and archived: no hero list, deleted-hero restore or fallen-hero list shows it.
			dbToon.Deleted = true;
			dbToon.Archieved = true;
			dbToon.Name = build.HeroName;
			dbToon.Flags = build.Female ? ToonFlags.Female : ToonFlags.Male;
			dbToon.Level = 70;
			dbToon.Experience = 0;
			dbToon.Dead = false;
			dbToon.isHardcore = false;
			dbToon.isSeasoned = false;
			dbToon.CurrentDifficulty = 0;
			dbToon.HighestSoloRift = 0;
			dbToon.ParagonBonuses = HeroParagonPoints.ToArray();
		}

		/// <summary>The challenge heroes' own Paragon level: every account plays the same hero, whatever its Paragon.</summary>
		public const int HeroParagon = 2800;

		/// <summary>
		/// Life per Vitality at level 70 in the real game. Other heroes join with 10 here, which leaves a finished hero
		/// about 150,000 life: one pack kills it in seconds, and nobody can swap the challenge hero's gear for more.
		/// </summary>
		public const float HeroLifePerVitality = 100;

		// Paragon points spent, tab by tab: Core (main attribute, Vitality, movement speed, resource), then the 50 points
		// each of the four Offense, Defense and Utility bonuses take.
		private static readonly ushort[] HeroParagonPoints = { 1400, 700, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50, 50 };

		/// <summary>
		/// Gives the player's challenge hero the build's gear, cooked in a scope seeded from the week, so everyone plays
		/// the same rolls. Saved like any worn item: the inventory loads it when the player enters the hub.
		/// </summary>
		public static void Outfit(Player player, ChallengeRiftWeek week)
		{
			var account = player.Toon.GameAccount.DBGameAccount;
			using (RandomHelper.Seeded(week.Seed))
				foreach (var (slot, name) in week.Build.Items)
				{
					if (!ItemGenerator.Items.ContainsKey(StringHashHelper.HashItemName(name)))
					{
						Logger.Warn("Challenge Rift {0}: no item {1} in the game data", week.Number, name);
						continue;
					}
					// A challenge hero is a finished one: ancient items, well rolled.
					var item = Enumerable.Range(0, RollsPerItem).Select(_ => ItemGenerator.Cook(player, name, 1)).MaxBy(i => Worth(player, i));
					item.Owner = player;
					item.SetInventoryLocation((int)slot, 0, 0);
					player.Inventory.SaveItemToDB(account, player.Toon.DbToon, slot, item);
				}
			player.Toon.VisualEquipmentChanged = true;
		}

		private const int RollsPerItem = 60;

		/// <summary>How good a roll is for the hero: weapon damage first, then the main attribute, criticals, speed and toughness.</summary>
		private static float Worth(Player player, Item item)
		{
			var a = item.Attributes;
			var main = player.Toon.HeroTable.CoreAttribute switch
			{
				DiIiS_NA.Core.MPQ.FileFormats.GameBalance.PrimaryAttribute.Strength => a[GameAttributes.Strength_Item],
				DiIiS_NA.Core.MPQ.FileFormats.GameBalance.PrimaryAttribute.Dexterity => a[GameAttributes.Dexterity_Item],
				_ => a[GameAttributes.Intelligence_Item]
			};
			// Physical weapon damage feeds every skill; an element's only the skills of that element (HitPayload).
			var weapon = Enumerable.Range(0, 7).Sum(t =>
				(a[GameAttributes.Damage_Weapon_Min_Total, t] + a[GameAttributes.Damage_Weapon_Delta_Total, t] / 2) * (t == 0 ? 1 : 0.2f));
			return weapon * 2
			       + main + a[GameAttributes.Vitality_Item]
			       + (a[GameAttributes.Weapon_Crit_Chance] + a[GameAttributes.Crit_Percent_Bonus_Capped]) * 10000 + a[GameAttributes.Crit_Damage_Percent] * 1000
			       + a[GameAttributes.Attacks_Per_Second_Percent] * 5000 + a[GameAttributes.Hitpoints_Max_Percent_Bonus_Item] * 3000;
		}

		#endregion

		#region Run

		/// <summary>The obelisk was clicked: build the week's rift (again) and open its portal beside the obelisk.</summary>
		public static void StartRun(Player player, Actor obelisk)
		{
			var game = player.World.Game;
			if (!game.IsChallengeRift || game.RiftOpening || player.World.SNO != WorldSno.weekly_challenge_hub) return;
			var week = game.Challenge;
			var hub = player.World;
			// Every attempt meets a fresh copy of the same floor: the last run's floor is dropped first, once nobody
			// is left in it.
			var oldFloor = game.GetWorldIfLoaded(week.Build.Floor);
			if (oldFloor != null && oldFloor.Players.Any()) return;
			game.RiftOpening = true;
			if (oldFloor != null) game.RemoveWorld(oldFloor);
			ClosePortal(game);

			// Set before the floor is generated: its monsters take the tier's health and damage as they spawn, and the
			// client is told the floor is X1_LR_Level_01.
			game.NephalemGreater = true;
			game.NephalemGreaterLevel = Math.Clamp(week.Build.Tier - 1, 0, Game.GreaterRiftLevels.Count - 1);
			game.GreaterRiftTimed = false;
			game.UrshiVisited = true;
			game.WorldOfPortalNephalem = week.Build.Floor;
			game.WorldOfPortalNephalemSec = WorldSno.__NONE;
			game.ActiveNephalemTimer = false;
			game.ActiveNephalemProgress = 0;
			game.ActiveNephalemKilledMobs = false;
			game.ActiveNephalemKilledBoss = false;
			game.RiftHeroes = new long[Game.PlayerSlots];

			game.PrepareWorldAsync(week.Build.Floor, week.Seed).ContinueWith(t => game.EnqueueTickAction(() =>
			{
				game.RiftOpening = false;
				var floor = t.IsCompletedSuccessfully ? t.Result : null;
				if (floor == null || !floor.StartingPoints.Any())
				{
					Logger.Warn("Challenge Rift {0}: floor {1} could not be generated", week.Number, week.Build.Floor);
					game.NephalemGreater = false;
					game.NephalemGreaterLevel = -1;
					return;
				}
				OpenPortal(game, hub, floor, obelisk);
			}));
		}

		private static void OpenPortal(Game game, World hub, World floor, Actor obelisk)
		{
			var week = game.Challenge;
			// Killing ShareToKill of what stands on the floor brings the guardian, whatever the floor's size.
			var progress = floor.Monsters.Where(m => !m.Dead && m.Visible).Sum(m => m.Quality + 1);
			game.ChallengeRun = new ChallengeRun { Floor = floor.SNO, ProgressScale = Math.Max(1f, 650f / Math.Max(1f, progress * ShareToKill)) };

			// The floor's own ways out lead back to the hub; no waypoint.
			foreach (var actor in floor.Actors.Values.ToArray())
				if (actor is Portal portal)
				{
					if (portal.CurrentScene?.SceneSNO.Name.ToLower().Contains("entrance") == true)
					{
						portal.Destination.WorldSNO = (int)WorldSno.weekly_challenge_hub;
						portal.Destination.DestLevelAreaSNO = HubLevelArea;
						portal.Destination.StartingPointActorTag = -1;
					}
					else portal.Destroy();
				}
				else if (actor is ActorSystem.Implementations.Waypoint) actor.Destroy();

			var tags = new TagMap();
			tags.Add(new TagKeySNO(526850), new TagMapEntry(526850, (int)floor.SNO, 0)); // world
			tags.Add(new TagKeySNO(526853), new TagMapEntry(526853, RiftLevelArea, 0)); // zone
			tags.Add(new TagKeySNO(526851), new TagMapEntry(526851, Player.RiftEntryPoint(floor), 0)); // entry point
			game.ActiveNephalemPortal = true;
			SetObeliskUsable(hub, false);
			new Portal(hub, ActorSno._x1_openworld_challenge_rifts_portal, tags).EnterWorld(obelisk.Position);
			Logger.Info("Challenge Rift {0}: {1} tier {2} open (seed {3})", week.Number, floor.SNO, week.Build.Tier, week.Seed);
		}

		private static void SetObeliskUsable(World hub, bool usable)
		{
			foreach (var obelisk in hub.Actors.Values.OfType<ActorSystem.Implementations.ChallengeObelisk>()) obelisk.SetUsable(usable);
		}

		/// <summary>The hub's portal closes and the obelisk can start another run.</summary>
		private static void ClosePortal(Game game)
		{
			if (game.GetWorldIfLoaded(WorldSno.weekly_challenge_hub) is not { } hub) return;
			game.ActiveNephalemPortal = false;
			foreach (var portal in hub.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal)) portal.Destroy();
			SetObeliskUsable(hub, true);
		}

		public static void OnEnterWorld(Player player, World world)
		{
			if (world.SNO == WorldSno.weekly_challenge_hub) OnEnterHub(player);
			else if (world.SNO == world.Game.ChallengeRun?.Floor) OnEnterFloor(player);
		}

		/// <summary>
		/// A player steps into the floor: they join the run, and the first one starts its clock. The last one out of the
		/// hub closes the portal, so coming back there before the guardian is dead means starting again at the obelisk.
		/// </summary>
		private static void OnEnterFloor(Player player)
		{
			var game = player.World.Game;
			var run = game.ChallengeRun;
			var first = run.StartTick == null;
			run.StartTick ??= game.TickCounter;
			game.ActiveNephalemTimer = !run.Finished;
			game.RiftHeroes[player.PlayerIndex] = (long)player.Toon.PersistentID;
			player.Attributes[GameAttributes.Banner_Usable] = false;
			player.Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] = true;
			player.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] = game.NephalemGreaterLevel;
			player.Attributes[GameAttributes.In_Tiered_Challenge_Rift] = 1f;
			if (first) player.Attributes[GameAttributes.Tiered_Loot_Run_Death_Count] = 0;
			player.Attributes.BroadcastChangedIfRevealed();
			if (!run.Finished)
			{
				// What ShowGreaterRift sends, less the Greater Rift quest: the challenge has its own.
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.RiftStartedMessage));
				player.SendRiftState();
				player.InGameClient.SendMessage(new IntDataMessage(Opcodes.DungeonFinderSeedMessage) { Field0 = game.Challenge.Seed });
				player.InGameClient.SendMessage(new IntDataMessage(Opcodes.DungeonFinderParticipatingPlayerCount) { Field0 = game.Players.Count });
				Quest(player, game.ActiveNephalemKilledMobs ? 3 : 1);
				player.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage) { Field0 = game.ActiveNephalemProgress });
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.SimpleMessage92));
				player.InGameClient.SendMessage(new TimedEventStartedMessage
				{
					Event = new ActiveEvent
					{
						snoTimedEvent = TimedEvent,
						StartTime = run.StartTick.Value,
						// the clock bar runs out with the time to beat
						ExpirationTime = run.StartTick.Value + (int)(game.Challenge.Build.TargetMs / (float)game.UpdateFrequency * game.TickRate),
						ArtificiallyElapsedTime = 0
					}
				});
				player.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent) { Field0 = TimedEvent });
				// Too late to beat the time: the run goes on, but the client would keep its countdown at 00 on screen.
				var left = game.Challenge.Build.TargetMs / 1000f - (game.TickCounter - run.StartTick.Value) * game.UpdateFrequency / game.TickRate / 1000f;
				if (left > 0)
					player.AddTimedAction(left, _ =>
					{
						if (game.ChallengeRun == run && !run.Finished && player.World?.SNO == run.Floor)
							player.InGameClient?.SendMessage(new SNODataMessage(Opcodes.TimedEventFinishedMessage) { Field0 = TimedEvent });
					});
			}
			if (first) player.Conversations.StartConversation(ConversationStartBanter);
			if (game.ActiveNephalemPortal && game.GetWorldIfLoaded(WorldSno.weekly_challenge_hub)?.Players.Values.Any(p => p != player) != true) ClosePortal(game);
		}

		/// <summary>Back in the hub: no rift on the HUD any more, and the obelisk is free once nobody is left in the rift.</summary>
		private static void OnEnterHub(Player player)
		{
			var game = player.World.Game;
			if (game.ChallengeRun is not { StartTick: not null } run) return;
			player.Attributes[GameAttributes.Banner_Usable] = true;
			player.Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] = false;
			player.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] = -1;
			player.Attributes[GameAttributes.In_Tiered_Challenge_Rift] = 0f;
			player.Attributes.BroadcastChangedIfRevealed();
			player.InGameClient.SendMessage(new SNODataMessage(Opcodes.TimedEventResetMessage) { Field0 = TimedEvent });
			player.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage) { Field0 = 0 });
			player.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent) { Field0 = 0 });
			Quest(player, 5);
			if (game.ActiveNephalemPortal && game.GetWorldIfLoaded(run.Floor)?.Players.Values.Any(p => p != player) != true) ClosePortal(game);
		}

		/// <summary>The progress bar is full: the guardian comes, the same one every attempt.</summary>
		public static void OnProgressFull(Game game, Player plr)
		{
			plr.InGameClient.SendMessage(new QuestCounterMessage
			{
				snoQuest = QuestSno, snoLevelArea = RiftLevelArea, StepID = 1, TaskIndex = 0, Checked = 1, Counter = 1
			});
			Quest(plr, 3);
		}

		public static IDisposable GuardianSeed(Game game) =>
			game.IsChallengeRift ? RandomHelper.Seeded(unchecked(game.Challenge.Seed * 31 + 17)) : null;

		/// <summary>
		/// The guardian died: the clock stops, everyone in the run gets the victory screen against the time to beat,
		/// and a way back to the hub opens.
		/// </summary>
		public static void OnGuardianKilled(Actor guardian)
		{
			var world = guardian.World;
			var game = world.Game;
			game.ActiveNephalemKilledBoss = true;
			if (game.ChallengeRun is not { Finished: false } run) return;
			var week = game.Challenge;
			run.Finished = true;
			var ticks = game.TickCounter - (run.StartTick ?? game.TickCounter);
			// 60 game ticks a second (UpdateFrequency 50 ms, TickRate 3)
			run.CompletionMs = (int)(ticks * game.UpdateFrequency / game.TickRate);
			run.BeatTarget = run.CompletionMs <= week.Build.TargetMs;
			game.GreaterRiftTimed = run.BeatTarget;
			Logger.Info("Challenge Rift {0} cleared in {1} ms (to beat {2} ms)", week.Number, run.CompletionMs, week.Build.TargetMs);

			var tags = new TagMap();
			tags.Add(new TagKeySNO(526850), new TagMapEntry(526850, (int)WorldSno.weekly_challenge_hub, 0));
			tags.Add(new TagKeySNO(526853), new TagMapEntry(526853, HubLevelArea, 0));
			tags.Add(new TagKeySNO(526851), new TagMapEntry(526851, -1, 0));
			new Portal(world, ActorSno._p6_weekly_challenge_return_portal, tags)
				.EnterWorld(PowerSystem.Payloads.DeathPayload.RiftExitSpot(world, guardian.Position));

			var participants = game.Players.Values.Where(p => game.RiftHeroes.Contains((long)p.Toon.PersistentID)).ToArray();
			foreach (var plr in participants)
			{
				var reward = Reward(plr, week, run);
				plr.Attributes[GameAttributes.Banner_Usable] = true;
				plr.Attributes.BroadcastChangedIfRevealed();
				plr.InGameClient.SendMessage(new QuestCounterMessage
				{
					snoQuest = QuestSno, snoLevelArea = RiftLevelArea, StepID = 3, TaskIndex = 0, Checked = 1, Counter = 1
				});
				Quest(plr, 10);
				plr.InGameClient.SendMessage(new SNODataMessage(Opcodes.TimedEventResetMessage) { Field0 = TimedEvent });
				plr.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.RiftEndScreenInfoBlobMessage)
				{
					Data = D3.GameMessage.RiftEndScreenInfo.CreateBuilder()
						.SetSuccess(run.BeatTarget)
						.SetIsFromCheat(false)
						.SetRiftTier(week.Build.Tier)
						.SetCompletionTimeMs(run.CompletionMs)
						.SetXpReward(0)
						.SetGoldReward(0)
						.SetNewPersonalBest(false)
						.AddRangeParticipantGameAccounts(participants.Select(p => D3.OnlineService.GameAccountHandle.CreateBuilder()
							.SetId((uint)p.Toon.GameAccount.BnetEntityId.Low).SetProgram(17459).SetRegion(1).Build()))
						.SetBannerConfiguration(plr.Toon.GameAccount.BannerConfigurationField.Value)
						.SetChallengeRiftNumber((uint)week.Number)
						.SetChallengeRiftRewardGbid(RewardBagGbid)
						.SetChallengeRiftTimeToBeatMs(week.Build.TargetMs)
						.SetChallengeRiftRewardState(reward)
						.Build().ToByteArray()
				});
				// "You finished with N minutes and N seconds remaining": what was left of the time to beat
				var leftMs = week.Build.TargetMs - run.CompletionMs;
				if (run.BeatTarget)
					plr.InGameClient.SendMessage(new DisplayGameTextMessage(Opcodes.DisplayGameTextMessage)
					{
						Message = "Messages:TieredRift_Success",
						Param1 = leftMs / 60000,
						Param2 = leftMs / 1000 % 60
					});
				plr.Conversations.StartConversation(run.BeatTarget ? ConversationEnd : ConversationEndFail);
			}
			game.ActiveNephalemTimer = false;
			ClosePortal(game);
		}

		/// <summary>
		/// The victory screen's reward state: 0 not earned (slower than the time to beat), 1 earned now (the cache is
		/// mailed to the hero the player came in with), 2 already earned this week.
		/// </summary>
		private static int Reward(Player plr, ChallengeRiftWeek week, ChallengeRun run)
		{
			var gameAccount = plr.Toon.GameAccount;
			var dbGameAccount = gameAccount.DBGameAccount;
			lock (dbGameAccount)
			{
				dbGameAccount.ChallengeTried = week.Number;
				if (!run.BeatTarget)
				{
					DBSessions.SessionUpdate(dbGameAccount);
					return 0;
				}
				if (dbGameAccount.ChallengeRewardEarned >= week.Number || !run.Rewarded.Add(gameAccount.PersistentID))
				{
					DBSessions.SessionUpdate(dbGameAccount);
					return 2;
				}
				dbGameAccount.ChallengeRewardEarned = week.Number;
				DBSessions.SessionUpdate(dbGameAccount);
			}
			var heroId = plr.ChallengeEnteredAs;
			var hero = heroId == 0 ? null : DBSessions.SessionGet<DBToon>(heroId);
			if (hero != null)
				DBSessions.SessionSave(new DBMail
				{
					DBToon = hero,
					Claimed = false,
					Title = $"Challenge Rift {week.Number}",
					Body = "You beat the time of this week's Challenge Rift. Here is your Challenge Rift cache.",
					ItemGBID = RewardBagGbid
				});
			Logger.Info("Challenge Rift {0}: cache earned by {1} for hero {2}", week.Number, gameAccount.PersistentID, heroId);
			return 1;
		}

		private static void Quest(Player plr, int step) =>
			plr.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = QuestSno, snoLevelArea = RiftLevelArea, StepID = step, DisplayButton = true, Failed = false
			});

		/// <summary>Opening the cache: gold, blood shards, Death's Breath, Forgotten Souls and crafting and bounty materials.</summary>
		public static void OpenCache(Player player)
		{
			var account = player.InGameClient.BnetClient.Account.GameAccount;
			account.CraftItem1 += 500; // Reusable Parts
			account.CraftItem2 += 500; // Arcane Dust
			account.CraftItem3 += 500; // Veiled Crystal
			account.CraftItem4 += 50; // Death's Breath
			account.CraftItem5 += 5; // Forgotten Souls
			account.HoradricA1Res += 5;
			account.HoradricA2Res += 5;
			account.HoradricA3Res += 5;
			account.HoradricA4Res += 5;
			account.HoradricA5Res += 5;
			account.BloodShards += 100;
			player.Inventory.AddGoldAmount(1000000);
			player.Inventory.UpdateCurrencies();
		}

		#endregion
	}
}
