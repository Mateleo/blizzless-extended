using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._skeletonking,
		ActorSno._spiderqueen,
		ActorSno._butcher,
		ActorSno._maghda,
		ActorSno._zoltunkulle,
		ActorSno._belial_trueform,
		ActorSno._belial,
		ActorSno._gluttony,
		ActorSno._siegebreakerdemon,
		ActorSno._mistressofpain,
		ActorSno._azmodan,
		ActorSno._bigred_izual,
		ActorSno._terrordemon_a_unique_1000monster,
		ActorSno._despair,
		ActorSno._diablo,
		ActorSno._terrordiablo,
		ActorSno._x1_urzael_boss,
		ActorSno._x1_adria_boss,
		ActorSno._x1_malthael_boss,
		ActorSno._x1_lr_boss_mistressofpain,
		ActorSno._x1_lr_boss_angel_corrupt_a,
		ActorSno._x1_lr_boss_creepmob_a,
		ActorSno._x1_lr_boss_skeletonsummoner_c,
		ActorSno._x1_lr_boss_succubus_a,
		ActorSno._x1_lr_boss_snakeman_melee_belial,
		ActorSno._x1_lr_boss_terrordemon_a,
		ActorSno._p4_lr_boss_sandmonster_turret,
		ActorSno._x1_lr_boss_skeletonking,
		ActorSno._x1_lr_boss_gluttony,
		ActorSno._x1_lr_boss_despair,
		ActorSno._x1_lr_boss_malletdemon,
		ActorSno._x1_lr_boss_morluspellcaster_ice,
		ActorSno._x1_lr_boss_sandmonster,
		ActorSno._x1_lr_boss_morluspellcaster_fire,
		ActorSno._x1_lr_boss_deathmaiden,
		ActorSno._x1_lr_boss_secret_cow,
		ActorSno._x1_lr_boss_squigglet,
		ActorSno._x1_lr_boss_sniperangel,
		ActorSno._x1_lr_boss_westmarchbrute,
		ActorSno._x1_lr_boss_dark_angel,
		ActorSno._x1_lr_boss_bigred_izual,
		ActorSno._x1_lr_boss_demonflyermega,
		ActorSno._x1_lr_boss_ratking_a,
		ActorSno._x1_lr_boss_ratking_a_ui,
		ActorSno._x1_lr_boss_terrordemon_a_breathminion,
		ActorSno._x1_lr_boss_butcher,
		ActorSno._x1_lr_boss_zoltunkulle,
		ActorSno._x1_lr_boss_minion_shadowvermin_a,
		ActorSno._x1_lr_boss_minion_terrordemon_clone_c,
		ActorSno._x1_lr_boss_minion_swarm_a,
		ActorSno._x1_lr_boss_minion_electriceel_b
	)]
	public sealed class Boss : Monster
	{
		private static readonly Logger Logger = LogManager.CreateLogger(nameof(Boss));

		// Our choice: the Butcher's blows in retail footage are above his plain factor of 1 (#512).
		public override float DmgMultiplier => 1f + DataModifier(55);
		protected override float WeaponDamageMultiplier => GameModsConfig.Instance.Boss.DamageMultiplier;
		protected override float HealthMultiplier => GameModsConfig.Instance.Boss.HealthMultiplier;

		public Boss(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (sno == ActorSno._zoltunkulle && world.SNO == WorldSno.a2dun_zolt_lobby) SetVisible(false);
			// In Campaign the scene's SpiderQueen marker (QuestRange 228844) sits off-arena at Loc_SpiderQueen_Hide
			// during 72546/17..19; keep it hidden and inactive so the boss bar does not show before step 19 wakes her.
			if (sno == ActorSno._spiderqueen && world.SNO == WorldSno.a1dun_spidercave_02 &&
			    world.Game.CurrentAct == 0 && _questRange != null)
			{
				Hidden = true;
				SetScriptVisibility(false);
				Brain?.DeActivate();
			}
			Attributes[GameAttributes.MinimapActive] = true;
			Attributes[GameAttributes.using_Bossbar] = true;
			Attributes[GameAttributes.InBossEncounter] = true;
			Attributes[GameAttributes.TeamID] = 10;

			WalkSpeed *= 0.5f;
			if (Brain is MonsterBrain monsterBrain)
			{
				switch (sno)
				{
					case ActorSno._diablo:
						monsterBrain.AddPresetPower(136223);
						monsterBrain.AddPresetPower(136226);
						break;
					case ActorSno._terrordiablo:
						monsterBrain.AddPresetPower(136281);
						monsterBrain.AddPresetPower(136223);
						monsterBrain.AddPresetPower(136226);
						break;
					case ActorSno._skeletonking:
						monsterBrain.RemovePresetPower(30592);
						monsterBrain.AddPresetPower(30496);
						monsterBrain.AddPresetPower(30504);
						monsterBrain.AddPresetPower(73824);
						monsterBrain.AddPresetPower(79334);
						break;
					case ActorSno._spiderqueen:
						// Monster 26298 declares 30550 (Summon_Zombie_Crawler) with no summon actor and fixed Plagued affix (-1333953694 -> 231115).
						monsterBrain.RemovePresetPower(30550);
						monsterBrain.AddPresetPower(151218);
						monsterBrain.AddPresetPower(151219);
						monsterBrain.AddPresetPower(151516);
						monsterBrain.AddPresetPower(231115);
						break;
					case ActorSno._butcher:
						monsterBrain.AddPresetPower(198671);
						monsterBrain.AddPresetPower(83008);
						monsterBrain.AddPresetPower(85001);
						break;
					case ActorSno._x1_lr_boss_butcher:
						monsterBrain.AddPresetPower(416435);
						monsterBrain.AddPresetPower(83008);
						monsterBrain.AddPresetPower(364220);
						break;
					case ActorSno._belial_trueform:
						HasLoot = false;
						break;
					case ActorSno._belial:
						monsterBrain.AddPresetPower(152540);
						break;
					case ActorSno._maghda:
						monsterBrain.AddPresetPower(131744);
						monsterBrain.AddPresetPower(131749);
						break;
					case ActorSno._gluttony:
						monsterBrain.AddPresetPower(93676);
						monsterBrain.AddPresetPower(211292);
						break;
					case ActorSno._siegebreakerdemon:
						monsterBrain.AddPresetPower(30492);
						monsterBrain.AddPresetPower(30490);
						monsterBrain.AddPresetPower(30487);
						monsterBrain.AddPresetPower(182586);
						break;
					case ActorSno._mistressofpain:
						monsterBrain.AddPresetPower(136790);
						monsterBrain.AddPresetPower(136722);
						monsterBrain.AddPresetPower(136958);
						break;
					case ActorSno._x1_lr_boss_mistressofpain:
						monsterBrain.AddPresetPower(369693);
						monsterBrain.AddPresetPower(136722);
						monsterBrain.AddPresetPower(136958);
						break;
					case ActorSno._azmodan:
						monsterBrain.AddPresetPower(122699);
						monsterBrain.AddPresetPower(122700);
						monsterBrain.AddPresetPower(129243);
						monsterBrain.AddPresetPower(123466);
						monsterBrain.AddPresetPower(133744);
						break;
					case ActorSno._x1_urzael_boss:
						monsterBrain.AddPresetPower(340870);
						monsterBrain.AddPresetPower(347799);
						monsterBrain.AddPresetPower(346045);
						monsterBrain.AddPresetPower(346168);
						monsterBrain.AddPresetPower(347842);
						monsterBrain.AddPresetPower(292061);
						break;
					case ActorSno._x1_adria_boss:
						monsterBrain.AddPresetPower(359746);
						monsterBrain.AddPresetPower(354328);
						monsterBrain.AddPresetPower(354340);
						monsterBrain.AddPresetPower(293151);
						monsterBrain.AddPresetPower(355825);
						break;
					case ActorSno._x1_malthael_boss:
						monsterBrain.AddPresetPower(325184);
						monsterBrain.AddPresetPower(327847);
						monsterBrain.AddPresetPower(327766);
						monsterBrain.AddPresetPower(325648);
						monsterBrain.AddPresetPower(323604);
						monsterBrain.AddPresetPower(324846);
						monsterBrain.AddPresetPower(330366);
						monsterBrain.AddPresetPower(334760);
						break;
					default:
						Logger.Warn($"Unhandled boss type {sno}");
						break;
				}
			}
			else
			{
				Logger.Error($"Boss $[underline red]${GetType().Name}$[/]$ ({sno}) has no monster brain!");
			}
		}

		public int AntiCCTriggerCount = 0;

		public override int Quality
		{
			get => (int) SpawnType.Boss;
			set => Logger.Warn("Boss MonsterQuality setter not implemented.");
		}

		public override void OnEnter(MapSystem.World world)
		{
			base.OnEnter(world);
			if (SNO == ActorSno._butcher && world.SNO == WorldSno.trdun_butcherslair_02 &&
			    world.BuffManager.GetFirstBuff<ButcherArenaBuff>(this) == null)
				world.BuffManager.AddBuff(this, this, new ButcherArenaBuff());
			if (SNO == ActorSno._spiderqueen && world.SNO == WorldSno.a1dun_spidercave_02 &&
			    world.BuffManager.GetFirstBuff<SpiderQueenPhaseBuff>(this) == null)
				world.BuffManager.AddBuff(this, this, new SpiderQueenPhaseBuff());
		}

		protected override bool OnReveal(PlayerSystem.Player player)
		{
			if (SNO == ActorSno._terrordemon_a_unique_1000monster)
			{
				Destroy();
				return false;
			}

			return base.OnReveal(player);
		}
	}
}
