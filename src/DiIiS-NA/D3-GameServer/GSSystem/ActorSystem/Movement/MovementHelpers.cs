using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Misc;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public static class MovementHelpers
	{
		public static float GetFacingAngle(Vector3D lookerPosition, Vector3D targetPosition)
		{
			if ((lookerPosition == null) || (targetPosition == null))
				return 0f;

			float a = (float)Math.Atan2((targetPosition.Y - lookerPosition.Y), (targetPosition.X - lookerPosition.X));
			if (a < 0f)
				a += (float)Math.PI * 2f;

			return a;
		}

		public static float GetFacingAngle(Actor looker, Actor target)
		{
			return GetFacingAngle(looker.Position, target.Position);
		}

		public static float GetFacingAngle(Actor looker, Vector2F targetPosition)
		{
			return GetFacingAngle(looker.Position, new Vector3D(targetPosition.X, targetPosition.Y, 0));
		}

		public static float GetFacingAngle(Actor looker, Vector3D targetPosition)
		{
			if (looker == null)
				return GetFacingAngle(new Vector3D(0f, 0f, 0f), targetPosition);
			else
				return GetFacingAngle(looker.Position, targetPosition);
		}

		public static float GetDistance(Vector3D startPosition, Vector3D targetPosition)
		{
			if ((startPosition == null) || (targetPosition == null)) return 0;
			return (float)Math.Sqrt(Math.Pow(startPosition.X - targetPosition.X, 2) + Math.Pow(startPosition.Y - targetPosition.Y, 2));
		}

		public static Vector3D GetMovementPosition(Vector3D position, float speed, float facingAngle, int ticks = 6)
		{
			var xDelta = (speed * ticks) * (float)Math.Cos(facingAngle);
			var yDelta = (speed * ticks) * (float)Math.Sin(facingAngle);

			return new Vector3D(position.X + xDelta, position.Y + yDelta, position.Z);
		}

		public static Vector3D OnGround(MapSystem.World world, Vector3D position) =>
			new(position.X, position.Y, world.GetZForLocation(position, position.Z));

		// Walkable ground beside center (for companions joining, arriving by portal/waypoint, or catching up)
		// so they never spawn or stop inside the hero at d = 0.
		public static Vector3D Beside(MapSystem.World world, Vector3D center, Vector3D from = null, float angleOffset = 0f)
		{
			if (world == null || center == null) return center;
			var baseAngle = (from != null && PowerMath.Distance2D(center, from) > 0.1f
				? GetFacingAngle(center, from) : 0f) + angleOffset;
			float[] turns = { 0f, 0.25f, -0.25f, 0.5f, -0.5f, 0.75f, -0.75f, 1f };

			foreach (var radius in new[] { 5f, 3.5f })
				foreach (var turn in turns)
				{
					var angle = baseAngle + turn * MathF.PI;
					var spot = new Vector3D(center.X + MathF.Cos(angle) * radius, center.Y + MathF.Sin(angle) * radius, center.Z);
					if (IsWalkableLine(world, center, spot)) return OnGround(world, spot);
				}

			foreach (var radius in new[] { 3.5f, 5f, 7.5f })
				foreach (var turn in turns)
				{
					var angle = baseAngle + turn * MathF.PI;
					var spot = new Vector3D(center.X + MathF.Cos(angle) * radius, center.Y + MathF.Sin(angle) * radius, center.Z);
					if (IsWalkable(world, spot)) return OnGround(world, spot);
				}

			return world.NearestWalkable(center.X, center.Y, center.Z, 10f) ?? new Vector3D(center);
		}

		public static bool IsWalkableLine(MapSystem.World world, Vector3D from, Vector3D to)
		{
			var distance = PowerMath.Distance2D(from, to);
			for (var walked = 1f; walked < distance; walked += 1f)
				if (!IsWalkable(world, PowerMath.TranslateDirection2D(from, to, from, walked))) return false;
			return IsWalkable(world, to);
		}

		internal static bool IsWalkable(MapSystem.World world, Vector3D point) =>
			world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) &&
			!world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoNavMeshIntersected);

		public static Vector3D[] WalkablePath(MapSystem.World world, Vector3D from, Vector3D to) =>
			FindPath(world, from, to) ?? new[] { to };

		const float PathCell = 2.5f;
		const int PathCellsSearched = 4000;

		// The corners of a walk from -> to that stays on the navmesh (to included), or null when there is none.
		public static Vector3D[] FindPath(MapSystem.World world, Vector3D from, Vector3D to)
		{
			if (IsWalkableLine(world, from, to)) return new[] { to };

			Vector3D Spot((int X, int Y) cell) => new(from.X + cell.X * PathCell, from.Y + cell.Y * PathCell, from.Z);
			var walkable = new Dictionary<(int, int), bool> { [(0, 0)] = true };
			bool Open((int X, int Y) cell) =>
				walkable.TryGetValue(cell, out var open) ? open : walkable[cell] = IsWalkable(world, Spot(cell));

			var cost = new Dictionary<(int, int), float> { [(0, 0)] = 0f };
			var cameFrom = new Dictionary<(int, int), (int X, int Y)>();
			var frontier = new PriorityQueue<(int X, int Y), float>();
			var done = new HashSet<(int, int)>();
			frontier.Enqueue((0, 0), 0f);

			while (done.Count < PathCellsSearched && frontier.TryDequeue(out var cell, out _))
			{
				if (!done.Add(cell)) continue;
				var at = Spot(cell);
				if (PowerMath.Distance2D(at, to) <= PathCell * 2f && IsWalkableLine(world, at, to))
				{
					var cells = new List<Vector3D> { to };
					for (; cell != (0, 0); cell = cameFrom[cell]) cells.Add(OnGround(world, Spot(cell)));
					cells.Reverse();
					return Straighten(world, from, cells);
				}

				for (var dx = -1; dx <= 1; dx++)
					for (var dy = -1; dy <= 1; dy++)
					{
						var next = (X: cell.X + dx, Y: cell.Y + dy);
						if ((dx == 0 && dy == 0) || done.Contains(next) || !Open(next)) continue;
						if (dx != 0 && dy != 0 && (!Open((cell.X + dx, cell.Y)) || !Open((cell.X, cell.Y + dy)))) continue;
						var total = cost[cell] + (dx != 0 && dy != 0 ? 1.4142f : 1f) * PathCell;
						if (cost.TryGetValue(next, out var known) && known <= total) continue;
						if (!IsWalkableLine(world, at, Spot(next))) continue;
						cost[next] = total;
						cameFrom[next] = cell;
						frontier.Enqueue(next, total + PowerMath.Distance2D(Spot(next), to));
					}
			}

			return null;
		}

		private static Vector3D[] Straighten(MapSystem.World world, Vector3D from, List<Vector3D> cells)
		{
			var path = new List<Vector3D>();
			var at = from;
			for (var i = 0; i < cells.Count; i++)
			{
				var next = cells.Count - 1;
				while (next > i && !IsWalkableLine(world, at, cells[next])) next--;
				path.Add(at = cells[next]);
				i = next;
			}

			return path.ToArray();
		}

		public static List<Actor> GetUnitsOnPath(MapSystem.World world, Vector3D startPoint, Vector3D direction, float length, float thickness = 0f)
		{
			Vector3D beamEnd = PowerMath.TranslateDirection2D(startPoint, direction, startPoint, length);

			List<Actor> units = new List<Actor>();

			foreach (Actor actor in world.QuadTree.Query<Actor>(new Circle(startPoint.X, startPoint.Y, length + thickness + 25f)))
			{
				if (PowerMath.CircleInBeam(new Circle(actor.Position.X, actor.Position.Y, actor.ActorData.Cylinder.Ax2), startPoint, beamEnd, thickness) &&
					!world.PowerManager.IsDeletingActor(actor) &&
					(actor is Monster) &&
					(PowerMath.Distance2D(startPoint, actor.Position) - (actor.ActorData.Cylinder.Ax2 + thickness)) <= length + thickness)
				{
					units.Add(actor);
				}
			}

			return units;
		}

		public static Vector3D GetCorrectPosition(Vector3D startPosition, Vector3D endPosition, MapSystem.World world, float divider = 6.0f)
		{
			float distance = PowerMath.Distance2D(startPosition, endPosition);
			Vector3D destination = startPosition;
			for (int i = 1; i <= divider; i++)
			{
				var point = PowerMath.TranslateDirection2D(startPosition, endPosition, startPosition, (distance * (float)i) / divider);
				if (world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
				{
					destination = point;
				}
				else
					return destination;
			}

			return destination;
		}
	}
}
