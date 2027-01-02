using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActI
	{
		const int RescueCain = 72095;
		const int LeahGoesToAdriasHut = 167513;
		const int GardenWaypointScene = 93992;

		static readonly Vector3D LeahBookLocation = new(71.57f, 67.17f, 0f);
		static readonly Vector3D CainBookshelf = new(85.64f, 158.13f, 0.26f);
		static readonly Vector3D SecondWaveTrigger = new(113.85f, 217.74f, 6.54f);
		const float SecondWaveRange = 35f;
		const float OutOfTheArrivalRoom = 160f;
		const int GateLine = 166678;
		const int OldTristramRoad = 101351;
		const string CainFight = "cain-fight", CainWaitsForLeah = "cain-waits-for-leah";

		SceneScript _gateScene, _adriaTalk, _daltynFight, _gardenScene, _hutBreach;

		bool IsRescuing(params int[] steps) => Game.CurrentQuest == RescueCain && steps.Contains(Game.CurrentStep);

		static void Say(Actor speaker, int conversation)
		{
			if (speaker?.World == null) return;
			foreach (var player in speaker.World.Players.Values.Where(player => speaker.IsRevealedToPlayer(player)).ToList())
				player.Conversations.StartConversation(conversation);
		}

		#region Leah on the way to Adria's hut

		const int TownWaypoint = 0;

		void PointAtTownWaypoint() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			if (IsRescuing(7))
				ActiveArrow(Game.GetWorld(WorldSno.trout_town).GetAllWaypoints().FirstOrDefault(w => w.WaypointId == TownWaypoint));
		});

		void BringLeahAlong() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			if (!IsRescuing(7, 28, 49, 39)) return;
			EnsureFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah, LeahGoesToAdriasHut);
		});

		// "Look, a hidden cellar! Follow me!": she climbs down ahead of the heroes.
		void LeahGoesDownFirst() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			if (!IsRescuing(41)) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			var cellar = town.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)WorldSno.trout_adriascellar);
			if (cellar == null) return;
			EnsureFollower(town, ActorSno._leah, LeahGoesToAdriasHut);

			Minion leah = null;
			// The hero is in the hut: she calls out at once, and when she has said it runs past them to the hole, stops there
			// and climbs down (#442).
			var scene = new SceneScript(town, () => IsRescuing(41))
				.WaitUntil(() => (leah = Follower(ActorSno._leah))?.World == town &&
					MovementHelpers.GetDistance(leah.Position, cellar.Position) < 60f && town.Players.Values.Any(leah.IsRevealedToPlayer))
				.Then(() =>
				{
					leah.Brain?.DeActivate();
					Say(leah, 167051);
				})
				.WaitUntil(() => Said(167051), 5f);
			scene.Then(() =>
			{
				var walk = new SceneScript(town, () => IsRescuing(41));
				foreach (var point in MovementHelpers.WalkablePath(town, leah.Position, cellar.Position)) walk.Walk(leah, point, 0.35f);
				Game.Play(walk.Wait(0.2f).Then(() => FollowerLeaves(ActorSno._leah)));
			});
			Game.Play(scene);
		});

		static Actor NearestTo(Actor landmark, ActorSno sno) => landmark?.World.GetActorsBySNO(sno)
			.OrderBy(a => MovementHelpers.GetDistance(a.Position, landmark.Position)).FirstOrDefault();

		static bool IsInside(Player hero, Actor trigger) => trigger?.World == hero.World &&
			PowerSystem.PowerMath.Distance2D(hero.Position, trigger.Position) <= (float)trigger.Tags[MarkerKeys.TriggerDistance];

		Actor AdriasCellarEntrance => Game.GetWorld(WorldSno.trout_town).GetActorsBySNO(ActorSno._g_portal_square_blue_cellar).FirstOrDefault();

		// "Find Adria's Hut" ends in the scene's AdriaTrigger, around the checkpoint outside...
		bool FoundAdriasHut(Player hero) => hero.World.SNO == WorldSno.trout_town &&
			(IsInside(hero, NearestTo(AdriasCellarEntrance, ActorSno._spheretrigger)) || IsInAdriasHut(hero));

		// ...and "Search Adria's Hut" among its walls: in the scene's Trigger_AdriaHut, which covers the hut up to the
		// doorway, or a few steps from the hole. Retail's hero has searched it on the doorstep, before any fight (#442).
		bool IsInAdriasHut(Player hero) => AdriasCellarEntrance is { } hole && hole.World == hero.World &&
			(PowerSystem.PowerMath.Distance2D(hero.Position, hole.Position) <= 10f || IsInside(hero, AdriasHutTrigger));

		const int AdriasHutRange = 202910;

		Actor AdriasHutTrigger => Game.GetWorld(WorldSno.trout_town).GetActorsBySNO(ActorSno._spheretrigger__one_shot_)
			.FirstOrDefault(a => a.Tags != null && a.Tags.ContainsKey(MarkerKeys.QuestRange) && a.Tags[MarkerKeys.QuestRange].Id == AdriasHutRange);

		// The hero climbs out of the cellar: Risen tear the hut's back wall down and rise around it.
		void RisenBreakIntoTheHut()
		{
			if (_hutBreach is { Finished: false }) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			DesctructibleLootContainer wall = null;
			Actor intruder = null;
			_hutBreach = Game.Play(new SceneScript(town, () => IsRescuing(47))
				.WaitUntil(() => town.Players.Values.Any(p => !p.BetweenWorlds && AdriasCellarEntrance is { } hole &&
					MovementHelpers.GetDistance(p.Position, hole.Position) < 40f))
				.Wait(1f)
				.Then(() =>
				{
					wall = NearestTo(AdriasCellarEntrance, ActorSno._trout_adria_door_breakable) as DesctructibleLootContainer;
					if (wall is not { Visible: true, Dead: false }) return;
					intruder = NearestTo(wall, ActorSno._zombieskinny_a);
					if (intruder == null || MovementHelpers.GetDistance(intruder.Position, wall.Position) > 10f) return;
					intruder.TranslateFacing(wall.Position);
					intruder.PlayActionAnimation(AnimationSno.zombie_male_skinny_attack_01);
				})
				.Wait(0.7f)
				.Then(() =>
				{
					if (wall is not { World: not null, Visible: true, Dead: false }) return;
					var graves = town.GetActorsBySNO(ActorSno._spawner_zombieskinny_a)
						.Where(a => MovementHelpers.GetDistance(a.Position, wall.Position) < 45f)
						.DistinctBy(a => (a.Position.X, a.Position.Y)).Select(a => new Vector3D(a.Position)).ToList();
					wall.Die(intruder);
					foreach (var grave in graves)
						town.SpawnMonster(ActorSno._zombieskinny_a, grave)?.PlayAnimation(5, AnimationSno.zombie_male_skinny_spawn);
				}));
		}

		void LeahOpensTheGate()
		{
			var town = Game.GetWorld(WorldSno.trout_town);
			var gate = town.GetAllDoors(ActorSno._trout_oldtristram_exit_gate).FirstOrDefault(d => d.Visible);
			if (!IsRescuing(28) || _gateScene is { Finished: false }) return;
			if (gate == null || gate.isOpened)
			{
				// Nobody has to open it, so nobody says the line that ends the step.
				Game.Play(new SceneScript(town, () => IsRescuing(28)).Then(() => Game.QuestManager.Advance()));
				return;
			}

			var first = town.Players.Values.OrderBy(p => MovementHelpers.GetDistance(p.Position, gate.Position)).First();
			if (Follower(ActorSno._leah) is { } away && (away.World != town || MovementHelpers.GetDistance(away.Position, gate.Position) > 150f))
				DestroyFollower(ActorSno._leah);
			EnsureFollower(town, ActorSno._leah, LeahGoesToAdriasHut, first);

			Minion leah = null;
			Vector3D besideTheGate = null;
			var waitedAtTheGate = 0;
			bool HeroWithin(float range) => town.Players.Values.Any(p => MovementHelpers.GetDistance(p.Position, gate.Position) <= range);
			bool LeahCanWalkThere()
			{
				leah = Follower(ActorSno._leah);
				if (leah?.World == town)
				{
					var distance = MovementHelpers.GetDistance(leah.Position, gate.Position);
					besideTheGate = distance <= 4f ? leah.Position : MovementHelpers.OnGround(town,
						PowerSystem.PowerMath.TranslateDirection2D(gate.Position, leah.Position, gate.Position, 4f));
					if (distance < 70f && MovementHelpers.IsWalkableLine(town, leah.Position, besideTheGate)) return true;
				}

				return HeroWithin(15f) && ++waitedAtTheGate > 60;
			}

			_gateScene = Game.Play(new SceneScript(town, () => IsRescuing(28, 49), () =>
				{
					if (gate.World != null && !gate.isOpened) gate.Open();
					leah?.Brain?.Activate();
				})
				.WaitUntil(() => HeroWithin(30f), 4f)
				.WaitUntil(LeahCanWalkThere)
				.Then(() =>
				{
					leah?.Brain?.DeActivate();
					Say(leah, GateLine);
				})
				.Walk(() => leah, () => besideTheGate, () => leah != null ? Math.Min(leah.WalkSpeed, 0.35f) : 0.35f)
				.Then(() =>
				{
					if (leah?.World == town) leah.TranslateFacing(gate.Position);
				})
				// The end of her line completes the step. Without a hero to hear it, the open gate does.
				.WaitUntil(() => !IsRescuing(28), 5f)
				.Then(() =>
				{
					gate.Open();
					if (IsRescuing(28)) Game.QuestManager.Advance();
				}));
		}

		// "Adria was my mother...": retail plays it about a second after a hero walks through the gate onto the road (#307).
		void LeahTellsOfAdria() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			if (!IsRescuing(49) || _adriaTalk is { Finished: false }) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			Minion leah = null;
			_adriaTalk = Game.Play(new SceneScript(town, () => IsRescuing(49))
				.WaitUntil(() => town.Players.Values.Any(p => town.LevelAreaAt(p.Position) == OldTristramRoad))
				.Wait(1f)
				.WaitUntil(() => (leah = Follower(ActorSno._leah))?.World == town && town.Players.Values.Any(leah.IsRevealedToPlayer))
				.Then(() => Say(leah, 167034)));
		});

		#endregion

		#region Adria's cellar

		// With her back to the ladder, as the retail clips of #366 show her.
		static readonly Vector3D LeahByTheLadder = new(158.2f, 44.6f, 0f);

		Actor CellarLeah => Game.GetWorld(WorldSno.trout_adriascellar).GetActorsBySNO(ActorSno._leah_adriacellar)
			.FirstOrDefault(actor => actor is not Minion);

		void PrepareCellar()
		{

			CellarLeah?.SetScriptVisibility(false);
			Game.AddOnLoadWorldAction(WorldSno.trout_adriascellar, () =>
			{
				if (!IsRescuing(41, 51, 43) || CellarLeah is not { } leah) return;
				DestroyFollower(ActorSno._leah);
				if (!HasFollower(ActorSno._leah_adriacellar))
					leah.World.Players.Values.FirstOrDefault()?.AddFollower(leah);
			});
		}

		void ExploreCellar() => Game.AddOnLoadWorldAction(WorldSno.trout_adriascellar, () =>
		{
			if (!IsRescuing(51)) return;
			var cellar = Game.GetWorld(WorldSno.trout_adriascellar);

			Minion leah = null;
			Player hero = null;
			// She steps to the foot of the ladder, turns to the hero and stays there until the hero moves on.
			// A hero who walks off takes her along at once.
			Game.Play(new SceneScript(cellar, () => IsRescuing(51) &&
					(hero == null || MovementHelpers.GetDistance(hero.Position, LeahByTheLadder) < 25f), () => leah?.Brain?.Activate())
				.WaitUntil(() => (leah = Follower(ActorSno._leah_adriacellar))?.World == cellar &&
					(hero = cellar.Players.Values.FirstOrDefault(leah.IsRevealedToPlayer)) != null)
				.Then(() => leah.Brain?.DeActivate())
				.Wait(0.5f)
				.Walk(() => leah, () => MovementHelpers.OnGround(cellar, LeahByTheLadder), () => 0.35f)
				.Then(() =>
				{
					leah.TranslateFacing(hero.Position);
					Say(leah, 167088);
				})
				.WaitUntil(() => MovementHelpers.GetDistance(hero.Position, LeahByTheLadder) > 10f));
		});

		void SpawnDaltyn()
		{
			var cellar = Game.GetWorld(WorldSno.trout_adriascellar);
			if (!IsRescuing(43) || _daltynFight is { Finished: false }) return;

			var risen = new[]
			{
				new Vector3D(43.5f, 102.5f, 0.1f), new Vector3D(51.7f, 93.5f, 0.1f),
				new Vector3D(60.5f, 101f, 0.1f), new Vector3D(46f, 112f, 0.1f)
			};
			var enemies = risen.Select(place => cellar.SpawnMonster(ActorSno._zombieskinny_a, place))
				.Append(cellar.SpawnMonster(ActorSno._unique_captaindaltyn, new Vector3D(58.19f, 117.9f, 0.1f)))
				.Where(enemy => enemy != null).ToList();
			foreach (var enemy in enemies)
			{
				enemy.Attributes[GameAttributes.Quest_Monster] = true;
				enemy.Attributes.BroadcastChangedIfRevealed();
				enemy.RefreshRevealState();
				enemy.PlayAnimation(5, AnimationSno.zombie_male_skinny_spawn);
			}

			Say(Follower(ActorSno._leah_adriacellar), 167115);
			_daltynFight = Game.Play(new SceneScript(cellar, () => IsRescuing(43))
				.WaitUntil(() => enemies.All(enemy => enemy.Dead || enemy.World == null))
				.Then(() => Game.QuestManager.Advance()));
		}

		void LeahGoesToTheBook()
		{
			var leah = CellarLeah;
			if (leah == null) return;
			var follower = Follower(ActorSno._leah_adriacellar);
			var from = follower?.World == leah.World ? follower.Position : null;
			DestroyFollower(ActorSno._leah_adriacellar);

			leah.Position = from ?? LeahBookLocation;
			leah.Hidden = false;
			leah.SetScriptVisibility(null);
			if (from == null) return;

			var scene = new SceneScript(leah.World, () => leah.World.HasPlayersIn && IsRescuing(45, 47), () =>
			{

				if (leah.Position != LeahBookLocation) leah.Position = LeahBookLocation;
			}).Wait(0.3f);
			foreach (var point in MovementHelpers.WalkablePath(leah.World, from, LeahBookLocation))
				scene.Walk(leah, point, 0.2f);
			scene.Wait(0.2f).Then(() =>
			{
				if (leah.World.Players.Values.OrderBy(p => MovementHelpers.GetDistance(p.Position, leah.Position)).FirstOrDefault() is { } hero)
					leah.TranslateFacing(hero.Position);
			});
			Game.Play(scene);
		}

		#endregion

		#region The dying guard

		// A militiaman lies wounded on the first level and speaks as a hero comes near ("We thought we could keep the
		// dead trapped here..."). The data has him in marker set 157889 (event A1_Cathedral_TreasureSeeker_A) but nothing
		// that places it, so he lies at the first object location out of the arrival room.
		void PlaceDyingGuard() => Game.AddOnLoadWorldAction(WorldSno.a1trdun_level01, () =>
		{
			var level = Game.GetWorld(WorldSno.a1trdun_level01);
			var arrival = level.StartingPoints.FirstOrDefault(start => start.ArrivalAnimationTag > 0)?.Position;
			if (arrival == null || level.GetActorBySNO(ActorSno._tristramguard_c_unarmed) != null) return;
			var spot = level.Scenes.Values.SelectMany(scene => scene.GizmoSpawningLocations ?? []).Where(places => places != null)
				.SelectMany(places => places).Select(place => place.Vector3D)
				.Where(place => MovementHelpers.GetDistance(place, arrival) > OutOfTheArrivalRoom && level.CheckLocationForFlag(place, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
				.MinBy(place => MovementHelpers.GetDistance(place, arrival));
			if (spot == null) return;

			var guard = ActorFactory.Create(level, ActorSno._tristramguard_c_unarmed, new TagMap
			{
				{ MarkerKeys.TriggeredConversation, new TagMapEntry(MarkerKeys.TriggeredConversation.ID, DyingGuard.LastWords, 2) },
				{ ActorKeys.TriggerOneShot, new TagMapEntry(ActorKeys.TriggerOneShot.ID, 1, 0) },
				{ MarkerKeys.Scale, new TagMapEntry(MarkerKeys.Scale.ID, 1.13f) }
			});
			guard.EnterWorld(spot);
			guard.SetFacingRotation(MovementHelpers.GetFacingAngle(spot, MovementHelpers.WalkablePath(level, spot, arrival)[0]));
		});

		#endregion

		#region Cain leads the way out

		static Actor RescuedCain(World passage) =>
			passage.GetActorsBySNO(ActorSno._cain_intro).FirstOrDefault(cain => cain.Position.Y > 140f);

		void PrepareCainsPassage()
		{
			if (IsRescuing(11)) RescuedCain(Game.GetWorld(WorldSno.trdun_cain_intro))?.SetScriptVisibility(false);
			Game.AddOnLoadWorldAction(WorldSno.trdun_cain_intro, () =>
			{
				if (IsRescuing(11)) RescuedCain(Game.GetWorld(WorldSno.trdun_cain_intro))?.SetScriptVisibility(false);
			});
		}

		// Leoric's skeletons hold Cain; more rise as the heroes come to his rescue, and Headcleaver comes last with his own.
		void DefendCain()
		{
			if (!IsRescuing(15)) return;
			var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
			var cain = RescuedCain(passage);
			cain?.SetScriptVisibility(null);
			passage.LockNpcs(CainFight, ActorSno._cain_intro);

			List<Monster> Alive() => passage.GetActorsBySNO(ActorSno._skeleton_a_cain, ActorSno._skeleton_a_cain_unique).OfType<Monster>().Where(guard => !guard.Dead).ToList();
			if (Alive().Count == 0) LeoricsGuards.RaiseAll(passage, LeoricsGuards.AroundCain);

			var siege = new LeoricsGuards.Siege();
			Game.Play(new SceneScript(passage, () => IsRescuing(15), () => siege.Lift(cain)).WaitUntil(() =>
			{
				siege.Update(cain);
				return false;
			}));
			Game.Play(new SceneScript(passage, () => IsRescuing(15))
				.WaitUntil(() => Alive().Count == 0 || passage.Players.Values.Any(hero => MovementHelpers.GetDistance(hero.Position, SecondWaveTrigger) < SecondWaveRange))
				.Then(() => StartConversation(passage, 87604))
				.Then(() => LeoricsGuards.RaiseAll(passage, LeoricsGuards.SecondWave))
				.WaitUntil(() => Alive().Count == 0)
				.Then(() => LeoricsGuards.RaiseAll(passage, LeoricsGuards.Headcleaver))
				.WaitUntil(() => Alive().Count == 0)
				.Then(() => Game.QuestManager.Advance()));
		}

		void CainOpensThePassage()
		{
			var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
			var cain = RescuedCain(passage);
			if (!passage.HasPlayersIn || cain == null) return;

			void OpenBookshelf()
			{
				foreach (var shelf in passage.GetAllDoors(ActorSno._trdun_cath_bookcaseshelf_door_reverse))
					if (shelf.Visible && !shelf.isOpened) shelf.Open();
			}

			Game.Play(new SceneScript(passage, () => IsRescuing(19), () =>
				{
					OpenBookshelf();
					cain.FadeAway();
				})
				.Wait(0.3f)
				.Walk(cain, CainBookshelf, 0.12f)
				.Then(() => Say(cain, 72496))
				.Wait(1.3f)
				.Then(OpenBookshelf)
				.WaitUntil(() => Said(72496), 8f));
		}

		void CainLeadsToTristram()
		{
			var town = Game.GetWorld(WorldSno.trout_town);
			var cain = town.GetActorBySNO(ActorSno._caindungeon, true);
			var waypoint = town.GetActorsBySNO(ActorSno._waypoint).FirstOrDefault(w => w.CurrentScene?.SceneSNO.Id == GardenWaypointScene);
			if (cain == null || waypoint == null)
			{
				Logger.Warn($"Cathedral garden: Cain {(cain == null ? "missing" : "found")}, waypoint {(waypoint == null ? "missing" : "found")}");
				return;
			}

			_gardenScene = Game.Play(new SceneScript(town, () => IsRescuing(19), () =>
				{
					cain.FadeAway();
					foreach (var player in Game.Players.Values)
						player.Conversations.Stop(72498);
				})
				.WaitUntil(() => town.Players.Values.Any(player => cain.IsRevealedToPlayer(player)), 10f)
				.Wait(0.3f)
				.Then(() => Say(cain, 72498))
				.Walk(cain, MovementHelpers.OnGround(town, waypoint.Position), 0.095f)
				.Then(() => cain.TranslateFacing(town.Players.Values.MinBy(hero => MovementHelpers.GetDistance(hero.Position, cain.Position))?.Position ?? cain.Position))
				.WaitUntil(() => Said(72498), 8f)
				.Wait(0.5f));
		}

		bool Said(int conversation) => Game.Players.Values.All(player => !player.Conversations.IsOpen(conversation));

		#endregion
	}
}
