using DiIiS_NA.GameServer.Core.Types.Math;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public class WalkStep
	{
		private readonly Actor _owner;
		private readonly Vector3D _start;
		private readonly Vector3D _end;
		private readonly float _speed;
		private readonly int _startTick;
		private Vector3D _position;

		public WalkStep(Actor owner, Vector3D end)
		{
			_owner = owner;
			_start = owner.Position;
			_end = end;
			_speed = owner.WalkSpeed;
			_startTick = owner.World.Game.TickCounter;
			_position = owner.Position;
		}

		public void Follow()
		{
			if (_owner.Position != _position) return;

			float distance = MovementHelpers.GetDistance(_start, _end);
			float travelled = _speed * (_owner.World.Game.TickCounter - _startTick);
			if (travelled >= distance)
				_position = _end;
			else
			{
				float part = travelled / distance;
				_position = new Vector3D(_start.X + (_end.X - _start.X) * part,
					_start.Y + (_end.Y - _start.Y) * part,
					_start.Z + (_end.Z - _start.Z) * part);
			}
			_owner.Position = _position;
		}

		public void Finish()
		{
			if (_owner.Position != _position) return;
			_owner.Position = _position = _end;
		}
	}
}
