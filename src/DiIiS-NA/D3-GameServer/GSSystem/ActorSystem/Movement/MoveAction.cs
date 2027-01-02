using System;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	// A brain's walk: to a place, or after an actor until within reach. The owner's Locomotor does the walking.
	public sealed class MoveAction : ActorAction
	{
		readonly Vector3D _goal;
		readonly Actor _target;
		readonly float _speed, _stopWithin;
		readonly Func<Vector3D> _goalOf;
		int _session;

		// Ends the walk early, where the client shows the actor, when it turns true.
		public Func<bool> Until { get; init; }
		// Runs once when the walk reaches its goal or Until turns true.
		public Action Arrived { get; init; }
		public float? EndFacing { get; init; }
		public WalkEnd End { get; private set; }
		public Vector3D Goal => _target == null ? _goal : Owner.Locomotor.Goal;

		public MoveAction(Actor owner, Vector3D goal, float speed = 0f, float stopWithin = 0f) : base(owner) =>
			(_goal, _speed, _stopWithin) = (goal, speed, stopWithin);

		public MoveAction(Actor owner, Actor target, float stopWithin, float speed = 0f, Func<Vector3D> goalOf = null) : base(owner) =>
			(_target, _stopWithin, _speed, _goalOf) = (target, stopWithin, speed, goalOf);

		public override void Start(int tickCounter)
		{
			Started = true;
			if (Until?.Invoke() == true) { Finish(WalkEnd.Arrived); return; }
			_session = _target != null
				? Owner.Locomotor.Chase(_target, _stopWithin, _speed, _goalOf)
				: Owner.Locomotor.Go(_goal, _speed, _stopWithin, endFacing: EndFacing);
			Check();
		}

		public override void Update(int tickCounter)
		{
			if (Done) return;
			if (Until?.Invoke() == true)
			{
				Owner.Locomotor.Stop(_session);
				Finish(WalkEnd.Arrived);
				return;
			}
			Check();
		}

		void Check()
		{
			var walker = Owner.Locomotor;
			if (walker.Session != _session) Finish(WalkEnd.Stopped);
			else if (!walker.Moving) Finish(walker.End);
		}

		void Finish(WalkEnd end)
		{
			Done = true;
			End = end;
			if (end == WalkEnd.Arrived) Arrived?.Invoke();
		}

		public override void Cancel(int tickCounter)
		{
			if (_session != 0) Owner.Locomotor.Stop(_session);
			Done = true;
			if (End == WalkEnd.None) End = WalkEnd.Stopped;
		}
	}
}
