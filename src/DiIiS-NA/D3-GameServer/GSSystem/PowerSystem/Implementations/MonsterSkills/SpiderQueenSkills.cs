using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using static DiIiS_NA.Core.MPQ.FileFormats.Scene;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(151218)]
	public class SpiderQueenWebSpit : BossSkill
	{
		private const float WebDuration = 7f, WebRadius = 6f, SlowAmount = 0.5f, Interval = 0.5f;

		public override float CooldownTime => 7f;

		protected override IEnumerable<TickTimer> Cast()
		{
			User.TranslateFacing(Aim, true);
			Animate(69936, 60);
			yield return WaitTicks(30);
			if (Gone) yield break;

			var at = MonsterAffixHelpers.WalkableNear(World, Aim, 0f, 1f);
			at.Z = World.GetZForLocation(at, User.Position.Z);

			var lob = new Projectile(this, ActorSno._spiderweblob, new Vector3D(User.Position))
			{
				DestroyOnArrival = true,
				Timeout = WaitSeconds(3f),
			};
			lob.OnUpdate = () =>
			{
				if (lob.World != null && Gone) lob.Destroy();
			};
			var landed = false;
			void Land()
			{
				if (landed || Gone) return;
				landed = true;
				Hazard(ActorSno._spider_web, at, WebDuration, Interval, web =>
				{
					foreach (var enemy in Within(web.Position, WebRadius).Actors)
						AddBuff(enemy, new DebuffSlowed(SlowAmount, WaitSeconds(0.75f)));
				});
			}
			lob.OnArrival = Land;
			lob.OnTimeout = Land;
			lob.LaunchArc(at, 8f, -0.05f);

			yield return WaitTicks(30);
		}
	}

	[ImplementsPowerSNO(151219)]
	public class SpiderQueenVomitCharge : BossSkill
	{
		private const float SpeedMultiplier = 3.2f, MaxChargeDistance = 40f;

		public override float CooldownTime => 8f;
		public override bool CanCast(Actor user, Actor target) => target != null && Gap(user, target) is >= 4f and <= 50f;

		protected override IEnumerable<TickTimer> Cast()
		{
			User.TranslateFacing(Aim, true);
			var gap = Gap(User, Prey);
			if (gap is > 1.5f and < 75f)
			{
				var speed = MathF.Max(0.45f, User.WalkSpeed * SpeedMultiplier);
				var rush = Move(BossMove.Charge(RunTo(Aim, MathF.Min(gap, MaxChargeDistance)), 69728, speed));
				while (!rush.Done && !Gone)
					yield return WaitTicks(2);
			}
			if (Gone) yield break;

			User.TranslateFacing(Aim, true);
			Animate(69904, 80);
			yield return WaitTicks(38);
			if (!Gone)
				Strike(GetEnemiesInArcDirection(User.Position, Aim, User.HitRadius + 8f, 120f), 1.5f, DamageType.Physical);
			yield return WaitTicks(42);
		}
	}

	[ImplementsPowerSNO(151516)]
	public class SpiderQueenVomitSpiders : BossSkill
	{
		private const float ConeRadius = 18f, ConeAngle = 75f, SpawnDelay = 0.2f;
		private const int SpidersPerCast = 5, MaxSpiderlings = 12, VomitPoolEffectGroup = 161051;

		public override float CooldownTime => 10f;
		public override bool CanCast(Actor user, Actor target) => target != null && Gap(user, target) + user.HitRadius <= ConeRadius + 4f;

		protected override IEnumerable<TickTimer> Cast()
		{
			var facing = Aim;
			User.TranslateFacing(facing, true);
			Animate(69792, 194);
			yield return WaitTicks(52);
			if (Gone) yield break;

			var splatter = RunTo(facing, MathF.Min(10f, MathF.Max(4f, PowerMath.Distance2D(User.Position, facing))));
			Burst(VomitPoolEffectGroup, splatter);

			var dmg = 1f + (float)Rand.NextDouble() * 0.5f;
			Strike(GetEnemiesInArcDirection(User.Position, facing, ConeRadius, ConeAngle), dmg, DamageType.Poison,
				hit => AddBuff(hit.Target, new VomitSwarmDot()));

			for (var i = 0; i < SpidersPerCast && !Gone; i++)
			{
				if (World.GetActorsBySNO(ActorSno._spiderling_a).Count(a => !a.Dead) < MaxSpiderlings)
				{
					var spot = MonsterAffixHelpers.WalkableNear(World, splatter, 1f, 6f);
					if (ActorFactory.Create(World, ActorSno._spiderling_a, new TagMap()) is Monster spiderling)
					{
						if (spiderling.Brain is MonsterBrain brain) brain.RemovePresetPower(30550);
						spiderling.HasLoot = false;
						spiderling.EnterWorld(spot);
						AddBuff(spiderling, new SpiderQueenAddBuff());
					}
				}
				yield return WaitSeconds(SpawnDelay);
			}

			yield return WaitTicks(82);
		}

		[ImplementsPowerBuff(0)]
		public class VomitSwarmDot : PowerBuff
		{
			private TickTimer _tick;

			public override void Init() => Timeout = WaitSeconds(3f);

			public override bool Update()
			{
				if (base.Update() || User.Dead || User.World != Target.World) return true;
				if (_tick == null || _tick.TimedOut)
				{
					_tick = WaitSeconds(0.5f);
					WeaponDamage(Target, BossSkill.LevelDamage(User, 0.25f), DamageType.Poison);
				}
				return false;
			}
		}
	}

	// Keeps Queen Araneae's spiderlings and Brood Daughters bound to her life.
	public class SpiderQueenAddBuff : Buff
	{
		public override bool Update()
		{
			var add = Target;
			if (add.World == null || add.Dead) return true;
			if (!User.Dead && User.World == add.World) return false;
			add.World.Game.EnqueueTickAction(() =>
			{
				if (add.World != null) add.Destroy();
			});
			return true;
		}
	}

	// Drives Queen Araneae's HP-threshold retreats in a1dun_spidercave_02 using the scene's LocHide, LocMinion, and Loc_SpiderDrop markers.
	public class SpiderQueenPhaseBuff : Buff
	{
		private enum PhaseState { Active, Retreating, Hidden, Dropping }

		private static readonly float[] Thresholds = { 0.75f, 0.50f, 0.25f };
		private static readonly Vector3D ArenaCenter = new(136.63f, 142.51f, 13.71f);
		private static readonly Vector3D[] HideSpots =
		{
			new(164.56f, 90.70f, 13.81f),
			new(114.28f, 93.99f, 13.89f),
			new(113.72f, 155.98f, 18.96f),
		};
		private static readonly Vector3D[] MinionSpots =
		{
			new(168.99f, 77.80f, 13.17f),
			new(105.99f, 83.92f, 13.78f),
			new(101.36f, 165.48f, 15.41f),
		};
		private static readonly Vector3D[] DropSpots =
		{
			new(105.24f, 123.11f, 13.79f),
			new(136.63f, 142.51f, 13.71f),
			new(158.68f, 123.00f, 13.79f),
		};

		private const int BroodPerWave = 3;
		private const float MinHideSeconds = 2.5f, MaxHideSeconds = 10f, ClearGraceSeconds = 0.75f;

		private PhaseState _state = PhaseState.Active;
		private int _nextPhase;
		private int _activePhase;
		private ActorMover _retreatMover;
		private TickTimer _stageTimer;
		private TickTimer _clearTimer;
		private readonly List<Monster> _wave = new();
		private bool _waveSpawned;

		public override bool Update()
		{
			if (Target is not Boss queen || queen.World == null || queen.Dead) return true;
			if (queen.World.SNO != WorldSno.a1dun_spidercave_02) return true;

			switch (_state)
			{
				case PhaseState.Active:
					if (queen.Hidden || !queen.Visible || queen.Brain?.State == BrainState.Off) return false;
					if (_nextPhase >= Thresholds.Length) return false;
					var maxHp = MathF.Max(1f, queen.Attributes[GameAttributes.Hitpoints_Max_Total]);
					var fraction = queen.Attributes[GameAttributes.Hitpoints_Cur] / maxHp;
					if (fraction > Thresholds[_nextPhase] || fraction <= 0.05f) return false;
					if (!queen.World.Players.Values.Any(p => p.World == queen.World && !p.Dead)) return false;

					_activePhase = _nextPhase;
					while (_nextPhase < Thresholds.Length && fraction <= Thresholds[_nextPhase]) _nextPhase++;
					BeginRetreat(queen);
					return false;

				case PhaseState.Retreating:
					var arrived = _retreatMover == null || _retreatMover.Update();
					if (arrived || _stageTimer.TimedOut)
						EnterHide(queen);
					return false;

				case PhaseState.Hidden:
					if (!_waveSpawned) return false;
					var anyAlive = _wave.Any(m => m.World == queen.World && !m.Dead);
					if (!anyAlive)
						_clearTimer ??= WaitSeconds(ClearGraceSeconds);
					var minElapsed = _stageTimer != null && _stageTimer.TimedOut;
					var maxElapsed = _stageTimer != null && queen.World.Game.TickCounter >= _stageTimer.TimeoutTick + (int)((MaxHideSeconds - MinHideSeconds) * 60f);
					if ((minElapsed && _clearTimer != null && _clearTimer.TimedOut) || maxElapsed)
						BeginDrop(queen);
					return false;

				case PhaseState.Dropping:
					if (_stageTimer.TimedOut)
					{
						queen.Attributes[GameAttributes.Untargetable] = false;
						queen.Attributes[GameAttributes.Invulnerable] = false;
						queen.Attributes.BroadcastChangedIfRevealed();
						queen.Brain?.Activate();
						_state = PhaseState.Active;
					}
					return false;
			}
			return false;
		}

		private void BeginRetreat(Boss queen)
		{
			_state = PhaseState.Retreating;
			queen.Brain?.DeActivate();
			queen.World.PowerManager.CancelAllPowers(queen);
			queen.Attributes[GameAttributes.Untargetable] = true;
			queen.Attributes[GameAttributes.Invulnerable] = true;
			queen.Attributes.BroadcastChangedIfRevealed();

			var rawHide = HideSpots[_activePhase % HideSpots.Length];
			var dest = WalkableAlong(queen.World, queen.Position, rawHide);
			_retreatMover = new ActorMover(queen);
			var speed = MathF.Max(0.55f, queen.WalkSpeed * 3.2f);
			_retreatMover.Move(dest, speed, new ACDTranslateNormalMessage
			{
				SnapFacing = true,
				AnimationTag = 69728,
			});
			_stageTimer = WaitSeconds(2.5f);
		}

		private void EnterHide(Boss queen)
		{
			_state = PhaseState.Hidden;
			_wave.Clear();
			_waveSpawned = false;
			_clearTimer = null;
			_stageTimer = WaitSeconds(MinHideSeconds);

			queen.Hidden = true;
			queen.Attributes[GameAttributes.using_Bossbar] = false;
			queen.SetScriptVisibility(false);
			queen.Attributes.BroadcastChangedIfRevealed();

			var world = queen.World;
			var phase = _activePhase;
			// Enqueue spawning and buffing so we never mutate BuffManager collections during Update().
			world.Game.EnqueueTickAction(() =>
			{
				if (queen.Dead || queen.World != world || _state != PhaseState.Hidden) return;
				for (var i = 0; i < BroodPerWave; i++)
				{
					var anchor = MinionSpots[(phase + i) % MinionSpots.Length];
					var spot = WalkableMinionSpot(world, anchor);
					if (ActorFactory.Create(world, ActorSno._spider_a_spiderqueen_minion, new TagMap()) is not Monster brood) continue;
					if (brood.Brain is MonsterBrain brain) brain.RemovePresetPower(30550);
					brood.HasLoot = false;
					brood.EnterWorld(spot);
					world.BuffManager.AddBuff(queen, brood, new SpiderQueenAddBuff());
					_wave.Add(brood);
				}
				_waveSpawned = true;
			});
		}

		private void BeginDrop(Boss queen)
		{
			_state = PhaseState.Dropping;
			var world = queen.World;
			var rawDrop = DropSpots[_activePhase % DropSpots.Length];
			var drop = WalkableMinionSpot(world, rawDrop);
			queen.Position = drop;
			queen.BasePoint = drop;
			queen.Hidden = false;
			queen.Attributes[GameAttributes.using_Bossbar] = true;
			queen.SetScriptVisibility(true);
			queen.Attributes.BroadcastChangedIfRevealed();
			queen.PlayAnimation(5, AnimationSno.spiderqueen_web_drop_down_fast, 1f, 88);
			_stageTimer = WaitTicks(64);
		}

		private static Vector3D WalkableAlong(MapSystem.World world, Vector3D from, Vector3D to)
		{
			var dist = PowerMath.Distance2D(from, to);
			var best = new Vector3D(from);
			for (var step = 2f; step <= dist; step += 2f)
			{
				var next = PowerMath.TranslateDirection2D(from, to, from, step);
				if (!world.CheckLocationForFlag(next, NavCellFlags.AllowWalk)) break;
				next.Z = world.GetZForLocation(next, best.Z);
				best = next;
			}
			return best;
		}

		private static Vector3D WalkableMinionSpot(MapSystem.World world, Vector3D anchor)
		{
			if (world.CheckLocationForFlag(anchor, NavCellFlags.AllowWalk))
				return new Vector3D(anchor.X, anchor.Y, world.GetZForLocation(anchor, anchor.Z));
			var near = MonsterAffixHelpers.WalkableNear(world, anchor, 2f, 18f);
			if (world.CheckLocationForFlag(near, NavCellFlags.AllowWalk))
				return near;
			return WalkableAlong(world, ArenaCenter, anchor);
		}
	}
}
