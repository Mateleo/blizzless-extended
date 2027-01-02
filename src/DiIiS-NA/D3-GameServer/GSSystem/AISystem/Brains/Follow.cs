using System;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.AISystem.Brains
{
	// How a companion (escort, hired follower, pet) keeps up with its hero: it walks to a spot beside the hero, runs when
	// it has fallen behind, never stands on the hero, and is only put beside the hero when no hero can see it and it
	// has no way there or is left far behind.
	internal sealed class Follow
	{
		// View is how far a hero sees, with room for a hero still moving while the brain thinks.
		public const float Keep = 8f, TooClose = 1.5f, RunFrom = 14f, View = 75f;
		// An escort farther than this from its hero goes back to it before it picks a fight.
		public const float FightWithin = 18f;
		const float Regoal = 6f;

		readonly Actor _body;
		readonly bool _escort;
		MoveAction _walk;
		bool _blocked;
		int _blockedAt;
		Vector3D _masterWas;
		bool _masterMoving;

		public Follow(Actor body, bool escort) => (_body, _escort) = (body, escort);

		public bool Walking(Brain brain) => _walk != null && brain.CurrentAction == _walk && !_walk.Done;

		// Whether it set the brain's action; false leaves the brain free to fight or stand.
		public bool Think(Brain brain, Actor master, float leash, int tick)
		{
			var world = _body.World;
			if (master?.World != world || world == null) return false;
			if (_walk is { Done: true })
			{
				_blocked = _walk.End == WalkEnd.Blocked;
				_blockedAt = tick;
				_walk = null;
			}
			var distance = MovementHelpers.GetDistance(_body.Position, master.Position);
			_masterMoving = _masterWas != null && MovementHelpers.GetDistance(_masterWas, master.Position) > 0.1f;
			_masterWas = new Vector3D(master.Position);

			if (Unseen(world) && (distance > leash || _blocked && distance > Keep))
			{
				brain.CurrentAction?.Cancel(tick);
				brain.CurrentAction = null;
				_walk = null;
				_blocked = false;
				_body.Teleport(MovementHelpers.Beside(world, master.Position, _body.Position), MoveCause.CatchUp);
				_body.RefreshRevealState();
				return true;
			}

			if (Walking(brain))
			{
				if (MovementHelpers.GetDistance(_walk.Goal, master.Position) <= Regoal) return true;
				// A new goal for the walk under way: the locomotor turns onto it without stopping.
				Start(brain, master, distance);
				return true;
			}

			if (distance <= Keep && distance >= TooClose) return false;
			if (_blocked && tick - _blockedAt < 60 && distance <= leash) return false;
			if (brain.CurrentAction != null)
			{
				// An escort's fight does not hold it back while its hero walks away.
				if (distance <= (_escort ? FightWithin * 1.5f : leash)) return false;
				brain.CurrentAction.Cancel(tick);
			}
			Start(brain, master, distance);
			return true;
		}

		void Start(Brain brain, Actor master, float distance)
		{
			// Runs with a hero on the move or when left behind; walks only to take its place beside a hero standing still.
			var speed = distance > RunFrom || _masterMoving ? RunSpeed(master) : 0f;
			_walk = new MoveAction(_body, Spot(master), speed);
			brain.CurrentAction = _walk;
		}

		// Faster than a hero on foot, so that it catches up; at a run, never by leaps.
		float RunSpeed(Actor master)
		{
			var hero = master is Player ? master.Attributes[GameAttributes.Running_Rate_Total] : 0f;
			return Math.Max(Math.Max(Locomotor.RunSpeed, hero * 1.1f), _body.WalkSpeed);
		}

		Vector3D Spot(Actor master)
		{
			var world = _body.World;
			if (!_escort)
			{
				var random = FastRandom.Instance;
				var angle = (float)(random.NextDouble() * Math.PI * 2);
				var radius = 3.5f + (float)random.NextDouble() * 4f;
				var near = new Vector3D(master.Position.X + MathF.Cos(angle) * radius, master.Position.Y + MathF.Sin(angle) * radius, master.Position.Z);
				if (world.Nav.LineClear(master.Position, near, 0f)) return world.Nav.OnGround(near);
			}
			return MovementHelpers.Beside(world, master.Position, _body.Position);
		}

		bool Unseen(MapSystem.World world) =>
			world.Players.Values.All(p => p.World != world || MovementHelpers.GetDistance(p.Position, _body.Position) > View);
	}
}
