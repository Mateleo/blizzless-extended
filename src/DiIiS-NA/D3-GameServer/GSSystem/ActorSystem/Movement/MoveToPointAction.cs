using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class MoveToPointAction : ActorAction
	{
		public Vector3D Heading { get; private set; }

		public SteppedRelativeTickTimer Timer;

		public MoveToPointAction(Actor owner, Vector3D heading)
			: base(owner)
		{
			Heading = heading;
		}

		public override void Start(int tickCounter)
		{
			var distance = MovementHelpers.GetDistance(Owner.Position, Heading);
			var facingAngle = MovementHelpers.GetFacingAngle(Owner, Heading);
			if (Owner is Minion { QuestFollower: true } && Owner.WalkSpeed > 0)
			{
				// Keep the simulated position on the same segment as the client.
				// The legacy action advances twelve ticks on a six-tick timer.
				var from = Owner.Position;
				// Each short leg costs an extra brain update. Reserve enough speed to
				// close a widening gap even while the owner runs in a straight line.
				var speed = Owner.WalkSpeed * (distance > 30f ? 3f : distance > 20f ? 2f : 1f);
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

			//Logger.Trace("Heading: " + this.Heading);
			//Logger.Trace("Start point: " + this.Owner.Position);

			Timer = new SteppedRelativeTickTimer(Owner.World.Game, 6, (int)(distance / Owner.WalkSpeed),
			(tick) =>
			{
				Owner.Position = MovementHelpers.GetMovementPosition(Owner.Position, Owner.WalkSpeed, facingAngle, 12);
				//Logger.Trace("Step: " + this.Owner.Position);
			},
			(tick) =>
			{
				Owner.Position = Heading;
				//Logger.Trace("Completed: " + this.Owner.Position);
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
