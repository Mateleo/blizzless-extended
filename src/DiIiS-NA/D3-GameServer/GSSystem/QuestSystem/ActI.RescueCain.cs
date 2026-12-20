using System;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// What Leah and Cain do during Rescue Cain (72095). The quest steps are in ActI.cs.
	public partial class ActI
	{
		const int RescueCain = 72095;
		const int LeahGoesToAdriasHut = 167513; // quest range of the town's Leah who comes along to Adria's hut
		const int GardenWaypointScene = 93992;

		static readonly Vector3D LeahBookLocation = new(71.57f, 67.17f, 0f);
		static readonly Vector3D CainBookshelf = new(85.64f, 158.13f, 0.26f);
		static readonly Vector3D CainExitPortal = new(72.58f, 158.03f, 0.05f);

		SceneScript _gateScene, _daltynFight, _gardenScene;

		bool IsRescuing(params int[] steps) => Game.CurrentQuest == RescueCain && steps.Contains(Game.CurrentStep);

		/// <summary>Plays a line for the heroes who see its speaker: anybody else would hear a stand-in above their head.</summary>
		static void Say(Actor speaker, int conversation)
		{
			if (speaker?.World == null) return;
			foreach (var player in speaker.World.Players.Values.Where(player => speaker.IsRevealedToPlayer(player)).ToList())
				player.Conversations.StartConversation(conversation);
		}

		#region Leah on the way to Adria's hut

		/// <summary>Has Leah at the party's side from the Old Ruins to Adria's hut, also when the quest is resumed there.</summary>
		void BringLeahAlong() => Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
		{
			if (!IsRescuing(7, 28, 49, 39, 41)) return;
			EnsureFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah, LeahGoesToAdriasHut);
		});

		/// <summary>Leah walks ahead to the Old Tristram gate, and opens it once she stands there.</summary>
		void LeahOpensTheGate()
		{
			var town = Game.GetWorld(WorldSno.trout_town);
			var gate = town.GetAllDoors(ActorSno._trout_oldtristram_exit_gate).FirstOrDefault(d => d.Visible);
			if (!IsRescuing(28) || gate == null || gate.isOpened || _gateScene is { Finished: false }) return;

			// In a party, someone else than the hero Leah follows may get here first.
			var first = town.Players.Values.OrderBy(p => MovementHelpers.GetDistance(p.Position, gate.Position)).First();
			if (Follower(ActorSno._leah) is { } away && (away.World != town || MovementHelpers.GetDistance(away.Position, gate.Position) > 150f))
				DestroyFollower(ActorSno._leah);
			EnsureFollower(town, ActorSno._leah, LeahGoesToAdriasHut, first);

			Minion leah = null;
			Vector3D besideTheGate = null;
			var waitedAtTheGate = 0;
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
				// The heroes don't stand before a closed gate for long, whatever became of her.
				return Game.CurrentStep == 49 && ++waitedAtTheGate > 60;
			}

			_gateScene = Game.Play(new SceneScript(town, () => IsRescuing(28, 49), () =>
				{
					if (gate.World != null && !gate.isOpened) gate.Open();
					leah?.Brain?.Activate();
				})
				.Wait(0.5f)
				.WaitUntil(LeahCanWalkThere)
				.ThenWait(() =>
				{
					if (leah?.World != town) return 0;
					leah.Brain.DeActivate();
					return leah.MoveScripted(besideTheGate, Math.Min(leah.WalkSpeed, 0.35f));
				})
				.Then(() =>
				{
					if (leah?.World == town) leah.TranslateFacing(gate.Position);
					Say(leah, 166678); // "Here, let me open the gate."
				})
				.Wait(1.4f)
				.Then(() => gate.Open())
				.Wait(1f));
		}

		#endregion

		#region Adria's cellar

		Actor CellarLeah => Game.GetWorld(WorldSno.trout_adriascellar).GetActorsBySNO(ActorSno._leah_adriacellar)
			.FirstOrDefault(actor => actor is not Minion);

		/// <summary>
		/// The cellar has its own Leah: she comes down with the heroes and fights beside them until Daltyn is dead, and
		/// is found at Adria's book ever after.
		/// </summary>
		void PrepareCellar()
		{
			// Out of sight before the heroes come in, or they would see her stand at the ladder for a moment.
			CellarLeah?.SetScriptVisibility(false);
			Game.AddOnLoadWorldAction(WorldSno.trout_adriascellar, () =>
			{
				if (!IsRescuing(41, 51, 43) || CellarLeah is not { } leah) return;
				DestroyFollower(ActorSno._leah);
				if (!HasFollower(ActorSno._leah_adriacellar))
					leah.World.Players.Values.FirstOrDefault()?.AddFollower(leah);
			});
		}

		void SpawnDaltyn()
		{
			var cellar = Game.GetWorld(WorldSno.trout_adriascellar);
			if (!IsRescuing(43) || _daltynFight is { Finished: false }) return;

			// Between the cauldron and the far wall. The spawners of this room put some of them in the side rooms,
			// where they never found their way to the fight.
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
				enemy.RefreshRevealState(); // also for a hero who still stands at the ladder
				enemy.PlayAnimation(5, AnimationSno.zombie_male_skinny_spawn);
			}

			// "Kill Captain Daltyn and the Risen": these ones, not any five.
			_daltynFight = Game.Play(new SceneScript(cellar, () => IsRescuing(43))
				.WaitUntil(() => enemies.All(enemy => enemy.Dead || enemy.World == null))
				.Then(() => Game.QuestManager.Advance()));
		}

		/// <summary>
		/// Leah leaves the heroes for her mother's book, from where she stands; with no heroes around yet, on a resumed
		/// quest, she is there already.
		/// </summary>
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
				// Nobody is there to see it, or the story went on without her.
				if (leah.Position != LeahBookLocation) leah.Position = LeahBookLocation;
			}).Wait(0.3f);
			foreach (var point in MovementHelpers.WalkablePath(leah.World, from, LeahBookLocation))
				scene.ThenWait(() => leah.MoveScripted(point, 0.2f));
			scene.Wait(0.2f)
				.Then(() =>
				{
					if (IsRescuing(45)) leah.PlayActionAnimation(AnimationSno.leah_read_stand_to_kneel_01);
				})
				.Wait(1.5f)
				.Then(() =>
				{
					if (IsRescuing(45)) leah.SetIdleAnimation(AnimationSno.leah_read_kneel_idle_01);
				});
			Game.Play(scene);
		}

		#endregion

		#region Cain leads the way out

		static Actor RescuedCain(World passage) =>
			passage.GetActorsBySNO(ActorSno._cain_intro).FirstOrDefault(cain => cain.Position.Y > 140f);

		/// <summary>Hides the post-rescue Cain before the cinematic starts so a hero who stands still never sees two.</summary>
		void PrepareCainsPassage()
		{
			if (IsRescuing(11)) RescuedCain(Game.GetWorld(WorldSno.trdun_cain_intro))?.SetScriptVisibility(false);
			Game.AddOnLoadWorldAction(WorldSno.trdun_cain_intro, () =>
			{
				if (IsRescuing(11)) RescuedCain(Game.GetWorld(WorldSno.trdun_cain_intro))?.SetScriptVisibility(false);
			});
		}

		/// <summary>The skeleton guarding Cain, for the heroes the ledge scene left behind.</summary>
		void SpawnCainsGuard()
		{
			var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
			if (!IsRescuing(15) || passage.GetActorsBySNO(ActorSno._skeleton_a_cain_unique).Any(actor => !actor.Dead)) return;
			var skeleton = passage.SpawnMonster(ActorSno._skeleton_a_cain_unique, new Vector3D(99.131f, 211.501f, 0.1f));
			if (skeleton == null) return;
			skeleton.Attributes[GameAttributes.Quest_Monster] = true;
			skeleton.Attributes.BroadcastChangedIfRevealed();
		}

		/// <summary>Cain opens the secret passage behind the bookshelf, and goes through it ahead of the heroes.</summary>
		void CainOpensThePassage()
		{
			var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
			var cain = passage.GetActorBySNO(ActorSno._cain_intro, true);
			if (!passage.HasPlayersIn || cain == null) return;

			void OpenBookshelf()
			{
				foreach (var shelf in passage.GetAllDoors(ActorSno._trdun_cath_bookcaseshelf_door_reverse))
					if (shelf.Visible && !shelf.isOpened) shelf.Open();
			}

			Game.Play(new SceneScript(passage, () => IsRescuing(19), () =>
				{
					OpenBookshelf();
					Leave(cain);
				})
				.Wait(0.3f)
				.Then(() => Say(cain, 72496)) // "It is wonderful to hear that Leah is well! ... I learned of this secret passage..."
				.ThenWait(() => cain.MoveScripted(CainBookshelf, 0.12f))
				.Then(OpenBookshelf)
				.Wait(2f)
				.ThenWait(() => cain.MoveScripted(CainExitPortal, 0.12f)));
		}

		/// <summary>Cain waits outside, in the Cathedral garden, and walks on to the waypoint that leads to New Tristram.</summary>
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

			bool Said(int conversation) => Game.Players.Values.All(player => !player.Conversations.IsPlaying(conversation));

			_gardenScene = Game.Play(new SceneScript(town, () => IsRescuing(19), () =>
				{
					Leave(cain); // first, so that cutting his line short finds nobody to play the next one
					foreach (var player in Game.Players.Values)
						player.Conversations.Stop(72498);
				})
				.WaitUntil(() => town.Players.Values.Any(player => cain.IsRevealedToPlayer(player)), 10f)
				.Wait(0.3f)
				.Then(() => Say(cain, 72498)) // "We must discuss the fallen star. Follow me to Tristram."
				.ThenWait(() => cain.MoveScripted(MovementHelpers.OnGround(town, waypoint.Position), 0.095f))
				.WaitUntil(() => Said(72498), 8f)
				.Wait(0.5f));
		}

		/// <summary>Takes someone out of the world for good, for every hero.</summary>
		static void Leave(Actor actor)
		{
			actor.Hidden = true;
			actor.SetVisible(false);
		}

		#endregion
	}
}
