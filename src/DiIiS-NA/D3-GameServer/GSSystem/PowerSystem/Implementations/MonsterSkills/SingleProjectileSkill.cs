using System;
using System.Collections.Generic;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Monsters;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations.MonsterSkills
{
	public abstract class SingleProjectileSkill : ActionTimedSkill
	{
		protected Projectile projectile;
		private float _speed;

		// Above the user's feet: a bow, a hand or a mouth.
		private const float WeaponHeight = 5f;

		protected void SetProjectile(PowerContext context, ActorSno actorSNO, Vector3D position, float speed = 1f, Action<Actor> OnCollision = null, float height = WeaponHeight)
		{
			if (User is Monster monster)
				if (monster.World.WorldSNO.Id is 1)
						position.Z = monster.Position.Z;
			projectile = new(context, actorSNO, position)
			{
				OnCollision = OnCollision
			};
			projectile.Position.Z += height;
			_speed = speed;
		}

		protected IEnumerable<TickTimer> Launch()
		{
			projectile.Launch(new Vector3D(Target.Position.X, Target.Position.Y, Target.Position.Z + 5f), _speed);
			yield break;
		}
	}

	[ImplementsPowerSNO(30334)]
	public class MonsterRangedProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			var projectileId = ActorSno._d3arrow;

			switch (User.SNO)
			{
				case ActorSno._fleshpitflyer_b: projectileId = ActorSno._skeletonmage_poison_projectile; break;
				case ActorSno._demonflyer_c_bomber: projectileId = ActorSno._demonflyer_bomb_projectile; break;
			}
			// The guards on New Tristram's towers shoot burning arrows, the ones on the ground plain ones. No data names the
			// burning one: of all the arrows with fire this one looks like the retail video's (#436).
			var burning = User.SNO is ActorSno._tristramgateguardr or ActorSno._tristramgateguardr_event;
			if (burning) projectileId = ActorSno._ranger_bombarrow;
			SetProjectile(this, projectileId, User.Position, 1f, (hit) =>
			{
				WeaponDamage(hit, 1.00f, burning ? DamageType.Fire : DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30599)]
	public class WeaponRangedProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._d3arrow, User.Position, 1f, (hit) =>
			{
				WeaponDamage(hit, 1.00f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(466879)]
	public class Necro_Revive_skeletonMage_Projectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._p6_necro_skeletonmage_f_archer_projectile, User.Position, 1f, (hit) =>
			{
				WeaponDamage(hit, ScriptFormula(0), DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30474)]
	public class ShieldSkeletonMeleeInstant : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			WeaponDamage(GetBestMeleeEnemy(), 1.50f, DamageType.Physical);
			yield break;
		}
	}

	[ImplementsPowerSNO(30258)]
	public class GraveRobberProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._graverobber_knife, User.Position, 1f, (hit) =>
			{
				WeaponDamage(hit, 1.00f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30503)]
	public class SkeletonSummonerProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonsummoner_projectile, User.Position, 0.9f, (hit) =>
			{
				hit.PlayEffectGroup(19052);
				ContactDamage(hit, DamageType.Arcane, 1.00f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(99077)]
	public class ShamanIceBallProjectile : SingleProjectileSkill
	{
		// The data names none, and without one the ball never left its caster. The speed is that of his lightning bolt.
		private const float Speed = 0.8f;

		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._goatwarrior_shaman_projectile, User.Position, Speed, (hit) =>
			{
				hit.PlayEffectGroup(99355);
				ContactDamage(hit, DamageType.Cold, 1.5f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(77342)]
	public class ShamanLightningProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonmage_lightning_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Lightning, 1f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	// Goatman spearmen, and the fallen shamans with their fireballs.
	[ImplementsPowerSNO(30252)]
	public class GoatmanRangedProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			var fireball = User is FallenShaman;
			SetProjectile(this, fireball ? ActorSno._fallenshaman_fireball_projectile : ActorSno._goatwarrior_piece_spear, User.Position, fireball ? 0.5f : 1f, (hit) =>
			{
				WeaponDamage(hit, 1f, fireball ? DamageType.Fire : DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(130798)]
	public class DemonFlyerProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._demonflyer_fireball_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Fire, 1f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(120874)]
	public class SuccubusProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._succubus_bloodstar_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				if (User is Minion) WeaponDamage(hit, 1f, DamageType.Physical);
				else Damage(hit, ScriptFormula(0), ScriptFormula(1), DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30449)]
	public class SandWaspProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._sandwasp_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Poison, 1.2f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(135412)]
	public class HoodedNightmareLightningOfUnlife : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._hoodednightmare_lighting_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				WeaponDamage(hit, 1f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(159004)]
	public class GoatMutantRangedProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._goatmutant_ranged_spear, User.Position, 1f, (hit) =>
			{
				WeaponDamage(hit, 1f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(157947)]
	public class GoatMutantShamanBlast : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._goatmutant_shaman_blast_projectile, User.Position, 0.5f, (hit) =>
			{
				WeaponDamage(hit, 1f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30570)]
	public class TriuneSummonerProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._triunesummoner_fireball_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Fire, 1f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30500)]
	public class SkeletonMageLightningpierce : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonmage_lightning_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Lightning, 1f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30497)]
	public class SkeletonMageColdprojectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonmage_cold_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Cold, 0.5f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30499)]
	public class SkeletonMageFireprojectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			var proj = ActorSno._skeletonmage_fire_projectile;
			// The Necromancer's Skeleton Archer borrows this power.
			if (User is Minion { SNO: ActorSno._p6_necro_skeletonmage_f_archer, Master: { } hero })
			{
				SetProjectile(this, ActorSno._p6_necro_skeletonmage_f_archer_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
				{
					WeaponDamage(hit, 1f, DamageType.Cold);
					World.BuffManager.AddBuff(hero, hero, new SummonSkeletalMage.ArcherHaste());
					projectile.Destroy();
				});
				return Launch();
			}
			SetProjectile(this, proj, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Fire, 1.1f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30502)]
	public class SkeletonMagePoisonpierce : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonmage_poison_projectile, User.Position, EvalTag(PowerKeys.ProjectileSpeed), (hit) =>
			{
				ContactDamage(hit, DamageType.Poison, 1.5f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30509)]
	public class SnakemanCasterElectricBurst : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._skeletonmage_lightning_projectile, User.Position, 0.7f, (hit) =>
			{
				ContactDamage(hit, DamageType.Lightning, 0.5f);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(129661)]
	public class TurretAttackProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._dh_sentry_arrow, User.Position, 0.5f, (hit) =>
			{
				WeaponDamage(hit, ScriptFormula(1), DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30001)]
	public class RunAway : ActionTimedSkill
	{
		public override IEnumerable<TickTimer> Main()
		{

			yield break;
		}

		[ImplementsPowerBuff(0)]
		class MoverBuff : PowerBuff
		{
			private Vector3D _destination;
			private ActorMover _mover;

			public MoverBuff(Vector3D destination)
			{
				_destination = destination;
			}

			public override bool Apply()
			{
				if (!base.Apply())
					return false;

				int aniTag;
				if (User.AnimationSet == null)
					aniTag = -1;
				else if (User.AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk))
					aniTag = User.AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk);
				else if (User.AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run))
					aniTag = User.AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run);
				else
					aniTag = -1;

				User.TranslateFacing(_destination, true);
				_mover = new ActorMover(User);
				_mover.Move(_destination, User.WalkSpeed, new ACDTranslateNormalMessage
				{
					SnapFacing = true,
					AnimationTag = aniTag,
				});

				Timeout = _mover.ArrivalTime;

				User.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				User.Attributes.BroadcastChangedIfRevealed();
			}

			public override bool Update()
			{
				_mover.Update();

				if (base.Update())
					return true;
				return false;
			}
		}
	}

	[ImplementsPowerSNO(105371)]
	public class TreasureGoblinEscape : ActionTimedSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			if (User.Attributes[GameAttributes.Hitpoints_Cur] < User.Attributes[GameAttributes.Hitpoints_Max_Total])
			{
				for (int i = 0; i < 4; i++)
				{
					var _destination = RandomDirection(User.Position, 20f, 30f);
					var moveBuff = new MoverBuff(MovementHelpers.GetCorrectPosition(User.Position, _destination, User.World));
					AddBuff(User, moveBuff);
					yield return moveBuff.Timeout;
				}
			}
			else
				yield return WaitSeconds(1f);

			yield break;
		}

		[ImplementsPowerBuff(0)]
		class MoverBuff : PowerBuff
		{
			private Vector3D _destination;
			private ActorMover _mover;

			public MoverBuff(Vector3D destination)
			{
				_destination = destination;
			}

			public override bool Apply()
			{
				if (!base.Apply())
					return false;

				int aniTag;
				if (User.AnimationSet == null)
					aniTag = -1;
				else if (User.AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run))
					aniTag = User.AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run);
				else
					aniTag = -1;

				User.TranslateFacing(_destination, true);
				_mover = new ActorMover(User);
				_mover.Move(_destination, 0.7f, new ACDTranslateNormalMessage
				{
					SnapFacing = true,
					AnimationTag = aniTag,
				});

				Timeout = _mover.ArrivalTime;

				User.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				User.Attributes.BroadcastChangedIfRevealed();
			}

			public override bool Update()
			{
				_mover.Update();

				if (base.Update())
					return true;
				return false;
			}
		}
	}

	[ImplementsPowerSNO(1729)]
	public class Wander : ActionTimedSkill
	{
		public override IEnumerable<TickTimer> Main()
		{

			var _destination = RandomDirection(User.Position, 10f, 20f);
			var moveBuff = new MoverBuff(MovementHelpers.GetCorrectPosition(User.Position, _destination, User.World));
			AddBuff(User, moveBuff);
			yield return moveBuff.Timeout;

			yield break;
		}

		[ImplementsPowerBuff(0)]
		class MoverBuff : PowerBuff
		{
			private Vector3D _destination;
			private ActorMover _mover;

			public MoverBuff(Vector3D destination)
			{
				_destination = destination;
			}

			public override bool Apply()
			{
				if (!base.Apply())
					return false;

				int aniTag;
				if (User.AnimationSet == null)
					aniTag = -1;
				else if (User.AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk))
					aniTag = User.AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk);
				else if (User.AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run))
					aniTag = User.AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run);
				else
					aniTag = -1;

				User.TranslateFacing(_destination, true);
				_mover = new ActorMover(User);
				_mover.Move(_destination, User.WalkSpeed, new ACDTranslateNormalMessage
				{
					SnapFacing = true,
					AnimationTag = aniTag,
				});

				Timeout = _mover.ArrivalTime;

				User.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				User.Attributes.BroadcastChangedIfRevealed();
			}

			public override bool Update()
			{
				_mover.Update();

				if (base.Update())
					return true;
				return false;
			}
		}
	}

	[ImplementsPowerSNO(152540)]
	public class UniqueMonsterGenericProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._x1_unique_monster_generic_projectile_physical, User.Position, 0.5f, (hit) =>
			{
				hit.PlayEffectGroup(159158);
				WeaponDamage(hit, 2.00f, DamageType.Arcane);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(107729)]
	public class QuillDemonProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._quilldemonhorn_projectile, User.Position, 1f, (hit) =>
			{
				ContactDamage(hit, DamageType.Physical, 1.00f);
				projectile.Destroy();
			}, height: 2f + (float)Rand.NextDouble() * 4);
			return Launch();
		}
	}

	[ImplementsPowerSNO(110518)]
	public class WretchedMotherProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._zombie_female_barfball_projectile, User.Position, 1.00f, (hit) =>
			{
				hit.PlayEffectGroup(142812);
				WeaponDamage(hit, 1.00f, DamageType.Poison);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(99902)]
	public class ScoundrelRangedProjectile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._dh_bonearrow_projectile, User.Position, 1.00f, (hit) =>
			{
				WeaponDamage(hit, 1.00f, DamageType.Physical);
				projectile.Destroy();
			});
			return Launch();
		}
	}

	[ImplementsPowerSNO(30273)]
	public class EnchantressMagicMissile : SingleProjectileSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			SetProjectile(this, ActorSno._g_magicprojectile, User.Position, 1.00f, (hit) =>
			{
				WeaponDamage(hit, 1.00f, DamageType.Arcane);
				projectile.Destroy();
			});
			return Launch();
		}
	}
}
