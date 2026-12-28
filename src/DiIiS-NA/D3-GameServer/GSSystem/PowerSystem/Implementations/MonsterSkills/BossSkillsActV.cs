using System;
using System.Collections.Generic;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	#region Urzael
	public abstract class UrzaelSkill : BossSkill
	{
		// Below half his health Urzael burns, and so do the cannonballs and the ceiling.
		protected static bool Burning(Actor user) => HealthLeft(user) < 0.5f;
	}

	[ImplementsPowerSNO(340870)]
	public class UrzaelCannonball : UrzaelSkill
	{
		protected virtual ActorSno Ball => ActorSno._x1_urzael_cannonball;
		protected virtual ActorSno Impact => ActorSno._x1_urzael_cannonball_impact;

		public override float CooldownTime => 8f;
		public override bool CanCast(Actor user, Actor target) => !Burning(user);

		protected override IEnumerable<TickTimer> Cast()
		{
			yield return Animate(69809, 80);
			for (var shot = 0; shot < 3; shot++)
			{
				User.TranslateFacing(Aim, true);
				Animate(69808, 20);
				Fire(Aim);
				yield return WaitTicks(20);
			}
			yield return Animate(69810, 40);
		}

		protected virtual void Fire(Vector3D at) => Shoot(Ball, User.Position, at, 1f, (ball, hit) =>
		{
			SpawnEffect(Impact, new Vector3D(hit.Position), 0f, WaitSeconds(2f));
			Strike(hit, 6f, DamageType.Physical);
			ball.Destroy();
		});
	}

	[ImplementsPowerSNO(347799)]
	public class UrzaelBurningCannonball : UrzaelCannonball
	{
		private const float TrailLength = 45f, TrailRadius = 3f, TrailSeconds = 20f, Interval = 0.25f;

		protected override ActorSno Ball => ActorSno._x1_urzael_cannonball_burning;
		protected override ActorSno Impact => ActorSno._x1_urzael_cannonball_burning_impact;

		public override float CooldownTime => 12f;
		public override bool CanCast(Actor user, Actor target) => Burning(user);

		protected override void Fire(Vector3D at)
		{
			base.Fire(at);
			var from = new Vector3D(User.Position);
			var to = RunTo(at, TrailLength);
			if (PowerMath.Distance2D(from, to) < 1f) return;
			var reach = PowerMath.Distance2D(from, to);
			var trail = Hazard(ActorSno._generic_proxy_normal, from, TrailSeconds, Interval, _ =>
				Strike(Only(GetEnemiesInRadius(from, reach + TrailRadius), hero => MonsterAffixHelpers.DistanceToSegment2D(hero.Position, from, to) - hero.HitRadius <= TrailRadius),
					5f * Interval, DamageType.Fire));
			trail.AddRopeEffect(348119, Hazard(ActorSno._generic_proxy_normal, to, TrailSeconds, 1f, _ => { }));
		}
	}

	[ImplementsPowerSNO(346045)]
	public class UrzaelLeap : UrzaelSkill
	{
		private const float TakeOffRadius = 13f, LandingRadius = 16f, MinRange = 24f;

		public override float CooldownTime => 12f;
		public override bool CanCast(Actor user, Actor target) => target != null && PowerMath.Distance2D(user.Position, target.Position) >= MinRange;

		protected override IEnumerable<TickTimer> Cast()
		{
			var burning = Burning(User);
			yield return Animate(burning ? 69825 : 69793, 120);
			var to = MonsterAffixHelpers.WalkableNear(World, Aim, 0f, 0.5f);
			if (!World.CheckLocationForFlag(to, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk)) yield break;
			User.TranslateFacing(to, true);
			Burst(347160, to);
			Strike(Within(User.Position, TakeOffRadius), 5f, DamageType.Fire);
			var leap = Move(BossMove.Leap(to, burning ? 69824 : 69792, 10f, -0.1f));
			while (!leap.Done)
				yield return WaitTicks(1);
			Burst(346949, to);
			Strike(Within(to, LandingRadius), 16f, DamageType.Physical, hit => Knockback(hit.Target, 16f, 8f, -0.15f));
			yield return Animate(burning ? 69826 : 69794, 58);
		}
	}

	[ImplementsPowerSNO(346168)]
	public class UrzaelCeilingDebris : UrzaelSkill
	{
		protected virtual int Tag => 90240;
		protected virtual float Delay => 2.15f;
		protected virtual int Pieces => 6 + Rand.Next(2);
		// How far from the hero the first piece may fall and still reach them if they stand still.
		protected virtual float FirstSpread => 5f;

		public override float CooldownTime => 14f;
		public override bool CanCast(Actor user, Actor target) => !Burning(user);

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(Tag, 140);
			yield return WaitTicks(82);
			var pieces = Pieces;
			for (var piece = 0; piece < pieces; piece++)
			{
				var first = piece == 0;
				var at = MonsterAffixHelpers.WalkableNear(World, Aim, first ? 0f : 4f, first ? FirstSpread : 60f);
				Drop(at, (float)Rand.NextDouble() * MathF.Tau);
				yield return WaitSeconds(0.35f + (float)Rand.NextDouble() * 0.35f);
			}
		}

		protected virtual void Drop(Vector3D at, float angle) => Warn(ActorSno._x1_urzael_ceilingdebris_beam_telegraph_shadow, at, Delay, () =>
		{
			SpawnEffect(ActorSno._x1_urzael_ceilingdebris_impact_circle, at, 0f, WaitSeconds(2f));
			Strike(Within(at, 12f), 3f, DamageType.Physical);
		}, angle);
	}

	[ImplementsPowerSNO(347842)]
	public class UrzaelBurningDebris : UrzaelCeilingDebris
	{
		private const float Width = 6f, Length = 26.2f, FireSeconds = 10f, Interval = 0.25f;

		protected override int Tag => 90256;
		protected override float Delay => 2.39f;
		protected override float FirstSpread => Width / 2f;

		public override bool CanCast(Actor user, Actor target) => Burning(user);

		protected override void Drop(Vector3D at, float angle)
		{
			var along = new Vector3D(at.X + MathF.Cos(angle), at.Y + MathF.Sin(angle), at.Z);
			var end = PowerMath.TranslateDirection2D(at, along, at, Length / 2f);
			var start = PowerMath.TranslateDirection2D(at, along, at, -Length / 2f);
			TargetList Under() => Only(GetEnemiesInRadius(at, Length / 2f + Width),
				hero => MonsterAffixHelpers.DistanceToSegment2D(hero.Position, start, end) - hero.HitRadius <= Width / 2f);

			Warn(ActorSno._x1_urzael_ceilingdebris_beam_telegraph_shadow, at, Delay, () =>
			{
				SpawnEffect(ActorSno._x1_urzael_ceilingdebris_impact_beam, at, angle, WaitSeconds(2f));
				Strike(Under(), 3f, DamageType.Physical);
				Hazard(ActorSno._x1_urzael_ceilingdebris_damagingfire_wall, at, FireSeconds, Interval, _ => Strike(Under(), 5f * Interval, DamageType.Fire), angle);
			}, angle);
		}
	}

	[ImplementsPowerSNO(292061)]
	public class UrzaelFlameSweep : UrzaelSkill
	{
		private const float Seconds = 2f, Interval = 0.1f, Radius = 50f, Pie = 8f, DegreesPerSecond = -42f;

		public override float CooldownTime => 12f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69920, 250);
			yield return WaitTicks(40);
			var from = new Vector3D(User.Position);
			var middle = Ahead(0f, 10f);
			var start = World.Game.TickCounter;
			var swept = -DegreesPerSecond * Seconds / 2f;
			var first = swept;
			Hazard(ActorSno._x1_urzael_flamesweep, from, Seconds, Interval, _ =>
			{
				var now = first + DegreesPerSecond * (World.Game.TickCounter - start) / 60f;
				Strike(GetEnemiesInArcDirection(from, Ahead(from, middle, (swept + now) / 2f, 10f), Radius, Pie + MathF.Abs(now - swept)), 3.25f, DamageType.Fire);
				swept = now;
			}, MathF.Atan2(middle.Y - from.Y, middle.X - from.X));
			yield return WaitTicks(210);
		}
	}
	#endregion

	#region Adria
	[ImplementsPowerSNO(359746)]
	public class AdriaSpit : BossSkill
	{
		private const float PoolRadius = 6f, Interval = 0.25f;

		public override float CooldownTime => 5f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69920, 76);
			yield return WaitTicks(44);
			var floor = User.Position.Z;
			var spit = Shoot(ActorSno._x1_adria_spitatplayer_projectile, User.Position, Aim, 1.2f, (projectile, hit) =>
			{
				Strike(hit, 1f, DamageType.Arcane);
				Pool(hit.Position);
				projectile.Destroy();
			});
			spit.OnTimeout = () => Pool(new Vector3D(spit.Position) { Z = floor });
			yield return WaitTicks(32);
		}

		private void Pool(Vector3D at)
		{
			if (Gone) return;
			Hazard(ActorSno._x1_adria_arcanepool, new Vector3D(at), 7f, Interval, pool => Strike(Within(pool.Position, PoolRadius), 2.5f * Interval, DamageType.Arcane));
		}
	}

	[ImplementsPowerSNO(354328)]
	public class AdriaWingSweepLeft : BossSkill
	{
		private const float Radius = 20f, Pie = 120f;

		protected virtual int Tag => 69952;
		protected virtual float Offset => 40f;

		public override float CooldownTime => 8f;
		public override bool CanCast(Actor user, Actor target) => Gap(user, target) + user.HitRadius <= Radius;

		protected override IEnumerable<TickTimer> Cast()
		{
			var at = Ahead(Offset, 10f);
			Animate(Tag, 130);
			yield return WaitTicks(90);
			Strike(GetEnemiesInArcDirection(User.Position, at, Radius, Pie), 6f, DamageType.Physical);
			yield return WaitTicks(40);
		}
	}

	[ImplementsPowerSNO(354340)]
	public class AdriaWingSweepRight : AdriaWingSweepLeft
	{
		protected override int Tag => 90112;
		protected override float Offset => -40f;
	}

	[ImplementsPowerSNO(293151)]
	public class AdriaDelayedTeleport : BossSkill
	{
		private const float Radius = 15f;

		public override float CooldownTime => 15f;

		protected override IEnumerable<TickTimer> Cast()
		{
			yield return Animate(410368, 30);
			var to = MonsterAffixHelpers.WalkableNear(World, Aim, 0f, 2f);
			Warn(ActorSno._x1_adria_blood_pool, to, 1.5f, () => { });
			yield return WaitSeconds(1f);
			User.Teleport(to);
			Animate(410624, 52);
			yield return WaitTicks(8);
			Strike(Within(to, Radius), 1f, DamageType.Physical);
			yield return WaitTicks(44);
		}
	}

	[ImplementsPowerSNO(355825)]
	public class AdriaCauldronPools : BossSkill
	{
		private const float PoolRadius = 5f, PoolSeconds = 10f, Interval = 0.25f;

		public override float CooldownTime => 20f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69828, 152);
			yield return WaitTicks(20);
			var pools = 20 + Rand.Next(3);
			for (var i = 0; i < pools; i++)
			{
				var at = i == 0 ? Aim : MonsterAffixHelpers.WalkableNear(World, User.Position, 5f, 55f);
				Warn(ActorSno._x1_adria_geyser_pending, at, 1f, () =>
				{
					Strike(Within(at, PoolRadius), 1f, DamageType.Physical);
					Hazard(ActorSno._x1_adria_geyser, at, PoolSeconds, Interval, _ => Strike(Within(at, PoolRadius), 0.25f, DamageType.Physical));
				});
				yield return WaitTicks(6 + Rand.Next(4));
			}
		}
	}
	#endregion

	#region Malthael
	public abstract class MalthaelSkill : BossSkill
	{
		// The client data names his forms' powers (his own, Mephisto and Baal, Diablo) but not the health each form starts at.
		protected static int Phase(Actor user) => HealthLeft(user) switch { > 2f / 3f => 1, > 1f / 3f => 2, _ => 3 };
	}

	[ImplementsPowerSNO(325184)]
	public class MalthaelDeathFog : MalthaelSkill
	{
		private const float Seconds = 30f, Interval = 0.5f, Radius = 8.5f, Drift = 0.12f;

		public override float CooldownTime => 20f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 1;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69904, 130);
			yield return WaitTicks(60);
			Hazard(ActorSno._x1_malthael_deathfogmonster, MonsterAffixHelpers.WalkableNear(World, User.Position, 20f, 30f), Seconds, Interval, fog =>
			{
				Strike(Within(fog.Position, Radius), 1.5f * Interval, DamageType.Cold, hit => AddBuff(hit.Target, new DebuffSlowed(0.15f, WaitSeconds(0.75f))));
				Pull(fog, Drift, Interval);
			});
			yield return WaitTicks(70);
		}
	}

	[ImplementsPowerSNO(327847)]
	public class MalthaelSickleThrow : MalthaelSkill
	{
		public override float CooldownTime => 10f;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69809, 64);
			yield return WaitTicks(50);
			Shoot(ActorSno._x1_malthael_sickle, User.Position, Aim, 2f, (sickle, hit) =>
			{
				Strike(hit, 1.5f, DamageType.Physical, landed => Knockback(landed.Target, 5f, 2f, -0.05f));
				sickle.Destroy();
			});
			yield return WaitTicks(30);
			User.Teleport(MonsterAffixHelpers.WalkableNear(World, Aim, 6f, 10f));
			User.TranslateFacing(Aim, true);
			yield return Animate(69810, 50);
		}
	}

	[ImplementsPowerSNO(327766)]
	public class MalthaelDrainSoul : MalthaelSkill
	{
		private const float Seconds = 10f, Ring = 30f;

		public override float CooldownTime => 30f;

		protected override IEnumerable<TickTimer> Cast()
		{
			yield return Animate(69793, 100);
			for (var tick = 0; tick < Seconds * 60f; tick += 30)
			{
				if (tick % 60 == 0) Animate(69792, 60);
				foreach (var hero in Within(User.Position, Ring).Actors)
					AddBuff(hero, new DebuffSlowed(0.35f, WaitSeconds(0.75f)));
				var from = MonsterAffixHelpers.WalkableNear(World, User.Position, Ring - 2f, Ring);
				Shoot(ActorSno._x1_malthael_drainsoul_ghost, from, User.Position, 0.3f, (ghost, hit) =>
				{
					Strike(hit, 5f, DamageType.Physical);
					ghost.Destroy();
				}, Math.Max(2f, PowerMath.Distance2D(from, User.Position)));
				yield return WaitTicks(30);
			}
			yield return Animate(69794, 52);
		}
	}

	[ImplementsPowerSNO(325648)]
	public class MalthaelSwordShield : MalthaelSkill
	{
		private const float Radius = 14f, Seconds = 4f;

		public override float CooldownTime => 18f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 1;

		protected override IEnumerable<TickTimer> Cast()
		{
			yield return Animate(94209, 80);
			for (var tick = 0; tick < Seconds * 60f; tick += 30)
			{
				Animate(94208, 30);
				Strike(Within(User.Position, Radius), 3f, DamageType.Physical);
				var speed = User.WalkSpeed * 0.5f;
				var gap = Gap(User, Prey);
				if (speed > 0f && gap is > 2f and < 90f) Move(BossMove.Charge(RunTo(Aim, Math.Min(gap, speed * 24f)), 94208, speed));
				yield return WaitTicks(30);
			}
		}
	}

	[ImplementsPowerSNO(323604)]
	public class MalthaelSkullMissile : MalthaelSkill
	{
		public override float CooldownTime => 5f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 2;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(90496, 100);
			yield return WaitTicks(66);
			Shoot(ActorSno._x1_malthael_mephisto_skullmissile, User.Position, Aim, 1.15f, (skull, hit) =>
			{
				Strike(hit, 4f, DamageType.Cold);
				skull.Destroy();
			});
			yield return WaitTicks(34);
		}
	}

	[ImplementsPowerSNO(324846)]
	public class MalthaelHoarfrost : MalthaelSkill
	{
		private const float Speed = 0.5f, Range = 60f, Behind = 8f, Lateral = 15f, Radius = 3f;

		public override float CooldownTime => 9f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 2;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69840, 80);
			yield return WaitTicks(48);
			var from = new Vector3D(User.Position);
			var to = Ahead(0f, 10f);
			var frozen = new HashSet<Actor>();
			var wave = Shoot(ActorSno._x1_malthael_baal_hoarfrost, from, to, Speed, null, Range);
			var end = wave.OnUpdate;
			wave.OnUpdate = () =>
			{
				end();
				if (wave.World == null) return;
				if (!World.CheckLocationForFlag(wave.Position, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
				{
					wave.Destroy();
					return;
				}
				var middle = Ahead(wave.Position, Ahead(from, to, 0f, 200f), 0f, -Behind);
				var left = Ahead(middle, Ahead(from, to, 0f, 200f), 90f, Lateral);
				var right = Ahead(middle, Ahead(from, to, 0f, 200f), -90f, Lateral);
				Strike(Only(GetEnemiesInRadius(middle, Lateral + Radius), hero =>
						MonsterAffixHelpers.DistanceToSegment2D(hero.Position, left, right) - hero.HitRadius <= Radius && frozen.Add(hero)),
					1f, DamageType.Cold, hit => Knockback(hit.Target, 25f, 3f, -0.05f));
			};
			yield return WaitTicks(32);
		}
	}

	[ImplementsPowerSNO(330366)]
	public class MalthaelPoisonCloud : MalthaelSkill
	{
		private const float Seconds = 25f, Interval = 0.5f, Radius = 15f;

		public override float CooldownTime => 20f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 2;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(90512, 60);
			yield return WaitTicks(30);
			Hazard(ActorSno._x1_malthael_mephisto_poisoncloud, Aim, Seconds, Interval, cloud => Strike(Within(cloud.Position, Radius), 4f * Interval, DamageType.Poison));
			yield return WaitTicks(30);
		}
	}

	[ImplementsPowerSNO(334760)]
	public class MalthaelFireNovaLightning : MalthaelSkill
	{
		private const int Novas = 6, NovaTick = 100, SweepTick = 168, EndTick = 355, Step = 6;
		private const float DegreesPerSecond = -104f;

		public override float CooldownTime => 12f;
		public override bool CanCast(Actor user, Actor target) => Phase(user) == 3;

		protected override IEnumerable<TickTimer> Cast()
		{
			Animate(69824, EndTick);
			yield return WaitTicks(NovaTick);
			for (var i = 0; i < Novas; i++)
				Shoot(ActorSno._x1_malthael_diablo_fire_projectile, User.Position, Ahead(i * 360f / Novas, 10f), 0.7f, (fire, hit) =>
				{
					Strike(hit, 5f, DamageType.Fire);
					fire.Destroy();
				});
			yield return WaitTicks(SweepTick - NovaTick);
			var from = new Vector3D(User.Position);
			var middle = Aim;
			var struck = new HashSet<Actor>();
			const int sweep = EndTick - SweepTick - 25;
			for (var tick = 0; tick < sweep; tick += Step)
			{
				if (Prey == null) break;
				var degrees = DegreesPerSecond * (tick - sweep / 2f) / 60f;
				Shoot(ActorSno._x1_malthael_diablo_lightningbreath_projectile, from, Ahead(from, middle, degrees, 10f), 1f, (_, hit) =>
				{
					if (struck.Add(hit)) Strike(hit, 12.5f, DamageType.Lightning);
				});
				yield return WaitTicks(Step);
			}
			yield return WaitTicks(25);
		}
	}
	#endregion
}
