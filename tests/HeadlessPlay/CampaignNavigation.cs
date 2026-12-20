using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

internal static class CampaignNavigation
{
    const float Cell = 2.5f;
    const int LocalSearchBudget = 18000;
    const int ExtendedSearchBudget = 100000;
    const int MaxDisplacements = 12;
    static readonly (int X, int Y)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    public static bool Approach(Session session, Bot bot, Vector3D target, float radius) =>
        Approach(session, bot, target, radius, out _);

    public static bool ApproachWithRecovery(Session session, Bot bot, Vector3D target, float radius, out string failure)
    {
        var player = bot.Player;
        var world = player.World;
        failure = null;
        if (!player.Dead && Approach(session, bot, target, radius, out failure)) return true;
        if (!player.Dead) return false;
        if (player.World != world || !TryReviveAtCorpse(session, bot))
        {
            failure = $"{bot.Name} died during the approach and could not revive at the corpse";
            return false;
        }
        return Approach(session, bot, target, radius, out failure);
    }

    public static bool TryReviveAtCorpse(Session session, Bot bot)
    {
        var player = bot.Player;
        var world = player?.World;
        if (world == null || !player.Dead || !bot.Client.Connected || session.Game.IsHardcore) return false;

        // Out of corpse revives (three deaths in a row at Adria's ritual brute), a player revives at the checkpoint.
        var atCorpse = player.Attributes[GameAttributes.Corpse_Resurrection_Charges] > 0;
        bot.Client.Send(new RessurectionPlayerMessage(Opcodes.RessurectionPlayerMessage) { Choice = atCorpse ? 2 : 1 });
        if (!session.WaitUntil(() => bot.InWorld && player.World == world && !player.Dead, TimeSpan.FromSeconds(5)))
            return false;
        Log.Info($"{bot.Name} revived at the {(atCorpse ? "corpse" : "checkpoint")} at {session.Game.CurrentQuest}/{session.Game.CurrentStep}");
        return true;
    }

    public static bool Approach(Session session, Bot bot, Vector3D target, float radius, out string failure)
    {
        // Combat can move a living hero off the planned line, several times in a row: each member of a Vortex pack
        // pulls on its own cooldown (#159). Replan from the actual position every time; only a hero that is still
        // being moved after MaxDisplacements gives up. A move that is refused in place is not retried.
        for (var displacements = 0; ; displacements++)
        {
            if (WalkRoute(session, bot, target, radius, out failure, out var displaced)) return true;
            if (!displaced) return false;
            if (displacements == MaxDisplacements)
            {
                failure = $"displaced {displacements + 1} times; last: {failure}";
                return false;
            }
        }
    }

    static bool WalkRoute(Session session, Bot bot, Vector3D target, float radius, out string failure, out bool displaced)
    {
        failure = null;
        displaced = false;
        var player = bot.Player;
        var world = player.World;
        if (!player.Dead && MovementHelpers.GetDistance(player.Position, target) <= radius) return true;
        var budget = MovementHelpers.GetDistance(player.Position, target) > 250f ? ExtendedSearchBudget : LocalSearchBudget;
        var path = FindPath(world, player.Position, target, radius, budget, out var visited, out var closest);
        if (path == null && visited == LocalSearchBudget)
            path = FindPath(world, player.Position, target, radius, ExtendedSearchBudget, out visited, out closest);
        if (path == null)
        {
            failure = $"no walkable route after checking {visited} cells (closest: {closest:0.0} units)";
            return false;
        }
        for (var i = 0; i < path.Count; i++)
        {
            // Combine up to four validated cells on a straight stretch. Keep turns,
            // approaches, changes of elevation and follower pacing at normal resolution.
            if (session.FastTravelSteps && player.Followers.Count == 0 && i > 0)
            {
                var end = Math.Min(i + 3, path.Count - 4);
                var from = path[i - 1];
                var dx = path[i].X - from.X;
                var dy = path[i].Y - from.Y;
                while (i < end && path[i + 1].X - path[i].X == dx && path[i + 1].Y - path[i].Y == dy &&
                       Math.Abs(path[i + 1].Z - from.Z) < 0.5f && Math.Abs(path[i].Z - from.Z) < 0.5f)
                    i++;
            }
            var point = path[i];
            if (!bot.Client.Connected || bot.Player.World != world || bot.Player.Dead)
            {
                failure = $"bot left the world or died during the walk (connected={bot.Client.Connected}, " +
                    $"dead={bot.Player.Dead}, world={bot.Player.World?.SNO.ToString() ?? "none"}, started in {world.SNO})";
                return false;
            }
            bot.DrinkPotionIfLow();
            var before = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
            bot.MoveTo(point);
            var sent = DateTime.UtcNow;
            // The server applies a move in its game update. A stalled database write in that update (quest saves
            // are synchronous) can hold it for seconds; a real client keeps walking meanwhile, so only a move that
            // is never applied counts as rejected.
            // A hero pushed elsewhere (knockback, a crowd) is reported at once, so the route can be planned again.
            bool Applied() => bot.Player.World == world && MovementHelpers.GetDistance(bot.Player.Position, point) < 0.5f;
            // A short shove can displace the hero less than one cell (e.g. at the
            // Cathedral entrance). Allow the pending move to settle before replanning.
            bool Pushed()
            {
                var delta = MovementHelpers.GetDistance(before, player.Position);
                return delta > Cell || (delta > 0.5f && DateTime.UtcNow - sent > TimeSpan.FromMilliseconds(500));
            }
            session.WaitUntil(() => Applied() || Pushed() || bot.Player.World != world || player.Dead || !bot.Client.Connected,
                TimeSpan.FromSeconds(10));
            if (!Applied())
            {
                displaced = bot.Client.Connected && !player.Dead && player.World == world && !player.BetweenWorlds &&
                    Pushed();
                failure = $"movement from {before} to {point} was not applied (connected={bot.Client.Connected}, dead={player.Dead}, " +
                    $"world={player.World?.SNO}, betweenWorlds={player.BetweenWorlds}, at={player.Position})";
                if (displaced) Log.Info($"{bot.Name} was displaced during a walk at {session.Game.CurrentQuest}/{session.Game.CurrentStep}: {failure}{ElitesNear(player)}");
                return false;
            }
            var applied = DateTime.UtcNow - sent;
            if (applied > TimeSpan.FromSeconds(2))
                Log.Info($"{bot.Name}'s move to {point} took {applied.TotalSeconds:0.0} s to apply at {session.Game.CurrentQuest}/{session.Game.CurrentStep}");
        }
        if (!player.Dead && player.World == world && MovementHelpers.GetDistance(player.Position, target) <= radius)
            return true;
        failure = $"bot did not finish the approach (dead={player.Dead}, world={player.World?.SNO}, at={player.Position})";
        return false;
    }

    /// <summary>Diagnostics: the elites that may have moved a hero, with their affixes and distance.</summary>
    static string ElitesNear(Player player)
    {
        var elites = player.GetActorsInRange(60f).OfType<Monster>().Where(m => !m.Dead && m.AffixList.Count > 0)
            .Select(m => $"{m.SNO} [{string.Join(", ", m.AffixList.Select(a => MonsterAffixGenerator.FindAffix(a.AffixGbid)?.Name ?? a.AffixGbid.ToString()))}] {MovementHelpers.GetDistance(m.Position, player.Position):0} yd")
            .ToArray();
        return elites.Length == 0 ? "; no elites near" : $"; elites near: {string.Join("; ", elites)}";
    }

    /// <summary>Diagnostics: the walkable cells joined to a point, flood-filled up to a budget.</summary>
    public static List<Vector3D> Region(World world, Vector3D start, int budget)
    {
        (int X, int Y) CellAt(Vector3D point) => ((int)MathF.Floor(point.X / Cell), (int)MathF.Floor(point.Y / Cell));
        Vector3D Position((int X, int Y) cell) => new((cell.X + 0.5f) * Cell, (cell.Y + 0.5f) * Cell, start.Z);
        bool Walkable(Vector3D p) => world.CheckLocationForFlag(p, Scene.NavCellFlags.AllowWalk) &&
                                        !world.CheckLocationForFlag(p, Scene.NavCellFlags.NoNavMeshIntersected);
        var seen = new HashSet<(int X, int Y)> { CellAt(start) };
        var queue = new Queue<(int X, int Y)>(seen);
        var cells = new List<Vector3D>();
        while (queue.TryDequeue(out var current) && cells.Count < budget)
        {
            var p = Position(current);
            cells.Add(p);
            foreach (var (x, y) in Neighbors)
            {
                var next = (current.X + x, current.Y + y);
                if (seen.Contains(next)) continue;
                var end = Position(next);
                var mid = new Vector3D((p.X + end.X) / 2f, (p.Y + end.Y) / 2f, p.Z);
                if (!Walkable(mid) || !Walkable(end)) continue;
                seen.Add(next);
                queue.Enqueue(next);
            }
        }
        return cells;
    }

    static List<Vector3D> FindPath(World world, Vector3D start, Vector3D target, float radius, int budget,
        out int checkedCells, out float closest)
    {
        (int X, int Y) CellAt(Vector3D point) => ((int)MathF.Floor(point.X / Cell), (int)MathF.Floor(point.Y / Cell));
        Vector3D Position((int X, int Y) cell) => new((cell.X + 0.5f) * Cell, (cell.Y + 0.5f) * Cell, start.Z);
        float Heuristic((int X, int Y) cell) => MovementHelpers.GetDistance(Position(cell), target);
        bool Walkable(Vector3D p) => world.CheckLocationForFlag(p, Scene.NavCellFlags.AllowWalk) &&
                                        !world.CheckLocationForFlag(p, Scene.NavCellFlags.NoNavMeshIntersected);

        var origin = CellAt(start);
        // Knocked or pushed onto a square nothing walks on: start from the nearest walkable one.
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
        closest = MovementHelpers.GetDistance(start, target);
        while (queue.TryDequeue(out var current, out _) && visited.Count < budget)
        {
            if (!visited.Add(current)) continue;
            var p = current == origin ? start : Position(current);
            var remaining = MovementHelpers.GetDistance(p, target);
            closest = Math.Min(closest, remaining);
            if (remaining <= radius && Walkable(p))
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
