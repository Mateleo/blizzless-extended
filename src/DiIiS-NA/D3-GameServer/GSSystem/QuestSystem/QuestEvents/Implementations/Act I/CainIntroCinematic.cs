using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I
{
	/// <summary>
	/// Rescue Cain, step 11: Cain flees three skeletons over the ledge in Leoric's Passage, the ledge collapses under
	/// them, and King Leoric's ghost sends his guards after him. Ends the step, however it ends.
	/// </summary>
	internal class CainIntroCinematic
	{
		const int Quest = 72095, FindCain = 11;
		const int CainRunning = 80920, LeoricTaunt = 17692; // conversations
		const int CollapseShake = 81546; // effect group
		const int RunTag = 70768;
		const float CollapseSeconds = 3.033f, LedgeGoneSeconds = 2f, GhostDespawnSeconds = 1.7f;

		// Markers of the scene trDun_Cath_Cain_Intro_01, which makes up the whole world.
		static readonly Vector3D BridgeEdge = new(120.37f, 125.29f, 0.91f);
		static readonly Vector3D PastTheBridge = new(119.26f, 151.13f, 0.66f);
		static readonly Vector3D CainRunTo = new(120.68f, 164.23f, 0.24f);
		static readonly Vector3D CameraProxy = new(116.98f, 134.07f, -0.23f);
		static readonly Vector3D KingGhost = new(119.92f, 116.08f, 1.27f);

		// Separate lanes through the archway so skeletons never clip the pillars or cross paths.
		static readonly Vector3D[] ArchwayPoints =
		{
			new(118.4f, 114f, 0.9f), new(119.7f, 114f, 0.9f), new(120.9f, 114f, 0.9f)
		};

		// From the left to the right of the passage, so that the skeletons' paths never cross.
		static readonly Vector3D[] SkeletonsStopAt =
		{
			new(113.58f, 140.07f, -0.44f), new(115.74f, 133.24f, -0.13f), new(122.66f, 135.55f, 0.73f)
		};

		readonly World _world;
		readonly Actor _cainRunning, _cainRescued, _bridge;
		readonly Monster[] _skeletons;
		readonly List<Player> _watching = new();
		Actor _ghost;
		bool _faded;

		CainIntroCinematic(World world)
		{
			_world = world;
			var cains = world.GetActorsBySNO(ActorSno._cain_intro);
			_cainRescued = cains.FirstOrDefault(cain => cain.Position.Y > 140f);
			_cainRunning = cains.FirstOrDefault(cain => cain.Position.Y <= 140f);
			_bridge = world.GetActorBySNO(ActorSno._test_cainintro_greybox_bridge_trout_tempworking);
			_skeletons = world.GetActorsBySNO(ActorSno._skeleton_cain).OfType<Monster>().OrderBy(s => s.Position.X).ToArray();
		}

		/// <summary>Plays the scene for the party that just entered Leoric's Passage.</summary>
		public static void Play(World world) => new CainIntroCinematic(world).Play();

		void Play()
		{
			// Seen once already, by a party that left before the end: only the quest is still behind.
			var scene = new SceneScript(_world,
				() => _world.HasPlayersIn && _cainRunning?.World != null && IsFindingCain, Finish) { IsCinematic = true };

			// Two Cains stand ready, one for the scene and one for after it: never both in sight.
			_cainRescued?.SetScriptVisibility(false);
			_cainRunning?.SetScriptVisibility(true);
			foreach (var skeleton in _skeletons) skeleton.Brain?.DeActivate();

			scene.Wait(1f)
				.Then(StartCamera)
				.Wait(0.5f)
				.Then(FocusCamera)
				.Wait(1.5f)
				.Then(() => Say(CainRunning))
				// "Foul minions! Stay back! Back!!" lasts as long as the run to the ledge.
				.WalkTimed(_cainRunning, BridgeEdge, 246, RunTag)
				.Then(() => _cainRunning.PlayActionAnimation(AnimationSno.cain_emote_lookup)) // "May this ledge hold..."
				.Wait(1.3f)
				.Then(() => Chase(scene, 6.0f))
				.Wait(1.9f)
				.WalkTimed(_cainRunning, PastTheBridge, 162, RunTag)
				.WalkTimed(_cainRunning, CainRunTo, 83, RunTag)
				.Wait(0.4f)
				.Then(Collapse)
				.Wait(LedgeGoneSeconds)
				.Then(DropSkeletons)
				.Wait(CollapseSeconds - LedgeGoneSeconds)
				.Then(ShowCollapsedLedge)
				.Then(RaiseGhost)
				.Wait(1f)
				.Then(() => Say(LeoricTaunt)) // "The Skeleton King?", then the king's speech: 15 seconds in all
				.Wait(12.3f)
				.Then(() => _ghost?.PlayActionAnimation(AnimationSno.skeletonking_ghost_summon_short_01)) // "Guards! Bring me his bones."
				.Wait(2.9f)
				.Then(() => _ghost?.PlayActionAnimation(AnimationSno.skeletonking_ghost_despawn))
				.Wait(GhostDespawnSeconds)
				.Then(() => Remove(_ghost))
				.Then(FadeOut)
				.Wait(1f);

			_world.Game.Play(scene);
		}

		bool IsFindingCain => _world.Game.CurrentQuest == Quest && _world.Game.CurrentStep == FindCain;

		void StartCamera()
		{
			foreach (var player in _world.Players.Values)
			{
				foreach (var actor in _skeletons.Append(_cainRunning).Append(_bridge))
					if (actor is { World: not null } && !actor.IsRevealedToPlayer(player)) actor.Reveal(player);
				player.InGameClient.SendMessage(new CameraCriptedSequenceStartMessage { Activate = true });
				_watching.Add(player);
			}
		}

		void FocusCamera()
		{
			var proxy = _world.GetActorsBySNO(ActorSno._generic_proxy)
				.Where(a => MovementHelpers.GetDistance(a.Position, CameraProxy) <= 5f)
				.OrderBy(a => MovementHelpers.GetDistance(a.Position, CameraProxy))
				.FirstOrDefault();
			foreach (var player in _watching.Where(p => p.World == _world))
			{
				var target = new[] { proxy, _bridge }.FirstOrDefault(a => a != null && (a.IsRevealedToPlayer(player) || a.Reveal(player)));
				if (target == null) continue;
				player.InGameClient.SendMessage(new CameraFocusMessage
				{
					ActorID = (int)target.DynamicID(player),
					Duration = 1f,
					Snap = false
				});
			}
		}

		/// <summary>Each skeleton exits through its own archway lane to its own spot on the ledge, trailing behind Cain.</summary>
		void Chase(SceneScript parent, float seconds)
		{
			var totalTicks = (int)(seconds * 60f);
			for (var i = 0; i < _skeletons.Length && i < SkeletonsStopAt.Length; i++)
			{
				var skeleton = _skeletons[i];
				if (skeleton.Dead) continue;
				var archway = ArchwayPoints[i];
				var stop = SkeletonsStopAt[i];
				var d1 = MovementHelpers.GetDistance(skeleton.Position, archway);
				var d2 = MovementHelpers.GetDistance(archway, stop);
				var t1 = System.Math.Max(1, (int)System.Math.Round(totalTicks * d1 / System.Math.Max(0.1f, d1 + d2)));
				var t2 = System.Math.Max(1, totalTicks - t1);
				_world.Game.Play(new SceneScript(_world, () => !parent.Finished && !skeleton.Dead && skeleton.World != null)
					.WalkTimed(skeleton, archway, t1)
					.WalkTimed(skeleton, stop, t2));
			}
		}

		void Collapse()
		{
			_bridge?.PlayEffectGroup(CollapseShake);
			foreach (var rocks in _world.GetActorsBySNO(ActorSno._trdun_cain_intro_falling_rocks_a))
				rocks.PlayAnimation(5, AnimationSno.trdun_cain_intro_falling_rocks_a_falling);
			_bridge?.PlayAnimation(5, AnimationSno.trdun_cath_cain_intro_bridge_falling);
		}

		void DropSkeletons()
		{
			foreach (var skeleton in _skeletons) Remove(skeleton);
		}

		void ShowCollapsedLedge() => _bridge?.SetIdleAnimation(AnimationSno.trdun_cath_cain_intro_bridge_end);

		void RaiseGhost()
		{
			var place = _world.GetActorBySNO(ActorSno._blizzcon_kingghost_spawner)?.Position ?? KingGhost;
			_ghost = _world.SpawnMonster(ActorSno._skeletonking_ghost, place);
			if (_ghost == null) return;
			(_ghost as Monster)?.Brain?.DeActivate();
			_ghost.Attributes[GameAttributes.Untargetable] = true;
			_ghost.Attributes[GameAttributes.Invulnerable] = true;
			foreach (var player in _world.Players.Values)
				if (!_ghost.IsRevealedToPlayer(player)) _ghost.Reveal(player);
			_ghost.Attributes.BroadcastChangedIfRevealed();
			_ghost.TranslateFacing(_cainRunning.Position, true);
			_cainRunning.TranslateFacing(_ghost.Position);
			_ghost.PlayActionAnimation(AnimationSno.skeletonking_ghost_spawn);
		}

		void Say(int conversation)
		{
			foreach (var player in _world.Players.Values) player.Conversations.StartConversation(conversation);
		}

		void FadeOut()
		{
			_faded = true;
			foreach (var player in _watching.Where(p => p.World != null))
				player.InGameClient.SendMessage(new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage) { Field0 = true });
		}

		static void Remove(Actor actor)
		{
			if (actor?.World != null) actor.Destroy();
		}

		/// <summary>Played to the end, skipped or left: the world looks the same afterwards, and the quest moves on.</summary>
		void Finish()
		{
			if (!_faded) FadeOut();
			foreach (var player in _watching.Where(p => p.World != null))
			{
				player.Conversations.Stop(CainRunning);
				player.Conversations.Stop(LeoricTaunt);
			}
			DropSkeletons();
			ShowCollapsedLedge();
			Remove(_ghost);
			Remove(_cainRunning);
			_cainRescued?.SetScriptVisibility(null);
			// Step 15 brings the skeleton guarding Cain.
			if (IsFindingCain) _world.Game.QuestManager.Advance();
			foreach (var player in _watching.Where(p => p.World != null))
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage));
		}
	}
}
