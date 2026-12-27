using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer.Toons;
using System;
using System.Collections.Generic;
using System.Linq;
using static DiIiS_NA.Core.MPQ.FileFormats.Scene;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
    #region Skeleton King
    [ImplementsPowerSNO(30496)]
	public class SkeletonKingSummonSkeleton : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			if (User.GetActorsInRange(80f).Count < 100)
				for (int i = 0; i < 3; i++)
				{
					var monster = ActorFactory.Create(User.World, (User as Monster).FirstSummon, new TagMap());
					if (monster == null) break;
					monster.Scale = 1.35f;
					monster.EnterWorld(RandomDirection(Target.Position, 3, 10));
					World.BuffManager.AddBuff(User, monster, new SummonedBuff());
				}
			yield break;
		}
	}

	[ImplementsPowerSNO(30504)]
	public class SkeletonKingCleave : Skill
	{
		public override IEnumerable<TickTimer> Main()
		{
			WeaponDamage(GetBestMeleeEnemy(11f), 1.0f, DamageType.Physical);
			AttackPayload attack = new AttackPayload(this);
			attack.Targets = GetEnemiesInArcDirection(User.Position, TargetPosition, 10f, 120f);
			attack.AddWeaponDamage(1.0f, DamageType.Physical);
			attack.Apply();
			yield break;
		}
	}

	[ImplementsPowerSNO(73824)]
	public class SkeletonKingWhirlwind : Skill
	{
		public override IEnumerable<TickTimer> Main()
		{

			AddBuff(User, new WhirlwindEffect());
			yield break;
		}

		[ImplementsPowerBuff(0)]
		public class WhirlwindEffect : PowerBuff
		{
			private TickTimer _damageTimer;
			private TickTimer _AnimTimer;

			public override void Init()
			{
				Timeout = WaitSeconds(7f);
				User.PlayAnimation(5, AnimationSno.skeletonking_whirlwind_start);
			}

			public override bool Apply()
			{
				if (!base.Apply())
					return false;
				User.Attributes[GameAttributes.Running_Rate] = User.Attributes[GameAttributes.Running_Rate] * EvalTag(PowerKeys.WalkingSpeedMultiplier);
				User.Attributes.BroadcastChangedIfRevealed();
				return true;
			}

			public override void Remove()
			{
				base.Remove();
				User.PlayActionAnimation(AnimationSno.skeletonking_whirlwind_end);
				User.Attributes[GameAttributes.Running_Rate] = User.Attributes[GameAttributes.Running_Rate] / EvalTag(PowerKeys.WalkingSpeedMultiplier);
				User.Attributes.BroadcastChangedIfRevealed();
			}

			public override bool Update()
			{
				if (base.Update())
					return true;
				if (_AnimTimer == null || _AnimTimer.TimedOut)
				{
					_AnimTimer = WaitSeconds(4f);
					User.PlayActionAnimation(AnimationSno.skeletonking_whirlwind_loop_fx);
				}

				if (_damageTimer == null || _damageTimer.TimedOut)
				{
					_damageTimer = WaitSeconds(0.25f);
					AttackPayload attack = new AttackPayload(this);
					attack.Targets = GetEnemiesInRadius(User.Position, 10f);
					attack.AddWeaponDamage(1.75f, DamageType.Physical);
					attack.OnHit = (hitPayload) =>
					{

					};
					attack.Apply();
				}

				return false;
			}
		}
	}

	[ImplementsPowerSNO(79334)]
	public class SkeletonKingTeleport : MonsterAffixSkill
	{
		public new float CooldownTime = 8f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null)
			{
				User.PlayEffectGroup(170232);
				User.Teleport(RandomDirection(Target.Position, 8f, 15f));
				User.Unstuck();
				User.PlayEffectGroup(170232);
			}
			yield break;
		}
	}
    #endregion
    #region Butcher
    [ImplementsPowerSNO(83008)]
	public class ButcherHook : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			var projectile = new Projectile(this, ActorSno._butcher_hook, User.Position);
			projectile.Scale = 3f;
			projectile.Timeout = WaitSeconds(0.5f);
			projectile.OnCollision = (hit) =>
			{
				_setupReturnProjectile(hit.Position);

				AttackPayload attack = new AttackPayload(this);
				attack.SetSingleTarget(hit);
				attack.AddWeaponDamage(0.5f, DamageType.Physical);
				attack.OnHit = (hitPayload) =>
				{
					Knockback(hitPayload.Target, -25f, ScriptFormula(3), ScriptFormula(4));
				};
				attack.Apply();

				projectile.Destroy();
			};
			projectile.OnTimeout = () =>
			{
				_setupReturnProjectile(projectile.Position);
			};

			projectile.Launch(TargetPosition, ScriptFormula(8));
			User.AddRopeEffect(79402, projectile);
			yield break;
		}

		private void _setupReturnProjectile(Vector3D spawnPosition)
		{
			Vector3D inFrontOfUser = PowerMath.TranslateDirection2D(User.Position, spawnPosition, User.Position, 5f);

			var return_proj = new Projectile(this, ActorSno._butcher_hook, new Vector3D(spawnPosition.X, spawnPosition.Y, User.Position.Z));
			return_proj.Scale = 3f;
			return_proj.DestroyOnArrival = true;
			return_proj.LaunchArc(inFrontOfUser, 1f, -0.03f);
			User.AddRopeEffect(79402, return_proj);
		}
	}
    #endregion
    #region Maghda
    [ImplementsPowerSNO(131749)]
	public class MaghdaTeleport : Skill
	{
		public float CooldownTime = 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (Target != null)
			{
				User.PlayEffectGroup(170232);
				User.Teleport(RandomDirection(Target.Position, 10f, 30f));
				User.Unstuck();
				User.PlayEffectGroup(170232);
			}
			yield break;
		}
	}
	[ImplementsPowerSNO(131744)]
	public class MaghdaSummonBerserker : SummoningSkill
	{
		public float CooldownTime = 5f;
		public override IEnumerable<TickTimer> Main()
		{
			if (User.GetActorsInRange(80f).Count < 20)
				for (int i = 0; i < 2; i++)
				{
					var monster = ActorFactory.Create(User.World, ActorSno._triune_berserker_maghdapet, new TagMap());
					monster.Scale = 1.35f;
					monster.EnterWorld(RandomDirection(User.Position, 3, 10));
					monster.Unstuck();
					World.BuffManager.AddBuff(User, monster, new SummonedBuff());
				}
			yield break;
		}
	}
	#endregion
	#region Belial
	[ImplementsPowerSNO(96212)]
	public class Belial_LightningStrike_v2 : Skill
	{
		public float CooldownTime = 10f;

		public override IEnumerable<TickTimer> Main()
		{

			yield break;
		}
	}
	[ImplementsPowerSNO(95856)]
	public class Belial_LightningBreath : Skill
	{
		public float CooldownTime = 20f;

		public override IEnumerable<TickTimer> Main()
		{

			yield break;
		}
	}
	[ImplementsPowerSNO(63079)]
	public class Belial_Ranged_Attack : Skill
	{
		public float CooldownTime = 10f;

		public override IEnumerable<TickTimer> Main()
		{

			yield break;
		}
	}
	#endregion
	#region Gluttony
	[ImplementsPowerSNO(93676)]
	public class GluttonyGasCloud : SummoningSkill
	{
		public float CooldownTime = 10f;

		public override IEnumerable<TickTimer> Main()
		{
			var GroundSpot = SpawnProxy(User.Position);
			var cloud = SpawnEffect(ActorSno._gluttony_gascloud_proxy, User.Position, 0, WaitSeconds(30f));
			cloud.UpdateDelay = 1f;
			cloud.OnUpdate = () =>
			{
				WeaponDamage(GetEnemiesInRadius(GroundSpot.Position, 10f), 0.5f, DamageType.Poison);
			};
			yield break;
		}
	}
	[ImplementsPowerSNO(211292)]
	public class GluttonySlimeSpawn : SummoningSkill
	{
		public float CooldownTime = 10f;

		public override IEnumerable<TickTimer> Main()
		{
			if (User.GetActorsInRange(80f).Count < 20)
				for (int i = 0; i < 2; i++)
				{
					var monster = ActorFactory.Create(User.World, ActorSno._gluttony_slime, new TagMap());
					monster.Scale = 1.35f;
					monster.EnterWorld(RandomDirection(Target.Position, 3, 10));
					monster.Unstuck();
					World.BuffManager.AddBuff(User, monster, new SummonedBuff());
				}
			yield break;
		}
	}
    #endregion

    #region Diablo
    [ImplementsPowerSNO(136223)]
	public class Diablo_RingOfFire : Skill
	{
		public float CooldownTime = 5f;
		public override IEnumerable<TickTimer> Main()
		{
			var PowerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.Power][136223].Data;
			User.PlayActionAnimation(AnimationSno.diablo_ring_of_fire);
			yield return WaitSeconds(0.5f);
			var Point = SpawnEffect(ActorSno._diablo_ringoffire_damagearea, TargetPosition, 0, WaitSeconds(1.5f));
			Point.PlayEffectGroup(226351);
			yield return WaitSeconds(0.5f);
			AttackPayload attack = new AttackPayload(this);
			attack.Targets = GetEnemiesInRadius(User.Position, 25f);
			attack.AddWeaponDamage(3.5f, DamageType.Fire);
			attack.OnHit = hit =>
			{
				hit.Target.PlayEffectGroup(184544);
			};

			attack.Apply();
			yield break;
		}
	}
	// Bone prisons close one after another around the heroes. A prison closes while its bones rise: that is the warning,
	// and only whoever is still inside at its end is held.
	[ImplementsPowerSNO(136226)]
	public class Diablo_HellSpikes : BossSkill
	{
		private const float WarningSeconds = 1.05f, StandingSeconds = 12f, HoldSeconds = 3.5f, TrapRadius = 5f;
		private const float StumbleTurn = 180f, StumbleStride = 20f;
		private const int StumbleSteps = 7, OpeningTicks = 100;

		public override float CooldownTime => 15f;

		// The power data gives Diablo's powers a second level for his last phase.
		private int Level => World.SNO == WorldSno.a4dun_diablo_arena_phase3 ? 2 : 1;

		protected override IEnumerable<TickTimer> Cast()
		{
			var casting = Animate(69952, 200);
			yield return WaitTicks(10);
			var standing = new List<Vector3D>();
			for (var left = Rand.Next(5 + Level, 7 + Level); left > 0 && !Gone; left--)
			{
				var prey = standing.Count == 0 ? Prey : AnyHero();
				if (prey == null) break;
				// The first goes for the target itself, so that standing still never pays.
				var at = standing.Count == 0 ? new Vector3D(prey.Position) : Stumble(prey.Position, standing);
				standing.Add(at);
				Raise(at);
				yield return WaitSeconds(0.5f + 0.15f * Level);
			}
			yield return casting;
		}

		private Player AnyHero()
		{
			var heroes = World.Players.Values.Where(hero => hero.World == World && !hero.Dead && PowerMath.Distance2D(hero.Position, User.Position) <= 90f).ToList();
			return heroes.Count == 0 ? null : heroes[Rand.Next(heroes.Count)];
		}

		// The data's "Drunkard's Stumble": a few steps of any length, each turning any way, clear of the other prisons.
		private Vector3D Stumble(Vector3D from, List<Vector3D> standing)
		{
			for (var attempt = 0; attempt < 30; attempt++)
			{
				var at = new Vector3D(from);
				var heading = (float)Rand.NextDouble() * 360f;
				for (var steps = Rand.Next(1, StumbleSteps + 1); steps > 0; steps--)
				{
					heading += ((float)Rand.NextDouble() * 2f - 1f) * StumbleTurn;
					var stride = (float)Rand.NextDouble() * StumbleStride;
					at.X += MathF.Cos(heading * PowerMath.DegreesToRadians) * stride;
					at.Y += MathF.Sin(heading * PowerMath.DegreesToRadians) * stride;
				}
				if (!World.CheckLocationForFlag(at, NavCellFlags.AllowWalk) || Crowded(at, standing)) continue;
				at.Z = World.GetZForLocation(at, from.Z);
				return at;
			}
			// Little floor left: take what is near, touching another prison if it must.
			var near = from;
			for (var attempt = 0; attempt < 10; attempt++)
			{
				near = MonsterAffixHelpers.WalkableNear(World, from, 2f * TrapRadius, 40f);
				if (!Crowded(near, standing)) break;
			}
			return near;
		}

		private static bool Crowded(Vector3D at, List<Vector3D> standing) =>
			standing.Any(other => PowerMath.Distance2D(at, other) < 2f * TrapRadius);

		private void Raise(Vector3D at)
		{
			var closed = WaitSeconds(WarningSeconds);
			var opens = WaitSeconds(StandingSeconds);
			bool sprung = false, opening = false;
			var prison = Hazard(ActorSno._a4dun_diablo_bone_prison_untargetable, at, StandingSeconds + OpeningTicks / 60f, 0f, cage =>
			{
				if (!sprung && closed.TimedOut)
				{
					sprung = true;
					foreach (var caught in Within(at, TrapRadius).Actors.Where(actor => actor is Player or Minion or Hireling).ToList())
						if (AddBuff(caught, new RootDebuff(WaitSeconds(HoldSeconds))))
							opens = WaitSeconds(HoldSeconds);
				}
				if (opening || !opens.TimedOut) return;
				opening = true;
				cage.PlayActionAnimation(AnimationSno.a4dun_diablo_bone_prison_opening, 1f, OpeningTicks);
				cage.Timeout = WaitTicks(OpeningTicks);
			});
			prison.PlayActionAnimation(AnimationSno.a4dun_diablo_bone_prison_closing, 1f, 160);
		}

		[ImplementsPowerBuff(0)]
		public class RootDebuff : SimpleBooleanStatusDebuff
		{
			public RootDebuff(TickTimer timeout) : base(GameAttributes.IsRooted, GameAttributes.Root_Immune) => Timeout = timeout;

			// A hero's buffs go along to another world as their own; the prison does not.
			public override bool Apply() => User != Target && !Target.Attributes[GameAttributes.Immunity] && base.Apply();

			public override bool Update() => base.Update() || User.Dead || User.World != Target.World;
		}
	}

	// One clone of each hero, of the hero's class.
	[ImplementsPowerSNO(136281)]
	public class Diablo_ShadowClones : BossSkill
	{
		private const float SpawnDistance = 20f;
		private const int SpawnEffectGroup = 203539;

		// Not in the power data: the retail clip has 50 seconds from one summoning to the next.
		public override float CooldownTime => 50f;

		public override bool CanCast(Actor user, Actor target) => Unshadowed(user.World).Any();

		protected override IEnumerable<TickTimer> Cast()
		{
			var casting = Animate(69776, 80);
			yield return WaitTicks(44);
			if (Gone) yield break;
			foreach (var hero in Unshadowed(World).ToList())
			{
				var at = MonsterAffixHelpers.WalkableNear(World, hero.Position, SpawnDistance - 5f, SpawnDistance);
				if (World.SpawnMonster(CloneOf(hero.Toon.Class, hero.Toon.Gender != 0), at) is not Monster clone) continue;
				clone.HasLoot = false;
				clone.PlayEffectGroup(SpawnEffectGroup);
				AddBuff(clone, new CloneBuff(hero));
			}
			yield return casting;
		}

		public static ActorSno CloneOf(ToonClass toonClass, bool female) => toonClass switch
		{
			ToonClass.Barbarian => female ? ActorSno._diablo_shadowclone_barbarian_female : ActorSno._diablo_shadowclone_barbarian_male,
			ToonClass.Crusader => female ? ActorSno._diablo_shadowclone_crusader_female : ActorSno._diablo_shadowclone_crusader_male,
			ToonClass.DemonHunter => female ? ActorSno._diablo_shadowclone_demonhunter_female : ActorSno._diablo_shadowclone_demonhunter_male,
			ToonClass.Monk => female ? ActorSno._diablo_shadowclone_monk_female : ActorSno._diablo_shadowclone_monk_male,
			ToonClass.Necromancer => female ? ActorSno._diablo_shadowclone_necromancer_female : ActorSno._diablo_shadowclone_necromancer_male,
			ToonClass.WitchDoctor => female ? ActorSno._diablo_shadowclone_witchdoctor_female : ActorSno._diablo_shadowclone_witchdoctor_male,
			ToonClass.Wizard => female ? ActorSno._diablo_shadowclone_wizard_female : ActorSno._diablo_shadowclone_wizard_male,
			_ => ActorSno.__NONE,
		};

		private static IEnumerable<Player> Unshadowed(World world)
		{
			var shadowed = ClonesIn(world).Select(clone => clone.Hero).ToHashSet();
			return world.Players.Values.Where(hero => hero.World == world && !hero.Dead && !shadowed.Contains(hero));
		}

		private static IEnumerable<CloneBuff> ClonesIn(World world) => world.Monsters
			.Where(monster => !monster.Dead)
			.Select(monster => world.BuffManager.GetFirstBuff<CloneBuff>(monster))
			.Where(clone => clone != null);

		// A world without heroes stands still, so the clones of whoever leaves cannot wait for their own update.
		internal static void OnHeroLeft(World world, Player hero)
		{
			if (world.SNO != WorldSno.a4dun_diablo_shadowrealm_01) return;
			foreach (var clone in ClonesIn(world).Where(clone => clone.Hero == hero).ToList()) clone.Vanish();
		}

		// A clone lasts as long as the Shadow, its hero's stay and the party's try.
		private class CloneBuff : Buff
		{
			public readonly Player Hero;

			public CloneBuff(Player hero) => Hero = hero;

			public override bool Update()
			{
				if (Target.World == null || Target.Dead) return true;
				if (!User.Dead && User.World == World && Hero.World == World && World.Players.Values.Any(hero => !hero.Dead)) return false;
				Vanish();
				return true;
			}

			// Not at once: the world's buffs or actors are being walked.
			public void Vanish()
			{
				var clone = Target;
				World.Game.EnqueueTickAction(() =>
				{
					if (clone.World != null) clone.Destroy();
				});
			}
		}
	}
    #endregion

}
