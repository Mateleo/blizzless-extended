using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// The scenes the data's conductors direct. Their timelines are not in the client data: the order and the pauses are retail's.
	public partial class ActV
	{
		const int FallOfWestmarch = 251355, PandemoniumGate = 263851, Battlefields = 273790, Breaching = 269552, AngelOfDeath = 273408;
		const int AlleyScene = 306708, CathedralScene = 311298, RamScene = 295373;
		const int PreRamRange = 281389;
		const ActorSno Tyrael = ActorSno._x1_tyrael_pandext;

		static bool HeroNear(World world, Vector3D place, float radius) => world.Players.Values.Any(hero =>
			!hero.Attributes[GameAttributes.Loading] && PowerMath.Distance2D(hero.Position, place) <= radius);

		static bool Silent(World world, int conversation) => world.Players.Values.All(hero => !hero.Conversations.IsOpen(conversation));

		static Vector3D SpotIn(World world, int scene, float x, float y, float z) =>
			world.GetSceneBySnoId(scene) is { } place ? place.Position + new Vector3D(x, y, z) : null;

		static float HealthLeft(Actor actor) =>
			actor.Attributes[GameAttributes.Hitpoints_Cur] / Math.Max(1f, actor.Attributes[GameAttributes.Hitpoints_Max_Total]);

		static void Show(Actor actor)
		{
			actor.Hidden = false;
			actor.UpdateQuestRangeVisibility();
		}

		// One line of a scene that must end: each wait gives up in time, so nobody who leaves can hold the others.
		internal static SceneScript Speak(SceneScript scene, World world, Func<Actor> speaker, int conversation) => scene
			.WaitUntil(() => world.Players.Values.All(hero => !hero.Conversations.IsAnythingSaid), 6f)
			.Then(() =>
			{
				if (speaker() is not { } actor || actor.World != world) return;
				foreach (var hero in world.Players.Values) hero.Conversations.StartConversation(conversation, actor, requirePresentSpeakers: true);
			})
			.WaitUntil(() => Silent(world, conversation), 15f);

		internal static SceneScript HeroesAnswer(SceneScript scene, World world, int conversation) => scene
			.Then(() => HeroesSay(world, conversation))
			.WaitUntil(() => Silent(world, conversation), 10f);

		static SceneScript Act(SceneScript scene, Actor actor, AnimationSno animation) => scene.ThenWait(() =>
		{
			actor.PlayActionAnimation(animation);
			return Math.Max(0, Actor.AnimationTicks(animation));
		});

		#region Westmarch
		bool _streetSceneBegan;

		void KasadyaInTheStreet()
		{
			Game.AddOnLoadWorldAction(WorldSno.x1_westm_intro, () =>
			{
				bool OnTheWay() => Game.CurrentQuest == FallOfWestmarch && Game.CurrentStep is 2 or 59 or 14;
				var streets = Game.GetWorld(WorldSno.x1_westm_intro);
				if (_streetSceneBegan || !OnTheWay() || streets.GetActorBySNO(ActorSno._x1_westmarchfemale_deathmaidenkill) is not { } ophelia) return;
				_streetSceneBegan = true;
				if (streets.GetActorsBySNO(ActorSno._x1_westm_intro_deathangel).MinBy(angel => PowerMath.Distance2D(angel.Position, ophelia.Position)) is not { } kasadya) return;
				var townsfolk = streets.GetActorsBySNO(ActorSno._x1_westm_intro_human_male, ActorSno._x1_westm_intro_human_male2)
					.Where(human => human.CurrentScene == ophelia.CurrentScene).Append(ophelia).ToList();

				var scene = new SceneScript(streets, OnTheWay, kasadya.HideFromPlayers)
					.WaitUntil(() => HeroNear(streets, ophelia.Position, 50f))
					.Then(() =>
					{
						foreach (var hero in streets.Players.Values) hero.Conversations.StartConversation(308768, ophelia, requirePresentSpeakers: true);
					})
					.Walk(() => ophelia, () => SpotIn(streets, AlleyScene, 232.31f, 175.71f, -9.85f), () => 0.25f)
					.Then(() =>
					{
						Show(kasadya);
						kasadya.TranslateFacing(ophelia.Position, true);
					});
				Act(scene, kasadya, AnimationSno.x1_deathmaiden_spawn_03).WaitUntil(() => Silent(streets, 308768), 6f);
				Speak(scene, streets, () => kasadya, 308772);
				Act(scene, kasadya, AnimationSno.x1_deathmaiden_attack_01).Then(() =>
				{
					foreach (var human in townsfolk.Where(human => human.World != null))
						human.PlayActionAnimation(AnimationSno.x1_westmhub_guard_wispkilled_transform_01, ticksToPlay: Actor.UntilReplaced);
				});
				scene.Walk(() => kasadya, () => SpotIn(streets, AlleyScene, 166.77f, 135.08f, 1.15f), () => 0.6f)
					.Then(kasadya.FadeAway);
				Game.Play(HeroesAnswer(scene, streets, 323834));
			});
		}

		// The one who fights before the Cathedral. Town's own stands in the same scene, for later.
		static Actor GeneralAtTheCathedral(World streets) => streets.GetActorsBySNO(ActorSno._x1_westmhub_general).FirstOrDefault(IsOnlyInTheStory);

		static bool IsOnlyInTheStory(Actor actor) => actor.Tags != null && actor.Tags.ContainsKey(MarkerKeys.StoryModeOnly);

		void GeneralDefendsTheChurch() => Game.AddOnLoadWorldAction(WorldSno.x1_westm_intro, () =>
		{
			var streets = Game.GetWorld(WorldSno.x1_westm_intro);
			if (GeneralAtTheCathedral(streets) is not { } general) return;
			Say(() => general.Visible && HeroNear(streets, general.Position, 70f) ? general : null, 308834, () => At(FallOfWestmarch, 14));
		});

		void GeneralLeadsToTheChurch() => Game.AddOnLoadWorldAction(WorldSno.x1_westm_intro, () =>
		{
			var streets = Game.GetWorld(WorldSno.x1_westm_intro);
			if (!At(FallOfWestmarch, 57) || GeneralAtTheCathedral(streets) is not { } general) return;
			var scene = new SceneScript(streets, () => At(FallOfWestmarch, 57), general.HideFromPlayers)
				.WaitUntil(() => HeroNear(streets, general.Position, 70f));
			Game.Play(Speak(scene, streets, () => general, 308964)
				.Walk(() => general, () => SpotIn(streets, CathedralScene, 97.78f, 38.35f, 15.35f), () => 0.4f)
				.Then(general.FadeAway));
		});

		void ShowdownInTheTower() => Game.AddOnLoadWorldAction(WorldSno.x1_westmarch_cath_int, () =>
		{
			if (!At(FallOfWestmarch, 18)) return;
			var church = Game.GetWorld(WorldSno.x1_westmarch_cath_int);
			var scene = new SceneScript(null, () => At(FallOfWestmarch, 18));
			Speak(scene, church, () => church.GetActorBySNO(ActorSno._x1_westmhub_general, true), 309278);
			Speak(scene, church, () => church.GetActorBySNO(ActorSno._x1_tyrael_hurt, true), 275873);
			Game.Play(Speak(scene, church, () => church.GetActorBySNO(ActorSno._x1_deathmaiden_unique_b, true), 309300));
		});
		#endregion

		#region The bosses' entrances
		internal static void Hold(Actor boss, bool held)
		{
			boss.Disable = held;
			boss.Attributes[GameAttributes.Untargetable] = held;
			boss.Attributes[GameAttributes.Immunity] = held;
			boss.Attributes.BroadcastChangedIfRevealed();
		}

		// Nobody can fight the boss before its entrance ends; whatever ends it lets the boss go.
		void Entrance(int quest, int step, WorldSno place, ActorSno sno, Action<SceneScript, World, Monster> direct, Action<World, Monster> fight)
		{
			Game.AddOnLoadWorldAction(place, () =>
			{
				if (!At(quest, step)) return;
				var arena = Game.GetWorld(place);
				if ((arena.GetActorBySNO(sno, true) ?? arena.GetActorBySNO(sno)) is not Monster { Dead: false } boss) return;
				Hold(boss, true);
				var scene = new SceneScript(arena, () => At(quest, step) && boss.World == arena && !boss.Dead, () =>
				{
					Hold(boss, false);
					if (At(quest, step) && !boss.Dead) fight(arena, boss);
				}).WaitUntil(() => HeroNear(arena, boss.Position, 70f));
				direct(scene, arena, boss);
				Game.Play(scene);
			});
		}

		SceneScript DuringTheFight(int quest, int step, Monster boss) => new(null, () => At(quest, step) && !boss.Dead);

		void UrzaelsEntrance() => Entrance(TheHarbinger, 12, WorldSno.x1_urzael_arena, ActorSno._x1_urzael_boss, (scene, arena, urzael) =>
		{
			Speak(scene, arena, () => urzael, 274357).Then(() => urzael.PlayActionAnimation(AnimationSno.x1_urzael_scripted_event_intro));
			// The hero's reply, 287468, follows by itself: the data chains it.
			Speak(scene, arena, () => urzael, 364382).WaitUntil(() => Silent(arena, 287468), 8f);
		}, (arena, urzael) => Game.Play(Speak(DuringTheFight(TheHarbinger, 12, urzael)
			// His powers burn from half health on.
			.WaitUntil(() => HealthLeft(urzael) < 0.5f), arena, () => urzael, 345773)));

		void AdriasEntrance() => Entrance(TheWitch, 14, WorldSno.x1_adria_boss_arena_02, ActorSno._x1_adria_boss, (scene, arena, demon) =>
		{
			// Two humans share the spot, one for each mode.
			var human = arena.GetActorsBySNO(ActorSno._x1_catacombs_adria).OrderBy(adria => adria._questRange?.Header.SNOId == demon._questRange?.Header.SNOId ? 0 : 1).FirstOrDefault();
			var changing = arena.GetActorBySNO(ActorSno._x1_adria_boss_scriptedsequenceonly);
			if (human == null || changing == null) return;
			demon.HideFromPlayers();
			Show(human);
			Speak(scene, arena, () => human, 351142);
			HeroesAnswer(scene, arena, 377054);
			Speak(scene, arena, () => human, 260103);
			Act(scene, human, AnimationSno.adria_scripted_fall_back_01).Then(() =>
			{
				human.HideFromPlayers();
				Show(changing);
			});
			Act(scene, changing, AnimationSno.x1_adria_scripted_rise__up);
			HeroesAnswer(scene, arena, 353175);
		}, (arena, demon) =>
		{
			foreach (var past in arena.GetActorsBySNO(ActorSno._x1_catacombs_adria, ActorSno._x1_adria_boss_scriptedsequenceonly)) past.HideFromPlayers();
			Show(demon);
			Game.Play(Speak(DuringTheFight(TheWitch, 14, demon).Wait(8f), arena, () => demon, 326076));
		});

		const float SoulstonePhase = 1f / 3f;
		static readonly ActorSno[] LastPhase = { ActorSno._x1_malthael_boss_arena_glow_red, ActorSno._x1_malthael_boss_bg_stage_2 };
		bool _soulstoneTaken;

		// A hit that would kill him, or skip his last phase, stops where that phase begins.
		internal static float? SoulstoneFloor(Actor target) =>
			target.World?.Game is { CurrentAct: 400, QuestProgress: ActV act } && target.World.SNO == WorldSno.x1_malthael_boss_arena &&
			target.SNO == ActorSno._x1_malthael_boss && act.At(AngelOfDeath, 8) && !act._soulstoneTaken
				? target.Attributes[GameAttributes.Hitpoints_Max_Total] * SoulstonePhase : null;

		void MalthaelsEntrance()
		{
			_soulstoneTaken = false;
			Entrance(AngelOfDeath, 8, WorldSno.x1_malthael_boss_arena, ActorSno._x1_malthael_boss, (scene, arena, malthael) =>
			{
				foreach (var line in new[] { 328785, 364144, 364146 }) Speak(scene, arena, () => malthael, line);
				Act(scene, malthael, AnimationSno.x1_malthael_scriptedevent_01_battle_ready_01);
			}, (arena, malthael) =>
			{
				Game.Play(Speak(DuringTheFight(AngelOfDeath, 8, malthael).Wait(15f), arena, () => HealthLeft(malthael) > 2f / 3f ? malthael : null, 351537));
				Game.Play(Speak(DuringTheFight(AngelOfDeath, 8, malthael).WaitUntil(() => HealthLeft(malthael) <= 2f / 3f),
					arena, () => HealthLeft(malthael) > SoulstonePhase + 0.01f ? malthael : null, 328787));
				Game.Play(DuringTheFight(AngelOfDeath, 8, malthael).WaitUntil(() => HealthLeft(malthael) <= SoulstonePhase + 0.001f)
					.Then(() => MalthaelTakesTheSoulstone(arena, malthael)));
			});
		}

		void MalthaelTakesTheSoulstone(World arena, Monster malthael)
		{
			Hold(malthael, true);
			_soulstoneTaken = true;
			var stone = arena.GetActorBySNO(ActorSno._event_blacksoulstone);
			var orb = arena.GetActorBySNO(ActorSno._x1_death_orb_little_event_worldstone);
			var scene = new SceneScript(arena, () => At(AngelOfDeath, 8) && !malthael.Dead, () =>
			{
				stone?.HideFromPlayers();
				orb?.HideFromPlayers();
				foreach (var prop in LastPhase) RevealStartsHidden(arena, prop);
				Hold(malthael, false);
				if (At(AngelOfDeath, 8) && !malthael.Dead) MalthaelsLastWords(arena, malthael);
			})
				.Then(() =>
				{
					if (SpotIn(arena, 328483, 130.38f, 130.47f, 0.26f) is { } middle) malthael.Teleport(middle);
					if (orb != null) Show(orb);
				});
			Speak(Act(scene, malthael, AnimationSno.x1_malthael_scriptedevent_02_deathorb_implode_02), arena, () => malthael, 328791)
				.Then(() =>
				{
					orb?.HideFromPlayers();
					if (stone != null) Show(stone);
				});
			Act(scene, malthael, AnimationSno.x1_malthael_scriptedevent_03_ss_withdraw).Then(() => stone?.HideFromPlayers());
			Act(scene, malthael, AnimationSno.x1_malthael_scriptedevent_04_ss_shard);
			Game.Play(Speak(scene, arena, () => malthael, 364682));
		}

		void MalthaelsLastWords(World arena, Monster malthael)
		{
			var spoken = false;
			void Taunt()
			{
				if (spoken) return;
				spoken = true;
				foreach (var hero in arena.Players.Values) hero.Conversations.StartConversation(358159, malthael, requirePresentSpeakers: true);
			}
			malthael.OnKilled += Taunt;
			Game.Play(DuringTheFight(AngelOfDeath, 8, malthael).WaitUntil(() => HealthLeft(malthael) < 0.1f).Then(Taunt));
		}
		#endregion

		#region Pandemonium
		bool _lamielSpoke;

		void LamielSpeaks() => Game.AddOnLoadWorldAction(WorldSno.x1_heaven_pandemonium_portal, () =>
		{
			bool Lives() => Game.CurrentQuest == PandemoniumGate && Game.CurrentStep is 15 or 17;
			var heaven = Game.GetWorld(WorldSno.x1_heaven_pandemonium_portal);
			if (_lamielSpoke || !Lives() || heaven.GetActorBySNO(ActorSno._x1_deathmaiden_unique_heaven_vo) is not { } lamiel) return;
			_lamielSpoke = true;
			var scene = new SceneScript(null, Lives).WaitUntil(() => HeroNear(heaven, lamiel.Position, 65f));
			Game.Play(Speak(Speak(scene, heaven, () => lamiel, 361123), heaven, () => lamiel, 361166));
		});

		void ImperiusSeesTheGateSafe() => Say(() => Game.GetWorld(WorldSno.x1_heaven_pandemonium_portal).GetActorBySNO(ActorSno._x1_imperius_heaventopandgate, true),
			361184, () => At(PandemoniumGate, 19));

		static Actor ImperiusOfTheCharge(World path) => path.GetActorsBySNO(ActorSno._x1_imperius).FirstOrDefault(imperius => imperius._questRange?.Header.SNOId != PreRamRange);

		void ImperiusCharges() => Game.AddOnLoadWorldAction(WorldSno.x1_pand_ext_gateoverlook, () =>
		{
			var path = Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook);
			if (!At(Battlefields, 1) || ImperiusOfTheCharge(path) is not { Hidden: false } imperius) return;
			var scene = new SceneScript(null, () => At(Battlefields, 1));
			Act(Speak(scene, path, () => imperius, 361265), imperius, AnimationSno.x1_omninpc_male_imperius_leapsmash_intro).Then(imperius.HideFromPlayers);
			Game.Play(scene);
		});

		void ImperiusLandsAtTheFirstRune() => Game.AddOnLoadWorldAction(WorldSno.x1_pand_ext_gateoverlook, () =>
		{
			if (!At(Battlefields, 51)) return;
			var path = Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook);
			RevealStartsHidden(path, ActorSno._x1_pandext_siegerune);
			Game.QuestManager.AutoSetQuestMarker();
			if (path.GetActorBySNO(ActorSno._x1_pandext_siegerune) is not { } rune || ImperiusOfTheCharge(path) is not { } imperius) return;
			// His combat AI can chase nearby enemies before the landing line even starts.
			Brain paused = null;
			var scene = new SceneScript(null, () => Game.CurrentQuest == Battlefields && Game.CurrentStep is 51 or 11, () =>
			{
				imperius.HideFromPlayers();
				paused?.Activate();
			})
				.WaitUntil(() => HeroNear(path, rune.Position, 60f))
				.Then(() =>
				{
					imperius.HideFromPlayers();
					if (imperius is Living { Brain: { State: not (BrainState.Off or BrainState.Dead) } brain })
					{
						paused = brain;
						paused.DeActivate();
					}
					imperius.Teleport(MonsterAffixHelpers.WalkableNear(path, rune.Position, 8f, 12f));
					Show(imperius);
					imperius.PlayActionAnimation(AnimationSno.x1_omninpc_male_imperius_leapsmash_out);
				});
			Speak(scene, path, () => imperius, 361280).WaitUntil(() => At(Battlefields, 11)).Wait(1f);
			Game.Play(Act(scene, imperius, AnimationSno.x1_omninpc_male_imperius_leapsmash_intro));
		});

		void TalkToImperiusAtTheOverlook()
		{
			var overlook = new ConcurrentDictionary<uint, byte>();
			ListenInteract(ActorSno._x1_imperius, 1, new LaunchConversation(361252), targetIds: overlook);
			Game.AddOnLoadWorldAction(WorldSno.x1_pand_ext_gateoverlook, () =>
			{
				foreach (var imperius in Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook).GetActorsBySNO(ActorSno._x1_imperius)
					.Where(imperius => imperius._questRange?.Header.SNOId == PreRamRange))
				{
					overlook[imperius.GlobalID] = 0;
					imperius.NotifyConversation(1);
				}
				Game.QuestManager.AutoSetQuestMarker();
			});
		}

		void CollectTheGuardedRunes()
		{
			// Each rune counts once, and the one taken on the Path of War does not.
			var runes = new ConcurrentDictionary<uint, byte>();
			ListenInteract(ActorSno._x1_pandext_siegerune, 2, new Advance(), WorldSno.x1_pand_ext_2_battlefields, targetIds: runes);
			Game.AddOnLoadWorldAction(WorldSno.x1_pand_ext_2_battlefields, () =>
			{
				if (!At(Battlefields, 43)) return;
				foreach (var rune in Game.GetWorld(WorldSno.x1_pand_ext_2_battlefields).GetActorsBySNO(ActorSno._x1_pandext_siegerune))
				{
					runes[rune.GlobalID] = 0;
					if (rune.Hidden) ActiveArrow(SiegeRunes.GuardianOf(rune));
				}
				Game.QuestManager.AutoSetQuestMarker();
			});
		}
		#endregion

		#region The Battering Ram
		static readonly (float X, float Y, float Z)[] HookSpots = { (75.14f, 113.83f, 0.02f), (77.85f, 148.43f, -0.02f), (113.36f, 141.29f, 0.18f), (92.97f, 163.19f, 0.04f) };

		World Ram => Game.GetWorld(WorldSno.x1_pand_batteringram);
		Actor RamTyrael() => Follower(Tyrael);

		void TyraelJoins() => Game.AddOnLoadWorldAction(WorldSno.x1_pand_batteringram, () =>
		{
			if (Game.CurrentQuest == Breaching && Game.CurrentStep is 25 or 27 or 29) AddUniqueFollower(Ram, Tyrael);
		});

		void TyraelStaysOnTheRam()
		{
			FollowerLeaves(Tyrael);
			Game.AddOnLoadWorldAction(WorldSno.x1_pand_batteringram, () =>
			{
				if (!At(Breaching, 22)) return;
				foreach (var tyrael in Ram.GetActorsBySNO(Tyrael)) tyrael.HideFromPlayers();
				HeroesSay(Ram, 292310);
			});
		}

		List<Objective> MordrathAndHooks() => new() { Objective.Default(), Objective.Default(), Objective.Default() };

		// The data's first objective is the one the hero reads. It is met by the two unnamed ones: Mordrath, then the hooks.
		void KillMordrathAndBreakTheHooks()
		{
			var goals = Game.QuestManager.Quests[Breaching].Steps[27].Objectives = MordrathAndHooks();
			QuestEvent Done(int goal) => new RunScript(() =>
			{
				Game.QuestManager.CompleteObjective(goal);
				if (goals[1].Counter > 0 && goals[2].Counter > 0) Game.QuestManager.CompleteObjective(0);
			});
			ListenKill(ActorSno._x1_westmarchbrute_batteringramboss, 1, Done(1), WorldSno.x1_pand_batteringram, taskIndex: 1);
			ListenKill(ActorSno._x1_pand_batteringram_hook_b, HookSpots.Length, Done(2), WorldSno.x1_pand_batteringram, taskIndex: 2);

			Game.AddOnLoadWorldAction(WorldSno.x1_pand_batteringram, () =>
			{
				if (!At(Breaching, 27)) return;
				foreach (var (x, y, z) in HookSpots)
				{
					if (SpotIn(Ram, RamScene, x, y, z) is not { } spot || Ram.SpawnMonster(ActorSno._x1_pand_batteringram_hook_b, spot) is not Monster hook) continue;
					hook.Brain?.DeActivate();
					hook.PlayActionAnimation(AnimationSno.x1_pand_batteringram_hook_b_opening);
				}
			});

			bool HooksHold() => At(Breaching, 27) && goals[2].Counter == 0;
			Game.Play(Say(Say(new SceneScript(null, HooksHold), RamTyrael, 312669).Wait(17f), RamTyrael, 312669));
		}

		void OneMoreHit(World ram)
		{
			new ThirdWaveRam().Execute(ram);
			Say(RamTyrael, 292240, () => At(Breaching, 29));
		}
		#endregion
	}
}
