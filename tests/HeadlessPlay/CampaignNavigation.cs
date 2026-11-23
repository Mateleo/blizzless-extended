using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

internal static class CampaignNavigation
{
    const float Cell = 2.5f;
    static readonly (int X, int Y)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    public static bool Approach(Session session, Bot bot, Vector3D target, float radius) =>
        Approach(session, bot, target, radius, out _);

    public static bool Approach(Session session, Bot bot, Vector3D target, float radius, out string failure)
    {
        failure = null;
        var player = bot.Player;
        var world = player.World;
        if (MovementHelpers.GetDistance(player.Position, target) <= radius) return true;
        var path = FindPath(world, player.Position, target, radius, out var visited);
        if (path == null)
        {
            failure = $"no walkable route after checking {visited} cells";
            return false;
        }
        foreach (var point in path)
        {
            if (!bot.Client.Connected || bot.Player.World != world || bot.Player.Dead)
            {
                failure = $"bot left the world or died during the walk (connected={bot.Client.Connected}, " +
                    $"dead={bot.Player.Dead}, world={bot.Player.World?.SNO.ToString() ?? "none"}, started in {world.SNO})";
                return false;
            }
            bot.MoveTo(point);
            if (!session.WaitUntil(() => bot.Player.World == world &&
                    MovementHelpers.GetDistance(bot.Player.Position, point) < 0.5f, TimeSpan.FromSeconds(2)))
            {
                failure = $"movement to {point} was not applied";
                return false;
            }
        }
        return MovementHelpers.GetDistance(bot.Player.Position, target) <= radius;
    }

    static List<Vector3D> FindPath(World world, Vector3D start, Vector3D target, float radius, out int checkedCells)
    {
        (int X, int Y) CellAt(Vector3D point) => ((int)MathF.Floor(point.X / Cell), (int)MathF.Floor(point.Y / Cell));
        Vector3D Position((int X, int Y) cell) => new((cell.X + 0.5f) * Cell, (cell.Y + 0.5f) * Cell, start.Z);
        float Heuristic((int X, int Y) cell) => MovementHelpers.GetDistance(Position(cell), target);
        bool Walkable(Vector3D p) => world.CheckLocationForFlag(p, Scene.NavCellFlags.AllowWalk) &&
                                        !world.CheckLocationForFlag(p, Scene.NavCellFlags.NoNavMeshIntersected);

        var origin = CellAt(start);
        var queue = new PriorityQueue<(int X, int Y), float>();
        var visited = new HashSet<(int X, int Y)>();
        var distances = new Dictionary<(int X, int Y), int> { [origin] = 0 };
        var previous = new Dictionary<(int X, int Y), (int X, int Y)>();
        queue.Enqueue(origin, Heuristic(origin));
        var budget = Heuristic(origin) > 250f ? 100000 : 18000;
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
                checkedCells = visited.Count;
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
        checkedCells = visited.Count;
        return null;
    }
}
