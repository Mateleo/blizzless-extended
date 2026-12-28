using DiIiS_NA.GameServer.Core.Types.Math;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class WalkStep
	{
		private readonly Actor _owner;
		private readonly Vector3D _start;
		public Vector3D End { get; }
		private readonly float _speed;
		private readonly int _startTick;
		private Vector3D _position;

		public WalkStep(Actor owner, Vector3D end, float? speed = null)
		{
			_owner = owner;
			_start = owner.Position;
			End = end;
			_speed = speed ?? owner.WalkSpeed;
			_startTick = owner.World.Game.TickCounter;
			_position = owner.Position;
		}

		public void Follow()
		{
			if (_owner.Position != _position) return;

			float distance = MovementHelpers.GetDistance(_start, End);
			float travelled = _speed * (_owner.World.Game.TickCounter - _startTick);
			if (travelled >= distance)
				_position = End;
			else
			{
				float part = travelled / distance;
				_position = new Vector3D(_start.X + (End.X - _start.X) * part,
					_start.Y + (End.Y - _start.Y) * part,
					_start.Z + (End.Z - _start.Z) * part);
			}
			_owner.Position = _position;
		}

		public void Finish()
		{
			if (_owner.Position != _position) return;
			_owner.Position = _position = End;
		}
	}
}
