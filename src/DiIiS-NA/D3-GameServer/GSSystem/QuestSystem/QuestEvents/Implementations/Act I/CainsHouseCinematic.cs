using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I
{
	internal class CainsHouseCinematic
	{
		const int Quest = 73236, RitualStep = 69;
		const string LockName = "CainsHouseRitual";

		const int ConvMaghdaIntro = 143386;
		const int ConvPre = 165125;
		const int ConvCainArgh = 190199;
		const int ConvLeahUncle = 190201;
		const int ConvLeahBlast = 165428;
		const int ConvMaghda1 = 129640;
		const int ConvMaghda2 = 178394;
		const int ConvLeahPost1 = 165161;
		const int ConvLeahPost2 = 165170;
		const int ConvCainSword = 120382;
		const int ConvCainFinal = 121703;
		const int ConvLeahFinal = 187161;

		static readonly int[] AllConversations =
		{
			ConvMaghdaIntro, ConvPre, ConvCainArgh, ConvLeahUncle, ConvLeahBlast,
			ConvMaghda1, ConvMaghda2, ConvLeahPost1, ConvLeahPost2,
			ConvCainSword, ConvCainFinal, ConvLeahFinal
		};

		const int LeahBoomPower = 190230;
		const int NegativeFlowBeam = 184322;
		const int PositiveFlowBeam = 184910;
		const int TargetBindEffect = 184602;
		const int LeahBuildUpEffect = 184931;
		const int LeahExplosionEffect = 130848;
		const int BoomShakeEffect = 184937;
		const int MaghdaProjectileEffect = 184339;
		const int MaghdaImpactEffect = 184336;
		const int FloorPortalEffect = 184365;
		const int MaghdaPhaseOutEffect = 168249;
		const int SwordAssembleEffect = 182191;
		const int SwordGroundEffect = 182209;
		const int LeahCryingRunTag = 71120;

		static readonly Vector3D CainPos = new(123.43f, 111.83f, 0.10f);
		static readonly Vector3D CultPortalPos = new(102.59f, 123.10f, 0.10f);
		static readonly Vector3D LeahToCainPos = new(131.63f, 114.08f, 0.65f);
		static readonly Vector3D SwordSpawnPos = new(119.53f, 119.20f, 0.08f);
		static readonly ActorSno[] SwordPieceSnos =
		{
			ActorSno._event_swordblade,
			ActorSno._event_swordhilt,
			ActorSno._event_swordshard
		};

		readonly World _world;
		readonly Actor _cain, _leah, _maghda, _stranger, _cameraEmitter;
		readonly Monster[] _cultists;
		readonly List<Player> _watching = new();
		readonly List<EffectActor> _beamProxies = new();
		readonly List<EffectActor> _portalProxies = new();
		Actor _assembledSword;
		bool _faded;
		bool _blasted;
		bool _swordAssembled;

		CainsHouseCinematic(World world)
		{
			_world = world;
			_cain = world.GetActorsBySNO(ActorSno._cainritual)
				.Where(a => a.Visible)
				.OrderBy(a => PowerMath.Distance2D(a.Position, CainPos))
				.FirstOrDefault() ?? world.GetActorBySNO(ActorSno._cainritual);
			_leah = world.GetActorBySNO(ActorSno._leahritual);
			_maghda = world.GetActorBySNO(ActorSno._maghda_nolaugh);
			_stranger = world.GetActorBySNO(ActorSno._stranger_event_readscroll);
			_cameraEmitter = world.GetActorBySNO(ActorSno._emitter_camera);
			_cultists = world.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent)
				.OfType<Monster>()
				.Where(m => !m.Dead)
				.ToArray();
		}

		public static void Play(World world)
		{
			if (world == null || world.Game.HasActiveCinematic(world)) return;
			if (world.Game.CurrentQuest != Quest || world.Game.CurrentStep != RitualStep) return;
			new CainsHouseCinematic(world).Play();
		}

		bool IsInRitual => _world.Game.CurrentQuest == Quest && _world.Game.CurrentStep == RitualStep;

		bool Continues()
		{
			ReleaseDepartedWatchers();
			return _world.HasPlayersIn && IsInRitual;
		}

		void Play()
		{
			PrepareStage();

			var scene = new SceneScript(_world, Continues, Finish) { IsCinematic = true };
			scene
				.Wait(0.5f)
				.Then(() =>
				{
					SyncWatchers();
					FocusCamera(_cameraEmitter ?? _cain, 1f);
					StartRitualArcs();
					Say(ConvMaghdaIntro);
				})
				.WaitUntil(() => Silent(ConvMaghdaIntro), 13f)
				.Then(() => Say(ConvPre))
				.WaitUntil(() => Silent(ConvPre), 18f)
				.Then(MaghdaStrikesCain)
				.Then(() => Say(ConvCainArgh))
				.WaitUntil(() => Silent(ConvCainArgh), 5f)
				.Then(() =>
				{
					FocusCamera(_leah, 0.6f);
					StartLeahBuildUp();
					Say(ConvLeahUncle);
				})
				.WaitUntil(() => Silent(ConvLeahUncle), 4f)
				.Then(() => Say(ConvLeahBlast))
				.Wait(0.35f)
				.Then(DetonateLeahBlast)
				.WaitUntil(() => Silent(ConvLeahBlast), 10f)
				.Then(() =>
				{
					FocusCamera(_maghda, 0.8f);
					Say(ConvMaghda1);
				})
				.WaitUntil(() => Silent(ConvMaghda1), 10f)
				.Then(() =>
				{
					OpenFloorPortal();
					Say(ConvMaghda2);
				})
				.Wait(0.5f)
				.Then(PullStrangerIntoPortal)
				.WaitUntil(() => Silent(ConvMaghda2), 10f)
				.Then(DismissStrangerAndPortal)
				.Then(MaghdaTeleportsOut)
				.Wait(0.6f)
				.Then(() =>
				{
					HideActor(_maghda);
					FocusCamera(_cain, 0.8f);
					Say(ConvLeahPost1);
				})
				.WalkTimed(_leah, LeahToCainPos, 54, LeahCryingRunTag)
				.Then(() =>
				{
					if (_leah?.World != null && _cain?.World != null)
						_leah.TranslateFacing(_cain.Position, true);
				})
				.WaitUntil(() => Silent(ConvLeahPost1), 4f)
				.Then(() => Say(ConvLeahPost2))
				.WaitUntil(() => Silent(ConvLeahPost2), 5f)
				.Then(() =>
				{
					_cain?.SetIdleAnimation(AnimationSno.cain_read_kneel_leanonstaff_talk);
					Say(ConvCainSword);
				})
				.WaitUntil(() => Silent(ConvCainSword), 15f)
				.Then(BeginSwordFusion)
				.Wait(0.6f)
				.Then(() =>
				{
					CompleteSwordFusion();
					Say(ConvCainFinal);
				})
				.WaitUntil(() => Silent(ConvCainFinal), 24f)
				.Then(() =>
				{
					_cain?.PlayActionAnimation(AnimationSno.cain_read_kneel_laydown_out, ticksToPlay: Actor.UntilReplaced);
					Say(ConvLeahFinal);
				})
				.WaitUntil(() => Silent(ConvLeahFinal), 4f)
				.Wait(0.6f)
				.Then(FadeOut)
				.Wait(0.6f);

			_world.Game.Play(scene);
		}

		void PrepareStage()
		{
			_world.LockAllNpcs(LockName);

			foreach (var actor in CastActors())
			{
				actor.Attributes[GameAttributes.Untargetable] = true;
				actor.Attributes[GameAttributes.Invulnerable] = true;
				actor.Attributes.BroadcastChangedIfRevealed();
			}

			foreach (var cultist in _cultists)
				cultist.Brain?.DeActivate();

			SyncWatchers();
			FocusCamera(_cameraEmitter ?? _cain, 1f);
		}

		IEnumerable<Actor> CastActors()
		{
			if (_cain != null) yield return _cain;
			if (_leah != null) yield return _leah;
			if (_maghda != null) yield return _maghda;
			if (_stranger != null) yield return _stranger;
			foreach (var cultist in _cultists) yield return cultist;
		}

		void ReleaseDepartedWatchers()
		{
			for (var i = _watching.Count - 1; i >= 0; i--)
			{
				var player = _watching[i];
				if (player.World == _world) continue;
				_watching.RemoveAt(i);
				if (player.World == null) continue;
				foreach (var conv in AllConversations)
					player.Conversations.Stop(conv);
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage));
			}
		}

		void SyncWatchers()
		{
			ReleaseDepartedWatchers();
			foreach (var player in _world.Players.Values)
			{
				foreach (var actor in CastActors().Append(_cameraEmitter))
					if (actor is { World: not null, Visible: true } && !actor.IsRevealedToPlayer(player))
						actor.Reveal(player);
				if (_watching.Contains(player)) continue;
				player.InGameClient.SendMessage(new CameraCriptedSequenceStartMessage { Activate = true });
				_watching.Add(player);
			}
		}

		void FocusCamera(Actor target, float duration)
		{
			if (target?.World == null) return;
			SyncWatchers();
			foreach (var player in _watching.Where(p => p.World == _world))
			{
				if (!target.IsRevealedToPlayer(player)) target.Reveal(player);
				player.InGameClient.SendMessage(new CameraFocusMessage
				{
					ActorID = (int)target.DynamicID(player),
					Duration = duration,
					Snap = false
				});
			}
		}

		Actor RitualTargetFor(Monster cultist)
		{
			var candidates = new[] { _leah, _cain, _stranger }.Where(a => a?.World != null).ToArray();
			return candidates.OrderBy(a => PowerMath.Distance2D(cultist.Position, a.Position)).FirstOrDefault();
		}

		void StartRitualArcs()
		{
			_cain?.SetIdleAnimation(AnimationSno.cain_read_kneel_idle_01);
			_stranger?.SetIdleAnimation(AnimationSno.omninpc_stranger_event_readscroll_standbind);
			_leah?.SetIdleAnimation(AnimationSno.leah_hulkout_pre);

			var ctx = new PowerContext { World = _world, User = _leah ?? _cain };
			foreach (var cultist in _cultists)
			{
				if (cultist.World == null || cultist.Dead) continue;
				var target = RitualTargetFor(cultist);
				if (target == null) continue;

				cultist.TranslateFacing(target.Position, true);
				cultist.SetIdleAnimation(AnimationSno.triunesummoner_summon_loop);

				// Attach the rope to a dedicated proxy so destroying the proxy cuts the beam on the blast frame
				// while the cultist corpse remains visible on the floor.
				var origin = new Vector3D(cultist.Position.X, cultist.Position.Y, cultist.Position.Z + 3.5f);
				var proxy = new EffectActor(ctx, ActorSno._generic_proxy, origin);
				proxy.Spawn(cultist.RotationW);
				RevealToWatchers(proxy);
				proxy.AddRopeEffect(NegativeFlowBeam, target);
				_beamProxies.Add(proxy);
			}

			AddBindEffect(ctx, _cain);
			AddBindEffect(ctx, _stranger);
		}

		void AddBindEffect(PowerContext ctx, Actor target)
		{
			if (target?.World == null) return;
			var rings = new EffectActor(ctx, ActorSno._event19_hurt_targetrings, new Vector3D(target.Position));
			rings.Spawn();
			RevealToWatchers(rings);
			rings.PlayEffectGroup(TargetBindEffect);
			_beamProxies.Add(rings);
		}

		void MaghdaStrikesCain()
		{
			if (_maghda?.World == null || _cain?.World == null) return;
			_maghda.TranslateFacing(_cain.Position, true);
			_maghda.PlayActionAnimation(AnimationSno.maghda_cast_01);
			var ctx = new PowerContext { World = _world, User = _maghda };
			var castProxy = new EffectActor(ctx, ActorSno._generic_proxy, new Vector3D(_maghda.Position));
			castProxy.Timeout = new TickerSystem.SecondsTickTimer(_world.Game, 1.5f);
			castProxy.Spawn(_maghda.RotationW);
			RevealToWatchers(castProxy);
			castProxy.PlayEffectGroup(MaghdaProjectileEffect, _cain);
			_beamProxies.Add(castProxy);
			_cain.PlayEffectGroup(MaghdaImpactEffect);
			_cain.PlayActionAnimation(AnimationSno.cain_read_kneel_gethit_01);
		}

		void StartLeahBuildUp()
		{
			if (_leah?.World == null) return;
			_leah.PlayEffectGroup(LeahBuildUpEffect);

			var ctx = new PowerContext { World = _world, User = _leah };
			foreach (var cultist in _cultists)
			{
				if (cultist.World == null || cultist.Dead || RitualTargetFor(cultist) != _leah) continue;
				var origin = new Vector3D(cultist.Position.X, cultist.Position.Y, cultist.Position.Z + 3.5f);
				var proxy = new EffectActor(ctx, ActorSno._generic_proxy, origin);
				proxy.Spawn(cultist.RotationW);
				RevealToWatchers(proxy);
				proxy.AddRopeEffect(PositiveFlowBeam, _leah);
				_beamProxies.Add(proxy);
			}
		}

		void DetonateLeahBlast()
		{
			if (_blasted) return;
			_blasted = true;
			ClearProxies(_beamProxies);

			if (_leah?.World != null)
			{
				_world.PowerManager.RunPower(_leah, LeahBoomPower);
				_leah.PlayEffectGroup(LeahExplosionEffect);
				_leah.PlayEffectGroup(BoomShakeEffect);
			}

			// Ensure all 5 cultists are dead even if Leah was unavailable or power execution was skipped.
			foreach (var cultist in _cultists)
				if (cultist.World != null && !cultist.Dead)
					cultist.Kill(lootAndExp: false);

			if (_stranger?.World != null)
			{
				_stranger.PlayActionAnimation(AnimationSno.omninpc_stranger_event_readscroll_stand_to_kneel);
				_stranger.SetIdleAnimation(AnimationSno.omninpc_stranger_event_readscroll_kneel);
			}
		}

		void OpenFloorPortal()
		{
			var portalPos = _stranger?.World != null ? new Vector3D(_stranger.Position) : CultPortalPos;
			if (_maghda?.World != null)
			{
				_maghda.TranslateFacing(portalPos, true);
				_maghda.PlayActionAnimation(AnimationSno.maghda_cast_03_event19);
			}

			var ctx = new PowerContext { World = _world, User = _maghda ?? _leah };
			var portal = new EffectActor(ctx, ActorSno._stranger_event19_portal, portalPos);
			portal.Spawn();
			RevealToWatchers(portal);
			portal.PlayEffectGroup(FloorPortalEffect);
			_portalProxies.Add(portal);
		}

		void PullStrangerIntoPortal()
		{
			if (_stranger?.World == null) return;
			_stranger.PlayActionAnimation(AnimationSno.omninpc_stranger_event_readscroll_pulleddown, ticksToPlay: Actor.UntilReplaced);
		}

		void DismissStrangerAndPortal()
		{
			HideActor(_stranger);
			ClearProxies(_portalProxies);
		}

		void MaghdaTeleportsOut()
		{
			if (_maghda?.World == null) return;
			_maghda.PlayActionAnimation(AnimationSno.maghda_teleport);
			_maghda.PlayEffectGroup(MaghdaPhaseOutEffect);
		}

		void BeginSwordFusion()
		{
			_cain?.SetIdleAnimation(AnimationSno.cain_read_kneel_repair_sword);
			var ctx = new PowerContext { World = _world, User = _cain ?? _leah };
			var flash = new EffectActor(ctx, ActorSno._generic_proxy, SwordSpawnPos);
			flash.Timeout = new TickerSystem.SecondsTickTimer(_world.Game, 3f);
			flash.Spawn();
			RevealToWatchers(flash);
			flash.PlayEffectGroup(SwordAssembleEffect);
			_portalProxies.Add(flash);
		}

		void CompleteSwordFusion()
		{
			if (_swordAssembled) return;
			_swordAssembled = true;

			foreach (var piece in _world.GetActorsBySNO(SwordPieceSnos))
				if (piece.World != null && piece.Visible)
					piece.HideFromPlayers();

			_assembledSword = _world.GetActorBySNO(ActorSno._event_swordofjustice);
			if (_assembledSword == null)
			{
				_assembledSword = _world.SpawnMonster(ActorSno._event_swordofjustice, SwordSpawnPos);
				if (_assembledSword != null)
				{
					_assembledSword.SetFacingRotation(0.98f);
					_assembledSword.Attributes[GameAttributes.Untargetable] = true;
					_assembledSword.Attributes.BroadcastChangedIfRevealed();
					RevealToWatchers(_assembledSword);
					_assembledSword.PlayEffectGroup(SwordGroundEffect);
				}
			}
		}

		void RevealToWatchers(Actor actor)
		{
			foreach (var player in _world.Players.Values)
				if (!actor.IsRevealedToPlayer(player)) actor.Reveal(player);
		}

		static void ClearProxies(List<EffectActor> proxies)
		{
			foreach (var proxy in proxies)
				if (proxy?.World != null) proxy.Destroy();
			proxies.Clear();
		}

		static void HideActor(Actor actor)
		{
			if (actor?.World != null && actor.Visible) actor.FadeAway();
		}

		void Say(int conversation)
		{
			SyncWatchers();
			foreach (var player in _world.Players.Values)
				player.Conversations.StartConversation(conversation);
		}

		bool Silent(int conversation) =>
			_world.Players.Values.All(player => !player.Conversations.IsOpen(conversation));

		void FadeOut()
		{
			ReleaseDepartedWatchers();
			var present = _watching.Where(p => p.World == _world).ToList();
			if (present.Count == 0) return;
			_faded = true;
			foreach (var player in present)
				player.InGameClient.SendMessage(new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage) { Field0 = true });
		}

		void Finish()
		{
			SyncWatchers();
			var present = _watching.Where(p => p.World == _world).ToList();
			if (!_faded && present.Count > 0) FadeOut();

			foreach (var player in present)
				foreach (var conv in AllConversations)
					player.Conversations.Stop(conv);

			ClearProxies(_beamProxies);
			ClearProxies(_portalProxies);

			foreach (var cultist in _cultists)
				if (cultist.World != null && !cultist.Dead)
					cultist.Kill(lootAndExp: false);

			// FadeAway hides the cast cleanly on clients while preserving the marker actor for QuestRange evaluation.
			HideActor(_maghda);
			HideActor(_stranger);
			CompleteSwordFusion();

			foreach (var actor in new[] { _cain, _leah })
			{
				if (actor?.World == null) continue;
				actor.Attributes[GameAttributes.Untargetable] = false;
				actor.Attributes[GameAttributes.Invulnerable] = false;
				actor.Attributes.BroadcastChangedIfRevealed();
			}

			_world.UnlockNpcs(LockName);
			_world.Game.CurrentEncounter.Activated = false;

			foreach (var player in present)
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage));
			_watching.Clear();

			if (IsInRitual)
				_world.Game.QuestManager.Advance();
		}
	}
}
