using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using static DiIiS_NA.Core.MPQ.FileFormats.Scene;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	// A boss's own power. The numbers in the powers are the ones in the client's power data (ScriptFormulas and payload
	// parameters, damage as a multiple of the monster's level damage) and the waits are its animations' strike frames.
	public abstract class BossSkill : MonsterAffixSkill
	{
		// True until the animations end; the boss neither walks nor picks another power before that.
		public bool Casting { get; private set; }

		public sealed override IEnumerable<TickTimer> Main()
		{
			Casting = true;
			foreach (var timer in Cast())
				yield return timer;
			Casting = false;
		}

		protected abstract IEnumerable<TickTimer> Cast();

		// Whether the boss may pick this power now, against this target.
		public virtual bool CanCast(Actor user, Actor target) => true;

		// Cast() plays the animations: most of these powers are an intro, a loop and an outro.
		public override AnimationSno GetActionAnimationSNO() => AnimationSno._NONE;
		public override float GetContactDelay() => 0f;

		protected static float HealthLeft(Actor user) =>
			user.Attributes[GameAttributes.Hitpoints_Cur] / Math.Max(1f, user.Attributes[GameAttributes.Hitpoints_Max_Total]);

		// Distance from edge to edge.
		protected static float Gap(Actor user, Actor target) => target == null
			? float.MaxValue
			: PowerMath.Distance2D(user.Position, target.Position) - user.HitRadius - target.HitRadius;

		protected bool Gone => User.World != World || User.Dead;

		protected TickTimer Animate(int tag, int ticks)
		{
			if (User.AnimationSet != null && User.AnimationSet.Animations.TryGetValue(tag, out var animation) && animation != AnimationSno._NONE)
				User.PlayActionAnimation(animation, 1f, ticks);
			return WaitTicks(ticks);
		}

		// The power's target while it can be fought, else the hero nearest to the boss.
		protected Actor Prey => Target != null && Target.World == World && !Target.Dead ? Target : NearestHero(User.Position);

		protected Vector3D Aim => new(Prey?.Position ?? TargetPosition ?? User.Position);

		protected Player NearestHero(Vector3D from) => World.Players.Values
			.Where(player => player.World == World && !player.Dead && PowerMath.Distance2D(player.Position, from) <= 90f)
			.MinBy(player => PowerMath.Distance2D(player.Position, from));

		protected Vector3D Ahead(float degrees, float distance) => Ahead(User.Position, Aim, degrees, distance);

		protected static Vector3D Ahead(Vector3D from, Vector3D to, float degrees, float distance)
		{
			var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X) + degrees * PowerMath.DegreesToRadians;
			return new Vector3D(from.X + MathF.Cos(angle) * distance, from.Y + MathF.Sin(angle) * distance, from.Z);
		}

		protected TargetList Within(Vector3D center, float radius) =>
			Only(GetEnemiesInRadius(center, radius), actor => PowerMath.Distance2D(center, actor.Position) - actor.HitRadius <= radius);

		protected static TargetList Only(TargetList targets, Func<Actor, bool> reached)
		{
			targets.Actors.RemoveAll(actor => !reached(actor));
			return targets;
		}

		protected void Strike(TargetList targets, float levelDamage, DamageType type, Action<HitPayload> onHit = null)
		{
			if (targets.Actors.Count == 0) return;
			var attack = new AttackPayload(this) { Targets = targets };
			attack.AddWeaponDamage(LevelDamage(User, levelDamage), type);
			if (onHit != null) attack.OnHit = onHit;
			attack.Apply();
		}

		protected void Strike(Actor target, float levelDamage, DamageType type, Action<HitPayload> onHit = null) =>
			Strike(new TargetList { Actors = { target } }, levelDamage, type, onHit);

		// A monster's weapon is its level damage times its own multiplier, which the power data leaves out.
		internal static float LevelDamage(Actor user, float levelDamage) => user is Monster monster ? levelDamage / monster.DmgMultiplier : levelDamage;

		// Something that stays on the ground and acts at each interval, for as long as its boss lives.
		protected EffectActor Hazard(ActorSno sno, Vector3D at, float seconds, float interval, Action<EffectActor> tick, float angle = 0f)
		{
			var hazard = SpawnEffect(sno, at, angle, WaitSeconds(seconds));
			hazard.UpdateDelay = interval;
			hazard.OnUpdate = () =>
			{
				if (Gone) hazard.Destroy();
				else tick(hazard);
			};
			return hazard;
		}

		// A warning on the ground, then what it warns of.
		protected EffectActor Warn(ActorSno sno, Vector3D at, float seconds, Action land, float angle = 0f)
		{
			var warning = Hazard(sno, at, seconds, 0f, _ => { }, angle);
			warning.OnTimeout = () =>
			{
				if (!Gone) land();
			};
			return warning;
		}

		protected void Burst(int effectGroup, Vector3D at) => SpawnProxy(at, WaitSeconds(3f)).PlayEffectGroup(effectGroup);

		protected void Pull(EffectActor hazard, float unitsPerTick, float interval)
		{
			var hero = NearestHero(hazard.Position);
			if (hero == null) return;
			var distance = PowerMath.Distance2D(hazard.Position, hero.Position);
			if (distance < 1f) return;
			TranslateEffect(hazard, PowerMath.TranslateDirection2D(hazard.Position, hero.Position, hazard.Position, Math.Min(distance, unitsPerTick * interval * 60f)), unitsPerTick);
		}

		// Projectile.Launch flies at three quarters of the speed it is given.
		protected static float FlightSeconds(float distance, float speed) => distance / (speed * 0.75f * 60f);

		protected Projectile Shoot(ActorSno sno, Vector3D from, Vector3D to, float speed, Action<Projectile, Actor> onHit, float range = 60f)
		{
			var projectile = new Projectile(this, sno, from) { Timeout = WaitSeconds(FlightSeconds(range, speed)) };
			if (onHit != null) projectile.OnCollision = hit => onHit(projectile, hit);
			projectile.OnUpdate = () =>
			{
				if (projectile.World != null && Gone) projectile.Destroy();
			};
			projectile.Launch(PowerMath.TranslateDirection2D(from, to, from, range), speed);
			return projectile;
		}

		// As far towards a point as the floor goes.
		protected Vector3D RunTo(Vector3D to, float distance)
		{
			var end = new Vector3D(User.Position);
			for (var step = 2f; step <= distance; step += 2f)
			{
				var next = PowerMath.TranslateDirection2D(User.Position, to, User.Position, step);
				if (!World.CheckLocationForFlag(next, NavCellFlags.AllowWalk)) break;
				next.Z = World.GetZForLocation(next, end.Z);
				end = next;
			}
			return end;
		}

		protected BossMove Move(BossMove move)
		{
			AddBuff(User, move);
			return move;
		}
	}

	// Carries a boss through a charge or a leap. It outlives the power, so a boss stunned in the air still comes down.
	public class BossMove : Buff
	{
		private readonly Vector3D _to;
		private readonly float _speed, _height, _gravity;
		private readonly int _animationTag;
		private ActorMover _mover;

		public bool Done { get; private set; }

		private BossMove(Vector3D to, int animationTag, float speed, float height, float gravity)
		{
			_to = to;
			_animationTag = animationTag;
			_speed = speed;
			_height = height;
			_gravity = gravity;
		}

		public static BossMove Charge(Vector3D to, int animationTag, float speed) => new(to, animationTag, speed, 0f, 0f);
		public static BossMove Leap(Vector3D to, int animationTag, float height, float gravity) => new(to, animationTag, 0f, height, gravity);

		public override bool Apply()
		{
			_mover = new ActorMover(Target);
			if (_speed > 0f)
				_mover.Move(_to, _speed, new ACDTranslateNormalMessage { SnapFacing = true, AnimationTag = _animationTag });
			else
				_mover.MoveArc(_to, _height, _gravity, new ACDTranslateArcMessage
				{
					Field3 = 0x2006,
					FlyingAnimationTagID = _animationTag,
					LandingAnimationTagID = -1,
					PowerSNO = -1,
				});
			return true;
		}

		public override bool Update()
		{
			if (Target.World == null || Target.Dead) return Done = true;
			if (_speed > 0f && (Target.Attributes[GameAttributes.Stunned] || Target.Attributes[GameAttributes.Frozen]))
			{
				Target.Snap(Target.Position);
				return Done = true;
			}
			return Done = _mover.Update();
		}

		public override void Remove() => Done = true;
	}
}
