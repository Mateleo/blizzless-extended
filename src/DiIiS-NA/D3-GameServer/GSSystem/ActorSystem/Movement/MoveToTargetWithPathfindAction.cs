using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class MoveToTargetWithPathfindAction : ActorAction
	{
		public Actor Target { get; private set; }
		public Vector3D Heading { get; private set; }
		public float AttackRadius { get; private set; }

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

		public override void Start(int tickCounter)
		{

			if (Owner.WalkSpeed == 0)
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
			float travel = Math.Max(0f, MovementHelpers.GetDistance(Owner.Position, Target.Position) - Math.Min(contact, AttackRadius * 0.5f));
			Vector3D destPoint = PowerMath.TranslateDirection2D(Owner.Position, Target.Position, Owner.Position, Math.Min(travel, Owner.WalkSpeed * 30));
			var points = PowerMath.GenerateSpreadPositions(Owner.Position, destPoint, 30f, 6).OrderBy((pos) => MovementHelpers.GetDistance(pos, destPoint)).ToList();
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

					if (Owner == null ||
						Owner.Attributes[GameAttributes.Hitpoints_Cur] == 0 ||
						Owner.GetObjectsInRange<Player>(60f).Count == 0 ||
						MovementHelpers.GetDistance(Owner.Position, Target.Position) < AttackRadius ||
						(Owner is Monster && (Owner as Monster).Brain.CurrentAction == null)
					)
						Done = true;

					if (!Done)
					{
						Move();
					}
					else
					{
						if (Owner is Monster && Target != null)
						{
							var brain = (Owner as Monster).Brain as MonsterBrain;

							if (PrioritySkillSNO > 0)
							{
								brain.FastAttack(Target, PrioritySkillSNO);
							}
						}
					}
				}
			);

		}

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
