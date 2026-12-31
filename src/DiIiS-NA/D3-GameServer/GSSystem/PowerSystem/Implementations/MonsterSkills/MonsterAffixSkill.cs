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

		public static bool HeroNear(Actor actor)
		{
			if (actor?.World == null) return false;
			foreach (var (_, player) in actor.World.Players)
				if (player.World == actor.World && PowerMath.Distance2D(player.Position, actor.Position) <= player.DefaultQueryProximityRadius)
					return true;
			return false;
		}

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

		// Full damage where it lands, the lesser one from there to the outer radius. The damages are pairs of formulas: least, spread.
		public static void Blast(PowerContext ctx, Vector3D at, float centerRadius, (int Min, int Delta) center, float radius, (int Min, int Delta) around, DamageType type)
		{
			var hit = ctx.GetEnemiesInRadius(at, centerRadius);
			var near = ctx.GetEnemiesInRadius(at, radius);
			near.Actors.RemoveAll(hit.Actors.Contains);
			ctx.Damage(hit, ctx.ScriptFormula(center.Min), ctx.ScriptFormula(center.Delta), type);
			ctx.Damage(near, ctx.ScriptFormula(around.Min), ctx.ScriptFormula(around.Delta), type);
		}

		public static EffectActor SpawnGroundDot(PowerContext ctx, ActorSno sno, Vector3D pos, float duration, float interval, float radius, float damagePerSecond, DamageType dmgType)
		{
			var center = new Vector3D(pos);
			var effect = ctx.SpawnEffect(sno, pos, 0, ctx.WaitSeconds(duration));
			effect.UpdateDelay = interval;
			effect.OnUpdate = () =>
			{
				Tick(ctx, ctx.GetEnemiesInRadius(center, radius), interval, damagePerSecond, dmgType);
			};
			return effect;
		}

		private static readonly ConditionalWeakTable<Actor, Dictionary<int, int>> _lastTicks = new();

		// Where the pools of one power overlap, their victim burns in one of them at a time.
		public static void Tick(PowerContext ctx, TargetList victims, float interval, float damagePerSecond, DamageType dmgType)
		{
			var game = ctx.World.Game;
			var now = game.TickCounter;
			var wait = (int)(interval * 1000f / game.UpdateFrequency * game.TickRate) - game.TickRate;
			victims.Actors.RemoveAll(victim =>
			{
				var last = _lastTicks.GetOrCreateValue(victim);
				if (last.TryGetValue(ctx.PowerSNO, out var tick) && now >= tick && now - tick < wait) return true;
				last[ctx.PowerSNO] = now;
				return false;
			});
			if (victims.Actors.Count > 0) ctx.Damage(victims, damagePerSecond * interval, 0f, dmgType);
		}
	}

	[ImplementsPowerSNO(231115)]
	public class MonsterAffixPlagued : MonsterAffixSkill
	{
		private const float PoolRadius = 7f, BossPoolSeconds = 15f, TickInterval = 0.5f;

		public override float CooldownTime => 5f;

		public override IEnumerable<TickTimer> Main()
		{
			if (User.SNO != ActorSno._spiderqueen)
			{
				MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_plagued_endcloud, User.Position, 12f, TickInterval, PoolRadius, ScriptFormula(0), DamageType.Poison);
				yield break;
			}

			if (User.AnimationSet != null &&
			    User.AnimationSet.Animations.TryGetValue(AnimationSetKeys.GenericCast.ID, out var castAnim) &&
			    castAnim != AnimationSno._NONE)
			{
				User.PlayActionAnimation(castAnim, 1f, 40);
				yield return WaitTicks(10);
				if (User.World != World || User.Dead) yield break;
			}

			// Power 231115 SF2=7 (radius), SF3=0.5 (spawn on player chance), SF4=100 (range).
			var pos = User.Position;
			if (Target != null && Target.World == World && !Target.Dead &&
			    PowerMath.Distance2D(User.Position, Target.Position) <= 100f &&
			    Rand.NextDouble() < 0.5)
			{
				pos = new Vector3D(Target.Position);
				pos.Z = World.GetZForLocation(pos, Target.Position.Z);
			}

			var center = new Vector3D(pos);
			var effect = SpawnEffect(ActorSno._monsteraffix_plagued_endcloud, pos, 0, WaitSeconds(BossPoolSeconds));
			effect.UpdateDelay = TickInterval;
			effect.OnUpdate = () =>
			{
				if (User.Dead || User.World != World)
				{
					effect.Destroy();
					return;
				}
				MonsterAffixHelpers.Tick(this, GetEnemiesInRadius(center, PoolRadius), TickInterval, ScriptFormula(0), DamageType.Poison);
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(231149)]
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
				var interval = ScriptFormula(3);
				cluster.UpdateDelay = interval;
				cluster.OnUpdate = () =>
				{
					MonsterAffixHelpers.Tick(this, GetEnemiesInRadius(spot.Position, 5f), interval, ScriptFormula(2), DamageType.Cold);
				};
				cluster.OnTimeout = () =>
				{
					SpawnEffect(ActorSno._monsteraffix_frozen_deathexplosion_proxy, spot.Position);
					var victims = GetEnemiesInRadius(spot.Position, 7f);
					Damage(victims, ScriptFormula(5), ScriptFormula(6), DamageType.Cold);
					foreach (var victim in victims.Actors)
						AddBuff(victim, new DebuffFrozen(WaitSeconds(2f)));
				};
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(155959)]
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

	[ImplementsPowerSNO(120305)]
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
				Damage(Target, ScriptFormula(2), 0f, DamageType.Physical);
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(156105)]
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
				MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_desecrator_damage_aoe, pos, 10f, 0.5f, 4f, ScriptFormula(0), DamageType.Fire);
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(226294)]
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

	[ImplementsPowerSNO(231118)]
	public class MonsterAffixWallerRare : MonsterAffixWaller { }

	[ImplementsPowerSNO(70650)]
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

	[ImplementsPowerSNO(226438)]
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

	[ImplementsPowerSNO(70849)]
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

	[ImplementsPowerSNO(222744)]
	public class MonsterAffixJailer : MonsterAffixSkill
	{
		public override float CooldownTime => 12f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null && !Target.Dead)
			{
				Damage(Target, ScriptFormula(1), 0f, DamageType.Arcane);
				AddBuff(Target, new RootDebuff());
				AddBuff(Target, new RootCDDebuff());
			}
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class RootDebuff : PowerBuff, IRoot
		{
			public bool Roots { get; private set; }

			public override void Init() => Timeout = WaitSeconds(2.5f);

			public override bool Apply()
			{
				if (!base.Apply()) return false;
				if (!Target.Attributes[GameAttributes.Root_Immune] && !Target.Attributes[GameAttributes.Immunity])
				{
					Roots = true;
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
				Target.Attributes[GameAttributes.IsRooted] = IRoot.HeldByAnother(this);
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

	[ImplementsPowerSNO(81420)]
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
						Damage(hit, ScriptFormula(1), ScriptFormula(2), DamageType.Lightning);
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

	[ImplementsPowerSNO(70655)]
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

	[ImplementsPowerSNO(285770)]
	public class MonsterAffixReflectsDamage : MonsterAffixSkill
	{
		public override float CooldownTime => 9f + (float)FastRandom.Instance.NextDouble() * 3f;

		public override IEnumerable<TickTimer> Main()
		{
			AddBuff(User, new ReflectDamageBuff());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class ReflectDamageBuff : PowerBuff
		{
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
					var amount = ScriptFormula(0);
					if (amount <= 0f) return;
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

	[ImplementsPowerSNO(90314)]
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
						MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._monsteraffix_molten_trail, _lastTrailPos, 3.5f, 0.5f, 3.5f, ScriptFormula(0), DamageType.Fire);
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
					float dmgMin = ScriptFormula(2), dmgDelta = ScriptFormula(3);
					var world = World;
					var bomb = new EffectActor(new PowerContext { World = world, User = Target, PowerSNO = PowerSNO }, ActorSno._monsteraffix_molten_deathstart_proxy, deathPos);
					// Armor and resistances are weighed against the attacker's level: at level 0 they would stop everything.
					bomb.Attributes[GameAttributes.Level] = Target.Attributes[GameAttributes.Level];
					bomb.Timeout = WaitSeconds(2.5f);
					bomb.OnTimeout = () =>
					{
						if (!world.Game.Working) return;
						var ctx = new PowerContext { World = world, User = bomb, PowerSNO = PowerSNO };
						ctx.SpawnEffect(ActorSno._monsteraffix_molten_deathexplosion_proxy, deathPos);
						ctx.Damage(ctx.GetEnemiesInRadius(deathPos, 10f), dmgMin, dmgDelta, DamageType.Fire);
					};
					bomb.Spawn();
				}
			}
		}
	}

	[ImplementsPowerSNO(214791)]
	public class MonsterAffixArcaneEnchanted : MonsterAffixSkill
	{
		// The beam is the sentry's own power, 219671: a full turn in 10 seconds, 30 long, its damage at each refresh.
		private const int SentryPower = 219671;

		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var origin = MonsterAffixHelpers.WalkableNear(User.World, Target.Position, 2f, 10f);
			var spawnIndicator = SpawnEffect(ActorSno._arcaneenchanteddummy_spawn, origin, 0, WaitSeconds(1.2f));
			spawnIndicator.OnTimeout = () =>
			{
				var world = User.World;
				if (world == null || !world.Game.Working) return;
				var beam = new PowerContext { World = world, User = User, PowerSNO = SentryPower };
				float reach = beam.ScriptFormula(1), turn = beam.ScriptFormula(3) * MathF.PI / 180f, damage = beam.ScriptFormula(4);
				float angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2.0);
				var sentry = SpawnEffect(ActorSno._monsteraffix_arcaneenchanted_petsweep, origin, angle, WaitSeconds(beam.ScriptFormula(2)));
				sentry.UpdateDelay = beam.ScriptFormula(5);
				sentry.OnUpdate = () =>
				{
					angle += turn;
					var tip = new Vector3D(origin.X + (float)Math.Cos(angle) * reach, origin.Y + (float)Math.Sin(angle) * reach, origin.Z);
					Damage(GetEnemiesInBeamDirection(origin, tip, reach, 2.5f), damage, 0f, DamageType.Arcane);
				};
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(308318)]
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
				Damage(GetEnemiesInRadius(origin, 4f), ScriptFormula(6), ScriptFormula(8), DamageType.Poison);
				float baseAngle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 0.5);
				for (int i = 0; i < 4; i++)
				{
					float a = baseAngle + i * (float)(Math.PI / 2.0);
					var dest = new Vector3D(origin.X + (float)Math.Cos(a) * 18f, origin.Y + (float)Math.Sin(a) * 18f, origin.Z);
					var proj = new Projectile(this, ActorSno._x1_monsteraffix_corpsebomber_projectile, origin);
					proj.OnCollision = (hit) =>
					{
						if (hit == User) return;
						Damage(hit, ScriptFormula(15), 0f, DamageType.Poison);
						proj.Destroy();
					};
					proj.Launch(dest, 0.45f);
				}
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(309248)]
	public class MonsterAffixPoisonEnchantedRare : MonsterAffixPoisonEnchanted { }

	[ImplementsPowerSNO(336179)]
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
				MonsterAffixHelpers.Blast(this, strikePos, ScriptFormula(5), (0, 1), ScriptFormula(6), (2, 3), DamageType.Lightning);
				yield return WaitSeconds(0.75f);
			}
		}
	}

	[ImplementsPowerSNO(215757)]
	public class MonsterAffixMortar : MonsterAffixSkill
	{
		private const float CenterRadius = 3f;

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
					MonsterAffixHelpers.Blast(this, landPos, CenterRadius, (0, 1), ScriptFormula(9), (7, 8), DamageType.Fire);
				};
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(343527)]
	public class MonsterAffixOrbiter : MonsterAffixSkill
	{
		public override float CooldownTime => 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target == null || User.World == null) yield break;
			var focalPos = new Vector3D(Target.Position);
			MonsterAffixHelpers.SpawnGroundDot(this, ActorSno._x1_monsteraffix_orbiter_focalpoint, focalPos, 5f, 0.5f, ScriptFormula(15), ScriptFormula(0), DamageType.Lightning);
			for (int i = 0; i < 3; i++)
			{
				float startAngle = i * (float)(Math.PI * 2.0 / 3.0);
				var orbPos = new Vector3D(focalPos.X + (float)Math.Cos(startAngle) * 7f, focalPos.Y + (float)Math.Sin(startAngle) * 7f, focalPos.Z);
				var proj = new Projectile(this, ActorSno._x1_monsteraffix_orbiter_projectile_orb, orbPos);
				proj.OnCollision = (hit) =>
				{
					if (hit == User) return;
					Damage(hit, ScriptFormula(0), ScriptFormula(1), DamageType.Lightning);
				};
				proj.LaunchCircle(focalPos, 7f, 0.35f, 5f);
			}
			yield break;
		}
	}

	[ImplementsPowerSNO(345215)]
	public class MonsterAffixOrbiterChampion : MonsterAffixOrbiter { }

	[ImplementsPowerSNO(328053)]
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
				Damage(victims, ScriptFormula(4), 0f, DamageType.Cold);
				foreach (var victim in victims.Actors)
					AddBuff(victim, new DebuffChilled(0.4f, WaitSeconds(1.5f)));
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(337107)]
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
					Damage(victim, ScriptFormula(20), ScriptFormula(21), DamageType.Arcane);
				}
			};
			yield break;
		}
	}

	[ImplementsPowerSNO(71239)]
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

	[ImplementsPowerSNO(226289)]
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

	[ImplementsPowerSNO(226497)]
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
				var interval = ScriptFormula(5);
				_chainTimer = WaitSeconds(interval);
				if (!MonsterAffixHelpers.HeroNear(Target)) return false;

				var peers = MonsterAffixHelpers.GetPackmates(Target, 45f);
				if (peers.Count == 0) return false;

				var damaged = new HashSet<uint>();
				foreach (var peer in peers)
				{
					if (Target.GlobalID > peer.GlobalID) continue;
					float midX = (Target.Position.X + peer.Position.X) * 0.5f;
					float midY = (Target.Position.Y + peer.Position.Y) * 0.5f;
					float halfLen = PowerMath.Distance2D(Target.Position, peer.Position) * 0.5f + 4f;
					foreach (var enemy in GetEnemiesInRadius(new Vector3D(midX, midY, Target.Position.Z), halfLen).Actors)
					{
						if (damaged.Contains(enemy.GlobalID)) continue;
						if (MonsterAffixHelpers.DistanceToSegment2D(enemy.Position, Target.Position, peer.Position) <= 3.0f)
						{
							damaged.Add(enemy.GlobalID);
							Damage(enemy, ScriptFormula(2) * interval, 0f, DamageType.Fire);
							SpawnEffect(ActorSno._monsteraffix_linked_chainhit, enemy.Position, 0, WaitSeconds(0.5f));
						}
					}
				}
				return false;
			}
		}
	}

	[ImplementsPowerSNO(376860)]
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

	[ImplementsPowerSNO(455436)]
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

	[ImplementsPowerSNO(247258)]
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

	[ImplementsPowerSNO(70309)]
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

	[ImplementsPowerSNO(264185)]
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
				clone.Attributes[GameAttributes.Damage_Done_Reduction_Percent] = ScriptFormula(3);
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
