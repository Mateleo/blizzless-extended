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
		/// <summary>
		/// Returns 2D angle to face the target position.
		/// </summary>
		/// <param name="lookerPosition">The looker.</param>
		/// <param name="targetPosition">The target.</param>
		/// <returns></returns>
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

		/// <summary>
		/// Moves a position onto the walkable ground. Monster paths are worked out in 2D, so without this a monster
		/// keeps the height it spawned at and ends up under or above the floor on slopes and stairs.
		/// </summary>
		public static Vector3D OnGround(MapSystem.World world, Vector3D position) =>
			new(position.X, position.Y, world.GetZForLocation(position, position.Z));

		/// <summary>Whether someone can walk straight from one point to the other, as far as the ground goes.</summary>
		public static bool IsWalkableLine(MapSystem.World world, Vector3D from, Vector3D to)
		{
			var distance = PowerMath.Distance2D(from, to);
			for (var walked = 1f; walked < distance; walked += 1f)
				if (!IsWalkable(world, PowerMath.TranslateDirection2D(from, to, from, walked))) return false;
			return IsWalkable(world, to);
		}

		private static bool IsWalkable(MapSystem.World world, Vector3D point) =>
			world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) &&
			!world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoNavMeshIntersected);

		/// <summary>
		/// The points a scripted walk passes inside one room: the destination, after the shortest way around an obstacle
		/// when there is one. Goes straight when a single turn isn't enough.
		/// </summary>
		public static Vector3D[] WalkablePath(MapSystem.World world, Vector3D from, Vector3D to)
		{
			if (IsWalkableLine(world, from, to)) return new[] { to };
			const float margin = 30f, spacing = 4f;
			var turns = new List<Vector3D>();
			for (var x = System.Math.Min(from.X, to.X) - margin; x <= System.Math.Max(from.X, to.X) + margin; x += spacing)
				for (var y = System.Math.Min(from.Y, to.Y) - margin; y <= System.Math.Max(from.Y, to.Y) + margin; y += spacing)
					turns.Add(new Vector3D(x, y, from.Z));
			var turn = turns.Where(point => IsWalkable(world, point))
				.OrderBy(point => PowerMath.Distance2D(from, point) + PowerMath.Distance2D(point, to))
				.FirstOrDefault(point => IsWalkableLine(world, from, point) && IsWalkableLine(world, point, to));
			return turn == null ? new[] { to } : new[] { OnGround(world, turn), to };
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
