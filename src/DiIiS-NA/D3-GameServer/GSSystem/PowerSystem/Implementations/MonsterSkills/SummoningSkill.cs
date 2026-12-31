using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	public abstract class SummoningSkill : ActionTimedSkill
	{
		public Vector3D SpawnPosition { get; set; }

		protected void RandomPostion()
		{
			SpawnPosition = RandomDirection(User.Position, 5, 10);
		}

		protected void UserPostion()
		{
			SpawnPosition = User.Position;
		}

		protected void InFrontPostion()
		{
			float userFacing = (float)Math.Acos(User.RotationW) * 2f;
			SpawnPosition = new Vector3D(User.Position.X + 8 * (float)Math.Cos(userFacing),
											 User.Position.Y + 8 * (float)Math.Sin(userFacing),
											 User.Position.Z);
		}

		public void SummonMonster(ActorSno actorSNO)
		{
			if (User.GetActorsInRange(80f).Count > 100) return;
			var monster = ActorFactory.Create(User.World, actorSNO, new TagMap());
			if (monster == null) return;
			monster.Scale = 1f;
			monster.EnterWorld(SpawnPosition);
			World.BuffManager.AddBuff(User, monster, new SummonedBuff());
		}
	}

	[ImplementsPowerSNO(94734)]
	public class WretchedMotherVomit : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			InFrontPostion();
			SummonMonster((User as Monster).FirstSummon);
			yield break;
		}
	}

	[ImplementsPowerSNO(30550)]
	public class SpawnZombieCrawler : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			World.BuffManager.AddBuff(User, User, new DeathTriggerBuff());
			if ((User is Monster) && ((User as Monster).Brain is MonsterBrain))
				((User as Monster).Brain as MonsterBrain).PresetPowers.Remove(30550);
			yield break;
		}

		class DeathTriggerBuff : Buff
		{
			public DeathTriggerBuff() { }

			public override void OnPayload(Payload payload)
			{
				if (payload.Target != User || payload is not DeathPayload death || User.GetActorsInRange(80f).Count > 100) return;
				var summon = (User as Monster).FirstSummon;
				if (User.AnimationSet?.TagMapAnimDefault.ContainsKey(AnimationSetKeys.DeathInTwo) != true)
				{
					Spawn(User.World, summon, User.Position, 1.35f, null);
					return;
				}

				// The body falls in two: the crawler takes the place of the upper half once the client has let go of it (#443).
				death.DeathAnimation = (AnimationSno)User.AnimationSet.TagMapAnimDefault[AnimationSetKeys.DeathInTwo];
				var (world, scale) = (User.World, User.Scale);
				var facing = MathF.Atan2(User.RotationAxis?.Z ?? 0f, User.RotationW) * 2f;
				var torso = new Vector3D(User.Position.X + MathF.Cos(facing) * TorsoFalls * scale, User.Position.Y + MathF.Sin(facing) * TorsoFalls * scale, User.Position.Z);
				if (!MovementHelpers.IsWalkable(world, torso)) torso = User.Position;
				world.Game.Play(new SceneScript(world, () => true).Wait(TorsoComesOff).Then(() => Spawn(world, summon, MovementHelpers.OnGround(world, torso), scale, facing)));
			}

			// Zombie_male_death_02: when it changes the body's look, and how far ahead of the crawler's own hips it leaves the hips.
			const float TorsoComesOff = 48 / 60f, TorsoFalls = 4.1f;

			static void Spawn(MapSystem.World world, ActorSno summon, Vector3D place, float scale, float? facing)
			{
				var monster = ActorFactory.Create(world, summon, new TagMap());
				if (monster == null) return;
				monster.Scale = scale;
				if (facing is { } angle) monster.SetFacingRotation(angle);
				monster.EnterWorld(place);
				world.BuffManager.AddBuff(monster, monster, new SummonedBuff());
			}
		}
	}

	[ImplementsPowerSNO(30178)]
	public class CorpulentExplode : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			World.BuffManager.AddBuff(User, User, new DeathTriggerBuff());
			if ((User is Monster) && ((User as Monster).Brain is MonsterBrain))
				((User as Monster).Brain as MonsterBrain).PresetPowers.Remove(30178);
			yield break;
		}

		class DeathTriggerBuff : Buff
		{
			public DeathTriggerBuff() { }

			public override void OnPayload(Payload payload)
			{
				if (payload.Target == User && payload is DeathPayload death)
				{
					if (User.GetActorsInRange(80f).Count > 100) return;
					death.DeathAnimation = (AnimationSno)User.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Explode];
					for (int i = 0; i < 3; i++)
					{
						var monster = ActorFactory.Create(User.World, (User as Monster).FirstSummon, new TagMap());
						if (monster == null) break;
						monster.Scale = 1.35f;
						monster.EnterWorld(RandomDirection(User.Position, 1, 3));
						World.BuffManager.AddBuff(User, monster, new SummonedBuff());
					}
				}
			}
		}
	}

	[ImplementsPowerSNO(66547)]
	public class FallenLunaticSuicide : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			World.BuffManager.AddBuff(User, User, new SuicideBuff());
			if ((User is Monster) && ((User as Monster).Brain is MonsterBrain))
				((User as Monster).Brain as MonsterBrain).PresetPowers.Remove(66547);
			yield break;
		}

		class SuicideBuff : Buff
		{
			public TickTimer SuicideTimer = null;

			public SuicideBuff() { }

			public override bool Update()
			{
				if (base.Update())
					return true;

				var targets = User.GetPlayersInRange(15f);
				if (targets.Count > 0)
				{
					if (SuicideTimer == null) SuicideTimer = new SecondsTickTimer(User.World.Game, 2f);
				}
				else
				{
					SuicideTimer = null;
					return false;
				}

				if (SuicideTimer != null && SuicideTimer.TimedOut)
				{
					SuicideTimer = null;
					var dmgTargets = GetEnemiesInRadius(User.Position, 6f);
					if (User is Minion) WeaponDamage(dmgTargets, 5.0f, DamageType.Physical);
					else Damage(dmgTargets, ScriptFormula(0), ScriptFormula(1), DamageType.Physical);
					if (User.AnimationSet?.TagMapAnimDefault.ContainsKey(AnimationSetKeys.Attack) == true)
						User.PlayAnimation(11, (AnimationSno)User.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Attack]);
					WeaponDamage(User, 1000.0f, DamageType.Physical);
				}
				return false;
			}

			public override void OnPayload(Payload payload)
			{
				if (payload.Target == Target && payload is DeathPayload)
				{
					SuicideTimer = null;
				}
			}
		}
	}

	[ImplementsPowerSNO(30543)]
	public class SummonSkeleton : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			RandomPostion();
			if (User is Monster)
				SummonMonster((User as Monster).FirstSummon);
			yield break;
		}
	}

	[ImplementsPowerSNO(30800)]
	public class SummonSpores : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			RandomPostion();
			SummonMonster(ActorSno._spore);
			yield break;
		}
	}
	[ImplementsPowerSNO(117580)]
	public class SummonFleshPitFlyers : SummoningSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			UserPostion();
			SummonMonster((User as Monster).FirstSummon);
			yield break;
		}
	}
}
