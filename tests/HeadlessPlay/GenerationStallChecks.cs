using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// A new level is built when a player first goes there: a rift's floors when the obelisk is used, a world reached
/// by waypoint or by a dungeon's portal. Building one takes 100-400 ms, and it used to run inside a game update,
/// so every player in the game froze for that long. This plays those trips over the wire and fails when the game
/// loop stalls for more than <see cref="Budget"/> ms during one.
/// </summary>
internal static class GenerationStallChecks
{
    /// <summary>Longest acceptable gap between two game updates (one update is due every 50 ms).</summary>
    const double Budget = 100;

    static readonly WorldSno[] RiftFloors =
    {
        WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_crypt, WorldSno.x1_lr_tileset_icecave,
        WorldSno.x1_lr_tileset_fortress_large,
    };

    /// <summary>
    /// Watches the game loop from outside: the longest time <see cref="Game.TickCounter"/> stood still. That covers
    /// a slow update and a client message holding the update lock (the loop waits for it).
    /// </summary>
    sealed class TickWatch : IDisposable
    {
        readonly Game _game;
        readonly Thread _thread;
        volatile bool _stop;
        long _worstTicks, _resetAt;

        public TickWatch(Game game)
        {
            _game = game;
            _thread = new Thread(Run) { IsBackground = true, Name = "TickWatch", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        void Run()
        {
            var last = _game.TickCounter;
            var since = System.Diagnostics.Stopwatch.GetTimestamp();
            while (!_stop)
            {
                Thread.Sleep(1);
                var now = System.Diagnostics.Stopwatch.GetTimestamp();
                var tick = _game.TickCounter;
                if (Interlocked.Exchange(ref _resetAt, 0) != 0)
                {
                    Interlocked.Exchange(ref _worstTicks, 0);
                    since = now;
                    last = tick;
                    continue;
                }
                var gap = now - since;
                if (gap > Interlocked.Read(ref _worstTicks)) Interlocked.Exchange(ref _worstTicks, gap);
                if (tick == last) continue;
                last = tick;
                since = now;
            }
        }

        public void Reset()
        {
            Interlocked.Exchange(ref _resetAt, 1);
            while (Interlocked.Read(ref _resetAt) != 0) Thread.Sleep(1);
        }

        public double WorstMs => Interlocked.Read(ref _worstTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        public void Dispose()
        {
            _stop = true;
            _thread.Join();
        }
    }

    public static bool Run(Options o)
    {
        var ok = true;
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gs{Guid.NewGuid():N}"), act: 3000, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        using var watch = new TickWatch(s.Game);
        Thread.Sleep(1000);
        var results = new List<(string What, double Ms)>();
        bool Within(string what, double ms)
        {
            results.Add((what, ms));
            return Scenarios.Expect(ms <= Budget, $"{what}: the game loop never stalled over {Budget:0} ms (worst {ms:0} ms)");
        }

        ok &= Rifts(s, watch, Within);
        ok &= Waypoints(s, watch, Within);
        var worst = results.OrderByDescending(r => r.Ms).FirstOrDefault();
        Log.Info($"genstall: worst stall {worst.Ms:0} ms ({worst.What}); {results.Count} trips, " +
                 $"{results.Count(r => r.Ms > Budget)} over {Budget:0} ms");
        return ok;
    }

    /// <summary>Opens a rift at the obelisk on several tilesets and takes the town portal into its first floor.</summary>
    static bool Rifts(Session s, TickWatch watch, Func<string, double, bool> within)
    {
        var ok = true;
        var bot = s.Bot0;
        var town = bot.Player.World;
        var gate = RiftPartyChecks.UpdateLock.GetValue(s.Game)!;
        foreach (var first in RiftFloors)
        {
            Player.NextRiftFirstFloor = first;
            watch.Reset();
            bot.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
            Actor portal = null;
            var opened = s.WaitUntil(() => (portal = town.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal)
                .FirstOrDefault(p => p.Visible)) != null, TimeSpan.FromSeconds(30));
            if (!Scenarios.Expect(opened && s.Game.WorldOfPortalNephalem == first, $"{first}: the rift opened on it (on {s.Game.WorldOfPortalNephalem})"))
            {
                ok = false;
                break;
            }
            ok &= within($"{first}: opening the rift", watch.WorstMs);

            lock (gate) bot.Player.Teleport(new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z));
            s.WaitUntil(() => portal.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(10));
            Thread.Sleep(300);
            watch.Reset();
            bot.Use(-1, portal);
            var entered = s.WaitUntil(() => bot.Player.World?.SNO == first && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(20));
            Thread.Sleep(500); // the reveal of the floor around the hero
            ok &= Scenarios.Expect(entered, $"{first}: the town portal takes the hero onto the first floor (in {bot.Player.World?.SNO})");
            ok &= within($"{first}: entering the first floor", watch.WorstMs);

            // Back to town and close the rift, as the obelisk does when everyone has left.
            lock (gate)
            {
                bot.Player.ChangeWorld(town, town.StartingPoints.First().Position);
                foreach (var p in town.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal)) p.Destroy();
                s.Game.ActiveNephalemPortal = false;
                s.Game.ActiveNephalemTimer = false;
            }
            s.WaitUntil(() => bot.Player.World == town && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        }
        return ok;
    }

    /// <summary>
    /// Map waypoints into worlds not loaded yet, then from each the first portal into a level not loaded yet.
    /// </summary>
    static bool Waypoints(Session s, TickWatch watch, Func<string, double, bool> within)
    {
        var ok = true;
        var bot = s.Bot0;
        var gate = RiftPartyChecks.UpdateLock.GetValue(s.Game)!;
        var infos = new[] { 70015, 70016, 70017, 70018, 236915 }
            .SelectMany(a => ((Act)MPQStorage.Data.Assets[SNOGroup.Act][a].Data).WayPointInfo)
            .Where(w => w.SNOWorld != -1 && (w.Flags == 3 || w.Flags == 2)).ToList();
        // A spread over the five acts, each into a world nobody has been to.
        var picks = Enumerable.Range(0, infos.Count).Where(i => !s.Game.WorldExists((WorldSno)infos[i].SNOWorld))
            .GroupBy(i => (WorldSno)infos[i].SNOWorld).Select(g => g.First()).Where((_, n) => n % 4 == 0).Take(8).ToList();
        var waypointTrips = 0;
        var portalTrips = 0;
        foreach (var i in picks)
        {
            var info = infos[i];
            var to = (WorldSno)info.SNOWorld;
            if (s.Game.WorldExists(to)) continue;
            var mark = bot.Client.MarkInbox();
            watch.Reset();
            bot.Client.Send(new DWordDataMessage { Id = (int)Opcodes.TeleportToWaypoint, Field0 = i });
            var arrived = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PortedToWaypointMessage>().Any() &&
                                            bot.Player.World?.SNO == to && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(20));
            Thread.Sleep(500);
            if (!arrived)
            {
                // Some adventure worlds can't be generated (see advwaypoints); the stall still counts.
                Log.Info($"   waypoint {i} into {to}: no arrival (in {bot.Player.World?.SNO})");
                ok &= within($"waypoint {i} into {to} (no arrival)", watch.WorstMs);
                continue;
            }
            waypointTrips++;
            ok &= within($"waypoint {i} into {to}", watch.WorstMs);

            var world = bot.Player.World;
            var door = world.Portals.Where(p => p.Visible && !p.Hidden && p.Destination != null &&
                                                p.Destination.WorldSNO != (int)WorldSno.__NONE &&
                                                !s.Game.WorldExists((WorldSno)p.Destination.WorldSNO))
                .OrderBy(p => Distance(p.Position, bot.Player.Position)).FirstOrDefault();
            if (door == null) continue;
            var into = (WorldSno)door.Destination.WorldSNO;
            lock (gate) bot.Player.Teleport(new Vector3D(door.Position.X, door.Position.Y, door.Position.Z));
            if (!s.WaitUntil(() => door.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(10))) continue;
            Thread.Sleep(300);
            watch.Reset();
            bot.Use(-1, door);
            var entered = s.WaitUntil(() => bot.Player.World?.SNO == into && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(20));
            Thread.Sleep(500);
            if (entered) portalTrips++;
            else Log.Info($"   {door.SNO} in {world.SNO} into {into}: no arrival (closed door or quest gate)");
            ok &= within($"{door.SNO} from {world.SNO} into {into}{(entered ? "" : " (no arrival)")}", watch.WorstMs);
        }
        ok &= Scenarios.Expect(waypointTrips >= 4, $"waypoints into new worlds were taken ({waypointTrips} of {picks.Count})");
        ok &= Scenarios.Expect(portalTrips >= 2, $"portals into new levels were taken ({portalTrips})");
        return ok;
    }

    static float Distance(Vector3D a, Vector3D b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
