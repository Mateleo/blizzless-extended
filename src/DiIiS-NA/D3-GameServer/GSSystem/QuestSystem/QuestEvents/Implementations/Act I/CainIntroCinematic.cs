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
	internal class CainIntroCinematic
	{
		const int Quest = 72095, FindCain = 11;
		const int CainRunning = 80920, LeoricTaunt = 17692;
		const int CollapseShake = 81546;
		const int RunTag = 70768, WalkBackTag = 397344, FallTag = 69808, GetUpTag = 69810;
		// The ledge's animation breaks the floor at tick 100. The skeletons fall apart just before, so that their bones go down
		// with it.
		const int SkeletonsFall = 90, LedgeEnds = 182;
		const int CainFalls = 44, CainGetsUp = 42;
		const float GhostRises = 0.55f, CainSpeaks = 1.42f, GhostDespawnSeconds = 1.7f;

		static readonly Vector3D BridgeEdge = new(120.37f, 125.29f, 0.91f);
		static readonly Vector3D PastTheBridge = new(119.26f, 151.13f, 0.66f);
		static readonly Vector3D CainRunTo = new(120.68f, 164.23f, 0.24f);
		// Measured on retail footage, against the marker he runs to (#444).
		static readonly Vector3D LiesAt = new(118.9f, 159f, 0.3f);
		static readonly Vector3D GetsUpAt = new(118.9f, 161.5f, 0.3f);
		static readonly Vector3D BacksAwayTo = new(118.8f, 167.7f, 0.2f);
		static readonly Vector3D CameraProxy = new(116.98f, 134.07f, -0.23f);
		static readonly Vector3D KingGhost = new(119.92f, 116.08f, 1.27f);

		// The rubble markers: three over the pit, one over the ledge itself.
		static readonly Vector3D FallingPieces = new(152.96f, 141.3f, 44.31f);
		static readonly Vector3D Debris = new(155f, 149.04f, 47.88f);
		static readonly Vector3D Debris1 = new(115.13f, 131.14f, 22.11f);
		static readonly Vector3D Debris2 = new(153.13f, 152.63f, 48.35f);

		// Each skeleton keeps its own line from the marker it stands at, so that the three never bunch up: through the
		// archway, across the ledge and to where it stops, in seconds after Cain has set out.
		static readonly (Vector3D Place, float At)[][] ChaseLines =
		{
			new[] { (new Vector3D(118.6f, 113.4f, 0.9f), 4.3f), (new Vector3D(117.5f, 124.2f, 0.5f), 5.5f), (new Vector3D(115.74f, 133.24f, -0.13f), 6.5f) },
			new[] { (new Vector3D(116.6f, 115.8f, 0.9f), 4.3f), (new Vector3D(115f, 125.8f, 0.4f), 5.5f), (new Vector3D(113.58f, 140.07f, -0.44f), 7.1f) },
			new[] { (new Vector3D(119.6f, 110.9f, 0.9f), 4.3f), (new Vector3D(120.5f, 121.5f, 0.9f), 5.5f), (new Vector3D(122.66f, 135.55f, 0.73f), 7.1f) }
		};
		const float ChaseSpeed = 0.145f;

		readonly World _world;
		readonly Actor _cainRunning, _cainRescued, _bridge;
		readonly Monster[] _skeletons;
		readonly List<Player> _watching = new();
		readonly Queue<Actor> _guardSpawners;
		readonly LeoricsGuards.Siege _siege = new();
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
			_guardSpawners = new(LeoricsGuards.Spawners(world, LeoricsGuards.AroundCain));
		}

		public static void Play(World world) => new CainIntroCinematic(world).Play();

		void Play()
		{
			var scene = new SceneScript(_world,
				() => _world.HasPlayersIn && _cainRunning?.World != null && IsFindingCain, Finish) { IsCinematic = true };

			_cainRescued?.SetScriptVisibility(false);
			_cainRunning?.SetScriptVisibility(true);
			foreach (var skeleton in _skeletons) skeleton.Brain?.DeActivate();

			// Timed on the tester's retail clip of #444 (streamable yxncty), from Cain's first line.
			scene.Wait(1f)
				.Then(StartCamera)
				.Wait(0.5f)
				.Then(FocusCamera)
				.Wait(2f)
				.Then(() => Say(CainRunning))
				.Wait(0.5f)
				.Then(() => DropRocks(FallingPieces))
				.Wait(0.5f)
				.Then(() => Chase(scene))
				.WalkTimed(_cainRunning, BridgeEdge, 123, RunTag)
				.Then(() => _cainRunning.PlayActionAnimation(AnimationSno.cain_emote_lookup))
				.Wait(0.9f)
				.Then(() => DropRocks(Debris))
				.Wait(0.5f)
				.Then(() => DropRocks(Debris2))
				.Wait(1.7f)
				.WalkTimed(_cainRunning, PastTheBridge, 84, RunTag)
				.Then(() => _bridge?.PlayAnimation(5, AnimationSno.trdun_cath_cain_intro_bridge_falling))
				.Then(() => Stumble(scene))
				.Wait(1.3f)
				.Then(() => DropRocks(Debris1))
				.Wait(SkeletonsFall / 60f - 1.3f)
				.Then(DropSkeletons)
				.Wait(GhostRises)
				.Then(RaiseGhost)
				.Wait(CainSpeaks - GhostRises)
				.Then(() => Say(LeoricTaunt))
				.Wait((LedgeEnds - SkeletonsFall) / 60f - CainSpeaks)
				.Then(ShowCollapsedLedge)
				.Wait(16.3f)
				.Then(() => _ghost?.PlayActionAnimation(AnimationSno.skeletonking_ghost_summon_short_01))
				.Wait(0.5f)
				.Then(RaiseGuard)
				.Wait(1.1f)
				.Then(RaiseGuard)
				.Wait(0.9f)
				.Then(RaiseGuard)
				.Wait(0.3f)
				.Then(() => _ghost?.PlayActionAnimation(AnimationSno.skeletonking_ghost_despawn))
				.Wait(0.4f)
				.Then(RaiseGuard)
				.Wait(GhostDespawnSeconds - 0.4f)
				.Then(() => Remove(_ghost))
				.Wait(1.4f)
				.Then(FadeOut)
				.Wait(1f);

			_world.Game.Play(scene);
			_world.Game.Play(new SceneScript(_world, () => !scene.Finished).WaitUntil(() =>
			{
				_siege.Update(_cainRunning);
				return false;
			}));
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

		void Chase(SceneScript parent)
		{
			for (var i = 0; i < _skeletons.Length && i < ChaseLines.Length; i++)
			{
				var skeleton = _skeletons[i];
				if (skeleton.Dead) continue;
				var (archway, through) = ChaseLines[i][0];
				var setsOut = System.Math.Max(0f, through - MovementHelpers.GetDistance(skeleton.Position, archway) / ChaseSpeed / 60f);
				var chase = new SceneScript(_world, () => !parent.Finished && !skeleton.Dead && skeleton.World != null).Wait(setsOut);
				var at = setsOut;
				foreach (var (place, arrives) in ChaseLines[i])
				{
					chase.WalkTimed(skeleton, place, (int)((arrives - at) * 60f));
					at = arrives;
				}
				_world.Game.Play(chase);
			}
		}

		// Cain falls as the ledge cracks behind him and slides on, gets up and turns to see it go. He leans forward to make out
		// who rises on the other side, backs away from the king, and runs forward again as the king calls his guards. The fall
		// is the animation of the walk itself: played on top of a walk it would hold him on the spot.
		void Stumble(SceneScript parent) => _world.Game.Play(new SceneScript(_world, () => !parent.Finished && _cainRunning.World != null)
			.WalkTimed(_cainRunning, MovementHelpers.OnGround(_world, LiesAt), CainFalls, FallTag)
			.WalkTimed(_cainRunning, MovementHelpers.OnGround(_world, GetsUpAt), CainGetsUp, GetUpTag)
			.Wait(0.15f)
			.Then(() => _cainRunning.TranslateFacing(KingGhost))
			.Wait(0.15f)
			.Then(() => _cainRunning.PlayActionAnimation(AnimationSno.cain_emote_lookdown_01))
			.Wait(3.3f)
			.ThenWait(() => BackAway(MovementHelpers.OnGround(_world, BacksAwayTo), 186))
			.Wait(11.35f)
			.WalkTimed(_cainRunning, CainRunTo, 20, RunTag)
			.Then(() => _cainRunning.TranslateFacing(KingGhost)));

		int BackAway(Vector3D to, int ticks) => _cainRunning.MoveScripted(to, MovementHelpers.GetFacingAngle(to, _cainRunning.Position),
			MovementHelpers.GetDistance(_cainRunning.Position, to) / ticks, WalkBackTag);

		void DropRocks(Vector3D from) => _world.GetActorsBySNO(ActorSno._trdun_cain_intro_falling_rocks_a)
			.FirstOrDefault(rocks => MovementHelpers.GetDistance(rocks.Position, from) < 1f)
			?.PlayAnimation(5, AnimationSno.trdun_cain_intro_falling_rocks_a_falling);

		void DropSkeletons()
		{
			_bridge?.PlayEffectGroup(CollapseShake);
			foreach (var skeleton in _skeletons.Where(skeleton => skeleton.World != null && !skeleton.Dead)) skeleton.Kill();
		}

		void RaiseGuard()
		{
			if (_guardSpawners.TryDequeue(out var spawner)) LeoricsGuards.Raise(spawner);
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
			_ghost.TranslateFacing(CainRunTo, true);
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

		void Finish()
		{
			if (!_faded) FadeOut();
			foreach (var player in _watching.Where(p => p.World != null))
			{
				player.Conversations.Stop(CainRunning);
				player.Conversations.Stop(LeoricTaunt);
			}
			foreach (var skeleton in _skeletons.Where(skeleton => !skeleton.Dead)) Remove(skeleton);
			ShowCollapsedLedge();
			Remove(_ghost);
			Remove(_cainRunning);
			_cainRescued?.SetScriptVisibility(null);
			if (IsFindingCain)
			{
				while (_guardSpawners.Count > 0) RaiseGuard();
				_world.Game.QuestManager.Advance();
			}
			foreach (var player in _watching.Where(p => p.World != null))
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage));
		}
	}
}
