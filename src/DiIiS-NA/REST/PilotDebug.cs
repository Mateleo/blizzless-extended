using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Scene = DiIiS_NA.Core.MPQ.FileFormats.Scene;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using ResolvedPortalDestination = DiIiS_NA.GameServer.MessageSystem.Message.Fields.ResolvedPortalDestination;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.REST
{
	/// <summary>
	/// Test harness aid, off unless [REST] PilotDebug = true: GET /debug/pilot?name=HERO[&amp;tx=X&amp;ty=Y | &amp;actor=GLOBALID]
	/// returns the hero's position, the current quest triggers, nearby monsters and actors, and a walkable
	/// route, so a script can play a real client with ordinary mouse input.
	/// </summary>
	public static class PilotDebug
	{
		public const string Route = "/debug/pilot";
		const float Cell = 2.5f;
		static readonly (int X, int Y)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

		public static bool Enabled => RestConfig.Instance.PilotDebug;

		public static string Handle(string path)
		{
			var query = new Dictionary<string, string>();
			var q = path.IndexOf('?');
			if (q >= 0)
				foreach (var part in path[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
				{
					var kv = part.Split('=', 2);
					query[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
				}
			query.TryGetValue("name", out var name);
			Player player = null;
			Game game = null;
			foreach (var g in GameManager.Games.Values.ToArray())
				foreach (var p in g.Players.Values.ToArray())
					if (string.Equals(p.Toon?.Name, name, StringComparison.OrdinalIgnoreCase)) { player = p; game = g; }
			if (player == null || player.World == null) return "{\"error\":\"no such hero in game\"}";

			var world = player.World;
			var pos = player.Position;
			var sb = new StringBuilder("{");
			sb.Append($"\"quest\":{game.CurrentQuest},\"step\":{game.CurrentStep},\"act\":{game.CurrentAct},");
			sb.Append("\"triggers\":[");
			sb.Append(string.Join(",", game.QuestProgress.QuestTriggers.ToArray().Select(t =>
				$"{{\"type\":\"{t.Value.TriggerType}\",\"key\":{t.Key},\"counter\":{t.Value.Counter},\"count\":{t.Value.Count}," +
				$"\"targets\":[{string.Join(",", Targets(game, t.Value.TriggerType, t.Key, player).Take(6).Select(a =>
					$"{{\"id\":{a.GlobalID},\"sno\":\"{a.SNO}\",\"world\":\"{a.World.SNO}\",{P(a.Position)},\"shown\":{B(a.Visible)}}}"))}]}}")));
			sb.Append("],");
			float hp = player.Attributes[GameAttributes.Hitpoints_Cur] / Math.Max(1f, player.Attributes[GameAttributes.Hitpoints_Max_Total]);
			sb.Append($"\"player\":{{\"world\":\"{world.SNO}\",\"wid\":{world.GlobalID},{P(pos)},\"hp\":{F(hp)},\"dead\":{B(player.Dead)}," +
				$"\"level\":{player.Level},\"conv\":{B(player.Conversations.ConversationRunning())},\"between\":{B(player.BetweenWorlds)}," +
				$"\"scene\":\"{player.CurrentScene?.SceneSNO.Name}\"}},");
			sb.Append("\"others\":[");
			sb.Append(string.Join(",", game.Players.Values.ToArray().Where(p => p != player).Select(p =>
				$"{{\"name\":\"{p.Toon?.Name}\",\"world\":\"{p.World?.SNO}\",{P(p.Position)},\"dead\":{B(p.Dead)}}}")));
			sb.Append("],");

			// portals stay listed while hidden: a closed door in front of one makes it invisible until the door opens
			var actors = world.Actors.Values.ToArray().Where(a => (a.Visible || IsExit(a)) && !a.Hidden && a != player).ToArray();
			float D(Actor a) => MovementHelpers.GetDistance(a.Position, pos);
			// mr=RADIUS: monsters farther than the default 60 (e.g. the nearest pack of a whole rift level)
			var monsterRadius = query.TryGetValue("mr", out var mrs) ? float.Parse(mrs, CultureInfo.InvariantCulture) : 60f;
			sb.Append("\"monsters\":[");
			sb.Append(string.Join(",", actors.Where(a => a is Monster && !a.Dead && !a.Attributes[GameAttributes.God] &&
					!a.Attributes[GameAttributes.Untargetable] && D(a) < monsterRadius).OrderBy(D).Take(25)
				.Select(a => $"{{\"id\":{a.GlobalID},\"sno\":\"{a.SNO}\",{P(a.Position)},\"d\":{F(D(a))}," +
					$"\"hp\":{F(a.Attributes[GameAttributes.Hitpoints_Cur])},\"vis\":{(a.IsRevealedToPlayer(player) ? "true" : "false")}}}")));
			sb.Append("],");
			var radius = query.TryGetValue("r", out var rs) ? float.Parse(rs, CultureInfo.InvariantCulture) : 120f;
			sb.Append("\"actors\":[");
			query.TryGetValue("find", out var find);
			bool Wanted(Actor a) => string.IsNullOrEmpty(find)
				? a is not Monster && (D(a) < radius || IsExit(a))
				: find.Split(',').Any(f => a.SNO.ToString().Contains(f, StringComparison.OrdinalIgnoreCase));
			sb.Append(string.Join(",", actors.Where(a => a is not Player && Wanted(a))
				.OrderBy(D).Take(300).Select(a =>
				{
					var to = Dest(a);
					var dest = to != null ? $",\"to\":\"{(DiIiS_NA.D3_GameServer.Core.Types.SNO.WorldSno)to.WorldSNO}\",\"la\":{to.DestLevelAreaSNO},\"vis\":{(a.IsRevealedToPlayer(player) ? "true" : "false")},\"shown\":{B(a.Visible)}" : "";
					return $"{{\"id\":{a.GlobalID},\"sno\":\"{a.SNO}\",\"type\":\"{a.GetType().Name}\",{P(a.Position)},\"d\":{F(D(a))}{dest}}}";
				})));
			sb.Append("]");

			// find=NAME&all=1: matching actors of every world, hidden ones too, with the quest range that decides
			// their visibility (start quest/step to end quest/step per entry)
			if (!string.IsNullOrEmpty(find) && query.ContainsKey("all"))
			{
				sb.Append(",\"found\":[");
				sb.Append(string.Join(",", game.Worlds.ToArray().SelectMany(w => w.Actors.Values.ToArray())
					.Where(a => find.Split(',').Any(f => a.SNO.ToString().Contains(f, StringComparison.OrdinalIgnoreCase))).Take(100)
					.Select(a =>
					{
						var qr = a._questRange == null ? "null" : $"{{\"sno\":{a._questRange.Header.SNOId},\"e\":[" +
							string.Join(",", a._questRange.Enitys.Where(e => e != null).Select(e =>
								$"[{e.Start.SNOQuest},{e.Start.StepID},{e.End.SNOQuest},{e.End.StepID}]")) + "]}";
						return $"{{\"id\":{a.GlobalID},\"sno\":\"{a.SNO}\",\"world\":\"{a.World.SNO}\",{P(a.Position)}," +
							$"\"shown\":{B(a.Visible)},\"hidden\":{B(a.Hidden)},\"qr\":{qr}}}";
					})));
				sb.Append("]");
			}

			if (query.ContainsKey("scenes"))
			{
				// scene instances sharing an SNO and position: their markers spawn every actor more than once
				var dup = world.Scenes.Values.Concat(world.Scenes.Values.SelectMany(sc => sc.Subscenes)).Distinct()
					.GroupBy(sc => (sc.SceneSNO.Id, (int)sc.Position.X, (int)sc.Position.Y))
					.Where(g => g.Count() > 1)
					.Select(g => $"{{\"sno\":{g.Key.Item1},\"x\":{g.Key.Item2},\"y\":{g.Key.Item3},\"n\":{g.Count()},\"sub\":{g.Count(sc => sc.Parent != null)}}}");
				sb.Append(",\"scenes\":{\"total\":").Append(world.Scenes.Count).Append(",\"dup\":[").Append(string.Join(",", dup)).Append("]}");
			}

			Vector3D target = null;
			if (query.TryGetValue("actor", out var ids) && uint.TryParse(ids, out var id) && world.Actors.TryGetValue(id, out var ta))
				target = ta.Position;
			else if (query.TryGetValue("tx", out var tx) && query.TryGetValue("ty", out var ty))
				target = new Vector3D(float.Parse(tx, CultureInfo.InvariantCulture), float.Parse(ty, CultureInfo.InvariantCulture), pos.Z);
			if (target != null)
			{
				var near = query.TryGetValue("near", out var ns) ? float.Parse(ns, CultureInfo.InvariantCulture) : 4f;
				var route = FindPath(world, pos, target, near, 150000);
				sb.Append(",\"path\":");
				sb.Append(route == null ? "null" : "[" + string.Join(",", route.Select(p => $"[{F(p.X)},{F(p.Y)},{F(p.Z)}]")) + "]");
			}
			if (query.TryGetValue("attrs", out var attrNames))
				sb.Append(",\"attrs\":{").Append(string.Join(",", attrNames.Split(',', StringSplitOptions.RemoveEmptyEntries)
					.Select(n => $"\"{n}\":{Attr(player, n)}"))).Append('}');
			sb.Append("}");
			return sb.ToString();
		}

		/// <summary>One attribute of the hero by name, "Name" or "Name:key" for keyed attributes (e.g. Resistance:1).</summary>
		static string Attr(Player player, string spec)
		{
			var parts = spec.Split(':', 2);
			int? key = parts.Length > 1 && int.TryParse(parts[1], out var k) ? k : null;
			var field = typeof(GameAttributes).GetField(parts[0]);
			return field?.GetValue(null) switch
			{
				GameAttributeF f => player.Attributes[f, key].ToString("0.#####", CultureInfo.InvariantCulture),
				GameAttributeI i => player.Attributes[i, key].ToString(CultureInfo.InvariantCulture),
				GameAttributeB b => B(player.Attributes[b, key]),
				_ => "null",
			};
		}

		/// <summary>Actors that can satisfy a quest trigger, the hero's world first.</summary>
		static IEnumerable<Actor> Targets(Game game, DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType type, int key, Player player)
		{
			Func<Actor, bool> match = type switch
			{
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.HadConversation =>
					a => a is InteractiveNPC npc && npc.Conversations.ToArray().Any(c => c.ConversationSNO == key),
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea =>
					a => Dest(a)?.DestLevelAreaSNO == key,
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.KillMonster or
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.MonsterFromGroup or
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor or
				DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger => a => (int)a.SNO == key && !a.Dead,
				_ => a => false,
			};
			return game.Worlds.ToArray().OrderBy(w => w == player.World ? 0 : 1)
				.SelectMany(w => w.Actors.Values.ToArray().Where(a => (a.Visible || IsExit(a)) && !a.Hidden && match(a))
					.OrderBy(a => w == player.World ? MovementHelpers.GetDistance(a.Position, player.Position) : 0f));
		}

		/// <summary>Where a portal leads; boss portals (the Spider Queens lair, Leorics chamber) are not <see cref="Portal"/>s.</summary>
		static ResolvedPortalDestination Dest(Actor a) => a switch
		{
			Portal portal => portal.Destination,
			BossPortal boss => boss.Destination,
			_ => null,
		};

		static bool IsExit(Actor a) => a is Portal or BossPortal;

		static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
		static string B(bool v) => v ? "true" : "false";
		static string P(Vector3D p) => $"\"x\":{F(p.X)},\"y\":{F(p.Y)},\"z\":{F(p.Z)}";

		/// <summary>Grid A* over the navmesh (as HeadlessPlay's CampaignNavigation); every point of the route.</summary>
		static List<Vector3D> FindPath(World world, Vector3D start, Vector3D target, float radius, int budget)
		{
			(int X, int Y) CellAt(Vector3D point) => ((int)MathF.Floor(point.X / Cell), (int)MathF.Floor(point.Y / Cell));
			Vector3D Position((int X, int Y) cell) => new((cell.X + 0.5f) * Cell, (cell.Y + 0.5f) * Cell, start.Z);
			float Heuristic((int X, int Y) cell) => MovementHelpers.GetDistance(Position(cell), target);
			bool Walkable(Vector3D p) => world.CheckLocationForFlag(p, Scene.NavCellFlags.AllowWalk) &&
				!world.CheckLocationForFlag(p, Scene.NavCellFlags.NoNavMeshIntersected);
			var origin = CellAt(start);
			if (!Walkable(start))
				for (var ring = 1; ring <= 4 && !Walkable(Position(origin)); ring++)
				{
					var near = Enumerable.Range(-ring, 2 * ring + 1).SelectMany(dx => Enumerable.Range(-ring, 2 * ring + 1), (dx, dy) => (origin.X + dx, origin.Y + dy))
						.Where(c => Walkable(Position(c))).OrderBy(c => MovementHelpers.GetDistance(Position(c), start)).ToArray();
					if (near.Length > 0) { origin = near[0]; start = Position(origin); }
				}
			var queue = new PriorityQueue<(int X, int Y), float>();
			var visited = new HashSet<(int X, int Y)>();
			var distances = new Dictionary<(int X, int Y), int> { [origin] = 0 };
			var previous = new Dictionary<(int X, int Y), (int X, int Y)>();
			queue.Enqueue(origin, Heuristic(origin));
			while (queue.TryDequeue(out var current, out _) && visited.Count < budget)
			{
				if (!visited.Add(current)) continue;
				var p = current == origin ? start : Position(current);
				if (MovementHelpers.GetDistance(p, target) <= radius && Walkable(p))
				{
					var path = new List<Vector3D>();
					while (current != origin)
					{
						path.Add(MovementHelpers.OnGround(world, Position(current)));
						current = previous[current];
					}
					path.Reverse();
					return path;
				}
				foreach (var (x, y) in Neighbors)
				{
					var next = (current.X + x, current.Y + y);
					var distance = distances[current] + 1;
					if (visited.Contains(next) || distances.TryGetValue(next, out var existing) && existing <= distance) continue;
					var end = Position(next);
					var mid = new Vector3D((p.X + end.X) / 2f, (p.Y + end.Y) / 2f, p.Z);
					if (!Walkable(mid) || !Walkable(end)) continue;
					distances[next] = distance;
					previous[next] = current;
					queue.Enqueue(next, distance * Cell + 1.5f * Heuristic(next));
				}
			}
			return null;
		}
	}
}
