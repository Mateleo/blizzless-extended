using System;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using AnimationTags = DiIiS_NA.Core.MPQ.FileFormats.AnimationTags;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public enum WalkEnd
	{
		None,
		Arrived,
		Blocked,
		Stopped,
	}

	// The one way an NPC, monster or companion walks. It plans over the world's NavGrid, sends the client legs it walks
	// without warping, and keeps the server's position on the client's line every tick, so nothing snaps back.
	public sealed class Locomotor
	{
		// The 2.8.0 client (FUN_1407eb7f0) warps a remote actor straight to a walk's end when 15 units or more of it remain
		// and its collision triggers. No leg is longer than this.
		public const float MaxLeg = 12f;
		public const float RunSpeed = 0.36f;
		const int LeadTicks = 3;
		const int ReplanTicks = 18;
		const int GiveUpTicks = 240;

		readonly Actor _actor;
		int _session;
		bool _active;
		Vector3D _goal;
		Actor _target;
		Func<Vector3D> _goalOf;
		float _stopWithin;
		float _speed;
		int _animation = -1;
		float? _facing;
		float? _endFacing;
		NavPath _path;
		int _corner;
		int _plannedAt = int.MinValue;
		int _holdUntil;
		float _bestLeft = float.MaxValue;
		int _bestAt;

		Vector3D _legFrom, _legTo, _placed;
		int _legStart;
		float _legSpeed;
		bool _inLeg;
		bool _redirect;

		public Locomotor(Actor actor) => _actor = actor;

		public Actor Actor => _actor;
		public bool Moving => _active;
		public bool Holding => _active && _actor.World != null && _actor.World.Game.TickCounter < _holdUntil;
		public float PlannedLength => _path?.Length(_actor.Position) ?? MovementHelpers.GetDistance(_actor.Position, _goal ?? _actor.Position);
		public bool Scripted { get; private set; }
		public WalkEnd End { get; private set; }
		public Vector3D Goal => _goal;
		public int Session => _session;
		// Where the actor will stand when the walk ends, for whoever keeps clear of it.
		public Vector3D Destination => _active ? _goal : _actor.Position;

		bool Held => _actor.WalkSpeed <= 0f || _actor.Attributes[GameAttributes.Stunned] || _actor.Attributes[GameAttributes.Frozen] ||
			_actor.Attributes[GameAttributes.IsRooted] || _actor.Attributes[GameAttributes.Webbed];

		float Speed => _speed > 0f ? _speed : _actor.WalkSpeed;
		float Radius => _actor.ActorData.Cylinder.Ax2;

		public int Go(Vector3D goal, float speed = 0f, float stopWithin = 0f, int animation = -1, float? facing = null,
			float? endFacing = null, bool scripted = false)
		{
			Begin(speed, stopWithin, animation, facing, endFacing, scripted);
			_goal = new Vector3D(goal);
			Kick();
			return _session;
		}

		public int Chase(Actor target, float stopWithin, float speed = 0f, Func<Vector3D> goalOf = null)
		{
			Begin(speed, stopWithin, -1, null, null, false);
			_target = target;
			_goalOf = goalOf;
			_goal = new Vector3D(goalOf?.Invoke() ?? target.Position);
			Kick();
			return _session;
		}

		void Begin(float speed, float stopWithin, int animation, float? facing, float? endFacing, bool scripted)
		{
			_session++;
			_speed = speed;
			_stopWithin = stopWithin;
			_animation = animation;
			_facing = facing;
			_endFacing = endFacing;
			Scripted = scripted;
			_target = null;
			_goalOf = null;
			_path = null;
			_holdUntil = 0;
			_bestLeft = float.MaxValue;
			_bestAt = _actor.World?.Game.TickCounter ?? 0;
			End = WalkEnd.None;
			// Moved by something else since the last walk: the old leg is no longer where the client draws it.
			if (!ReferenceEquals(_actor.Position, _placed)) _inLeg = false;
			_placed = _actor.Position;
		}

		void Kick()
		{
			if (_actor.World == null) { End = WalkEnd.Stopped; return; }
			_active = true;
			_actor.World.AddWalker(this);
			Update(_actor.World.Game.TickCounter);
		}

		// Stops where the client draws the actor now, optionally turning to face a point. A stale session does nothing.
		public void Stop(int session = 0, Vector3D face = null)
		{
			if (session != 0 && session != _session) return;
			if (_active) Settle(_actor.World.Game.TickCounter);
			Finish(WalkEnd.Stopped);
			if (face != null && _actor.World != null) _actor.TranslateFacing(face);
		}

		// Something else moved the actor (a teleport, a power, a change of world): forget the walk, send nothing.
		public void Halt()
		{
			_inLeg = false;
			_placed = null;
			if (_active) Finish(WalkEnd.Stopped);
		}

		// A hero talks to it: stand where the client shows it and face the hero for a while, then go on.
		public void Hold(Actor lookAt, int ticks)
		{
			if (!_active || _actor.World == null) return;
			var tick = _actor.World.Game.TickCounter;
			Settle(tick);
			_holdUntil = tick + ticks;
			_path = null;
			if (lookAt != null) _actor.TranslateFacing(lookAt.Position);
		}

		void Finish(WalkEnd end)
		{
			_active = false;
			_inLeg = false;
			if (End == WalkEnd.None) End = end;
		}

		public void Update(int tick)
		{
			if (!_active) return;
			var world = _actor.World;
			if (world == null || _actor.Dead && !Scripted) { Halt(); return; }
			if (!ReferenceEquals(_actor.Position, _placed)) { Halt(); return; }
			Advance(tick);
			if (tick < _holdUntil) return;

			var speed = Speed;
			if (speed <= 0f || !Scripted && Held) { Settle(tick); Finish(WalkEnd.Stopped); return; }

			var here = _actor.Position;
			if (_target != null)
			{
				if (_target.World != world || _target.Dead) { Settle(tick); Finish(WalkEnd.Blocked); return; }
				var goal = _goalOf?.Invoke() ?? _target.Position;
				var moved = MovementHelpers.GetDistance(goal, _goal);
				if (moved > Math.Max(2f, 0.2f * MovementHelpers.GetDistance(here, goal)) && tick - _plannedAt >= ReplanTicks)
				{
					_goal = new Vector3D(goal);
					_path = null;
					_bestLeft = float.MaxValue;
					_bestAt = tick;
				}
				if (MovementHelpers.GetDistance(here, _target.Position) <= _stopWithin) { Arrive(tick); return; }
			}
			if (MovementHelpers.GetDistance(here, _goal) <= Math.Max(0.1f, _target == null ? _stopWithin : 0.1f)) { Arrive(tick); return; }

			var left = MovementHelpers.GetDistance(here, _goal);
			if (left < _bestLeft - 1f) { _bestLeft = left; _bestAt = tick; }
			else if (tick - _bestAt > GiveUpTicks) { Settle(tick); Finish(WalkEnd.Blocked); return; }

			if (_path == null)
			{
				var path = world.Nav.Plan(here, _goal, Radius, tick, keepsLedge: !Scripted);
				if (path == null) return;
				if (path.Corners.Length == 0) { Settle(tick); Finish(WalkEnd.Blocked); return; }
				_path = path;
				_corner = 0;
				_plannedAt = tick;
				_redirect = true;
			}

			if (_inLeg && !_redirect && LegLeft(tick) > speed * LeadTicks) return;
			_redirect = false;
			NextLeg(tick, here, speed);
		}

		void Arrive(int tick)
		{
			Settle(tick);
			Finish(WalkEnd.Arrived);
			if (_endFacing is { } angle) _actor.TranslateFacing(angle);
			else if (_target != null) _actor.TranslateFacing(_target.Position);
		}

		void NextLeg(int tick, Vector3D here, float speed)
		{
			// The leg about to end reaches its corner: the next leg heads for the one after, from where the actor is now.
			if (_inLeg && _corner < _path.Corners.Length && MovementHelpers.GetDistance(_legTo, _path.Corners[_corner]) < 0.05f) _corner++;
			while (_corner < _path.Corners.Length && MovementHelpers.GetDistance(here, _path.Corners[_corner]) < 0.05f) _corner++;
			if (_corner >= _path.Corners.Length)
			{
				if (_inLeg && LegLeft(tick) > 0f) return;
				if (_path.Complete) { Arrive(tick); return; }
				// As close as the search got: look again from here, and give up if that finds nothing farther.
				if (tick - _plannedAt < ReplanTicks) return;
				_path = null;
				return;
			}

			var corner = _path.Corners[_corner];
			// Turning early would cut the corner through its wall: finish the leg first.
			if (_inLeg && !_actor.World.Nav.LineClear(here, corner, 0f)) return;
			var last = _corner == _path.Corners.Length - 1;
			var length = MovementHelpers.GetDistance(here, corner);
			var end = corner;
			if (last && _path.Complete && _stopWithin > 0f && _target != null && _goalOf == null)
			{
				var short_ = length - Math.Max(0f, _stopWithin - 0.25f);
				if (short_ <= 0.05f) { Arrive(tick); return; }
				end = Along(here, corner, short_ / length);
				length = short_;
			}
			if (length > MaxLeg)
			{
				end = Along(here, end, MaxLeg / length);
				length = MaxLeg;
			}
			end = new Vector3D(end.X, end.Y, _actor.World.GetZForLocation(end, end.Z));
			Send(tick, here, end, speed);
		}

		static Vector3D Along(Vector3D from, Vector3D to, float t) =>
			new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Z + (to.Z - from.Z) * t);

		void Send(int tick, Vector3D from, Vector3D to, float speed)
		{
			var angle = _facing ?? MovementHelpers.GetFacingAngle(from, to);
			_legFrom = new Vector3D(from);
			_legTo = to;
			_legStart = tick;
			_legSpeed = speed;
			_inLeg = true;
			_placed = _actor.Position;
			_actor.CurrentDestination = _goal;
			_actor.SetFacingRotation(angle);
			var animation = _animation >= 0 ? _animation : Gait(_actor, speed);
			_actor.World.BroadcastIfRevealed(plr => new ACDTranslateNormalMessage
			{
				ActorId = _actor.DynamicID(plr),
				Position = to,
				Angle = angle,
				SnapFacing = false,
				MovementSpeed = speed,
				MoveFlags = 0,
				AnimationTag = animation,
			}, _actor);
		}

		// A hero who starts to see it mid-walk gets the rest of the leg, from where it is now.
		public void Revealed(PlayerSystem.Player player, uint id)
		{
			if (!_active || !_inLeg || _actor.World == null) return;
			Advance(_actor.World.Game.TickCounter);
			if (!_inLeg) return;
			player.InGameClient.SendMessage(new ACDTranslateNormalMessage
			{
				ActorId = id,
				Position = _legTo,
				Angle = _actor.FacingAngle,
				SnapFacing = false,
				MovementSpeed = _legSpeed,
				MoveFlags = 0,
				AnimationTag = _animation >= 0 ? _animation : Gait(_actor, _legSpeed),
			});
		}

		// Puts the actor where the client draws it at the game's current tick. Whoever reads its position before this update's
		// walks would otherwise send a place it has already left.
		public void CatchUp()
		{
			if (_active && _actor.World != null) Advance(_actor.World.Game.TickCounter);
		}

		float LegLeft(int tick) =>
			Math.Max(0f, MovementHelpers.GetDistance(_legFrom, _legTo) - _legSpeed * (tick - _legStart));

		void Advance(int tick)
		{
			if (!_inLeg) return;
			// Put somewhere else since (beside a hero who teleported, say): the old leg must not pull it back.
			if (!ReferenceEquals(_actor.Position, _placed)) { Halt(); return; }
			var length = MovementHelpers.GetDistance(_legFrom, _legTo);
			var walked = _legSpeed * (tick - _legStart);
			Place(walked >= length || length < 0.001f ? new Vector3D(_legTo) : Along(_legFrom, _legTo, walked / length));
			if (walked >= length) _inLeg = false;
		}

		void Place(Vector3D at)
		{
			_placed = at;
			_actor.Position = at;
		}

		// Ends the client's current leg where the server has the actor, with a last short walk to it.
		void Settle(int tick)
		{
			if (!_inLeg) return;
			Advance(tick);
			if (!_inLeg) return;
			var here = _actor.Position;
			_inLeg = false;
			_actor.World.BroadcastIfRevealed(plr => new ACDTranslateNormalMessage
			{
				ActorId = _actor.DynamicID(plr),
				Position = here,
				Angle = _actor.FacingAngle,
				SnapFacing = false,
				MovementSpeed = _legSpeed,
				MoveFlags = 0,
				AnimationTag = _animation >= 0 ? _animation : Gait(_actor, _legSpeed),
			}, _actor);
		}

		public static int Gait(Actor actor, float speed)
		{
			var set = actor.AnimationSet;
			if (set == null) return -1;
			foreach (var gait in speed >= 0.2f ? new[] { AnimationTags.Run, AnimationTags.Walk } : new[] { AnimationTags.Walk, AnimationTags.Run })
				if (set.TagExists(gait)) return set.GetAnimationTag(gait);
			return -1;
		}

		// How long a walk along the planned way takes, for scripts that wait for it.
		public static int TicksFor(float length, float speed) => speed > 0f ? Math.Max(1, (int)Math.Ceiling(length / speed)) : 0;
	}
}
