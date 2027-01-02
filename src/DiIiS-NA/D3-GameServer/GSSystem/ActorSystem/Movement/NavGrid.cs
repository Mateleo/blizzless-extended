using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.MapSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	public sealed class NavPath
	{
		public Vector3D[] Corners;
		// False when the goal could not be reached: the corners lead as close to it as the search got.
		public bool Complete;

		public float Length(Vector3D from)
		{
			var length = 0f;
			foreach (var corner in Corners)
			{
				length += MovementHelpers.GetDistance(from, corner);
				from = corner;
			}
			return length;
		}
	}

	// A world's navmesh as one grid of 2.5-unit cells across its scenes, with each cell's distance to the nearest wall,
	// and the one path search every mover uses. Filled a 32x32-cell chunk at a time on first use.
	public sealed class NavGrid
	{
		public const float Cell = 2.5f;
		const int ChunkSize = 32;
		const float MaxClearance = 7.5f;
		const float Inset = Cell / 2f - 0.05f;
		// Nodes a search may expand: bounds the time one plan holds the update lock.
		public const int SearchLimit = 6000;
		// Nodes all searches of a world may expand per game update; a plan past it waits for the next update.
		const int UpdateBudget = 24000;
		const int Window = 256;
		const float CliffHeight = 8f;

		public delegate bool CellSampler(float x, float y, out float z);

		readonly Func<RectangleF, CellSampler> _area;
		readonly object _gate = new();
		readonly Dictionary<long, Chunk> _chunks = new();
		int _budgetTick = -1, _budgetUsed;

		sealed class Chunk
		{
			public readonly bool[] Walk = new bool[ChunkSize * ChunkSize];
			public readonly float[] Z = new float[ChunkSize * ChunkSize];
			public readonly float[] Clear = new float[ChunkSize * ChunkSize];
		}

		static readonly (int X, int Y, float Distance)[] Ring = BuildRing();

		static (int, int, float)[] BuildRing()
		{
			var reach = (int)MathF.Ceiling(MaxClearance / Cell);
			var ring = new List<(int, int, float)>();
			for (var dx = -reach; dx <= reach; dx++)
				for (var dy = -reach; dy <= reach; dy++)
					if (dx != 0 || dy != 0) ring.Add((dx, dy, MathF.Sqrt(dx * dx + dy * dy) * Cell - Cell / 2f));
			ring.Sort((a, b) => a.Item3.CompareTo(b.Item3));
			return ring.ToArray();
		}

		public NavGrid(World world) : this(area =>
		{
			// In the world's own order, as NavSquareAt reads overlapping scenes.
			var near = world.Scenes.LiveValues().Where(scene => scene.Bounds.IntersectsWith(area)).ToList();
			return (float x, float y, out float z) => world.WalkableIn(near, x, y, out z);
		}) { }

		// `area` gives what is walkable, and how high, in one chunk's rectangle.
		public NavGrid(Func<RectangleF, CellSampler> area) => _area = area;

		public static int ToCell(float v) => (int)MathF.Floor(v / Cell);
		public static float Center(int c) => (c + 0.5f) * Cell;
		static long Key(int x, int y) => ((long)x << 32) | (uint)y;

		public void Forget(RectangleF bounds)
		{
			lock (_gate)
			{
				int x0 = ToCell(bounds.Left) / ChunkSize - 1, x1 = ToCell(bounds.Right) / ChunkSize + 1;
				int y0 = ToCell(bounds.Top) / ChunkSize - 1, y1 = ToCell(bounds.Bottom) / ChunkSize + 1;
				for (var x = x0; x <= x1; x++)
					for (var y = y0; y <= y1; y++)
						_chunks.Remove(Key(x, y));
			}
		}

		Chunk ChunkOf(int cx, int cy, out int index)
		{
			int kx = (int)MathF.Floor(cx / (float)ChunkSize), ky = (int)MathF.Floor(cy / (float)ChunkSize);
			index = (cy - ky * ChunkSize) * ChunkSize + (cx - kx * ChunkSize);
			if (_chunks.TryGetValue(Key(kx, ky), out var chunk)) return chunk;
			chunk = new Chunk();
			var left = kx * ChunkSize * Cell;
			var top = ky * ChunkSize * Cell;
			var sample = _area(new RectangleF(left - 1f, top - 1f, ChunkSize * Cell + 2f, ChunkSize * Cell + 2f));
			for (var i = 0; i < chunk.Walk.Length; i++)
			{
				float x = left + (i % ChunkSize + 0.5f) * Cell, y = top + (i / ChunkSize + 0.5f) * Cell;
				// Scenes need not line up with this grid: a cell is floor only if the navmesh is floor all over it.
				chunk.Walk[i] = sample(x, y, out chunk.Z[i]) && sample(x - Inset, y - Inset, out _) && sample(x + Inset, y - Inset, out _) &&
					sample(x - Inset, y + Inset, out _) && sample(x + Inset, y + Inset, out _);
				chunk.Clear[i] = -1f;
			}
			_chunks[Key(kx, ky)] = chunk;
			return chunk;
		}

		bool WalkCell(int cx, int cy) => ChunkOf(cx, cy, out var i).Walk[i];

		float ClearCell(int cx, int cy)
		{
			var chunk = ChunkOf(cx, cy, out var i);
			if (!chunk.Walk[i]) return 0f;
			if (chunk.Clear[i] >= 0f) return chunk.Clear[i];
			var clear = MaxClearance;
			foreach (var (dx, dy, distance) in Ring)
				if (!WalkCell(cx + dx, cy + dy)) { clear = distance; break; }
			// The ring filled other chunks: this one's slot is still ours.
			return ChunkOf(cx, cy, out i).Clear[i] = clear;
		}

		public bool Walkable(Vector3D at)
		{
			lock (_gate) return WalkCell(ToCell(at.X), ToCell(at.Y));
		}

		// How far from a wall a point is, to half a cell; 0 off the navmesh.
		public float Clearance(Vector3D at)
		{
			lock (_gate) return ClearCell(ToCell(at.X), ToCell(at.Y));
		}

		public Vector3D OnGround(Vector3D at)
		{
			lock (_gate)
			{
				var chunk = ChunkOf(ToCell(at.X), ToCell(at.Y), out var i);
				return chunk.Walk[i] ? new Vector3D(at.X, at.Y, chunk.Z[i]) : new Vector3D(at);
			}
		}

		// Whether `passes` holds in every cell the straight line crosses, but for `ends` units at either end. Asked at least
		// once a unit, for scenes that don't line up with the cells.
		public static bool EveryCell(Vector3D from, Vector3D to, float ends, Func<float, float, bool> passes)
		{
			float dx = to.X - from.X, dy = to.Y - from.Y;
			var length = MathF.Sqrt(dx * dx + dy * dy);
			if (length <= 2f * ends) return true;
			dx /= length;
			dy /= length;
			// The distance along the line to the next edge between two cells.
			static float Edge(float at, float direction)
			{
				if (MathF.Abs(direction) < 1e-5f) return float.MaxValue;
				var cell = at / Cell;
				var next = direction > 0f ? MathF.Floor(cell) + 1f : MathF.Ceiling(cell) - 1f;
				return MathF.Max((next * Cell - at) / direction, 0f);
			}
			for (var d = ends; d < length - ends;)
			{
				float x = from.X + dx * d, y = from.Y + dy * d;
				var step = MathF.Min(MathF.Min(Edge(x, dx), Edge(y, dy)), MathF.Min(1f, length - ends - d));
				if (step > 0.005f && !passes(x + dx * step / 2f, y + dy * step / 2f)) return false;
				d += MathF.Max(step, 0.002f);
			}
			return true;
		}

		// Whether an actor that wants `clearance` from walls can walk the straight line (never less than a point).
		public bool LineClear(Vector3D from, Vector3D to, float clearance)
		{
			lock (_gate) return Line(from.X, from.Y, to.X, to.Y, clearance);
		}

		bool Line(float x0, float y0, float x1, float y1, float clearance)
		{
			float dx = x1 - x0, dy = y1 - y0;
			var length = MathF.Sqrt(dx * dx + dy * dy);
			var steps = Math.Max(1, (int)MathF.Ceiling(length / 0.5f));
			int lastX = int.MinValue, lastY = int.MinValue;
			for (var s = 0; s <= steps; s++)
			{
				int cx = ToCell(x0 + dx * s / steps), cy = ToCell(y0 + dy * s / steps);
				if (cx == lastX && cy == lastY) continue;
				if (lastX != int.MinValue && cx != lastX && cy != lastY &&
					(!WalkCell(lastX, cy) || !WalkCell(cx, lastY))) return false;
				lastX = cx;
				lastY = cy;
				if (!WalkCell(cx, cy) || (clearance > 0f && ClearCell(cx, cy) < clearance)) return false;
			}
			return true;
		}

		// The nearest cell a walker of this clearance can stand on, within `reach` units; null when there is none.
		public Vector3D NearestStand(Vector3D at, float reach, float clearance = 0f)
		{
			lock (_gate) return Nearest(at, reach, clearance) is { } c ? Point(c.X, c.Y) : null;
		}

		(int X, int Y)? Nearest(Vector3D at, float reach, float clearance)
		{
			int sx = ToCell(at.X), sy = ToCell(at.Y);
			var cells = (int)MathF.Ceiling(reach / Cell);
			(int, int)? best = null;
			var bestDistance = float.MaxValue;
			for (var dx = -cells; dx <= cells; dx++)
				for (var dy = -cells; dy <= cells; dy++)
				{
					int cx = sx + dx, cy = sy + dy;
					float ex = Center(cx) - at.X, ey = Center(cy) - at.Y;
					var distance = ex * ex + ey * ey;
					if (distance >= bestDistance || distance > reach * reach + Cell * Cell) continue;
					if (!WalkCell(cx, cy) || ClearCell(cx, cy) < clearance) continue;
					best = (cx, cy);
					bestDistance = distance;
				}
			return best;
		}

		Vector3D Point(int cx, int cy)
		{
			var chunk = ChunkOf(cx, cy, out var i);
			return new Vector3D(Center(cx), Center(cy), chunk.Z[i]);
		}

		Vector3D Ground(float x, float y, float fallbackZ)
		{
			var chunk = ChunkOf(ToCell(x), ToCell(y), out var i);
			return new Vector3D(x, y, chunk.Walk[i] ? chunk.Z[i] : fallbackZ);
		}

		static bool IsCliff(Vector3D from, Vector3D to)
		{
			var height = MathF.Abs(from.Z - to.Z);
			return height > CliffHeight && height > MovementHelpers.GetDistance(from, to);
		}

		float[] _cost;
		int[] _parent;
		int[] _stamp;
		int _generation;

		// A walk from `from` to `to` for an actor of `radius`: A* over the cells, preferring the ones at least the radius
		// away from walls and going through narrower ones only where it must, then pulled straight to few corners.
		// Null while this update's search budget is used up: ask again next update.
		// One that stands on a ledge off the navmesh stays there with `keepsLedge`: no way leads down a cliff.
		public NavPath Plan(Vector3D from, Vector3D to, float radius, int tick, bool partial = true, bool keepsLedge = false)
		{
			lock (_gate)
			{
				var want = Math.Clamp(radius, 0f, 3f);
				var ends = MathF.Min(want, MathF.Min(ClearCell(ToCell(from.X), ToCell(from.Y)), ClearCell(ToCell(to.X), ToCell(to.Y))));
				if (WalkCell(ToCell(to.X), ToCell(to.Y)) && Line(from.X, from.Y, to.X, to.Y, ends))
					return new NavPath { Corners = new[] { Ground(to.X, to.Y, to.Z) }, Complete = true };

				if (tick != _budgetTick) { _budgetTick = tick; _budgetUsed = 0; }
				if (_budgetUsed >= UpdateBudget) return null;

				var start = WalkCell(ToCell(from.X), ToCell(from.Y)) ? (ToCell(from.X), ToCell(from.Y)) : Nearest(from, 7.5f, 0f);
				var goal = WalkCell(ToCell(to.X), ToCell(to.Y)) ? (ToCell(to.X), ToCell(to.Y)) : Nearest(to, 10f, 0f);
				if (keepsLedge && !WalkCell(ToCell(from.X), ToCell(from.Y)) && (start ?? Nearest(from, 30f, 0f) ?? goal) is { } floor && IsCliff(from, Point(floor.X, floor.Y)))
					return new NavPath { Corners = Array.Empty<Vector3D>(), Complete = false };
				// Put off the navmesh by a script or a push, it has no floor to keep to: straight back onto it.
				if (start == null && goal != null) return new NavPath { Corners = new[] { Point(goal.Value.X, goal.Value.Y) }, Complete = true };
				if (start == null || goal == null) return new NavPath { Corners = Array.Empty<Vector3D>(), Complete = false };
				var (sx, sy) = start.Value;
				var (gx, gy) = goal.Value;

				// The window holds the start, and the goal when it is near enough.
				var span = MathF.Max(1f, MathF.Sqrt((gx - sx) * (gx - sx) + (gy - sy) * (gy - sy)));
				var shift = MathF.Min(span / 2f, Window / 2f - 2f) / span;
				int ox = sx + (int)((gx - sx) * shift) - Window / 2, oy = sy + (int)((gy - sy) * shift) - Window / 2;
				bool Inside(int x, int y) => x >= ox && y >= oy && x < ox + Window && y < oy + Window;
				int Index(int x, int y) => (y - oy) * Window + (x - ox);
				if (_cost == null)
				{
					_cost = new float[Window * Window];
					_parent = new int[Window * Window];
					_stamp = new int[Window * Window];
				}
				if (++_generation == int.MaxValue) { Array.Clear(_stamp); _generation = 1; }

				float Heuristic(int x, int y)
				{
					int ax = Math.Abs(x - gx), ay = Math.Abs(y - gy);
					return (Math.Max(ax, ay) + 0.4142f * Math.Min(ax, ay)) * Cell;
				}

				var open = new PriorityQueue<int, float>();
				var startIndex = Index(sx, sy);
				_stamp[startIndex] = _generation;
				_cost[startIndex] = 0f;
				_parent[startIndex] = -1;
				open.Enqueue(startIndex, Heuristic(sx, sy));
				var closed = new HashSet<int>();
				int best = startIndex, reached = -1;
				var bestHeuristic = Heuristic(sx, sy);
				var expanded = 0;

				while (expanded < SearchLimit && open.TryDequeue(out var node, out _))
				{
					if (!closed.Add(node)) continue;
					expanded++;
					int x = node % Window + ox, y = node / Window + oy;
					if (x == gx && y == gy) { reached = node; break; }
					var h = Heuristic(x, y);
					if (h < bestHeuristic) { bestHeuristic = h; best = node; }
					for (var dx = -1; dx <= 1; dx++)
						for (var dy = -1; dy <= 1; dy++)
						{
							if (dx == 0 && dy == 0) continue;
							int nx = x + dx, ny = y + dy;
							if (!Inside(nx, ny) || !WalkCell(nx, ny)) continue;
							if (dx != 0 && dy != 0 && (!WalkCell(x + dx, y) || !WalkCell(x, y + dy))) continue;
							var next = Index(nx, ny);
							if (closed.Contains(next)) continue;
							var clear = ClearCell(nx, ny);
							var step = (dx != 0 && dy != 0 ? 1.4142f : 1f) * Cell;
							if (want > 0f && clear < want) step *= 1f + 4f * (want - clear) / want;
							var total = _cost[node] + step;
							if (_stamp[next] == _generation && _cost[next] <= total) continue;
							_stamp[next] = _generation;
							_cost[next] = total;
							_parent[next] = node;
							open.Enqueue(next, total + Heuristic(nx, ny));
						}
				}
				_budgetUsed += expanded;

				var end = reached >= 0 ? reached : partial ? best : -1;
				if (end < 0 || end == startIndex && reached < 0)
					return new NavPath { Corners = Array.Empty<Vector3D>(), Complete = false };

				var cells = new List<(int X, int Y)>();
				for (var n = end; n >= 0; n = _parent[n]) cells.Add((n % Window + ox, n / Window + oy));
				cells.Reverse();

				var narrowest = want;
				foreach (var (x, y) in cells) narrowest = MathF.Min(narrowest, ClearCell(x, y));

				var points = new List<Vector3D>(cells.Count + 1);
				for (var i = 1; i < cells.Count; i++) points.Add(Point(cells[i].X, cells[i].Y));
				if (reached >= 0 && WalkCell(ToCell(to.X), ToCell(to.Y))) points.Add(Ground(to.X, to.Y, to.Z));
				else if (points.Count == 0) points.Add(Point(cells[0].X, cells[0].Y));

				// String pulling: from each corner, the farthest point of the cell path still in a straight clear line.
				var corners = new List<Vector3D>();
				float atX = from.X, atY = from.Y;
				var index = 0;
				while (index < points.Count)
				{
					var far = index;
					while (far + 1 < points.Count && Line(atX, atY, points[far + 1].X, points[far + 1].Y, narrowest)) far++;
					corners.Add(points[far]);
					atX = points[far].X;
					atY = points[far].Y;
					index = far + 1;
				}
				return new NavPath { Corners = corners.ToArray(), Complete = reached >= 0 };
			}
		}
	}
}
