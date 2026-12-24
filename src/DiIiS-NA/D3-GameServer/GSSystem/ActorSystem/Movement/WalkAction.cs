using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	// One straight walk, with the server's position kept where the client draws the actor. MoveToPointAction runs ahead of
	// it and snaps back, which an actor that judges its distance to others can't afford.
	public class WalkAction : ActorAction
	{
		public Vector3D End { get; }
		private WalkStep _step;
		private int _arrival;

		public WalkAction(Actor owner, Vector3D end) : base(owner) => End = end;

		public override void Start(int tickCounter)
		{
			Started = true;
			Owner.Move(End, MovementHelpers.GetFacingAngle(Owner, End));
			_arrival = tickCounter + (int)(MovementHelpers.GetDistance(Owner.Position, End) / Owner.WalkSpeed);
			_step = new WalkStep(Owner, End);
		}

		public override void Update(int tickCounter)
		{
			_step.Follow();
			if (tickCounter < _arrival) return;
			_step.Finish();
			Done = true;
		}

		public override void Cancel(int tickCounter)
		{
			Done = true;
			_step?.Follow();
			Owner.World.BroadcastIfRevealed(Owner.ACDWorldPositionMessage, Owner);
		}
	}
}
