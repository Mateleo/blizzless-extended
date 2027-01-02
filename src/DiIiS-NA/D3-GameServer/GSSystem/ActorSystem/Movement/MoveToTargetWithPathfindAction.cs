using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class MoveToTargetWithPathfindAction : ActorAction
	{
		public Actor Target { get; private set; }
		public Vector3D Heading { get; private set; }
		public float AttackRadius { get; private set; }

		private const float NeighbourRange = 15f;
		private const float ChaseRange = 60f;

		private int _lastDelay = 0;
		private int PrioritySkillSNO = -1;

		private TickTimer Timer;
		private WalkStep _step;
		private bool Stucked = true;
		private bool Canceled = false;

		public MoveToTargetWithPathfindAction(Actor owner, Actor target, float attackRadius = 6f, int prioritySkillSNO = -1)
			: base(owner)
		{
			Target = target;
			Heading = target.Position;
			AttackRadius = attackRadius;
			PrioritySkillSNO = prioritySkillSNO;
		}

		// An ordinary monster walks after a hero within ChaseRange, or packs would stream in from off the screen. A boss, a
		// wave of the quest and a monster that was hit come from as far as they look.
		public static bool CanChase(Actor owner)
		{
			var far = owner is Boss || owner.Attributes[GameAttributes.Quest_Monster] ||
				owner is Monster { Brain: MonsterBrain { AttackedBy: not null } };
			var range = far ? Math.Max(ChaseRange, GameModsConfig.Instance.Monster.LookupRange) : ChaseRange;
			return owner.GetObjectsInRange<Player>(range).Count != 0;
		}

		public override void Start(int tickCounter)
		{
			if (Owner == null || Owner.World == null || Owner.Dead || Owner.WalkSpeed == 0 ||
				Target == null || Target.Dead || Target.World != Owner.World)
			{
				Done = true;
				return;
			}

			Started = true;
			if (!Done)
				Move();
		}

		private void Move()
		{
			Stucked = true;
			float contact = Owner.ActorData.Cylinder.Ax2 + Target.ActorData.Cylinder.Ax2;
			float travel = Math.Max(0f, MovementHelpers.GetDistance(Owner.Position, Target.Position) - StopDistance(contact, AttackRadius));
			Vector3D destPoint = PowerMath.TranslateDirection2D(Owner.Position, Target.Position, Owner.Position, Math.Min(travel, Owner.WalkSpeed * 30));
			var points = RankSteps(PowerMath.GenerateSpreadPositions(Owner.Position, destPoint, 30f, 6), Owner.Position, Target.Position, destPoint, Neighbours(MovementHelpers.GetDistance(Owner.Position, destPoint)));
			foreach (var point in points)
			{
				bool point_accessible = true;
				for (float i = 0.5f; i <= MovementHelpers.GetDistance(Owner.Position, point); i += 1f)
				{
					var point_check = PowerMath.TranslateDirection2D(Owner.Position, point, Owner.Position, i);
					if (!(Owner.World.CheckLocationForFlag(point_check, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) && !Owner.World.CheckLocationForFlag(point_check, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoNavMeshIntersected)))
					{
						point_accessible = false;
						break;
					}
				}
				if (point_accessible)
				{
					destPoint = point;
					Stucked = false;
					break;
				}
			}

			if (!Stucked && Owner.WalkSpeed > 0f)
			{
				destPoint = MovementHelpers.OnGround(Owner.World, destPoint);
				Owner.Move(destPoint, MovementHelpers.GetFacingAngle(Owner, destPoint));
				_lastDelay = (int)(MovementHelpers.GetDistance(Owner.Position, destPoint) / (Owner.WalkSpeed));
				_step = new WalkStep(Owner, destPoint);

			}
			else
			{
				_lastDelay = 60;
				_step = null;
			}

			Timer = TickTimer.WaitTicks(
				Owner.World.Game,
				_lastDelay,
				(tick) =>
				{
					if (Canceled) return;
					_step?.Finish();

					if (Owner == null || Owner.World == null || Owner.Dead ||
						Owner.Attributes[GameAttributes.Hitpoints_Cur] <= 0 ||
						Target == null || Target.Dead || Target.World != Owner.World)
					{
						Done = true;
						return;
					}

					var inRange = MovementHelpers.GetDistance(Owner.Position, Target.Position) < AttackRadius &&
						!(Owner is Monster && PrioritySkillSNO > 0 &&
							MonsterBrain.ShotIsBlocked(Owner, PowerLoader.CreateImplementationForPowerSNO(PrioritySkillSNO), Target, AttackRadius));

					if (inRange ||
						!CanChase(Owner) ||
						(Owner is Monster monster && monster.Brain.CurrentAction != this))
					{
						Done = true;
					}

					if (!Done)
					{
						Move();
					}
					else if (inRange && Owner is Monster { Brain: MonsterBrain brain } && brain.CurrentAction == this && PrioritySkillSNO > 0)
					{
						brain.FastAttack(Target, PrioritySkillSNO);
					}
				}
			);

		}

		// How close to the target's middle a chase ends: side by side, a little inside the reach. Half the reach put a big
		// monster with a short blow, such as a Savage Beast, inside the hero, who then looked mounted on it (#522).
		public static float StopDistance(float contact, float attackRadius) =>
			Math.Min(contact, Math.Max(attackRadius * 0.5f, attackRadius - 1f));

		// Where the monsters and the friendly fighters around stand or are about to stand, and how far to keep from them. A
		// big monster doesn't make way for small ones.
		private List<(Vector3D Place, float Spacing)> Neighbours(float step)
		{
			if (Owner is not Monster) return new();
			var monsters = Owner.GetObjectsInRange<Monster>(step + NeighbourRange).Where(other => other != Owner && !other.Dead && other.Visible && other.ActorData.Cylinder.Ax2 >= Owner.ActorData.Cylinder.Ax2 * 0.5f)
				.Select(other => ((other.Brain?.CurrentAction as MoveToTargetWithPathfindAction)?._step?.End ?? other.Position,
					Owner.ActorData.Cylinder.Ax2 + other.ActorData.Cylinder.Ax2));
			// Scripted allies are neither monsters nor heroes: a chase that passes their place must not end in it.
			var allies = Owner.GetObjectsInRange<Living>(step + NeighbourRange).Where(ally => ally.Visible && !ally.Hidden && ally.Brain is AggressiveNPCBrain)
				.Select(ally => ((ally.Brain.CurrentAction as WalkAction)?.End ?? ally.Position,
					Owner.ActorData.Cylinder.Ax2 + ally.ActorData.Cylinder.Ax2));
			return monsters.Concat(allies).ToList();
		}

		// The step closest to the goal that doesn't end inside another monster; in a crowd, the one that overlaps least.
		// Overlaps are rounded, so that brushing past someone isn't worth a detour. Steps away from the target come last:
		// they are only for walking around walls.
		public static List<Vector3D> RankSteps(IEnumerable<Vector3D> steps, Vector3D from, Vector3D target, Vector3D goal, IReadOnlyCollection<(Vector3D Place, float Spacing)> neighbours) =>
			steps.OrderBy(step => PowerMath.Distance2D(step, target) >= PowerMath.Distance2D(from, target))
				.ThenBy(step => neighbours.Select(other => MathF.Round(other.Spacing - PowerMath.Distance2D(other.Place, step))).Append(0f).Max())
				.ThenBy(step => MovementHelpers.GetDistance(step, goal)).ToList();

		public override void Update(int tickCounter)
		{
			_step?.Follow();
			if (Timer != null)
				Timer.Update(tickCounter);
		}

		public override void Cancel(int tickCounter)
		{
			Done = true;
			Canceled = true;
			_step?.Follow();
			Owner.World.BroadcastIfRevealed(Owner.ACDWorldPositionMessage, Owner);
		}
	}
}
