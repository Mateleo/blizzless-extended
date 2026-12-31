using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// The events of Acts I to III that belong to a scene of a random level, not to a step of the story. Each one plays
	// where its scene is, in Campaign and in Adventure Mode, and starts over if the heroes walk away from it.
	public partial class Events
	{
		private const int JarOfSouls = 84767, StrangerInNeed = 221565, GuardianSpirits = 87614, ForgedInBattle = 148860, CursedGlacier = 368056;
		private const int JarOfSoulsTimer = 85007, ForgeTimer = 148869;
		// The data gives the forge's and the glacier's timers no length; the jar's is the retail one.
		private const int JarSeconds = 60, ForgeSeconds = 60, GlacierSeconds = 90;
		private const int GlacierWaves = 5, WavesObjective = 1;
		internal const int GlacierScene = 188826;
		private const int LookEvery = 15, DesertedTicks = 1200;

		// A scene, where in it the heroes set its event off and from how far, and its quest if it has one.
		private sealed record SideScene(int Scene, Vector3D Center, float Reach, Func<Stage, SceneScript, SceneScript> Play, int Quest = 0);

		private sealed class Stage(SideScene what, World world, Vector3D origin)
		{
			public readonly SideScene What = what;
			public readonly World World = world;
			public readonly List<Actor> Foes = new();
			// How far from the center the heroes may go before the event is deserted.
			public float Room = what.Reach + 60f;
			public bool Launched, Won, TimeUp;
			// The heroes only have to live through it: nobody is marked as a target until the clock has run out.
			public bool Surviving;
			// Once, however the event ends; Undo only when it has to start over.
			public Action Closing, Undo;

			public Vector3D Center => At(What.Center.X, What.Center.Y, What.Center.Z);
			public Vector3D At(float x, float y, float z = 0f) => origin + new Vector3D(x, y, z);
			public bool Beaten => Foes.All(IsGone);

			public IEnumerable<Player> Heroes => World.Players.Values.Where(hero => !hero.Dead && PowerMath.Distance2D(hero.Position, Center) <= Room);
			public bool Attended => Heroes.Any();
			public bool HeroWithin(Vector3D place, float radius) => Heroes.Any(hero => PowerMath.Distance2D(hero.Position, place) <= radius);

			public List<Actor> Cast(params ActorSno[] who) => World.GetActorsBySNO(who)
				.Where(actor => actor is not Minion && PowerMath.Distance2D(actor.Position, Center) <= 200f)
				.OrderBy(actor => PowerMath.Distance2D(actor.Position, Center)).ToList();
		}

		private Dictionary<int, SideScene> _sideScenes = new();
		private readonly Dictionary<Scene, SceneScript> _playing = new();
		private readonly HashSet<Scene> _over = new();
		private int _lookAt;

		private void SetSideScenes()
		{
			AddEvent(JarOfSouls, -1, 1, 8, 6, 2);
			AddEvent(StrangerInNeed, -1, 1, 3, 6, 8, 10);
			AddEvent(GuardianSpirits, -1, 1, 7, 4);
			AddEvent(ForgedInBattle, -1, 1, 8, 3, 5);
			AddEvent(CursedGlacier, -1, 13, 1, 9, 2);
			var glacier = Game.QuestManager.SideQuests[CursedGlacier].Steps;
			glacier[13].OnAdvance = () => ListenInteract(Game.SideQuestGizmo.SNO, 1, new SideAdvance());
			glacier[1].OnAdvance = BeginGlacier;
			glacier[9].OnAdvance = () => ListenInteract(Game.SideQuestGizmo.SNO, 1, new SideAdvance());
			glacier[2].OnAdvance = () => (Game.SideQuestGizmo as CursedChest)?.OpenForAll();

			_playing.Clear();
			_over.Clear();
			_sideScenes = new SideScene[]
			{
				new(82768, new(100f, 100f, 0f), 130f, PlayJarOfSouls, JarOfSouls),
				new(80422, new(102.34f, 83.5f, 0f), 55f, PlayStrangerInNeed, StrangerInNeed),
				new(74383, new(44.52f, 41.12f, 0f), 25f, PlayRottingCoffin),
				new(123573, new(120.3f, 126.36f, 0f), 25f, PlayHermit),
				new(31623, new(131.93f, 134.67f, 0f), 60f, PlayGuardianSpirits, GuardianSpirits),
				new(129967, new(171.88f, 186.54f, 0f), 50f, PlayLugo),
				new(74182, new(66.91f, 71.48f, 0f), 20f, PlaySwarmCorpse),
				new(51245, new(162.82f, 135.5f, 0f), 60f, PlayBloodCellar),
				new(79983, new(94.68f, 95.36f, 0f), 45f, PlayForgedInBattle, ForgedInBattle),
				new(131458, new(280f, 120f, 0f), 110f, PlaySubmissivePrisoner)
			}.ToDictionary(scene => scene.Scene);
		}

		private void AddEvent(int quest, params int[] steps)
		{
			var chain = new Quest { NextQuest = -1 };
			for (var i = 0; i < steps.Length; i++)
				chain.Steps.Add(steps[i], new QuestStep { NextStep = i + 1 < steps.Length ? steps[i + 1] : -1, OnAdvance = () => { } });
			Game.QuestManager.SideQuests.Add(quest, chain);
		}

		#region Stage

		internal override void Update()
		{
			if (Game.TickCounter < _lookAt) return;
			_lookAt = Game.TickCounter + LookEvery;
			foreach (var hero in Game.Players.Values)
			{
				if (hero.World is not { } world || hero.BetweenWorlds || hero.Dead) continue;
				foreach (var scene in world.Scenes.Values)
					if (_sideScenes.TryGetValue(scene.SceneSNO.Id, out var what) &&
						PowerMath.Distance2D(hero.Position, scene.Position + what.Center) <= what.Reach &&
						(what.Quest == 0 || !Game.QuestManager.SideQuests[what.Quest].Completed))
						Begin(what, world, scene);
			}
		}

		private void Begin(SideScene what, World world, Scene scene)
		{
			if (_over.Contains(scene) || _playing.TryGetValue(scene, out var running) && !running.Finished) return;
			var stage = new Stage(what, world, scene.Position);
			var attendedAt = Game.TickCounter;
			bool GoesOn()
			{
				if (stage.Attended) attendedAt = Game.TickCounter;
				return Game.TickCounter - attendedAt < DesertedTicks && (!stage.Launched || stage.Won || Game.CurrentSideQuest == what.Quest);
			}
			_playing[scene] = Game.Play(what.Play(stage, new SceneScript(world, GoesOn, () =>
			{
				if (stage.Won) _over.Add(scene);
				Close(stage);
			})));
		}

		private void Close(Stage stage)
		{
			if (stage.Launched && !stage.Won)
			{
				EndTimedEvent();
				if (Game.CurrentSideQuest == stage.What.Quest) Game.QuestManager.AbandonSideQuest();
				Game.QuestManager.SideQuests[stage.What.Quest].Completed = false;
			}
			if (!stage.Won)
			{
				foreach (var foe in stage.Foes.Where(foe => !IsGone(foe))) foe.Destroy();
				stage.Undo?.Invoke();
			}
			stage.Closing?.Invoke();
		}

		private void Launch(Stage stage)
		{
			Game.QuestManager.LaunchSideQuest(stage.What.Quest, forceAbandon: true);
			stage.Launched = true;
		}

		private void Win(Stage stage)
		{
			stage.Won = true;
			if (stage.Launched) Game.QuestManager.SideAdvance();
		}

		private void Countdown(Stage stage, int timer, int seconds, bool hasBar = false)
		{
			stage.Surviving = true;
			StartTimedEvent(stage.World, timer, seconds, () =>
			{
				stage.TimeUp = true;
				stage.Surviving = false;
				SideEvent.Mark(stage.Foes.Where(foe => !IsGone(foe)));
				EndTimedEvent();
			}, hasBar ? stage.What.Quest : 0);
		}

		private static bool IsGone(Actor actor) => actor == null || actor.Dead || actor.World == null;
		private static bool IsUsed(Actor gizmo) => gizmo == null || gizmo.Attributes[GameAttributes.Gizmo_Has_Been_Operated];

		private static void Lock(Actor gizmo, bool locked)
		{
			if (gizmo == null) return;
			gizmo.Attributes[GameAttributes.Disabled] = locked;
			gizmo.Attributes[GameAttributes.Gizmo_Has_Been_Operated] = false;
			if (gizmo is not Door) gizmo.Attributes[GameAttributes.Chest_Open, 0xFFFFFF] = false;
			gizmo.Attributes.BroadcastChangedIfRevealed();
		}

		private static void Show(Actor actor, bool shown = true)
		{
			if (actor == null) return;
			actor.Hidden = !shown;
			actor.UpdateQuestRangeVisibility();
		}

		private static Actor Foe(Stage stage, ActorSno who, float x, float y, float z = 0f)
		{
			var place = stage.At(x, y, z);
			if (stage.World.NearestWalkable(place.X, place.Y, 0f, 10f) is { } ground && Math.Abs(ground.Z - place.Z) < 6f) place = ground;
			var foe = stage.World.SpawnMonster(who, place);
			if (foe == null) return null;
			if (stage.Launched && !stage.Surviving) SideEvent.Mark(new[] { foe });
			stage.Foes.Add(foe);
			return foe;
		}

		private static void Foes(Stage stage, ActorSno who, params (float X, float Y)[] places)
		{
			foreach (var (x, y) in places) Foe(stage, who, x, y);
		}

		// A new wave when the last one is dead, or has had its time, until the clock runs out.
		private Func<bool> WavesUntilTimeUp(Stage stage, params Action[] waves)
		{
			var (wave, next, atTheLatest) = (0, 0, 0);
			return () =>
			{
				if (stage.TimeUp) return true;
				if (Game.TickCounter < next || Game.TickCounter < atTheLatest && !stage.Beaten) return false;
				waves[wave++ % waves.Length]();
				next = Game.TickCounter + 180;
				atTheLatest = Game.TickCounter + 720;
				return false;
			};
		}

		private static bool Quiet(Stage stage) => !stage.Heroes.Any(hero => hero.Conversations.IsAnythingSaid);

		private static void Say(Stage stage, int conversation, Actor speaker = null)
		{
			foreach (var hero in stage.Heroes.ToList())
				hero.Conversations.StartConversation(conversation, speaker, requirePresentSpeakers: speaker is not null and not Gizmo);
		}

		private static Func<bool> Offer(Stage stage, Actor host, int talk)
		{
			var before = stage.World.Game.Players.Values.ToDictionary(hero => hero, hero => hero.Conversations.Plays(talk));
			(host as InteractiveNPC)?.OfferConversation(talk);
			var isSaid = host is InteractiveNPC;
			return () =>
			{
				// Someone the client gives no menu speaks up by themselves.
				if (!isSaid && (host == null || stage.HeroWithin(host.Position, 25f)) && Quiet(stage))
				{
					isSaid = true;
					Say(stage, talk, host);
				}
				if (!stage.World.Game.Players.Values.Any(hero =>
					hero.Conversations.Plays(talk) > before.GetValueOrDefault(hero) && !hero.Conversations.IsOpen(talk))) return false;
				(host as InteractiveNPC)?.WithdrawConversations();
				return true;
			};
		}

		#endregion

		#region Act I

		private SceneScript PlayJarOfSouls(Stage stage, SceneScript scene)
		{
			var gates = stage.Cast(ActorSno._trdun_cath_gate_d).OfType<Door>().ToList();
			var jar = stage.Cast(ActorSno._a1dun_crypts_jar_of_souls).FirstOrDefault();
			var spent = stage.Cast(ActorSno._a1dun_crypts_jar_of_souls_02).FirstOrDefault();
			void Free()
			{
				foreach (var gate in gates.Where(gate => !gate.isOpened)) gate.Open();
			}

			Free();
			stage.Closing = Free;
			stage.Undo = () =>
			{
				Show(spent, false);
				Show(jar);
				Lock(jar, false);
			};
			var laterOn = 0;
			return scene
				.WaitUntil(() => IsUsed(jar))
				.Then(() =>
				{
					stage.Room = 85f;
					Launch(stage);
					foreach (var gate in gates) gate.Close();
					Countdown(stage, JarOfSoulsTimer, JarSeconds, hasBar: true);
					laterOn = Game.TickCounter + 26 * 60;
					Say(stage, 138358);
					Game.Play(new SceneScript(stage.World, () => stage.Launched && !stage.Won && !stage.TimeUp && Game.CurrentSideQuest == JarOfSouls)
						.WaitUntil(() => Game.TickCounter >= laterOn && Quiet(stage))
						.Then(() => Say(stage, 138371)));
				})
				.WaitUntil(WavesUntilTimeUp(stage,
					() => Foes(stage, ActorSno._skeleton_a, (97.46f, 52.7f), (51.35f, 99.26f), (102.5f, 152.38f), (149.13f, 100.64f)),
					() => Foes(stage, ActorSno._skeleton_a, (85.91f, 116.69f), (117.58f, 86.75f), (115.3f, 116.25f), (85.56f, 85.35f)),
					() => Foes(stage, ActorSno._skeleton_a, (105.5f, 49.84f), (50.27f, 107.71f), (93.57f, 153.15f), (148.08f, 91.81f),
						(89.34f, 50.73f), (50.65f, 90.72f), (112.19f, 153.21f), (147.05f, 109.11f)),
					() => Foes(stage, ActorSno._skeleton_twohander_b, (61.5f, 61.38f), (63.07f, 137.63f), (133.87f, 139.29f), (135.1f, 59.07f))))
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Foe(stage, ActorSno._p2_ghost_a_jarofsouls, 103.48f, 104.08f, 2.24f);
				})
				.WaitUntil(() => stage.Beaten)
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Show(jar, false);
					Show(spent);
					Lock(spent, false);
					Free();
				})
				.WaitUntil(() => IsUsed(spent))
				.Then(() => Win(stage));
		}

		private SceneScript PlayStrangerInNeed(Stage stage, SceneScript scene)
		{
			const float PitFloor = -14f;
			var maiden = stage.Cast(ActorSno._a1dun_leoric_ironmaiden_event).FirstOrDefault() as Door;
			var merhan = stage.Cast(ActorSno._omninpc_tristram_male_leoric_rescueevent).FirstOrDefault();
			var unburiedSpawner = stage.Cast(ActorSno._a1dun_leoric_unburied_a_unique).FirstOrDefault();
			var zombieSpawners = stage.Cast(ActorSno._spawner_inferno_zombie_shortclimb);
			var pit = stage.At(0f, 0f, PitFloor).Z;
			Func<bool> hasThanked = null;
			Lock(maiden, true);
			stage.Undo = () =>
			{
				maiden?.Close();
				Lock(maiden, true);
				Show(merhan, false);
				(merhan as InteractiveNPC)?.WithdrawConversations();
				Show(unburiedSpawner);
				foreach (var spawner in zombieSpawners) Show(spawner);
			};
			return scene
				.Then(() =>
				{
					Launch(stage);
					Say(stage, 218060, maiden);
				})
				.WaitUntil(() => stage.Heroes.Any(hero => hero.Position.Z < pit))
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Show(unburiedSpawner, false);
					foreach (var spawner in zombieSpawners) Show(spawner, false);
					var spot = unburiedSpawner?.Position ?? stage.At(98.59f, 93.58f, -24.73f);
					var behemoth = Foe(stage, ActorSno._unburied_a_unique_leoricboss,
						spot.X - stage.At(0f, 0f).X, spot.Y - stage.At(0f, 0f).Y, spot.Z - stage.At(0f, 0f).Z);
					behemoth?.PlayAnimationAsSpawn(AnimationSno.unburied_spawn_fast);
					foreach (var (x, y) in new[] { (153.82f, 111.98f), (159.56f, 100.09f), (144.4f, 86.07f), (128.51f, 112.64f) })
						Foe(stage, ActorSno._zombie_inferno_c, x, y, -24.8f);
				})
				.WaitUntil(() => IsGone(stage.Foes.FirstOrDefault(foe => foe.SNO == ActorSno._unburied_a_unique_leoricboss)))
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Lock(maiden, false);
				})
				.WaitUntil(() => maiden == null || maiden.isOpened)
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Show(merhan);
				})
				.Wait(1f)
				.Then(() => Say(stage, 218062, merhan))
				.WaitUntil(() => Quiet(stage), 8f)
				.Then(() => hasThanked = Offer(stage, merhan, 218064))
				.WaitUntil(() => hasThanked())
				.Then(() => Win(stage));
		}

		private SceneScript PlayRottingCoffin(Stage stage, SceneScript scene)
		{
			var coffin = stage.Cast(ActorSno._trout_wilderness_hangingtree_gravechest).FirstOrDefault();
			stage.Undo = () => Lock(coffin, false);
			return scene
				.WaitUntil(() => Quiet(stage), 10f)
				.Then(() => Say(stage, 134777))
				.WaitUntil(() => IsUsed(coffin))
				.Wait(0.5f)
				.Then(() => Foes(stage, ActorSno._zombieskinny_a, (66.33f, 63.7f), (61.55f, 23.6f), (41.85f, 11.37f), (26.28f, 58.3f)))
				.Wait(1f)
				.WaitUntil(() => Quiet(stage), 5f)
				.Then(() => Say(stage, 138273))
				.WaitUntil(() => stage.Beaten)
				.WaitUntil(() => Quiet(stage), 5f)
				.Then(() =>
				{
					Say(stage, 140481);
					Win(stage);
				});
		}

		private SceneScript PlayHermit(Stage stage, SceneScript scene)
		{
			var hermit = stage.Cast(ActorSno._spidercavehermit).FirstOrDefault();
			return scene
				.Then(() => Say(stage, 123577, hermit))
				.Wait(1f)
				.WaitUntil(() => Quiet(stage), 8f)
				.Then(() =>
				{
					stage.Won = true;
					(hermit as Living)?.Kill();
					foreach (var (x, y) in new[] { (93.77f, 145.18f), (145.85f, 144.25f), (115.96f, 100.3f), (94.56f, 126.13f), (101.55f, 111.25f), (148.83f, 118.94f) })
						Foe(stage, ActorSno._spider_a, x, y, 10f);
				})
				.Wait(1f)
				.Then(() => Say(stage, 137582));
		}

		#endregion

		#region Act II

		private SceneScript PlayGuardianSpirits(Stage stage, SceneScript scene)
		{
			var necromancer = stage.Cast(ActorSno._a2c2dyingghostguy).FirstOrDefault();
			var prisons = stage.Cast(ActorSno._ghosttotem);
			var guards = new Dictionary<Actor, List<Actor>>();
			var ghosts = new[] { (166f, 139.5f), (145f, 136f), (116f, 144.5f), (94f, 125.5f) };
			var skeletons = new[] { (152.5f, 141.5f), (112f, 119f), (140.5f, 128f), (165f, 125.5f), (103f, 128.5f), (118.5f, 133f) };
			var emptied = 0;
			foreach (var prison in prisons) Lock(prison, true);
			stage.Undo = () => prisons.ForEach(prison => Lock(prison, true));

			void Release(Actor prison)
			{
				bool IsItsOwn((float X, float Y) post) =>
					prisons.MinBy(other => PowerMath.Distance2D(other.Position, stage.At(post.X, post.Y))) == prison;
				guards[prison] = ghosts.Where(IsItsOwn).Select(post => Foe(stage, ActorSno._ghost_c, post.Item1, post.Item2, 17f))
					.Concat(skeletons.Where(IsItsOwn).Select(post => Foe(stage, ActorSno._skeleton_c, post.Item1, post.Item2, 17f))).ToList();
			}

			var isAsked = Offer(stage, necromancer, 17971);
			return scene
				.WaitUntil(isAsked)
				.Then(() =>
				{
					Launch(stage);
					foreach (var prison in prisons) Lock(prison, false);
				})
				.WaitUntil(() =>
				{
					foreach (var prison in prisons.Where(prison => IsUsed(prison) && !guards.ContainsKey(prison)).ToList()) Release(prison);
					var free = guards.Values.Count(spirits => spirits.All(IsGone));
					if (free > emptied) Game.QuestManager.NotifySideQuest(emptied = free, free == prisons.Count);
					return emptied == prisons.Count;
				})
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Say(stage, 186695, necromancer);
				})
				.Wait(2f)
				.Then(() => Foe(stage, ActorSno._skeletonmage_lightning_b_ghezrim, 131f, 118f, 17.16f))
				.Wait(1f)
				.WaitUntil(() => Quiet(stage), 4f)
				.Then(() => Say(stage, 186677, stage.Foes[^1]))
				.WaitUntil(() => stage.Beaten)
				.Then(() => Win(stage));
		}

		private SceneScript PlayLugo(Stage stage, SceneScript scene)
		{
			var lugo = stage.Cast(ActorSno._a2_uniquevendor_curios).FirstOrDefault();
			var besiegers = stage.Cast(ActorSno._fallengrunt_b);
			return scene
				.Then(() =>
				{
					Say(stage, 161807, lugo);
					Foes(stage, ActorSno._fallengrunt_b, (167.63f, 165.93f), (197.18f, 188f), (167.47f, 156.37f), (201.73f, 157.09f));
					Foes(stage, ActorSno._fallenchampion_b, (196.86f, 169.06f), (163.13f, 177.26f));
				})
				.WaitUntil(() => stage.Beaten && besiegers.All(IsGone))
				.WaitUntil(() => Quiet(stage), 5f)
				.Then(() =>
				{
					Say(stage, 161840, lugo);
					Win(stage);
				});
		}

		private SceneScript PlaySwarmCorpse(Stage stage, SceneScript scene) => scene
			.WaitUntil(() => Quiet(stage), 10f)
			.Then(() => Say(stage, 114739))
			.Wait(2.5f)
			.Then(() =>
			{
				foreach (var _ in Enumerable.Range(0, 7))
				{
					var place = PowerSystem.Implementations.MonsterAffixHelpers.WalkableNear(stage.World, stage.Center, 2f, 10f);
					if (stage.World.SpawnMonster(ActorSno._swarm_a, place) is { } swarm) stage.Foes.Add(swarm);
				}
				Win(stage);
			});

		private SceneScript PlayBloodCellar(Stage stage, SceneScript scene)
		{
			var hounds = stage.Cast(ActorSno._fallenhound_a);
			Actor survivor = null;
			return scene
				.WaitUntil(() => hounds.All(IsGone) || hounds.Any(hound => !IsGone(hound) && stage.HeroWithin(hound.Position, 45f)))
				.WaitUntil(() => Quiet(stage), 3f)
				.Then(() =>
				{
					if (!hounds.All(IsGone)) Say(stage, 144295);
				})
				.WaitUntil(() => hounds.All(IsGone))
				.Wait(1f)
				.Then(() =>
				{
					stage.Won = true;
					survivor = stage.World.SpawnMonster(ActorSno._caldeumtortured_poor_male_c_dogbite, stage.At(162.82f, 135.5f));
				})
				.Wait(0.5f)
				.WaitUntil(() => Quiet(stage), 3f)
				.Then(() => Say(stage, 220090, survivor))
				.Wait(1f)
				.WaitUntil(() => Quiet(stage), 12f)
				.Walk(() => survivor, () => stage.At(159.09f, 83.59f, -0.23f), () => 0.35f)
				.Then(() =>
				{
					survivor?.FadeAway();
					survivor?.Destroy();
				});
		}

		#endregion

		#region Act III

		private SceneScript PlayForgedInBattle(Stage stage, SceneScript scene)
		{
			var maldonado = stage.Cast(ActorSno._a3_uniquevendor_weaponsmith).FirstOrDefault();
			var posts = new[]
			{
				(75.58f, 101.83f), (145.31f, 116.46f), (144.64f, 105.54f), (75.5f, 114.85f),
				(133.01f, 118.36f), (88.56f, 117.44f), (104.08f, 117.25f), (121.89f, 118.29f)
			};
			var (forge, anvil) = (maldonado?.Position, stage.At(123.31f, 99.22f));
			void Ambush(int count) => Foes(stage, ActorSno._skeleton_d_fire, posts.OrderBy(_ => RandomHelper.Next()).Take(count).ToArray());
			Func<bool> isThanked = null;
			stage.Undo = () => maldonado?.Teleport(forge);
			var isAsked = Offer(stage, maldonado, 148864);
			return scene
				.WaitUntil(isAsked)
				.Then(() =>
				{
					Launch(stage);
					Countdown(stage, ForgeTimer, ForgeSeconds);
					Say(stage, 149322, maldonado);
				})
				.Walk(maldonado, anvil, 0.25f)
				.Then(() =>
				{
					Game.Play(new SceneScript(stage.World, () => stage.Launched && !stage.Won && !stage.TimeUp && Game.CurrentSideQuest == ForgedInBattle)
						.WaitUntil(() => stage.Foes.Any(foe => !IsGone(foe) && PowerMath.Distance2D(foe.Position, anvil) < 10f) && Quiet(stage))
						.Then(() => Say(stage, 178546, maldonado)));
				})
				.WaitUntil(WavesUntilTimeUp(stage, () => Ambush(3), () => Ambush(4), () => Ambush(5)))
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					Foe(stage, ActorSno._skeleton_d_fire_blacksmithevent_unique, 112.64f, 118.29f);
				})
				.WaitUntil(() => stage.Beaten)
				.Then(() =>
				{
					Game.QuestManager.SideAdvance();
					isThanked = Offer(stage, maldonado, 148866);
				})
				.WaitUntil(() => isThanked())
				.Then(() => Win(stage));
		}

		// The succubi's thralls come to their senses when the one who holds them dies. The first one leads the heroes to the stairs.
		private SceneScript PlaySubmissivePrisoner(Stage stage, SceneScript scene)
		{
			var guide = ActorSno._crater_st_succubusprison_male_a;
			var succubi = stage.Cast(ActorSno._succubus_a);
			var (stairs, isLed) = (stage.At(358.85f, 185.78f), false);
			stage.Room = 260f;
			stage.Closing = () => FollowerLeaves(guide);
			var thralls = stage.Cast(guide).Where(thrall => thrall.Visible).Select(thrall =>
			{
				var mistress = succubi.MinBy(succubus => PowerMath.Distance2D(succubus.Position, thrall.Position));
				var isGuide = false;
				return Game.Play(new SceneScript(stage.World, () => thrall.World != null && (!scene.Finished || stage.Won))
					.WaitUntil(() => IsGone(mistress) && stage.HeroWithin(thrall.Position, 50f))
					.WaitUntil(() => Quiet(stage), 6f)
					.Then(() =>
					{
						isGuide = !isLed;
						isLed = true;
						Say(stage, 191325, thrall);
					})
					.Wait(2.5f)
					.Then(() =>
					{
						if (isGuide) Lead(thrall);
						else
						{
							thrall.FadeAway();
							thrall.Destroy();
						}
					}));
			}).ToList();

			void Lead(Actor thrall)
			{
				stage.Won = true;
				Say(stage, 191293, thrall);
				stage.Heroes.MinBy(hero => PowerMath.Distance2D(hero.Position, thrall.Position))?.AddFollower(thrall);
			}

			return scene
				.WaitUntil(() => stage.Won)
				.Wait(15f)
				.WaitUntil(() => Quiet(stage))
				.Then(() => Say(stage, 191690, Follower(guide)))
				.WaitUntil(() => stage.HeroWithin(stairs, 30f))
				.WaitUntil(() => Quiet(stage), 8f)
				.Then(() => Say(stage, 191301, Follower(guide)))
				.Wait(3.5f);
		}

		private void BeginGlacier()
		{
			if (Game.SideQuestGizmo is not CursedChest { World: { } world } chest ||
				world.Scenes.Values.Where(s => s.SceneSNO.Id == GlacierScene).MinBy(s => PowerMath.Distance2D(s.Position, chest.Position)) is not { } scene) return;
			Begin(new SideScene(GlacierScene, chest.Position - scene.Position, 60f, PlayCursedGlacier, CursedGlacier), world, scene);
		}

		private SceneScript PlayCursedGlacier(Stage stage, SceneScript scene)
		{
			var chest = (CursedChest)Game.SideQuestGizmo;
			var claws = new[] { (90f, 177.5f), (62.5f, 167.5f), (54.81f, 142.21f), (93.5f, 110f), (124.5f, 146f), (84f, 101f) };
			var packs = new[] { (115f, 128f), (52.5f, 164.5f), (55.5f, 132f), (106.5f, 119.5f), (111.5f, 156.5f), (75.5f, 115.5f) };
			var hunters = new[] { (67.5f, 175f), (105f, 170.5f), (50f, 125f), (107.5f, 109f) };
			var summoners = new[] { (125f, 157.5f), (117f, 168.5f), (65f, 117.5f), (47.5f, 149f) };
			var lastHunters = new[] { (117.5f, 141f), (69.5f, 107f) };
			void Hunt()
			{
				Foes(stage, ActorSno._lacunifemale_c, packs);
				Foes(stage, ActorSno._lacunimale_c, hunters);
			}
			void Summon()
			{
				Foes(stage, ActorSno._creepmob_a, summoners);
				Foes(stage, ActorSno._lacunimale_c, lastHunters);
			}
			var waves = new Action[]
			{
				() => Foes(stage, ActorSno._lacunifemale_c, claws),
				Hunt,
				Summon,
				Hunt,
				() =>
				{
					Summon();
					Foes(stage, ActorSno._lacunifemale_c, claws);
				}
			};
			stage.Launched = true;
			stage.Undo = chest.Rearm;
			Game.QuestManager.LaunchQuestTimer(CursedGlacier, GlacierSeconds, _ => stage.TimeUp = true);
			for (var i = 0; i < GlacierWaves; i++)
			{
				var wave = i;
				scene.Wait(1.5f).Then(waves[wave]).WaitUntil(() => stage.Beaten)
					.Then(() => Game.QuestManager.NotifySideQuest(wave + 1, wave + 1 == GlacierWaves, WavesObjective));
			}
			return scene.Then(() =>
			{
				if (!stage.TimeUp) chest.ShowBonusChests();
				Win(stage);
			});
		}

		#endregion
	}
}
