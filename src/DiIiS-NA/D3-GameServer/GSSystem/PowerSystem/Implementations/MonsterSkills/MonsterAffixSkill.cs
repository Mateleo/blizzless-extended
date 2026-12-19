using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	public abstract class MonsterAffixSkill : ActionTimedSkill
	{
		public virtual float CooldownTime => 10f;
	}

	internal static class MonsterAffixHelpers
	{
		/// <summary>Finds a walkable position near <paramref name="center"/> within [<paramref name="minR"/>, <paramref name="maxR"/>].</summary>
		public static Vector3D WalkableNear(MapSystem.World world, Vector3D center, float minR, float maxR)
		{
			if (world == null || center == null) return center;
			for (int i = 0; i < 16; i++)
			{
				float angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2.0);
				float radius = minR + (float)FastRandom.Instance.NextDouble() * (maxR - minR);
				var pt = new Vector3D(
					center.X + (float)Math.Cos(angle) * radius,
					center.Y + (float)Math.Sin(angle) * radius,
					center.Z);
				if (world.CheckLocationForFlag(pt, Scene.NavCellFlags.AllowWalk))
				{
					pt.Z = world.GetZForLocation(pt, center.Z);
					return pt;
				}
			}
			return center;
		}

		/// <summary>
		/// True when a hero is near enough to see what <paramref name="actor"/> does. An elite keeps its affix buffs for
		/// life and they tick wherever it stands, unlike the elite itself: they make effects only while this holds (#204).
		/// </summary>
		public static bool HeroNear(Actor actor)
		{
			if (actor?.World == null) return false;
			foreach (var (_, player) in actor.World.Players)
				if (player.World == actor.World && PowerMath.Distance2D(player.Position, actor.Position) <= player.DefaultQueryProximityRadius)
					return true;
			return false;
		}

		/// <summary>Returns living packmates of <paramref name="actor"/> within <paramref name="radius"/>.</summary>
		public static List<Monster> GetPackmates(Actor actor, float radius)
		{
			var result = new List<Monster>();
			if (actor?.World == null) return result;
			foreach (var candidate in actor.GetActorsInRange<Monster>(radius))
			{
				if (candidate == null || candidate == actor || candidate.Dead || candidate.IsIllusion || candidate.World != actor.World) continue;
				if (actor.GroupId != 0)
				{
					if (candidate.GroupId == actor.GroupId) result.Add(candidate);
				}
				else if (actor is Champion && candidate is Champion)
				{
					result.Add(candidate);
				}
			}
			return result;
		}

		/// <summary>2D Euclidean distance from point <paramref name="p"/> to line segment [<paramref name="a"/>, <paramref name="b"/>].</summary>
		public static float DistanceToSegment2D(Vector3D p, Vector3D a, Vector3D b)
		{
			float dx = b.X - a.X;
			float dy = b.Y - a.Y;
			float lenSq = dx * dx + dy * dy;
			if (lenSq <= 0.0001f) return PowerMath.Distance2D(p, a);
			float t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0f, 1f);
			float projX = a.X + t * dx;
			float projY = a.Y + t * dy;
			float ex = p.X - projX;
			float ey = p.Y - projY;
			return (float)Math.Sqrt(ex * ex + ey * ey);
		}

		/// <summary>Spawns a timed periodic ground hazard using the given <paramref name="ctx"/>.</summary>
		public static EffectActor SpawnGroundDot(PowerContext ctx, ActorSno sno, Vector3D pos, float duration, float interval, float radius, float dmgMult, DamageType dmgType, Action<EffectActor, TargetList> onTick = null)
		{
			var center = new Vector3D(pos);
			var effect = ctx.SpawnEffect(sno, pos, 0, ctx.WaitSeconds(duration));
			effect.UpdateDelay = interval;
			effect.OnUpdate = () =>
			{
				var enemies = ctx.GetEnemiesInRadius(center, radius);
				ctx.WeaponDamage(enemies, dmgMult, dmgType);
				onTick?.Invoke(effect, enemies);
			};
			return effect;
		}
	}

	[ImplementsPowerSNO(231115)] // MonsterAffix_PlaguedCast
	public class MonsterAffixPlagued : MonsterAffixSkill
	{
		public override float CooldownTime => 5f;

		public override IEnumerable<TickTimer> Main()
		{
			var pos = User.Position;
			MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_plagued_endcloud, pos, 12f, 1f, 4f, 0.25f, DamageType.Poison);
			yield break;
		}
	}

	[ImplementsPowerSNO(231149)] // MonsterAffix_FrozenCast
	public class MonsterAffixFrozen : MonsterAffixSkill
	{
		public override float CooldownTime => 12f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var center = Target.Position;
			for (int i = 0; i < 3; i++)
			{
				var pos = i == 0 ? center : MonsterAffixHelpers.WalkableNear(User.World, center, 4f, 12f);
				var spot = SpawnProxy(pos);
				var cluster = SpawnEffect(ActorSno._monsteraffix_frozen_iceclusters, pos, 0, WaitSeconds(3.5f));
				cluster.UpdateDelay = 1f;
				cluster.OnUpdate = () =>
				{
					WeaponDamage(GetEnemiesInRadius(spot.Position, 5f), 0.15f, DamageType.Cold);
				};
				cluster.OnTimeout = () =>
				{
					SpawnEffect(ActorSno._monsteraffix_frozen_deathexplosion_proxy, spot.Position);
					var victims = GetEnemiesInRadius(spot.Position, 7f);
					WeaponDamage(victims, 1.5f, DamageType.Cold);
					foreach (var victim in victims.Actors)
						AddBuff(victim, new DebuffFrozen(WaitSeconds(2f)));
				};
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(155959)] // MonsterAffix_TeleporterCast
	public class MonsterAffixTeleporter : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null && User.World != null)
			{
				var dest = MonsterAffixHelpers.WalkableNear(User.World, Target.Position, 8f, 22f);
				User.PlayEffectGroup(170232);
				User.Teleport(dest);
				User.PlayEffectGroup(170232);
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(120305)] // MonsterAffix_VortexCast
	public class MonsterAffixVortex : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null && User.World != null)
			{
				if (!Target.Attributes[GameAttributes.Immune_To_Knockback])
				{
					var pullPos = MonsterAffixHelpers.WalkableNear(User.World, User.Position, 3f, 7f);
					Target.PlayEffectGroup(170232);
					Target.Snap(pullPos);
					Target.PlayEffectGroup(170232);
				}
				WeaponDamage(Target, 0.2f, DamageType.Physical);
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(156105)] // MonsterAffix_DesecratorCast
	public class MonsterAffixDesecrator : MonsterAffixSkill
	{
		public override float CooldownTime => 6f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null) yield break;
			var pos = new Vector3D(Target.Position);
			var telegraph = SpawnEffect(ActorSno._monsteraffix_desecrator_telegraph, pos, 0, WaitSeconds(1f));
			telegraph.OnTimeout = () =>
			{
				MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_desecrator_damage_aoe, pos, 10f, 1f, 4f, 0.35f, DamageType.Fire);
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(226294)] // MonsterAffix_WallerCast
	public class MonsterAffixWaller : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var wallOrigin = Target.Position;
			float baseAngle = (float)Math.Atan2(wallOrigin.Y - User.Position.Y, wallOrigin.X - User.Position.X);
			int spawnedWalls = 0;
			for (int i = -1; i <= 1; i++)
			{
				float perp = baseAngle + (float)(Math.PI / 2.0);
				float offset = i * 4.5f;
				var pos = new Vector3D(
					wallOrigin.X + (float)Math.Cos(baseAngle) * 3.5f + (float)Math.Cos(perp) * offset,
					wallOrigin.Y + (float)Math.Sin(baseAngle) * 3.5f + (float)Math.Sin(perp) * offset,
					wallOrigin.Z);
				if (User.World.CheckLocationForFlag(pos, Scene.NavCellFlags.AllowWalk))
				{
					SpawnEffect(ActorSno._monsteraffix_waller_model, pos, baseAngle, WaitSeconds(6f));
					spawnedWalls++;
				}
			}
			if (spawnedWalls == 0)
			{
				var fallbackPos = MonsterAffixHelpers.WalkableNear(User.World, wallOrigin, 0.5f, 4f);
				SpawnEffect(ActorSno._monsteraffix_waller_model, fallbackPos, baseAngle, WaitSeconds(6f));
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(231118)] // MonsterAffix_WallerRareCast
	public class MonsterAffixWallerRare : MonsterAffixWaller { }

	[ImplementsPowerSNO(70650)] // MonsterAffix_ExtraHealth
	public class MonsterAffixExtraHealth : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new ExtraHealthBuff(permanent: false));
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class ExtraHealthBuff : PowerBuff
		{
			private readonly bool _permanent;
			private float _addedHp;

			public ExtraHealthBuff(bool permanent = false) => _permanent = permanent;

			public override void Init() => Timeout = _permanent ? null : WaitSeconds(30f);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				float curMax = Target.Attributes[GameAttributes.Hitpoints_Max];
				_addedHp = curMax * 0.5f;
				Target.Attributes[GameAttributes.Hitpoints_Max] = curMax + _addedHp;
				Target.Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(
					Target.Attributes[GameAttributes.Hitpoints_Max_Total],
					Target.Attributes[GameAttributes.Hitpoints_Cur] + _addedHp);
				Target.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				Target.Attributes[GameAttributes.Hitpoints_Max] = Math.Max(1f, Target.Attributes[GameAttributes.Hitpoints_Max] - _addedHp);
				if (Target.Attributes[GameAttributes.Hitpoints_Max_Total] < Target.Attributes[GameAttributes.Hitpoints_Cur])
					Target.Attributes[GameAttributes.Hitpoints_Cur] = Target.Attributes[GameAttributes.Hitpoints_Max_Total];
				Target.Attributes.BroadcastChangedIfRevealed();
			}
		}
	}

	[ImplementsPowerSNO(226438)] // MonsterAffix_ShieldingCast
	public class MonsterAffixShielding : MonsterAffixSkill
	{
		public override float CooldownTime => 12f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new ShieldBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class ShieldBuff : PowerBuff
		{
			public override void Init() => Timeout = WaitSeconds(5f);

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && Target.Equals(hit.Target))
					hit.TotalDamage *= 0.2f;
			}
		}
	}

	[ImplementsPowerSNO(70849)] // MonsterAffix_Fast
	public class MonsterAffixFast : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new FastBuff(permanent: false));
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class FastBuff : PowerBuff
		{
			private readonly bool _permanent;
			private float _walkDelta;

			public FastBuff(bool permanent = false) => _permanent = permanent;

			public override void Init() => Timeout = _permanent ? null : WaitSeconds(30f);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				_walkDelta = Target.WalkSpeed * 0.4f;
				Target.WalkSpeed += _walkDelta;
				Target.Attributes[GameAttributes.Attacks_Per_Second_Bonus] += 0.25f;
				Target.Attributes[GameAttributes.Movement_Scalar] += 0.3f;
				Target.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				Target.WalkSpeed = Math.Max(0.05f, Target.WalkSpeed - _walkDelta);
				Target.Attributes[GameAttributes.Attacks_Per_Second_Bonus] -= 0.25f;
				Target.Attributes[GameAttributes.Movement_Scalar] -= 0.3f;
				Target.Attributes.BroadcastChangedIfRevealed();
			}
		}
	}

	[ImplementsPowerSNO(222744)] // MonsterAffix_JailerCast
	public class MonsterAffixJailer : MonsterAffixSkill
	{
		public override float CooldownTime => 12f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null && !Target.Dead)
			{
				WeaponDamage(Target, 0.5f, DamageType.Arcane);
				AddBuff(Target, new RootDebuff());
				AddBuff(Target, new RootCDDebuff());
			}
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class RootDebuff : PowerBuff
		{
			public override void Init() => Timeout = WaitSeconds(2.5f);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				if (!Target.Attributes[GameAttributes.Root_Immune] && !Target.Attributes[GameAttributes.Immunity])
				{
					Target.Attributes[GameAttributes.IsRooted] = true;
					Target.Attributes.BroadcastChangedIfRevealed();
				}
				Target.World?.BroadcastIfRevealed(plr => new ACDTranslateSyncMessage
				{
					ActorId = Target.DynamicID(plr),
					Position = Target.Position,
					Snap = false
				}, Target);
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				Target.Attributes[GameAttributes.IsRooted] = false;
				Target.Attributes.BroadcastChangedIfRevealed();
			}
		}

		[ImplementsPowerBuff(1)]
		public class RootCDDebuff : PowerBuff
		{
			public override void Init() => Timeout = WaitSeconds(10f);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				Target.Attributes[GameAttributes.Root_Immune] = true;
				Target.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				Target.Attributes[GameAttributes.Root_Immune] = false;
				Target.Attributes.BroadcastChangedIfRevealed();
			}
		}
	}

	[ImplementsPowerSNO(81420)] // MonsterAffix_Electrified
	public class MonsterAffixElectrified : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new LightningsBuff(permanent: false));
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class LightningsBuff : PowerBuff
		{
			private readonly bool _permanent;
			private TickTimer _pulseTimer;
			private TickTimer _hitIcd;

			public LightningsBuff(bool permanent = false) => _permanent = permanent;

			public override void Init() => Timeout = _permanent ? null : WaitSeconds(10f);

			private void EmitBolts(Vector3D preferredDir = null)
			{
				if (Target?.World == null || Target.Dead) return;
				for (int n = 0; n < 4; n++)
				{
					var proj = new Projectile(this, ActorSno._wizard_chargedbolt_projectile, Target.Position);
					proj.OnCollision = (hit) =>
					{
						if (hit == Target) return;
						SpawnEffect(ActorSno._wizard_chargedbolt_projectile, new Vector3D(hit.Position.X, hit.Position.Y, hit.Position.Z + 5f));
						WeaponDamage(hit, 0.25f, DamageType.Lightning);
						proj.Destroy();
					};
					var dest = n == 0 && preferredDir != null
						? preferredDir
						: RandomDirection(Target.Position, 16f, 22f);
					proj.Launch(dest, 0.35f);
				}
			}

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Target == Target && !Target.Dead)
				{
					if (_hitIcd == null || _hitIcd.TimedOut)
					{
						_hitIcd = WaitSeconds(0.5f);
						EmitBolts(hit.Context?.User?.Position);
					}
				}
			}

			public override bool Update()
			{
				if (base.Update()) return true;
				if (_pulseTimer == null || _pulseTimer.TimedOut)
				{
					_pulseTimer = WaitSeconds(2.5f);
					if (MonsterAffixHelpers.HeroNear(Target)) EmitBolts();
				}
				return false;
			}
		}
	}

	[ImplementsPowerSNO(70655)] // MonsterAffix_Knockback
	public class MonsterAffixKnockback : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new KnockbackTriggerBuff(permanent: false));
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class KnockbackTriggerBuff : PowerBuff
		{
			private readonly bool _permanent;
			private TickTimer _icd;

			public KnockbackTriggerBuff(bool permanent = false) => _permanent = permanent;

			public override void Init() => Timeout = _permanent ? null : WaitSeconds(30f);

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Context?.User == Target && hit.Target != null && hit.Target != Target && !hit.Target.Dead)
				{
					if (_icd == null || _icd.TimedOut)
					{
						_icd = WaitSeconds(2f);
						Knockback(hit.Target, 4f);
					}
				}
			}
		}
	}

	[ImplementsPowerSNO(285770)] // MonsterAffix_ReflectsDamageCast
	public class MonsterAffixReflectsDamage : MonsterAffixSkill
	{
		// The power's data: SF_2 Cooldown Min 9, SF_3 Cooldown Delta 3.
		public override float CooldownTime => 9f + (float)FastRandom.Instance.NextDouble() * 3f;

		/// <summary>What one hit on a shielded monster deals back to its attacker. The power's SF_0, "Reflect Damage
		/// Amount = 0.6 * mDamageMin#Physical": a share of the monster's own minimum physical damage, whatever the
		/// size of the hit. (The spawn power 230877 still carries "Reflect % = 0.10", the pre-2.0 rule.)</summary>
		public static float ReflectAmount(Actor monster) => 0.6f * monster.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0];

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new ReflectDamageBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class ReflectDamageBuff : PowerBuff
		{
			// The power's data: SF_5 Warmup Time 1, then SF_1 Buff Duration 4.
			const float WarmupSeconds = 1f, ActiveSeconds = 4f;
			private TickTimer _warmup;

			public override void Init() => Timeout = WaitSeconds(WarmupSeconds + ActiveSeconds);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				_warmup = WaitSeconds(WarmupSeconds);
				if (Target?.World != null)
					SpawnEffect(ActorSno._monsteraffix_reflectdamage_warmup_sphere, Target.Position, 0, WaitSeconds(WarmupSeconds));
				return true;
			}

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Target == Target && hit.TotalDamage > 0f && (_warmup == null || _warmup.TimedOut))
				{
					var attacker = hit.Context?.User;
					if (attacker == null || attacker == Target || attacker.Dead || attacker.World != Target.World) return;
					if (hit.Context.PowerSNO is 285770 or 230877) return;
					var amount = ReflectAmount(Target);
					if (amount <= 0f) return;
					// Hit back once this hit is over: an attack made from inside the hit is too deep for
					// AttackPayload's recursion guard and was dropped.
					var world = Target.World;
					world.Game.EnqueueTickAction(() =>
					{
						if (attacker.World == world && !attacker.Dead && Target.World == world && !Target.Dead)
							Damage(attacker, amount, 0f, DamageType.Physical);
					});
				}
			}
		}
	}

	[ImplementsPowerSNO(90314)] // MonsterAffix_Molten
	public class MonsterAffixMolten : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new MoltenBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class MoltenBuff : PowerBuff
		{
			private TickTimer _trailTimer;
			private Vector3D _lastTrailPos;
			private bool _deathTriggered;

			public override void Init() => Timeout = null;

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				_lastTrailPos = new Vector3D(Target.Position);
				return true;
			}

			public override bool Update()
			{
				if (base.Update()) return true;
				if (Target?.World == null || Target.Dead) return false;
				if (_trailTimer == null || _trailTimer.TimedOut)
				{
					_trailTimer = WaitSeconds(0.8f);
					if (!MonsterAffixHelpers.HeroNear(Target)) return false;
					if (PowerMath.Distance2D(Target.Position, _lastTrailPos) >= 2.0f || _lastTrailPos == Target.Position)
					{
						_lastTrailPos = new Vector3D(Target.Position);
						MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_molten_trail, _lastTrailPos, 3.5f, 0.7f, 3.5f, 0.25f, DamageType.Fire);
					}
				}
				return false;
			}

			public override void OnPayload(Payload payload)
			{
				if (payload is DeathPayload && payload.Target == Target && !_deathTriggered && World != null)
				{
					_deathTriggered = true;
					var deathPos = new Vector3D(Target.Position);
					float dmgMin = Math.Max(10f, Target.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0]);
					float dmgDelta = Math.Max(5f, Target.Attributes[GameAttributes.Damage_Weapon_Delta_Total, 0]);
					var world = World;
					var bomb = new EffectActor(new PowerContext { World = world, User = Target, PowerSNO = PowerSNO }, ActorSno._monsteraffix_molten_deathstart_proxy, deathPos);
					bomb.Timeout = WaitSeconds(2.5f);
					bomb.OnTimeout = () =>
					{
						if (!world.Game.Working) return;
						var ctx = new PowerContext { World = world, User = bomb, PowerSNO = PowerSNO };
						ctx.SpawnEffect(ActorSno._monsteraffix_molten_deathexplosion_proxy, deathPos);
						ctx.Damage(ctx.GetEnemiesInRadius(deathPos, 10f), dmgMin * 2f, dmgDelta * 2f, DamageType.Fire);
					};
					bomb.Spawn();
				}
			}
		}
	}

	[ImplementsPowerSNO(214791)] // MonsterAffix_ArcaneEnchantedCast
	public class MonsterAffixArcaneEnchanted : MonsterAffixSkill
	{
		public override float CooldownTime => 8f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var origin = MonsterAffixHelpers.WalkableNear(User.World, Target.Position, 2f, 10f);
			var spawnIndicator = SpawnEffect(ActorSno._arcaneenchanteddummy_spawn, origin, 0, WaitSeconds(1.2f));
			spawnIndicator.OnTimeout = () =>
			{
				var world = User.World;
				if (world == null || !world.Game.Working) return;
				float angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2.0);
				var sentry = SpawnEffect(ActorSno._monsteraffix_arcaneenchanted_petsweep, origin, angle, WaitSeconds(5f));
				sentry.UpdateDelay = 0.25f;
				sentry.OnUpdate = () =>
				{
					angle += 0.35f;
					var tip = new Vector3D(origin.X + (float)Math.Cos(angle) * 20f, origin.Y + (float)Math.Sin(angle) * 20f, origin.Z);
					var hitTargets = GetEnemiesInBeamDirection(origin, tip, 20f, 2.5f);
					if (hitTargets.Actors.Count == 0 && User.World != null)
					{
						// Also strike directly under sentry pivot if target stands directly on it.
						hitTargets = GetEnemiesInRadius(origin, 3f);
					}
					WeaponDamage(hitTargets, 0.4f, DamageType.Arcane);
				};
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(308318)] // X1_MonsterAffix_CorpseBomberCast
	public class MonsterAffixPoisonEnchanted : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var origin = new Vector3D(Target.Position);
			var seed = SpawnEffect(ActorSno._x1_monsteraffix_corpsebomber_bomb_start, origin, 0, WaitSeconds(1.2f));
			seed.OnTimeout = () =>
			{
				var world = User.World;
				if (world == null || !world.Game.Working) return;
				WeaponDamage(GetEnemiesInRadius(origin, 4f), 0.3f, DamageType.Poison);
				float baseAngle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 0.5);
				for (int i = 0; i < 4; i++)
				{
					float a = baseAngle + i * (float)(Math.PI / 2.0);
					var dest = new Vector3D(origin.X + (float)Math.Cos(a) * 18f, origin.Y + (float)Math.Sin(a) * 18f, origin.Z);
					var proj = new Projectile(this, ActorSno._x1_monsteraffix_corpsebomber_projectile, origin);
					proj.OnCollision = (hit) =>
					{
						if (hit == User) return;
						WeaponDamage(hit, 0.35f, DamageType.Poison);
						proj.Destroy();
					};
					proj.Launch(dest, 0.45f);
				}
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(309248)] // X1_MonsterAffix_CorpseBomberRareCast
	public class MonsterAffixPoisonEnchantedRare : MonsterAffixPoisonEnchanted { }

	[ImplementsPowerSNO(336179)] // MonsterAffix_ThunderstormCast
	public class MonsterAffixThunderstorm : MonsterAffixSkill
	{
		public override float CooldownTime => 9f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			for (int i = 0; i < 3; i++)
			{
				if (Target == null || Target.Dead || User.Dead || User.World == null) yield break;
				var strikePos = new Vector3D(Target.Position);
				SpawnEffect(ActorSno._x1_monsteraffix_thunderstorm_impact, strikePos, 0, WaitSeconds(1f));
				WeaponDamage(GetEnemiesInRadius(strikePos, 7f), 0.45f, DamageType.Lightning);
				yield return WaitSeconds(0.75f);
			}
		}
	}

	[ImplementsPowerSNO(215757)] // MonsterAffix_MortarCast
	public class MonsterAffixMortar : MonsterAffixSkill
	{
		public override float CooldownTime => 8f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var center = new Vector3D(Target.Position);
			for (int i = 0; i < 3; i++)
			{
				var landPos = i == 0 ? center : MonsterAffixHelpers.WalkableNear(User.World, center, 4f, 14f);
				var pending = SpawnEffect(ActorSno._monsteraffix_mortar_pending, landPos, 0, WaitSeconds(1.2f));
				pending.OnTimeout = () =>
				{
					var world = User.World;
					if (world == null || !world.Game.Working) return;
					SpawnEffect(ActorSno._x1_monsteraffix_mortar_blastwave, landPos, 0, WaitSeconds(1f));
					WeaponDamage(GetEnemiesInRadius(landPos, 6f), 0.55f, DamageType.Fire);
				};
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(343527)] // X1_MonsterAffix_OrbiterCast
	public class MonsterAffixOrbiter : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var focalPos = new Vector3D(Target.Position);
			MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._x1_monsteraffix_orbiter_focalpoint, focalPos, 5f, 0.5f, 4f, 0.3f, DamageType.Lightning);
			for (int i = 0; i < 3; i++)
			{
				float startAngle = i * (float)(Math.PI * 2.0 / 3.0);
				var orbPos = new Vector3D(focalPos.X + (float)Math.Cos(startAngle) * 7f, focalPos.Y + (float)Math.Sin(startAngle) * 7f, focalPos.Z);
				var proj = new Projectile(this, ActorSno._x1_monsteraffix_orbiter_projectile_orb, orbPos);
				proj.OnCollision = (hit) =>
				{
					if (hit == User) return;
					WeaponDamage(hit, 0.3f, DamageType.Lightning);
				};
				proj.LaunchCircle(focalPos, 7f, 0.35f, 5f);
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(345215)] // X1_MonsterAffix_OrbiterChampionCast
	public class MonsterAffixOrbiterChampion : MonsterAffixOrbiter { }

	[ImplementsPowerSNO(328053)] // X1_MonsterAffix_LightningStormCast (FrozenPulse)
	public class MonsterAffixFrozenPulse : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var startPos = MonsterAffixHelpers.WalkableNear(User.World, Target.Position, 3f, 8f);
			var pulse = SpawnEffect(ActorSno._x1_monsteraffix_frozenpulse_monster, startPos, 0, WaitSeconds(5f));
			int ticks = 0;
			pulse.UpdateDelay = 0.5f;
			pulse.OnUpdate = () =>
			{
				ticks++;
				if (ticks <= 4 && Target != null && !Target.Dead && Target.World == User.World)
				{
					var next = PowerMath.TranslateDirection2D(pulse.Position, Target.Position, pulse.Position, Math.Min(4f, PowerMath.Distance2D(pulse.Position, Target.Position)));
					TranslateEffect(pulse, next, 0.4f);
				}
				var victims = GetEnemiesInRadius(pulse.Position, 6f);
				WeaponDamage(victims, 0.35f, DamageType.Cold);
				foreach (var victim in victims.Actors)
					AddBuff(victim, new DebuffChilled(0.4f, WaitSeconds(1.5f)));
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(337107)] // X1_MonsterAffix_TeleportMinesCast (Wormhole)
	public class MonsterAffixWormhole : MonsterAffixSkill
	{
		public override float CooldownTime => 12f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var entryPos = new Vector3D(Target.Position);
			var exitPos = MonsterAffixHelpers.WalkableNear(User.World, entryPos, 12f, 22f);
			var mine = SpawnEffect(ActorSno._x1_monsteraffix_teleportmines, entryPos, 0, WaitSeconds(1.8f));
			SpawnEffect(ActorSno._x1_monsteraffix_teleportmines, exitPos, 0, WaitSeconds(2.2f));
			mine.OnTimeout = () =>
			{
				var world = User.World;
				if (world == null || !world.Game.Working) return;
				var victims = GetEnemiesInRadius(entryPos, 6f);
				foreach (var victim in victims.Actors)
				{
					victim.PlayEffectGroup(170232);
					victim.Snap(exitPos);
					victim.PlayEffectGroup(170232);
					WeaponDamage(victim, 0.3f, DamageType.Arcane);
				}
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(71239)] // MonsterAffix_Healthlink
	public class MonsterAffixHealthLink : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new HealthLinkBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class HealthLinkBuff : PowerBuff
		{
			[ThreadStatic]
			private static bool _sharing;

			public override void Init() => Timeout = null;

			public override void OnPayload(Payload payload)
			{
				if (_sharing || payload is not HitPayload hit || hit.Target != Target || hit.TotalDamage <= 0f) return;
				var peers = MonsterAffixHelpers.GetPackmates(Target, 60f);
				if (peers.Count == 0) return;
				float share = hit.TotalDamage / (peers.Count + 1);
				hit.TotalDamage = share;
				_sharing = true;
				try
				{
					foreach (var peer in peers)
					{
						if (peer == null || peer.Dead || peer.World != Target.World) continue;
						float cur = peer.Attributes[GameAttributes.Hitpoints_Cur];
						if (cur > 1f)
						{
							peer.Attributes[GameAttributes.Hitpoints_Cur] = Math.Max(1f, cur - share);
							peer.Attributes.BroadcastChangedIfRevealed();
						}
					}
				}
				finally
				{
					_sharing = false;
				}
			}
		}
	}

	[ImplementsPowerSNO(226289)] // MonsterAffix_Avenger_Champion
	public class MonsterAffixAvenger : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new AvengerBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class AvengerBuff : PowerBuff
		{
			public int Stacks { get; private set; }

			public override void Init() => Timeout = null;

			public void OnSiblingDied()
			{
				if (Target == null || Target.Dead || Target.World == null) return;
				Stacks++;
				Target.WalkSpeed *= 1.2f;
				Target.Scale += 0.25f;
				Target.Attributes[GameAttributes.Damage_Weapon_Min, 0] *= 1.25f;
				Target.Attributes[GameAttributes.Damage_Weapon_Delta, 0] *= 1.25f;
				Target.Attributes[GameAttributes.Attacks_Per_Second_Bonus] += 0.2f;
				Target.Attributes.BroadcastChangedIfRevealed();
				SpawnEffect(ActorSno._monsteraffix_avenger_glowsphere, Target.Position, 0, WaitSeconds(2f));
			}

			public override void OnPayload(Payload payload)
			{
				if (payload is DeathPayload && payload.Target == Target && World != null)
				{
					foreach (var sibling in MonsterAffixHelpers.GetPackmates(Target, 80f))
						World.BuffManager.GetFirstBuff<AvengerBuff>(sibling)?.OnSiblingDied();
				}
			}
		}
	}

	[ImplementsPowerSNO(226497)] // MonsterAffix_Linked (FireChains)
	public class MonsterAffixFireChains : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new FireChainsBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class FireChainsBuff : PowerBuff
		{
			private TickTimer _chainTimer;

			public override void Init() => Timeout = null;

			public override bool Update()
			{
				if (base.Update()) return true;
				if (Target?.World == null || Target.Dead) return false;
				if (_chainTimer != null && !_chainTimer.TimedOut) return false;
				_chainTimer = WaitSeconds(0.5f);
				if (!MonsterAffixHelpers.HeroNear(Target)) return false;

				var peers = MonsterAffixHelpers.GetPackmates(Target, 45f);
				if (peers.Count == 0) return false;

				var damaged = new HashSet<uint>();
				foreach (var peer in peers)
				{
					if (Target.GlobalID > peer.GlobalID) continue; // Burn each pair once.
					float midX = (Target.Position.X + peer.Position.X) * 0.5f;
					float midY = (Target.Position.Y + peer.Position.Y) * 0.5f;
					float halfLen = PowerMath.Distance2D(Target.Position, peer.Position) * 0.5f + 4f;
					foreach (var enemy in GetEnemiesInRadius(new Vector3D(midX, midY, Target.Position.Z), halfLen).Actors)
					{
						if (damaged.Contains(enemy.GlobalID)) continue;
						if (MonsterAffixHelpers.DistanceToSegment2D(enemy.Position, Target.Position, peer.Position) <= 3.0f)
						{
							damaged.Add(enemy.GlobalID);
							WeaponDamage(enemy, 0.35f, DamageType.Fire);
							SpawnEffect(ActorSno._monsteraffix_linked_chainhit, enemy.Position, 0, WaitSeconds(0.5f));
						}
					}
				}
				return false;
			}
		}
	}

	[ImplementsPowerSNO(376860)] // MonsterAffix_MissileDampeningCast
	public class MonsterAffixMissileDampening : MonsterAffixSkill
	{
		public override float CooldownTime => 15f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new MissileDampeningBuff(permanent: false));
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class MissileDampeningBuff : PowerBuff
		{
			private readonly bool _permanent;
			private TickTimer _bubbleTimer;

			public MissileDampeningBuff(bool permanent = false) => _permanent = permanent;

			public override void Init() => Timeout = _permanent ? null : WaitSeconds(15f);

			public override bool Update()
			{
				if (base.Update()) return true;
				if (Target?.World == null || Target.Dead) return false;
				if (_bubbleTimer == null || _bubbleTimer.TimedOut)
				{
					_bubbleTimer = WaitSeconds(3f);
					if (MonsterAffixHelpers.HeroNear(Target))
						SpawnEffect(ActorSno._monsteraffix_missiledampening_dist, Target.Position, 0, WaitSeconds(3f));
				}
				foreach (var proj in Target.GetActorsInRange<Projectile>(15f))
				{
					if (proj.Attributes[GameAttributes.Projectile_Speed] > 0.1f)
						proj.Attributes[GameAttributes.Projectile_Speed] = Math.Max(0.05f, proj.Attributes[GameAttributes.Projectile_Speed] * 0.25f);
				}
				return false;
			}

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Target == Target && hit.Context?.User != null)
				{
					if (PowerMath.Distance2D(hit.Context.User.Position, Target.Position) > 8f)
						hit.TotalDamage *= 0.6f;
				}
			}
		}
	}

	[ImplementsPowerSNO(455436)] // MonsterAffix_Juggernaut
	public class MonsterAffixJuggernaut : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new JuggernautBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class JuggernautBuff : PowerBuff
		{
			private float _bonusHp;

			public override void Init() => Timeout = null;

			private void SetImmunities(bool immune)
			{
				Target.Attributes[GameAttributes.Stun_Immune] = immune;
				Target.Attributes[GameAttributes.Root_Immune] = immune;
				Target.Attributes[GameAttributes.Freeze_Immune] = immune;
				Target.Attributes[GameAttributes.Fear_Immune] = immune;
				Target.Attributes[GameAttributes.Slowdown_Immune] = immune;
				Target.Attributes[GameAttributes.Immune_To_Blind] = immune;
				Target.Attributes[GameAttributes.Immune_To_Charm] = immune;
				Target.Attributes[GameAttributes.Immune_To_Knockback] = immune;
			}

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				SetImmunities(true);
				_bonusHp = Target.Attributes[GameAttributes.Hitpoints_Max] * 0.3f;
				Target.Attributes[GameAttributes.Hitpoints_Max] += _bonusHp;
				Target.Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(
					Target.Attributes[GameAttributes.Hitpoints_Max_Total],
					Target.Attributes[GameAttributes.Hitpoints_Cur] + _bonusHp);
				Target.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				SetImmunities(false);
				Target.Attributes[GameAttributes.Hitpoints_Max] = Math.Max(1f, Target.Attributes[GameAttributes.Hitpoints_Max] - _bonusHp);
				Target.Attributes.BroadcastChangedIfRevealed();
			}
		}
	}

	[ImplementsPowerSNO(247258)] // MonsterAffix_Nightmarish
	public class MonsterAffixNightmarish : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new NightmarishBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class NightmarishBuff : PowerBuff
		{
			private TickTimer _icd;

			public override void Init() => Timeout = null;

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Context?.User == Target && hit.Target != null && hit.Target != Target && !hit.Target.Dead)
				{
					if (_icd == null || _icd.TimedOut)
					{
						_icd = WaitSeconds(3f);
						AddBuff(hit.Target, new DebuffFeared(WaitSeconds(2f)));
					}
				}
			}
		}
	}

	[ImplementsPowerSNO(70309)] // MonsterAffix_Vampiric
	public class MonsterAffixVampiric : MonsterAffixSkill
	{
		public override float CooldownTime => 30f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new VampiricBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class VampiricBuff : PowerBuff
		{
			public override void Init() => Timeout = null;

			public override void OnPayload(Payload payload)
			{
				if (payload is HitPayload hit && hit.Context?.User == Target && hit.TotalDamage > 0f && !Target.Dead)
				{
					float maxHp = Target.Attributes[GameAttributes.Hitpoints_Max_Total];
					float curHp = Target.Attributes[GameAttributes.Hitpoints_Cur];
					if (curHp < maxHp)
					{
						Target.Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(maxHp, curHp + Math.Max(1f, hit.TotalDamage * 2f));
						Target.Attributes.BroadcastChangedIfRevealed();
					}
				}
			}
		}
	}

	[ImplementsPowerSNO(264185)] // MonsterAffix_IllusionistCast
	public class MonsterAffixIllusionist : MonsterAffixSkill
	{
		private static readonly ConditionalWeakTable<Actor, List<Monster>> _clones = new();

		public override float CooldownTime => 14f;

		public override IEnumerable<TickTimer> Main()
		{
			if (User?.World == null || User.Dead) yield break;
			var list = _clones.GetOrCreateValue(User);
			list.RemoveAll(c => c == null || c.Dead || c.World != User.World);
			int toSpawn = 2 - list.Count;
			if (toSpawn <= 0) yield break;

			var sno = (ActorSno)User.ActorSNO.Id;
			for (int i = 0; i < toSpawn; i++)
			{
				var pos = MonsterAffixHelpers.WalkableNear(User.World, User.Position, 5f, 10f);
				Monster clone = User switch
				{
					Champion => new Champion(User.World, sno, new TagMap()),
					Rare => new Rare(User.World, sno, new TagMap()),
					RareMinion => new RareMinion(User.World, sno, new TagMap()),
					_ => new Monster(User.World, sno, new TagMap())
				};
				clone.GroupId = User.GroupId;
				clone.IsIllusion = true;
				clone.Scale = User.Scale * 0.85f;
				clone.Attributes[GameAttributes.Hitpoints_Max] = Math.Max(1f, User.Attributes[GameAttributes.Hitpoints_Max] * 0.25f);
				clone.Attributes[GameAttributes.Hitpoints_Cur] = clone.Attributes[GameAttributes.Hitpoints_Max_Total];
				clone.EnterWorld(pos);
				MonsterAffixGenerator.CopyAffixes(clone, User.AffixList, isIllusion: true);
				list.Add(clone);
			}
			yield break;
		}
	}
}
