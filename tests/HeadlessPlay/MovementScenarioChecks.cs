using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using NavFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;

namespace HeadlessPlay;

// How NPCs, monsters and companions walk, watched by MovementAudit on top of what each part asserts: Leah in the inn
// (#437), an escort through winding halls, a monster that walks round a wall to reach the hero.
internal static class MovementScenarioChecks
{
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    // Leah at the Slaughtered Calf Inn runs clear of the Risen, shoots, and goes back to her place facing the room.
    public static bool InnLeah(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"inn{Guid.NewGuid():N}"[..20]), act: 0, quest: 87700, step: 75, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var failure = ActOneInn.ClearZombies(s, fromCheckpoint: true);
        return Scenarios.Expect(failure == null, $"Leah's fight in the inn: {failure ?? "she ran, shot and went back to her place"}");
    }

    // An escort follows the hero through the Cathedral's halls: never far, never through a wall, never on the hero.
    public static bool EscortWinding(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"win{Guid.NewGuid():N}"[..20]), act: 0, quest: 72095, step: -1, level: 10);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = s.Game.GetWorld(WorldSno.a1trdun_level01);
        Vector3D start = null, goal = null;
        lock (s.Game.UpdateLock)
        {
            foreach (var m in world.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
            var floor = world.Scenes.Values.SelectMany(scene => Enumerable.Range(0, 24 * 24)
                    .Select(i => new Vector3D(scene.Position.X + 5f + i % 24 * 10f, scene.Position.Y + 5f + i / 24 * 10f, scene.Position.Z)))
                .Where(p => world.CheckLocationForFlag(p, NavFlags.AllowWalk)).Select(p => MovementHelpers.OnGround(world, p)).ToList();
            foreach (var from in floor.Where((_, i) => i % 7 == 0))
            {
                var far = floor.Where(p => MovementHelpers.GetDistance(from, p) is > 70f and < 110f).Take(40)
                    .Select(p => (To: p, Way: MovementHelpers.WalkablePath(world, from, p)))
                    .FirstOrDefault(w => w.Way.Length >= 4);
                if (far.To == null) continue;
                (start, goal) = (from, far.To);
                break;
            }
            if (start != null)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.ArriveAt(world, new Vector3D(start));
            }
        }
        if (!Scenarios.Expect(start != null, "the Cathedral has a winding way of 70 to 110 units")) return false;
        s.WaitUntil(() => player.World == world && MovementHelpers.GetDistance(player.Position, start) < 3f, Soon);
        Minion escort;
        lock (s.Game.UpdateLock)
        {
            player.AddFollower(world.SpawnMonster(ActorSno._leah, MovementHelpers.Beside(world, start)));
            escort = world.GetActorsBySNO(ActorSno._leah).OfType<Minion>().Single();
        }
        var ok = Scenarios.Expect(s.WaitUntil(() => escort.IsRevealedToPlayer(player), Soon), "the escort joins in the Cathedral");
        var farthest = 0f;
        var offMesh = 0;
        var walked = Task.Run(() => RunTo(s, goal));
        while (!walked.IsCompleted)
        {
            Thread.Sleep(100);
            farthest = MathF.Max(farthest, MovementHelpers.GetDistance(player.Position, escort.Position));
            if (!MovementHelpers.IsWalkable(world, escort.Position)) offMesh++;
        }
        ok &= Scenarios.Expect(walked.Result, $"the hero walks the winding way ({MovementHelpers.GetDistance(player.Position, goal):0.0} units left)");
        var joined = s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, escort.Position) is > 1.5f and < 9f && !escort.Walking, Soon);
        ok &= Scenarios.Expect(joined && farthest < 20f && offMesh == 0,
            $"the escort keeps up: at most {farthest:0.0} units behind, off the navmesh {offMesh} times, " +
            $"{MovementHelpers.GetDistance(player.Position, escort.Position):0.0} units from the hero at the end");
        lock (s.Game.UpdateLock) player.DestroyFollower(ActorSno._leah);
        return ok;
    }

    // Along the navmesh at the hero's own running speed. The campaign walk steps a cell per server update, faster than any
    // hero runs, and no escort could keep up with it.
    static bool RunTo(Session s, Vector3D goal)
    {
        var player = s.Bot0.Player;
        var speed = player.Attributes[GameAttributes.Running_Rate_Total] * 60f;
        var at = new Vector3D(player.Position);
        foreach (var corner in MovementHelpers.WalkablePath(player.World, at, goal))
        {
            var (from, length) = (at, MovementHelpers.GetDistance(at, corner));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var t = 0f; t < 1f;)
            {
                Thread.Sleep(50);
                t = length < 0.1f ? 1f : MathF.Min(1f, (float)clock.Elapsed.TotalSeconds * speed / length);
                s.Bot0.MoveTo(MovementHelpers.OnGround(player.World,
                    new Vector3D(from.X + (corner.X - from.X) * t, from.Y + (corner.Y - from.Y) * t, from.Z + (corner.Z - from.Z) * t)));
            }
            at = corner;
        }
        return s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, goal) < 3f, Soon);
    }

    // A Risen behind a wall walks round it to the hero and strikes; it does not stand facing the wall.
    public static bool WallChase(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"wal{Guid.NewGuid():N}"[..20]), act: 0, quest: 87700, step: -1, level: 10);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = s.Game.GetWorld(WorldSno.trout_town);
        List<(Vector3D From, Vector3D To)> walls;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            foreach (var m in world.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
            var ground = world.Scenes.Values.SelectMany(scene => Enumerable.Range(0, 24 * 24)
                    .Select(i => new Vector3D(scene.Position.X + 5f + i % 24 * 10f, scene.Position.Y + 5f + i / 24 * 10f, scene.Position.Z)))
                .Where(p => world.CheckLocationForFlag(p, NavFlags.AllowWalk) && PowerMath.Distance2D(p, player.Position) > 200f)
                .Select(p => MovementHelpers.OnGround(world, p)).ToList();
            walls = (from a in ground
                     from b in ground
                     let d = PowerMath.Distance2D(a, b)
                     where d is > 15f and < 25f && MathF.Abs(a.Z - b.Z) < 3f && !MovementHelpers.IsWalkableLine(world, a, b) &&
                           MovementHelpers.WalkablePath(world, a, b) is { Length: >= 2 } way && Length(a, way) < 60f
                     select (From: a, To: b)).DistinctBy(w => w.From).Take(3).ToList();
        }
        if (!Scenarios.Expect(walls.Count > 0, "New Tristram has a wall with a way round it")) return false;
        var ok = true;
        foreach (var (from, to) in walls)
        {
            lock (s.Game.UpdateLock) player.Teleport(new Vector3D(to));
            s.WaitUntil(() => PowerMath.Distance2D(player.Position, to) < 1f, TimeSpan.FromSeconds(5));
            Monster risen;
            lock (s.Game.UpdateLock) risen = (Monster)world.SpawnMonster(ActorSno._zombie_a, new Vector3D(from));
            var struck = s.WaitUntil(() => risen.Brain?.CurrentAction is DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction, TimeSpan.FromSeconds(20));
            var gap = PowerMath.Distance2D(risen.Position, player.Position) - risen.ActorData.Cylinder.Ax2 - player.ActorData.Cylinder.Ax2;
            ok &= Scenarios.Expect(struck && gap < 4f && MovementHelpers.IsWalkableLine(world, risen.Position, player.Position),
                $"a Risen behind a wall at {from} comes round it to the hero at {to} (struck {struck}, {gap:0.0} units from his side)");
            lock (s.Game.UpdateLock) risen.Destroy();
        }
        return ok;
    }

    static float Length(Vector3D from, Vector3D[] way)
    {
        var length = 0f;
        foreach (var corner in way)
        {
            length += PowerMath.Distance2D(from, corner);
            from = corner;
        }
        return length;
    }
}
