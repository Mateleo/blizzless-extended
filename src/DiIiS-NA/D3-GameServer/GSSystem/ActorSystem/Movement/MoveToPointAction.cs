using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class MoveToPointAction : ActorAction
	{
		public Vector3D Heading { get; private set; }

		// Where the walk ends up: Heading is only its next corner.
		public Vector3D Goal { get; init; }

		public SteppedRelativeTickTimer Timer;

		public MoveToPointAction(Actor owner, Vector3D heading)
			: base(owner)
		{
			Heading = heading;
			Goal = heading;
		}

		public override void Start(int tickCounter)
		{
			var distance = MovementHelpers.GetDistance(Owner.Position, Heading);
			var facingAngle = MovementHelpers.GetFacingAngle(Owner, Heading);
			if (Owner is Minion { QuestFollower: true } && Owner.WalkSpeed > 0)
			{
				var from = Owner.Position;
				// The whole way counts, not the next corner: else an escort strolls through every winding corridor.
				var remaining = MovementHelpers.GetDistance(Owner.Position, Goal);
				var speed = Owner.WalkSpeed * (remaining > Minion.EscortLeash ? 3f : remaining > 20f ? 2f : 1f);
				// Replan after one client-safe leg, keeping Heading for the brain's stale-goal check.
				Vector3D At(float t) => new(from.X + (Heading.X - from.X) * t,
					from.Y + (Heading.Y - from.Y) * t, from.Z + (Heading.Z - from.Z) * t);
				var leg = System.Math.Min(distance, SceneScript.MaxClientStep);
				var end = distance > leg ? leg / distance : 1f;
				var duration = System.Math.Max(1, (int)System.Math.Ceiling(leg / speed));
				Owner.Move(At(end), facingAngle, speed);
				Timer = new SteppedRelativeTickTimer(Owner.World.Game, 6, duration, tick =>
				{
					var fraction = System.Math.Clamp((tick - tickCounter) / (float)duration, 0f, 1f);
					Owner.Position = At(end * fraction);
				}, _ => { Owner.Position = At(end); Done = true; });
				Started = true;
				return;
			}
			Owner.Move(Heading, facingAngle);

			Timer = new SteppedRelativeTickTimer(Owner.World.Game, 6, (int)(distance / Owner.WalkSpeed),
			(tick) =>
			{
				Owner.Position = MovementHelpers.GetMovementPosition(Owner.Position, Owner.WalkSpeed, facingAngle, 12);
			},
			(tick) =>
			{
				Owner.Position = Heading;
				Done = true;
			});

			Started = true;
		}

		public override void Update(int tickCounter)
		{
			Timer.Update(tickCounter);
		}

		public override void Cancel(int tickCounter)
		{
			Done = true;
		}
	}
}
