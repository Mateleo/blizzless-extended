using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem
{
	public class ActorMover
	{
		public Actor Target;

		public Vector3D Velocity { get; private set; }
		public TickTimer ArrivalTime { get; private set; }
		public bool Arrived { get { return (ArrivalTime != null ? ArrivalTime.TimedOut : true); } }

		private Vector3D _startPosition;
		private Vector3D _endPosition;
		private int _startTick;
		private float _arcGravity;
		private float _angularSpeed;
		private float _curvatureRadius;
		private Vector3D _curvatureCenter;
		private float _startAngle;
		private float _circleSpeed;
		private int _nextCircleLegTick;
		private ACDTranslateArcMessage _leap;

		private enum MoveCommandType
		{
			Normal,
			Fixed,
			Arc,
			Circle
		}
		private MoveCommandType _moveCommand;

		public ActorMover(Actor target)
		{
			Target = target;
		}

		public void Move(Vector3D destination, float speed, ACDTranslateNormalMessage baseMessage = null)
		{
			if (Target == null || Target.World == null) return;
			ActorSystem.Movement.MovementEvents.Note(Target, Target.Position, destination, ActorSystem.Movement.MoveCause.Power);
			Target.HaltWalk();
			_SetupMove(destination, speed);
			_moveCommand = MoveCommandType.Normal;

			if (baseMessage == null)
				baseMessage = new ACDTranslateNormalMessage();

			baseMessage.Position = destination;
			baseMessage.Angle = (float)Math.Acos(Target.RotationW) * 2f;
			baseMessage.MovementSpeed = speed;
			GameSystem.PilotTrace.OnMove(Target, destination, baseMessage.AnimationTag ?? -1);

			Target.World.BroadcastIfRevealed(plr => { baseMessage.ActorId = Target.DynamicID(plr); return baseMessage; }, Target);
		}

		public void MoveFixed(Vector3D targetPosition, float speed, ACDTranslateFixedMessage baseMessage = null)
		{
			if (Target == null || Target.World == null) return;
			ActorSystem.Movement.MovementEvents.Note(Target, Target.Position, targetPosition, ActorSystem.Movement.MoveCause.Power);
			Target.HaltWalk();
			_SetupMove(targetPosition, speed);
			_moveCommand = MoveCommandType.Fixed;

			if (baseMessage == null)
				baseMessage = new ACDTranslateFixedMessage();

			baseMessage.Velocity = Velocity;

			Target.World.BroadcastIfRevealed(plr => { baseMessage.ActorId = (int)Target.DynamicID(plr); return baseMessage; }, Target);
		}

		public bool IsFixedMove()
		{
			return (_moveCommand == MoveCommandType.Fixed);
		}

		public Vector3D GetDestination()
		{
			return _endPosition;
		}

		public void MoveArc(Vector3D destination, float height, float gravity, ACDTranslateArcMessage baseMessage = null)
		{
			if (Target == null || Target.World == null) return;
			ActorSystem.Movement.MovementEvents.Note(Target, Target.Position, destination, ActorSystem.Movement.MoveCause.Power);
			Target.HaltWalk();
			_SetupArcMove(destination, height, gravity);
			_moveCommand = MoveCommandType.Arc;

			if (baseMessage == null)
				baseMessage = new ACDTranslateArcMessage();

			baseMessage.Start = Target.Position;
			baseMessage.Velocity = Velocity;
			baseMessage.Gravity = gravity;
			baseMessage.DestinationZ = destination.Z;

			Target.World.BroadcastIfRevealed(plr => { baseMessage.ActorId = (int)Target.DynamicID(plr); return baseMessage; }, Target);
		}

		// A throw that rises `crest` units and comes down on the destination, higher or lower than the start, after `ticks`.
		public void MoveLeap(Vector3D destination, float crest, int ticks, ACDTranslateArcMessage baseMessage)
		{
			if (Target == null || Target.World == null) return;
			ActorSystem.Movement.MovementEvents.Note(Target, Target.Position, destination, ActorSystem.Movement.MoveCause.Power);
			Target.HaltWalk();
			_moveCommand = MoveCommandType.Arc;
			_startPosition = Target.Position;
			_endPosition = destination;
			_startTick = Target.World.Game.TickCounter;
			ArrivalTime = new RelativeTickTimer(Target.World.Game, ticks);

			var fall = Math.Max(0f, crest + _startPosition.Z - destination.Z);
			var halves = MathF.Sqrt(crest) + MathF.Sqrt(fall);
			_arcGravity = -2f * halves * halves / (ticks * ticks);
			Velocity = new Vector3D((destination.X - _startPosition.X) / ticks, (destination.Y - _startPosition.Y) / ticks,
				MathF.Sqrt(-2f * _arcGravity * crest));

			baseMessage.Start = _startPosition;
			baseMessage.Velocity = Velocity;
			baseMessage.Gravity = _arcGravity;
			baseMessage.DestinationZ = destination.Z;
			_leap = baseMessage;
			Target.World.BroadcastIfRevealed(plr => { baseMessage.ActorId = (int)Target.DynamicID(plr); return baseMessage; }, Target);
		}

		// The rest of a leap, from where it is now.
		public void ShowLeap(PlayerSystem.Player player)
		{
			if (_leap == null || Arrived || Target?.World == null) return;
			_UpdatePosition();
			player.InGameClient.SendMessage(new ACDTranslateArcMessage
			{
				ActorId = (int)Target.DynamicID(player),
				Start = Target.Position,
				Velocity = new Vector3D(Velocity.X, Velocity.Y, Velocity.Z + _arcGravity * (Target.World.Game.TickCounter - _startTick)),
				Field3 = _leap.Field3,
				FlyingAnimationTagID = _leap.FlyingAnimationTagID,
				LandingAnimationTagID = _leap.LandingAnimationTagID,
				Gravity = _leap.Gravity,
				PowerSNO = _leap.PowerSNO,
				DestinationZ = _leap.DestinationZ,
			});
		}

		// Orbit center at radius, speed units per tick. The client gets the orbit as short straight legs (ACDTranslateNormal).
		// ACDTranslateDetPathSpiralMessage is not used: the 2.8 client hits a fatal error (c0000025) on a DPath it does not know,
		// and its spiral path types are not mapped.
		public void MoveCircle(Vector3D center, float radius, float speed, float duration)
		{
			if (Target == null || Target.World == null) return;

			ActorSystem.Movement.MovementEvents.Note(Target, Target.Position, center, ActorSystem.Movement.MoveCause.Power);
			Target.HaltWalk();
			_curvatureCenter = new Vector3D(center);
			_curvatureRadius = Math.Max(radius, 0.1f);
			_angularSpeed = speed / _curvatureRadius;
			_startAngle = (float)Math.Atan2(Target.Position.Y - center.Y, Target.Position.X - center.X);
			_circleSpeed = speed;
			ArrivalTime = new RelativeTickTimer(Target.World.Game, (int)(duration * 60f));

			_startPosition = Target.Position;
			_endPosition = null;
			_startTick = Target.World.Game.TickCounter;
			_moveCommand = MoveCommandType.Circle;
			_SendCircleLeg(_startTick);
		}

		private const int CircleLegTicks = 12;

		private Vector3D _CirclePoint(int ticks)
		{
			var angle = _startAngle + _angularSpeed * ticks;
			return new Vector3D(_curvatureCenter.X + (float)Math.Cos(angle) * _curvatureRadius,
				_curvatureCenter.Y + (float)Math.Sin(angle) * _curvatureRadius, _curvatureCenter.Z);
		}

		private void _SendCircleLeg(int tick)
		{
			_nextCircleLegTick = tick + CircleLegTicks;
			var to = _CirclePoint(_nextCircleLegTick - _startTick);
			var from = Target.Position;
			var message = new ACDTranslateNormalMessage
			{
				Position = to,
				Angle = (float)Math.Atan2(to.Y - from.Y, to.X - from.X),
				MovementSpeed = Math.Max(PowerMath.Distance2D(from, to) / CircleLegTicks, _circleSpeed * 0.1f),
			};
			Target.World.BroadcastIfRevealed(plr => { message.ActorId = Target.DynamicID(plr); return message; }, Target);
		}

		public bool Update()
		{
			if (Target == null || Target.World == null) return true;
			_UpdatePosition();
			return Arrived;
		}

		private void _SetupMove(Vector3D destination, float speed)
		{
			Vector3D dir_normal = PowerMath.Normalize(new Vector3D(destination.X - Target.Position.X,
																   destination.Y - Target.Position.Y,
																   destination.Z - Target.Position.Z));

			Velocity = new Vector3D(dir_normal.X * speed,
										 dir_normal.Y * speed,
										 dir_normal.Z * speed);

			ArrivalTime = new RelativeTickTimer(Target.World.Game,
													 (int)(PowerMath.Distance2D(Target.Position, destination) / speed));
			_startPosition = Target.Position;
			_endPosition = destination;
			_startTick = Target.World.Game.TickCounter;
		}

		private void _SetupArcMove(Vector3D destination, float crestHeight, float gravity)
		{
			float absGravity = Math.Abs(gravity);
			float arcLength = (float)Math.Sqrt(2f * crestHeight / absGravity);
			int arrivalTicks = (int)(arcLength * 2f);

			float distance = PowerMath.Distance2D(Target.Position, destination);
			Vector3D normal = PowerMath.Normalize(new Vector3D(destination.X - Target.Position.X,
															   destination.Y - Target.Position.Y,
															   0f));

			Velocity = new Vector3D(normal.X * (distance / arrivalTicks),
										 normal.Y * (distance / arrivalTicks),
										 absGravity * arcLength);

			ArrivalTime = new RelativeTickTimer(Target.World.Game, arrivalTicks);
			_startPosition = Target.Position;
			_endPosition = destination;
			_startTick = Target.World.Game.TickCounter;
			_arcGravity = gravity;
		}

		private void _UpdatePosition()
		{
			if (_moveCommand == MoveCommandType.Circle && Arrived)
			{
				Target.Destroy();
				return;
			}
			if (_moveCommand != MoveCommandType.Fixed && Arrived)
			{
				Target.Position = _endPosition;
				return;
			}
			int moveTicks = 1;
			try
			{
				moveTicks = Target.World.Game.TickCounter - _startTick;
			}
			catch { }

			if (_moveCommand == MoveCommandType.Arc)
			{
				Target.Position = new Vector3D(_startPosition.X + Velocity.X * moveTicks,
					_startPosition.Y + Velocity.Y * moveTicks,
					_startPosition.Z + 0.5f * _arcGravity * (moveTicks * moveTicks) + Velocity.Z * moveTicks);
			}
			else if (_moveCommand == MoveCommandType.Circle)
			{
				Target.Position = _CirclePoint(moveTicks);
				if (Target.World.Game.TickCounter >= _nextCircleLegTick)
					_SendCircleLeg(Target.World.Game.TickCounter);
			}
			else
			{
				Target.Position = new Vector3D(_startPosition.X + Velocity.X * moveTicks,
					_startPosition.Y + Velocity.Y * moveTicks,
					_startPosition.Z + Velocity.Z * moveTicks);
			}
		}
	}
}
