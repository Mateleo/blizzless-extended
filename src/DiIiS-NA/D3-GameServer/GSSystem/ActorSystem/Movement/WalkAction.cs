using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	// A walk or run along the corners of a path, with the server's position kept where the client draws the actor.
	// MoveToPointAction runs ahead of it and snaps back, which an actor that judges its distance to others can't afford.
	public class WalkAction : ActorAction
	{
		public Vector3D End => _corners[^1];
		private readonly Vector3D[] _corners;
		private readonly float _speed;
		private int _corner;
		private WalkStep _step;
		private int _arrival;

		public WalkAction(Actor owner, params Vector3D[] corners) : this(owner, owner.WalkSpeed, corners) { }

		public WalkAction(Actor owner, float speed, params Vector3D[] corners) : base(owner) => (_speed, _corners) = (speed, corners);

		public override void Start(int tickCounter)
		{
			Started = true;
			Leg(tickCounter);
		}

		private void Leg(int tickCounter)
		{
			var to = _corners[_corner];
			Owner.Move(to, MovementHelpers.GetFacingAngle(Owner, to), _speed);
			_arrival = tickCounter + (int)(MovementHelpers.GetDistance(Owner.Position, to) / _speed);
			_step = new WalkStep(Owner, to, _speed);
		}

		public override void Update(int tickCounter)
		{
			_step.Follow();
			if (tickCounter < _arrival) return;
			_step.Finish();
			if (++_corner < _corners.Length) Leg(tickCounter);
			else Done = true;
		}

		public override void Cancel(int tickCounter)
		{
			Done = true;
			_step?.Follow();
			Owner.World.BroadcastIfRevealed(Owner.ACDWorldPositionMessage, Owner);
		}
	}
}
