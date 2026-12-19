using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using Barbarian = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Barbarian;
using Crusader = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Crusader;
using DemonHunter = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.DemonHunter;
using Monk = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Monk;
using Necromancer = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Necromancer;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using WitchDoctor = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.WitchDoctor;
using Wizard = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Wizard;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>One of the 28 Set Dungeons. Names, quests, level areas and counts come from the game data by its key.</summary>
	/// <param name="Key">As in the game's asset and string names: Barb_Kings, Necro_Blood...</param>
	/// <param name="ItemSet">The set whose six-piece bonus opens it (ItemTable.SNOSet).</param>
	/// <param name="Completed">Achievement for the basic tier.</param>
	/// <param name="Mastered">Achievement for the mastery tier.</param>
	/// <param name="Elite">The elite that leads a pack, one to a pack.</param>
	/// <param name="Elites">How many there are; with a "kill every Elite" objective, as many as the quest counts.</param>
	/// <param name="Pack">Monsters in a pack: larger where an objective wants many enemies at once.</param>
	/// <param name="Affix">Affix every elite has, for the objectives about it.</param>
	public sealed record SetDungeonInfo(string Key, int ItemSet, ulong Completed, ulong Mastered, ActorSno[] Monsters, ActorSno Elite,
		int Elites, int Pack, Func<SetDungeonGoal> First, Func<SetDungeonGoal> Second, string Affix = null)
	{
		private bool Necro => Key.StartsWith("Necro_");
		public string Asset => (Necro ? "p6_SetDung_" : "p4_SetDung_") + Key;
		public WorldSno World => Enum.Parse<WorldSno>(Asset, true);
		public ActorSno Totem => Enum.Parse<ActorSno>((Necro ? "_p6_setdung_totem_" : "_p4_setdung_totem_") + Key, true);
		/// <summary>Opens in the totem for a hero in the set: it, not the totem, is what the client lets one click.</summary>
		public ActorSno Portal => Enum.Parse<ActorSno>((Necro ? "_p6_setdung_portal_" : "_p4_setdung_portal_") + Key, true);
		public int LevelArea => SetDungeons.FindAsset(SNOGroup.LevelArea, Asset);

		/// <summary>The client finds a dungeon's title and description by the hash of its string label.</summary>
		public int Label => StringHashHelper.HashNormal("Sets_" + Key);

		public int KillQuest => Quest("Kill");
		public int MasteryQuest => Quest("Master");
		public int TimerQuest => Quest("Timer");
		public int TrackQuest => Quest("TrackMonsters");
		public int BonusQuest(int number) => Quest((Necro ? "Bonus_" : "Bonus") + number);
		private int Quest(string name) => SetDungeons.FindAsset(SNOGroup.Quest, Asset + "_" + name);

		/// <summary>Kills the basic tier asks for.</summary>
		public int BasicKills => SetDungeons.Step(KillQuest, 1)[0].StepObjectives[0].CounterTarget;

		/// <summary>Monsters in the dungeon: mastery wants every one of them killed.</summary>
		public int TotalKills => SetDungeons.Step(MasteryQuest, 1).SelectMany(s => s.StepObjectives)
			.First(o => o.ObjectiveType == QuestStepObjectiveType.MonsterFromGroup).CounterTarget;
	}

	/// <summary>The table of Set Dungeons (#185): which item set opens which, what lives there and what it asks for.</summary>
	public static class SetDungeons
	{
		/// <summary>Set pieces the dungeon asks for: its six-piece bonus.</summary>
		public const int PiecesNeeded = 6;

		private static readonly Dictionary<(SNOGroup, string), int> Assets = new();

		internal static int FindAsset(SNOGroup group, string name)
		{
			lock (Assets)
			{
				if (Assets.TryGetValue((group, name), out var id)) return id;
				id = MPQStorage.Data.Assets[group].FirstOrDefault(a => a.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value?.SNOId ?? -1;
				return Assets[(group, name)] = id;
			}
		}

		/// <summary>The objective sets of a quest's step.</summary>
		internal static List<QuestStepObjectiveSet> Step(int quest, int step) =>
			((Quest)MPQStorage.Data.Assets[SNOGroup.Quest][quest].Data).QuestSteps.First(s => s.ID == step).StepObjectiveSets;

		public static SetDungeonInfo ByWorld(WorldSno world) => Worlds.Value.GetValueOrDefault(world);
		public static SetDungeonInfo ByPortal(ActorSno portal) => Portals.Value.GetValueOrDefault(portal);
		public static SetDungeonInfo ByTotem(ActorSno totem) => Totems.Value.GetValueOrDefault(totem);

		/// <summary>The dungeon of the set the player wears six pieces of, if any.</summary>
		public static SetDungeonInfo WornBy(Player player) => All.FirstOrDefault(d => Wears(player, d));

		public static bool Wears(Player player, SetDungeonInfo dungeon) =>
			player.Inventory.GetEquippedItems().Count(i => i.ItemDefinition.SNOSet == dungeon.ItemSet) >= PiecesNeeded;

		// The data places 24 totems. These and the tome stand in levels it lacks (the Shrouded Moors, the Larder, the Royal
		// Quarters), in a cave that is not always there, or in a variant of an oasis scene no world uses. The oasis one
		// gets its place there, the others wait outside New Tristram by the Crusader's (town and Adventure Mode's copy of it).
		private static readonly (ActorSno Actor, float X, float Y)[] ByTheGraveyard =
		{
			(ActorSno._p6_setdung_totem_necro_blood, 470, 405), (ActorSno._p6_setdung_totem_necro_bone, 495, 392),
			(ActorSno._p6_setdung_totem_necro_plague, 520, 385), (ActorSno._p4_setdung_clue_pedestal, 525, 412)
		};

		/// <summary>Adds the totems the level's own data leaves out.</summary>
		internal static void PlaceMissingTotems(World world)
		{
			switch (world.SNO)
			{
				case WorldSno.x1_tristram_adventure_mode_hub:
					foreach (var (actor, x, y) in ByTheGraveyard) Place(world, actor, x, y);
					break;
				case WorldSno.trout_town:
					foreach (var (actor, x, y) in ByTheGraveyard) Place(world, actor, 2580 + x, 2520 + y);
					break;
				case WorldSno.caout_town:
					Place(world, ActorSno._p4_setdung_totem_wd_spider, 2880 + 64, 2100 + 179);
					break;
			}
		}

		private static void Place(World world, ActorSno sno, float x, float y)
		{
			if (world.NearestWalkable(x, y, 0f, 20f) is { } at) ActorFactory.Create(world, sno, new TagMap())?.EnterWorld(at);
		}

		private static SetDungeonGoal Rage(int power, string text = null) => new KillsWhile((g, _) => g.Has(power));

		public static readonly SetDungeonInfo[] All =
		{
			// Barbarian
			new("Barb_Kings", 1376402780, 74987247821493, 74987256203596,
				new[] { ActorSno._p4_setdung_triune_berserker_a, ActorSno._triunecultist_a, ActorSno._skeleton_a }, ActorSno._p4_setdung_triune_berserker_a_unique, 7, 14,
				// 4000%: Wrath of the Berserker and Call of the Ancients together, the set's six-piece bonus.
				() => new EliteKills((g, _) => g.Has(Barbarian.Situational.WrathOfTheBerserker) && g.Owner.Followers.Values.Any(IsAncient)),
				() => Rage(Barbarian.Situational.WrathOfTheBerserker)),
			new("Barb_Might", -18261826, 74987251019087, 74987251579717,
				new[] { ActorSno._snakeman_melee_a, ActorSno._snakeman_caster_a, ActorSno._lacunimale_a }, ActorSno._p4_setdung_snakeman_caster_a_unique, 7, 14,
				() => new PowerCombo(6, Barbarian.FuryGenerators.LeapAttack, Barbarian.FuryGenerators.GroundStomp, Barbarian.Situational.Earthquake),
				() => new FreezeChain()),
			new("Barb_Raekor", -516198331, 74987250682247, 74987257288140,
				new[] { ActorSno._demontrooper_a, ActorSno._fallengrunt_c, ActorSno._fallenhound_c, ActorSno._fallenshaman_c }, ActorSno._p4_setdung_demontrooper_a_unique, 6, 24,
				() => new Catch(15, 2, false, Barbarian.FuryGenerators.FuriousCharge),
				() => new ChargedSpender(5, Barbarian.FuryGenerators.FuriousCharge, Barbarian.FurySpenders.List.ToArray())),
			new("Barb_Wastes", 858522158, 74987258248549, 74987249204944,
				new[] { ActorSno._p4_yeti_a, ActorSno._skeletonarcher_b, ActorSno._skeleton_b }, ActorSno._p4_setdung_brickhouse_b_unique, 5, 16,
				() => new Catch(10, 1, false, Barbarian.FurySpenders.Rend),
				() => new Unhurt((_, hit) => hit.DominantDamageType == DamageType.Physical)),

			// Crusader
			new("Cru_Akkhan", -1238836084, 74987248882202, 74987253018653,
				new[] { ActorSno._p4_setdung_angel_corrupt_a, ActorSno._hoodednightmare_a, ActorSno._morlumelee_a }, ActorSno._p4_setdung_angel_corrupt_a_unique, 5, 16,
				() => new Catch(10, 4, false, Crusader.Situational.Condemn),
				() => Rage(Crusader.FaithGenerators.AkaratChampion)),
			new("Cru_Roland", -1238836348, 74987253717557, 74987249251084,
				new[] { ActorSno._lacunifemale_a, ActorSno._spiderling_a, ActorSno._sandwasp_a, ActorSno._zombieskinny_a }, ActorSno._p4_setdung_creepmob_unique, 6, 24,
				() => new Catch(12, 2, false, Crusader.FaithSpenders.SweepAttack),
				() => new SpendFast(300, 10)),
			new("Cru_Seeker", -1238836346, 74987249519969, 74987259686449,
				new[] { ActorSno._spider_a, ActorSno._spiderling_a, ActorSno._spiderling_b }, ActorSno._p4_setdung_spider_a_unique_01, 8, 18,
				() => new CastFast(3, 15, Crusader.FaithSpenders.FallingSword),
				() => new Unhurt((_, hit) => hit.Context.PowerSNO == MortarPower), "Mortar"),
			new("Cru_Thorns", 1298357201, 74987250212667, 74987255667256,
				// Half of them throw spears: the first objective wants to be hit by 75.
				new[] { ActorSno._goatman_ranged_a, ActorSno._goatman_melee_a, ActorSno._goatman_ranged_b, ActorSno._goatman_melee_b },
				ActorSno._p4_setdung_goatmutant_melee_b_unique, 5, 10,
				() => new HurtBy(ActorSno._goatman_ranged_a, ActorSno._goatman_ranged_b),
				() => new EliteKills((g, _) => g.Has(Crusader.Situational.Consecration) && g.Has(Crusader.Situational.IronSkin))),

			// Demon Hunter
			new("DH_Ess", -1966874412, 74987258034439, 74987251858255,
				new[] { ActorSno._x1_leaperangel_a, ActorSno._x1_westmarchranged_b, ActorSno._x1_wraith_a, ActorSno._x1_squigglet_a }, ActorSno._p4_setdung_westmarchbrute_unique_a, 6, 28,
				() => new Catch(20, 2, false, DemonHunter.HatredSpenders.Multishot),
				() => new Unbroken(g => g.Owner.Attributes[MessageSystem.GameAttributes.Resource_Cur, g.Owner.SecondaryResourceID] >=
				                        g.Owner.Attributes[MessageSystem.GameAttributes.Resource_Max_Total, g.Owner.SecondaryResourceID] * 0.5f)),
			new("DH_Mar", -1966874149, 74987255054363, 74987253962266,
				new[] { ActorSno._x1_bogfamily_melee_a, ActorSno._x1_bogblight_maggot_a, ActorSno._zombie_b }, ActorSno._p4_setdung_fallenshaman_b_unique_01, 4, 10,
				() => new KillsWhile((g, _) => Sentry.Of(g.Owner).Count() >= 3),
				() => new Unbroken(g => !g.EnemiesWithin(MeleeRange).Any())),
			new("DH_Nat", 1376366843, 74987247103127, 74987249352478,
				new[] { ActorSno._demontrooper_b, ActorSno._fallengrunt_d, ActorSno._x1_portalguardianminion_ranged_a }, ActorSno._p4_setdung_terrordemon_a_unique, 5, 16,
				() => new Unbroken(g => g.Owner.Attributes[MessageSystem.GameAttributes.Resource_Cur, g.Owner.PrimaryResourceID] >= 1f),
				() => new Hits(false, DemonHunter.HatredGenerators.SpikeTrap)),
			new("DH_Shadow", -585237053, 74987257941810, 74987251526186,
				new[] { ActorSno._skeleton_a, ActorSno._skeletonarcher_a, ActorSno._shield_skeleton_a }, ActorSno._p4_setdung_skeletonsummoner_a, 4, 12,
				() => new HitChain(20, DemonHunter.HatredSpenders.Impale),
				() => new Hits(true, DemonHunter.Discipline.ShadowPower)),

			// Monk
			new("Monk_Innas", 1376474654, 74987247838000, 74987244738170,
				new[] { ActorSno._x1_molemutant_melee_a, ActorSno._x1_molemutant_ranged_a, ActorSno._x1_squigglet_a }, ActorSno._p4_setdung_thousandpounder_c_unique, 7, 20,
				() => new CastAmong(10, 10, Monk.SpiritSpenders.MysticAlly),
				() => new Unbroken(g => !g.Owner.Attributes[MessageSystem.GameAttributes.Frozen]), "Frozen"),
			new("Monk_Storms", 546014795, 74987252530539, 74987256601369,
				new[] { ActorSno._succubus_a, ActorSno._fallengrunt_b, ActorSno._fleshpitflyer_a, ActorSno._fallenhound_b }, ActorSno._p4_setdung_fallenshaman_b_unique_02, 6, 12,
				() => new ReachChest(120),
				() => new Unhurt((source, _) => source?.SNO == ActorSno._succubus_a)),
			new("Monk_Sunwuko", -1095384434, 74987258385746, 74987255996683,
				new[] { ActorSno._skeleton_a, ActorSno._zombieskinny_a, ActorSno._ghoul_a, ActorSno._skeletonarcher_a }, ActorSno._p4_setdung_malletdemon_a_unique, 6, 26,
				// The set sends out a decoy with each of these; what they hit stands for the decoys' hits.
				() => new Catch(20, 6, false, Monk.SpiritSpenders.LashingTailKick, Monk.SpiritSpenders.TempestRush, Monk.SpiritSpenders.WaveOfLight, Monk.SpiritSpenders.CycloneStrike) { Rolling = true },
				() => new Unbroken(g => g.Has(Monk.SpiritGenerator.SweepingWind)) { Grace = 10 }),
			new("Monk_Uliana", -91400190, 74987258084657, 74987244757504,
				new[] { ActorSno._fallenchampion_a, ActorSno._fallengrunt_a, ActorSno._fallenshaman_a }, ActorSno._p4_setdung_bigred_a_unique, 5, 20,
				() => new Catch(15, 1.5f, true, Monk.SpiritGenerator.ExplodingPalm) { Rolling = true },
				() => new Unhurt((_, hit) => hit.DominantDamageType == DamageType.Fire)),

			// Witch Doctor
			new("WD_Tooth", 1875714076, 74987243662179, 74987258261325,
				new[] { ActorSno._x1_bogfamily_melee_a, ActorSno._x1_bogfamily_ranged_a, ActorSno._spider_poison_a }, ActorSno._p4_setdung_goatmutant_melee_a_unique, 5, 24,
				() => new Catch(20, 15, true, WitchDoctor.PhysicalRealm.WallOfZombies),
				() => new Unhurt((_, hit) => hit.DominantDamageType == DamageType.Poison)),
			new("WD_Haunt", 1377337142, 74987245661559, 74987254465416,
				new[] { ActorSno._zombie_a, ActorSno._zombieskinny_a, ActorSno._unburied_a }, ActorSno._p4_setdung_westmarchbrute_unique_a_02, 4, 12,
				() => new Hits(true, WitchDoctor.Support.GraspOfTheDead),
				() => new Unbroken(g => !g.EnemiesWithin(MeleeRange).Any())),
			new("WD_Spider", 1875713814, 74987257243600, 74987244451025,
				new[] { ActorSno._lacunifemale_a, ActorSno._fleshpitflyer_a, ActorSno._fallengrunt_b }, ActorSno._p4_setdung_goatmutant_melee_b_unique_02, 5, 10,
				() => new Hits(true, WitchDoctor.PhysicalRealm.PlagueOfToads),
				() => new EliteKills((g, m) => g.Affected(m, WitchDoctor.PhysicalRealm.CorpseSpiders, 8) && g.Affected(m, WitchDoctor.PhysicalRealm.Piranhas, 8))),
			new("WD_Jade", -932389670, 74987259127826, 74987254367661,
				new[] { ActorSno._skeleton_b, ActorSno._ghoul_b, ActorSno._zombie_b, ActorSno._skeletonarcher_b }, ActorSno._p4_setdung_triune_berserker_a_unique_02, 6, 24,
				() => new CastAmong(15, 18, WitchDoctor.SpiritRealm.SoulHarvest),
				() => new KillsWhile((g, m) => g.Afflicts(m, WitchDoctor.PhysicalRealm.LocustSwarm) && g.Afflicts(m, WitchDoctor.SpiritRealm.Haunt))),

			// Wizard
			new("Wiz_Opus", -590199267, 74987252947018, 74987244133979,
				new[] { ActorSno._p4_molemutant_melee_a_setdung_opus, ActorSno._skeletonarcher_a, ActorSno._skeletonarcher_b }, ActorSno._p4_setdung_monstrosity_scorpionbug_a, 5, 26,
				// 1755 is the slow the bubble puts on enemies (SlowTimeDebuff).
				() => new Catch(20, 15, false, Wizard.Utility.SlowTime, 1755),
				() => new Reflected()),
			new("Wiz_Rasha", 1376438717, 74987255230914, 74987259343043,
				new[] { ActorSno._rockworm_a, ActorSno._fallenhound_a, ActorSno._fallengrunt_a }, ActorSno._p4_setdung_bigred_a_unique_02, 4, 12,
				() => new KillsWhile((g, _) => g.Elements(8) >= 4),
				() => new Unhurt((source, _) => source?.SNO == ActorSno._rockworm_a)),
			new("Wiz_Firebird", -389986258, 74987252834695, 74987246676919,
				new[] { ActorSno._p4_setdung_wiz_firebird_yeti_b, ActorSno._p4_yeti_a, ActorSno._azmodanbodyguard_a }, ActorSno._p4_setdung_wiz_firebird_yeti_b, 6, 26,
				() => new Ignite(20, 3),
				() => new Hits(true, SetDungeonRun.RevivingMeteor)),
			new("Wiz_Vyr", -650181911, 74987244822297, 74987245388136,
				new[] { ActorSno._triunecultist_a, ActorSno._skeleton_a, ActorSno._ghost_a, ActorSno._shield_skeleton_a }, ActorSno._p4_setdung_thousandpounder_c_unique_02, 6, 24,
				() => new ArchonStacks(100, Wizard.Utility.Archon),
				() => Rage(Wizard.Utility.Archon)),

			// Necromancer
			new("Necro_Blood", 1113279416, 74987253906426, 74987244678997,
				new[] { ActorSno._triunecultist_a, ActorSno._p4_setdung_triune_berserker_b, ActorSno._triune_summonable_a }, ActorSno._p6_setdung_necro_templemonstrosity_unique_a, 5, 16,
				() => new LifeMoved(false),
				() => new LifeMoved(true)),
			new("Necro_Bone", 1113279415, 74987252452176, 74987251704372,
				new[] { ActorSno._x1_beast_skeleton_a, ActorSno._skeleton_b, ActorSno._skeletonarcher_b }, ActorSno._p6_setdung_necro_bone_x1_beast_skeleton_unique_a, 5, 18,
				// Rathma: each hit of a minion takes a second off Army of the Dead's cooldown.
				() => new MinionHits(),
				() => new Revived()),
			new("Necro_Plague", 1113279418, 74987250771287, 74987253684126,
				new[] { ActorSno._x1_westmarch_rat_a, ActorSno._p4_rat_a, ActorSno._ghoul_b }, ActorSno._p6_setdung_necro_plague_p4_ratking_b_unique, 5, 18,
				() => new EmpoweredSpears(Necromancer.SecondrySkills.BoneSpear, Necromancer.ExtraSkills.CorpseExlosion, Necromancer.ExtraSkills.CorpseLance, Necromancer.ExtraSkills.Devour, Necromancer.ExtraSkills.Revive),
				() => new DamageCap(1000)),
			new("Necro_Saint", 1113279417, 74987257594515, 74987250597100,
				new[] { ActorSno._zombie_a, ActorSno._woodwraith_a_01, ActorSno._fallenhound_a }, ActorSno._p6_setdung_necro_saint_werewolf_white_unique_a, 5, 16,
				() => new Hits(false, Necromancer.ExtraSkills.BoneArmor),
				// Inarius: the bone tornado turns around a necromancer wearing Bone Armor.
				() => new KillsWhile((g, m) => g.Has(Necromancer.ExtraSkills.BoneArmor) && PowerMath.Distance2D(g.Owner.Position, m.Position) <= 20f)),
		};

		/// <summary>How close an enemy is in melee range.</summary>
		private const float MeleeRange = 7f;
		/// <summary>The Mortar elite affix (MonsterAffix_MortarCast).</summary>
		private const int MortarPower = 215757;

		private static bool IsAncient(ActorSno sno) => sno is ActorSno._barbarian_calloftheancients_1 or ActorSno._barbarian_calloftheancients_2 or ActorSno._barbarian_calloftheancients_3;

		private static readonly Lazy<Dictionary<WorldSno, SetDungeonInfo>> Worlds = new(() => All.ToDictionary(d => d.World));
		private static readonly Lazy<Dictionary<ActorSno, SetDungeonInfo>> Portals = new(() => All.ToDictionary(d => d.Portal));
		private static readonly Lazy<Dictionary<ActorSno, SetDungeonInfo>> Totems = new(() => All.ToDictionary(d => d.Totem));
	}
}
