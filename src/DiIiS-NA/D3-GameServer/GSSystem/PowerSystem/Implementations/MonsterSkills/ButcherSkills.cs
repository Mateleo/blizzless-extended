using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using static DiIiS_NA.Core.MPQ.FileFormats.Scene;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	#region Butcher
	internal static class ButcherTarget
	{
		internal static Actor FindHero(Actor user, Actor fallback) =>
			user.World?.Players.Values
				.Where(p => p.World == user.World && !p.Dead && PowerMath.Distance2D(p.Position, user.Position) <= 90f)
				.MinBy(p => PowerMath.Distance2D(p.Position, user.Position))
			?? fallback;
	}

	// Power 83008 Butcher_GrapplingHook: single blue chain hook (rope 30877) that damages, pulls, and stuns.
	[ImplementsPowerSNO(83008)]
	public class ButcherHook : BossSkill
	{
		private const float MaxRange = 60f, Speed = 2.3f, DamageScalar = 0.5f;
		private const float PullOffset = 5f, KnockHeight = 1f, KnockGravity = -0.025f, StunSeconds = 1.5f;
		private const int ChainRope = 30877, ImpactEffectGroup = 18748;

		public override float CooldownTime => 8f;

		public override bool CanCast(Actor user, Actor target)
		{
			var prey = ButcherTarget.FindHero(user, target);
			return prey != null && Gap(user, prey) <= MaxRange;
		}

		protected override IEnumerable<TickTimer> Cast()
		{
			var prey = NearestHero(User.Position) ?? Prey;
			if (prey == null) yield break;

			var aim = new Vector3D(prey.Position);
			User.TranslateFacing(aim, true);
			Animate(69827, 60);
			yield return WaitTicks(52);
			if (Gone) yield break;

			var far = PowerMath.TranslateDirection2D(User.Position, aim, User.Position, MaxRange);
			var hook = new Projectile(this, ActorSno._butcher_hook, User.Position)
			{
				Scale = 1.5f,
				Timeout = WaitSeconds(FlightSeconds(MaxRange, Speed)),
				CollisionFilter = actor => actor is Player || actor == prey,
			};

			var returned = false;
			void ReturnFrom(Vector3D from)
			{
				if (returned || Gone) return;
				returned = true;
				var inFront = PowerMath.TranslateDirection2D(User.Position, from, User.Position, PullOffset);
				var ret = new Projectile(this, ActorSno._butcher_hook_reversed, new Vector3D(from.X, from.Y, User.Position.Z))
				{
					Scale = 1.5f,
					DestroyOnArrival = true,
					Timeout = WaitSeconds(1.2f),
				};
				ret.OnUpdate = () =>
				{
					if (ret.World != null && Gone) ret.Destroy();
				};
				ret.LaunchArc(inFront, KnockHeight, KnockGravity);
				User.AddRopeEffect(ChainRope, ret);
			}

			hook.OnCollision = hit =>
			{
				ReturnFrom(hit.Position);
				hit.PlayEffectGroup(ImpactEffectGroup);
				Strike(hit, DamageScalar, DamageType.Physical, hitPayload =>
				{
					if (PowerMath.Distance2D(User.Position, hitPayload.Target.Position) > PullOffset + 1f)
					{
						var pullTo = PowerMath.TranslateDirection2D(User.Position, hitPayload.Target.Position, User.Position, PullOffset);
						if (!World.CheckLocationForFlag(pullTo, NavCellFlags.AllowWalk))
							pullTo = MonsterAffixHelpers.WalkableNear(World, pullTo, 0f, 4f);
						if (World.CheckLocationForFlag(pullTo, NavCellFlags.AllowWalk))
							AddBuff(hitPayload.Target, new KnockbackBuff(pullTo, KnockHeight, KnockGravity));
					}
					AddBuff(hitPayload.Target, new DebuffStunned(WaitSeconds(StunSeconds)));
				});
				hook.Destroy();
			};
			hook.OnTimeout = () => ReturnFrom(hook.Position);
			hook.OnArrival = () => ReturnFrom(hook.Position);
			hook.OnUpdate = () =>
			{
				if (hook.World != null && Gone) hook.Destroy();
			};

			hook.Launch(far, Speed);
			User.AddRopeEffect(ChainRope, hook);
			yield return Animate(69828, 98);
		}
	}

	// Power 198671 Butcher_Spears: fan of 10 piercing spears on chains (60° spread, speed 4, no pull).
	[ImplementsPowerSNO(198671)]
	public class ButcherSpears : BossSkill
	{
		private const int SpearCount = 10, SpearRope = 79402;
		private const float MaxRange = 60f, SpreadAngle = 60f, Speed = 4f;

		protected virtual float DamageScalar => 2.4f;

		public override float CooldownTime => 10f;

		public override bool CanCast(Actor user, Actor target)
		{
			var prey = ButcherTarget.FindHero(user, target);
			return prey != null && Gap(user, prey) <= 45f;
		}

		protected override IEnumerable<TickTimer> Cast()
		{
			var prey = NearestHero(User.Position) ?? Prey;
			if (prey == null) yield break;

			var aim = new Vector3D(prey.Position);
			User.TranslateFacing(aim, true);
			Animate(69952, 112);
			yield return WaitTicks(32);
			if (Gone) yield break;

			var struck = new HashSet<Actor>();
			var flight = FlightSeconds(MaxRange, Speed);
			for (var i = 0; i < SpearCount; i++)
			{
				var deg = -SpreadAngle * 0.5f + i * (SpreadAngle / (SpearCount - 1));
				var far = Ahead(User.Position, aim, deg, MaxRange);
				var spear = new Projectile(this, ActorSno._butcher_ancientspear_projectile, User.Position)
				{
					Timeout = WaitSeconds(flight),
				};

				var returned = false;
				void ReturnFrom(Vector3D from)
				{
					if (returned || Gone) return;
					returned = true;
					var inFront = PowerMath.TranslateDirection2D(User.Position, from, User.Position, 4f);
					var ret = new Projectile(this, ActorSno._butcher_ancientspear_projectilereturn, new Vector3D(from.X, from.Y, User.Position.Z))
					{
						DestroyOnArrival = true,
						Timeout = WaitSeconds(flight + 0.1f),
					};
					ret.OnUpdate = () =>
					{
						if (ret.World != null && Gone) ret.Destroy();
					};
					ret.Launch(inFront, Speed);
					User.AddRopeEffect(SpearRope, ret);
				}

				spear.OnCollision = hit =>
				{
					if (struck.Add(hit))
						Strike(hit, DamageScalar, DamageType.Physical);
				};
				spear.OnTimeout = () => ReturnFrom(spear.Position);
				spear.OnArrival = () => ReturnFrom(spear.Position);
				spear.OnUpdate = () =>
				{
					if (spear.World != null && Gone) spear.Destroy();
				};

				spear.Launch(far, Speed);
				User.AddRopeEffect(SpearRope, spear);
			}

			yield return WaitTicks(80);
		}
	}

	[ImplementsPowerSNO(416435)]
	public class ButcherRiftSpears : ButcherSpears
	{
		protected override float DamageScalar => 1.9f;
	}

	// Power 85001 Butcher_Frenzy: enraged knockback windup, fiery ground trail telegraph (194449), fast charge, and wall stun.
	[ImplementsPowerSNO(85001)]
	public class ButcherCharge : BossSkill
	{
		private const float MaxChargeDistance = 60f, WarningRange = 50f, SpeedMultiplier = 4.8f;
		private const float InitialRadius = 16f, InitialDamage = 0.1f;
		private const float ChargeRadius = 10f;

		protected virtual float ChargeDamage => 6f;
		protected virtual int WallStunTicks => 192;

		public override float CooldownTime => 12f;

		public override bool CanCast(Actor user, Actor target)
		{
			var prey = ButcherTarget.FindHero(user, target);
			return prey != null && Gap(user, prey) <= MaxChargeDistance;
		}

		protected override IEnumerable<TickTimer> Cast()
		{
			var prey = NearestHero(User.Position) ?? Prey;
			if (prey == null) yield break;

			var aim = new Vector3D(prey.Position);
			var dest = RunTo(aim, MaxChargeDistance);
			var chargeDist = PowerMath.Distance2D(User.Position, dest);
			if (chargeDist < 4f)
			{
				dest = RunTo(Ahead(User.Position, aim, 0f, MaxChargeDistance), MaxChargeDistance);
				chargeDist = PowerMath.Distance2D(User.Position, dest);
			}
			var hitWall = chargeDist < MaxChargeDistance - 2f;

			User.TranslateFacing(dest, true);
			Animate(94209, 107);
			yield return WaitTicks(18);
			if (Gone) yield break;

			Strike(Within(User.Position, InitialRadius), InitialDamage, DamageType.Physical,
				hit => Knockback(hit.Target, 35f, 2f, -0.12f));

			if (chargeDist >= 4f)
			{
				var telegraphEnd = RunTo(dest, MathF.Min(WarningRange, chargeDist));
				SpawnTrail(User.Position, telegraphEnd, 2.4f, 1.5f, destroyOnArrival: false);
			}

			yield return WaitTicks(89);
			if (Gone) yield break;

			var speed = MathF.Max(0.95f, User.WalkSpeed * SpeedMultiplier);
			if (chargeDist >= 4f)
				SpawnTrail(User.Position, dest, speed / 0.75f, FlightSeconds(chargeDist, speed / 0.75f) + 0.5f, destroyOnArrival: true);

			var charge = Move(BossMove.Charge(dest, 94208, speed));
			var trampled = new HashSet<Actor>();
			while (!charge.Done && !Gone)
			{
				Strike(Only(Within(User.Position, ChargeRadius), trampled.Add), ChargeDamage, DamageType.Physical,
					hit => Knockback(hit.Target, 20f, 2f, -0.1f));
				yield return WaitTicks(3);
			}
			if (Gone) yield break;

			if (hitWall && chargeDist >= 10f)
				yield return Animate(69680, WallStunTicks);
		}

		private void SpawnTrail(Vector3D from, Vector3D to, float speed, float seconds, bool destroyOnArrival)
		{
			var trail = new Projectile(this, ActorSno._butcher_charge_trailactor, new Vector3D(from))
			{
				DestroyOnArrival = destroyOnArrival,
				Timeout = WaitSeconds(seconds),
			};
			trail.OnUpdate = () =>
			{
				if (trail.World != null && Gone) trail.Destroy();
			};
			trail.Launch(to, speed);
		}
	}

	[ImplementsPowerSNO(364220)]
	public class ButcherRiftCharge : ButcherCharge
	{
		protected override float ChargeDamage => 3f;
		protected override int WallStunTicks => 180;
	}

	// Coordinates staggered floor grate warnings and flames in trdun_butcherslair_02 and extinguishes them on Butcher death.
	public class ButcherArenaBuff : Buff
	{
		private const int FloorPanelFirePower = 96925;
		private readonly Dictionary<uint, int> _lastIgnitedTick = new();
		private TickTimer _nextWave;
		private uint _lastPanelId;

		public override bool Update()
		{
			if (base.Update())
				return true;

			if (Target == null || Target.World == null || Target.Dead)
			{
				ExtinguishAllPanels(World);
				return true;
			}

			if (Target is Monster { Brain.State: BrainState.Off })
				return false;

			var hasHero = World.Players.Values.Any(p =>
				p.World == World && !p.Dead && !p.Attributes[GameAttributes.Loading] &&
				PowerMath.Distance2D(p.Position, Target.Position) <= 90f);
			if (!hasHero)
			{
				_nextWave = null;
				return false;
			}

			if (_nextWave == null)
			{
				_nextWave = WaitSeconds(3.5f);
				return false;
			}

			if (!_nextWave.TimedOut)
				return false;

			var hpFraction = Target.Attributes[GameAttributes.Hitpoints_Cur] /
				MathF.Max(1f, Target.Attributes[GameAttributes.Hitpoints_Max_Total]);
			var (maxConcurrent, staggerSeconds) = hpFraction switch
			{
				> 0.65f => (2, 2.5f),
				> 0.35f => (3, 2.0f),
				_ => (5, 1.4f),
			};

			var panels = World.Actors.Values.OfType<ButcherFloorPanel>().ToList();
			var activeCount = panels.Count(p => World.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p));
			if (activeCount < maxConcurrent)
			{
				var idle = panels
					.Where(p => !World.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p))
					.OrderBy(p => _lastIgnitedTick.GetValueOrDefault(p.GlobalID, int.MinValue))
					.ToList();

				if (idle.Count > 1 && idle[0].GlobalID == _lastPanelId)
					idle.RemoveAt(0);

				if (idle.Count > 0)
				{
					var pool = Math.Min(idle.Count, 3);
					var chosen = idle[Rand.Next(pool)];
					_lastIgnitedTick[chosen.GlobalID] = World.Game.TickCounter;
					_lastPanelId = chosen.GlobalID;
					World.PowerManager.RunPower(chosen, PowerLoader.CreateImplementationForPowerSNO(FloorPanelFirePower), chosen, chosen.Position);
				}
			}

			_nextWave = WaitSeconds(staggerSeconds);
			return false;
		}

		public override void OnPayload(Payload payload)
		{
			if (payload.Target == Target && payload is DeathPayload)
				ExtinguishAllPanels(World);
		}

		public override void Remove()
		{
			ExtinguishAllPanels(World);
			base.Remove();
		}

		internal static void ExtinguishAllPanels(World world)
		{
			if (world == null) return;
			foreach (var panel in world.Actors.Values.OfType<ButcherFloorPanel>().ToList())
			{
				world.PowerManager.CancelAllPowers(panel);
				world.BuffManager.RemoveBuffs(panel, FloorPanelFirePower);
			}
		}
	}
	#endregion
}
