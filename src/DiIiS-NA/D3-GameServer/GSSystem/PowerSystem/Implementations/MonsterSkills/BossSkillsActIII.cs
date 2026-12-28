using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	#region Siegebreaker
	[ImplementsPowerSNO(30492)]
	public class SiegebreakerStomp : BossSkill
	{
		private const float Radius = 22f;

		public override float CooldownTime => 10f;
		public override bool CanCast(Actor user, Actor target) => Gap(user, target) + user.HitRadius <= Radius;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69808, 240);
			yield return WaitTicks(136);
			Strike(Within(User.Position, Radius), 3f, DamageType.Physical);
			yield return WaitTicks(104);
		}
	}

	[ImplementsPowerSNO(30490)]
	public class SiegebreakerMiniCharge : BossSkill
	{
		private const float Radius = 20f, Arc = 170f;

		public override float CooldownTime => 8f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69920, 152);
			var last = 0;
			foreach (var strike in new[] { 34, 72, 112 })
			{
				User.TranslateFacing(Aim, false);
				var gap = Gap(User, Prey);
				if (gap is > 4f and < 90f) Move(BossMove.Charge(RunTo(Aim, Math.Min(gap - 2f, 10f)), 69920, 0.3f));
				yield return WaitTicks(strike - last);
				last = strike;
				Strike(GetEnemiesInArcDirection(User.Position, Aim, Radius, Arc), 1f, DamageType.Physical);
			}
			yield return WaitTicks(152 - last);
		}
	}

	[ImplementsPowerSNO(30487)]
	public class SiegebreakerGrab : BossSkill
	{
		private const float Reach = 5f;

		public override float CooldownTime => 14f;
		public override bool CanCast(Actor user, Actor target) => Gap(user, target) <= Reach;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69952, 60);
			yield return WaitTicks(40);
			var prey = Prey;
			if (Gap(User, prey) > Reach)
			{
				yield return WaitTicks(20);
				yield break;
			}
			AddBuff(prey, new DebuffStunned(WaitTicks(236)));
			yield return WaitTicks(20);
			Animate(90112, 294);
			yield return WaitTicks(216);
			// Another hero may have left with the prey, or the prey may have used a portal.
			if (prey.World == World && !prey.Dead && Gap(User, prey) <= Reach * 2f)
				Strike(prey, 5f, DamageType.Physical, hit => Knockback(hit.Target, 35f, 4f, -0.1f));
			yield return WaitTicks(78);
		}
	}

	[ImplementsPowerSNO(182586)]
	public class SiegebreakerCharge : BossSkill
	{
		private const float Radius = 10f, Speed = 1f;

		public override float CooldownTime => 12f;
		public override bool CanCast(Actor user, Actor target) => Gap(user, target) > 12f;

		protected override IEnumerable<TickTimer> Cast()
		{
			yield return Animate(94209, 60);
			User.TranslateFacing(Aim, true);
			var charge = Move(BossMove.Charge(RunTo(Aim, 60f), 94208, Speed));
			var trampled = new HashSet<Actor>();
			while (!charge.Done)
			{
				Strike(Only(Within(User.Position, Radius), trampled.Add), 3f, DamageType.Physical, hit => Knockback(hit.Target, 35f, 4f, -0.1f));
				yield return WaitTicks(3);
			}
			yield return Animate(94210, 44);
		}
	}
	#endregion

	#region Cydaea
	[ImplementsPowerSNO(136790)]
	public class CydaeaPainBolts : BossSkill
	{
		protected virtual int MinBolts => 3;
		protected virtual int MaxBolts => 6;
		protected virtual float BoltDamage => 0.5f;

		public override float CooldownTime => 4f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69936, 92);
			yield return WaitTicks(60);
			var bolts = Rand.Next(MinBolts, MaxBolts + 1);
			for (var i = 0; i < bolts; i++)
			{
				var spread = i == 0 ? 0f : (float)Rand.NextDouble() * 120f - 60f;
				Shoot(ActorSno._mistressofpain_painbolt_projectile, User.Position, Ahead(spread, 10f), 1f, (bolt, hit) =>
				{
					hit.PlayEffectGroup(182419);
					Strike(hit, BoltDamage, DamageType.Poison);
					bolt.Destroy();
				});
			}
			yield return WaitTicks(32);
		}
	}

	[ImplementsPowerSNO(369693)]
	public class CydaeaRiftPainBolts : CydaeaPainBolts
	{
		protected override int MinBolts => 6;
		protected override int MaxBolts => 8;
		protected override float BoltDamage => 2f;
	}

	[ImplementsPowerSNO(136722)]
	public class CydaeaWebPatch : BossSkill
	{
		public override float CooldownTime => 8f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69904, 92);
			yield return WaitTicks(48);
			Hazard(ActorSno._mistressofpain_webpatch, Aim, 30f, 0.5f, web =>
			{
				foreach (var hero in Within(web.Position, 4f).Actors)
					AddBuff(hero, new DebuffSlowed(0.5f, WaitSeconds(0.75f)));
			});
			yield return WaitTicks(44);
		}
	}

	[ImplementsPowerSNO(136958)]
	public class CydaeaSummonSpiders : BossSkill
	{
		private const int MostSpiderlings = 12;

		public override float CooldownTime => 15f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69920, 92);
			yield return WaitTicks(48);
			var nest = MonsterAffixHelpers.WalkableNear(World, Aim, 10f, 25f);
			Hazard(ActorSno._mistressofpain_spiderspawner, nest, 5f, 1f, spawner =>
			{
				if (World.GetActorsBySNO(ActorSno._mistressofpain_spiderling).Count(spider => !spider.Dead) >= MostSpiderlings) return;
				var spider = ActorFactory.Create(World, ActorSno._mistressofpain_spiderling, new TagMap());
				if (spider == null) return;
				// Cydaea's spiderlings do not split.
				if (spider is Monster { Brain: MonsterBrain brain }) brain.RemovePresetPower(30550);
				spider.HasLoot = false;
				spider.EnterWorld(MonsterAffixHelpers.WalkableNear(World, spawner.Position, 1f, 4f));
				AddBuff(spider, new SpiderlingFuse());
			});
			yield return WaitTicks(44);
		}
	}

	// A spiderling bursts on the first hero it reaches, and does not outlive Cydaea.
	[ImplementsPowerSNO(137143)]
	public class SpiderlingFuse : Buff
	{
		private const float Reach = 3f, Radius = 8f;

		public override bool Update()
		{
			var spider = Target;
			if (spider.World == null || spider.Dead) return true;
			var orphan = User.Dead || User.World != spider.World;
			if (!orphan)
			{
				var heroes = GetEnemiesInRadius(spider.Position, Radius);
				heroes.Actors.RemoveAll(hero => Gap(spider, hero) > Radius);
				if (!heroes.Actors.Any(hero => Gap(spider, hero) <= Reach)) return false;
				SpawnEffect(ActorSno._mistressofpain_spiderling_explosion, spider.Position, 0f, WaitSeconds(2f));
				WeaponDamage(heroes, BossSkill.LevelDamage(User, 1f), DamageType.Poison);
			}
			// Not here: the buffs are being walked.
			spider.World.Game.EnqueueTickAction(() =>
			{
				if (spider.World != null) spider.Destroy();
			});
			return true;
		}

		private static float Gap(Actor spider, Actor hero) =>
			PowerMath.Distance2D(spider.Position, hero.Position) - spider.HitRadius - hero.HitRadius;
	}
	#endregion

	#region Azmodan
	[ImplementsPowerSNO(122699)]
	public class AzmodanGlobe : BossSkill
	{
		public override float CooldownTime => 8f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69904, 84);
			yield return WaitTicks(26);
			const float speed = 0.28f;
			var from = new Vector3D(User.Position);
			var range = Math.Clamp(PowerMath.Distance2D(from, Aim) * 1.8f, 10f, 60f);
			var burst = false;
			void Explode(Projectile globe, Vector3D where)
			{
				if (burst || globe.World == null || Gone) return;
				burst = true;
				var at = new Vector3D(where) { Z = User.Position.Z };
				SpawnEffect(ActorSno._azmodan_orbofannihilation_groundexplode, at, 0f, WaitSeconds(2f));
				Strike(Within(at, 8f), 1f + 0.25f * PowerMath.Distance2D(from, at), DamageType.Fire);
				globe.Destroy();
			}
			var orb = Shoot(ActorSno._azmodan_orbofannihilation_projectile, from, Aim, speed, (globe, hit) => Explode(globe, hit.Position), range);
			orb.OnTimeout = () => Explode(orb, orb.Position);
			yield return WaitTicks(58);
		}
	}

	[ImplementsPowerSNO(122700)]
	public class AzmodanFallingCorpses : BossSkill
	{
		private const float Radius = 15.5f;

		public override float CooldownTime => 10f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69904, 84);
			yield return WaitTicks(26);
			var at = Aim;
			Warn(ActorSno._azmodan_fallingcorpses_pending, at, 1f, () =>
			{
				Burst(123484, at);
				Hazard(ActorSno._generic_proxy_normal, at, 5f, 0.5f, _ => Strike(Within(at, Radius), 0.5f, DamageType.Poison));
			});
			yield return WaitTicks(58);
		}
	}

	[ImplementsPowerSNO(129243)]
	public class AzmodanLaser : BossSkill
	{
		private const float Seconds = 7f, Interval = 0.5f, Radius = 2.5f, TrackingSpeed = 0.12f;

		public override float CooldownTime => 18f;

		protected override IEnumerable<TickTimer> Cast()
		{
			var toHero = PowerMath.Distance2D(User.Position, Aim);
			var spot = Hazard(ActorSno._azmodan_laserattack_proxy, Ahead(0f, Math.Max(0f, toHero - 10f)), Seconds, Interval, beam =>
			{
				Strike(Within(beam.Position, Radius), 2f, DamageType.Fire);
				Pull(beam, TrackingSpeed, Interval);
			});
			User.AddRopeEffect(209045, spot);
			spot.PlayEffectGroup(209063);
			for (var left = (int)(Seconds * 60f); left > 0; left -= 100)
			{
				User.TranslateFacing(Aim, false);
				yield return Animate(69920, Math.Min(left, 100));
			}
		}
	}

	[ImplementsPowerSNO(123466)]
	public class AzmodanPools : BossSkill
	{
		private const float Radius = 25f, GrowSeconds = 0.5f;

		public override float CooldownTime => 20f;
		public override bool CanCast(Actor user, Actor target) => HealthLeft(user) <= 0.35f;

		protected override IEnumerable<TickTimer> Cast()
		{
			for (var i = 0; i < 2; i++)
			{
				var grown = WaitSeconds(GrowSeconds);
				Hazard(ActorSno._azmodan_aod_lava, i == 0 ? Aim : MonsterAffixHelpers.WalkableNear(World, Aim, 20f, 40f), 10f, 0.5f, pool =>
				{
					if (grown.TimedOut) Strike(Within(pool.Position, Radius), 0.25f, DamageType.Fire);
				});
				yield return Animate(69920, 100);
			}
		}
	}

	[ImplementsPowerSNO(133744)]
	public class AzmodanMelee : BossSkill
	{
		private const float Radius = 25f;

		public override float CooldownTime => 10f;
		public override bool CanCast(Actor user, Actor target) => Gap(user, target) + user.HitRadius <= Radius;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69776, 90);
			var at = Aim;
			yield return WaitTicks(47);
			Strike(GetEnemiesInArcDirection(User.Position, at, Radius, 120f), 1f, DamageType.Physical);
			yield return WaitTicks(43);
		}
	}
	#endregion
}
