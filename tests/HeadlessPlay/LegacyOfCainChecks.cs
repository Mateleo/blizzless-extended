using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

// The Legacy of Cain (#307): how Leah joins and follows, and what the minimap and the waypoints show.
internal static class LegacyOfCainChecks
{
    const int Quest = 72095, CathedralLevel1 = 19780;

    static List<MapMarkerInfoMessage> Markers(Bot bot, uint worldId)
    {
        var hashes = Enumerable.Range(0, 8).Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (hashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).ToList();
    }

    static Session Load(Options o, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"cain{Guid.NewGuid():N}"), act: 0, quest: Quest, step: step, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Protect();
        return s;
    }

    static bool Marked(Session s, Actor target, string what)
    {
        List<MapMarkerInfoMessage> markers = new();
        return Scenarios.Expect(target != null && s.WaitUntil(() => (markers = Markers(s.Bot0, target.World.GlobalID))
                .Any(m => MovementHelpers.GetDistance(m.Place.Position, target.Position) < 1f), TimeSpan.FromSeconds(10)),
            $"{what} is marked (markers: {string.Join(" ", markers.Select(m => m.Place.Position))})");
    }

    public static bool Run(Options o)
    {
        var ok = FollowerJoinsWhereTheNpcStands(o);
        ok &= WaypointUsableOnEscort(o);
        ok &= WaypointAndGate(o);
        ok &= CathedralEntrance(o);
        ok &= HutObjectives(o);
        ok &= HutSearchedByTheTables(o);
        ok &= HutCheckpoint(o);
        ok &= LeahAtTheHole(o);
        ok &= HutWall(o);
        ok &= Cellar(o);
        return ok;
    }

    static bool FollowerJoinsWhereTheNpcStands(Options o)
    {
        using var s = Load(o, -1);
        var player = s.Bot0.Player;
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var leah = town.GetActorsBySNO(ActorSno._leah).FirstOrDefault(l => l.Visible && !l.Hidden);
        if (!Scenarios.Expect(leah != null, "Leah stands in town")) return false;
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(leah.Position.X + 3f, leah.Position.Y + 7f, leah.Position.Z));
        var post = new Vector3D(leah.Position);
        Actor follower;
        lock (s.Game.UpdateLock)
        {
            player.AddFollower(leah);
            follower = player.Followers.Keys.Select(town.GetActorByGlobalId).FirstOrDefault(a => a?.SNO == ActorSno._leah);
        }
        var ok = Scenarios.Expect(follower != null && MovementHelpers.GetDistance(follower.Position, post) < 1f,
            $"the follower takes Leah's place at {post} (at {follower?.Position}, hero at {player.Position})");

        ok &= FollowerKeepsToTheFloor(s, follower);
        return ok;
    }

    // Two places of the town with a wall between them: the follower has to go around it.
    static bool FollowerKeepsToTheFloor(Session s, Actor follower)
    {
        var (player, town) = (s.Bot0.Player, follower.World);
        bool Floor(Vector3D p) => town.CheckLocationForFlag(p, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk);
        // Either side of a wall of Adria's hut.
        Vector3D from = new(1741.2f, 2939.85f, 20.07f), to = new(1765.2f, 2929.9f, 20.23f);
        if (!Scenarios.Expect(Floor(from) && Floor(to) && !MovementHelpers.IsWalkableLine(town, from, to),
                "a wall of Adria's hut is between the two places")) return false;

        lock (s.Game.UpdateLock)
        {
            player.ArriveAt(town, to);
            // Nothing for the follower to stop and fight.
            foreach (var monster in town.Actors.Values.OfType<Monster>().Where(m => MovementHelpers.GetDistance(m.Position, from) < 100f).ToList())
                monster.Destroy();
            MovementAudit.Stage(follower, from);
        }
        var off = new List<Vector3D>();
        var arrived = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                if (!Floor(follower.Position)) off.Add(new Vector3D(follower.Position));
            return MovementHelpers.GetDistance(follower.Position, player.Position) < 15f;
        }, TimeSpan.FromSeconds(30));
        return Scenarios.Expect(arrived && off.Count == 0,
            $"the follower walks from {from} to {to} on the floor (arrived {arrived}, {off.Count} places off it{(off.Count > 0 ? $", first {off[0]}" : "")})");
    }

    // The quest opens the Old Ruins mid-game. The client targets the town's waypoint only once its saved data holds
    // that one and another, so without the new bits it has no highlight and ignores clicks (#332).
    static bool WaypointUsableOnEscort(Options o)
    {
        const int town = 0, oldRuins = 1;
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = Load(o, -1);
            int? Told() => s.Bot0.Client.Inbox.OfType<HeroStateMessage>().LastOrDefault()?.State.PlayerSavedData.WaypointFlags;
            lock (s.Game.UpdateLock)
            {
                var world = s.Game.GetWorld(WorldSno.trout_town);
                var waypoint = world.GetAllWaypoints().First(w => w.WaypointId == town);
                s.Bot0.Player.ArriveAt(world, new Vector3D(waypoint.Position.X + 12f, waypoint.Position.Y, waypoint.Position.Z));
                s.Game.QuestManager.Advance();
            }
            const int both = 1 << town | 1 << oldRuins;
            var ok = Scenarios.Expect(s.Game.CurrentStep == 7 && s.WaitUntil(() => (Told() & both) == both, TimeSpan.FromSeconds(5)),
                $"the hero is told the town and Old Ruins waypoints are open (step {s.Game.CurrentStep}, saved flags {Told()})");
            Thread.Sleep((int)PlaythroughRules.Limits.Waypoint + 2000);
            var findings = PlaythroughWatch.Findings(s.Game).Where(f => f.Rule == "waypoint-inactive").ToList();
            return ok & Scenarios.Expect(findings.Count == 0, $"the detectors find no unusable waypoint ({string.Join("; ", findings)})");
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool WaypointAndGate(Options o)
    {
        using var s = Load(o, 7);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var waypoint = town.GetAllWaypoints().FirstOrDefault(w => w.WaypointId == 0);
        if (!Scenarios.Expect(waypoint != null && s.Game.CurrentStep == 7, "the New Tristram waypoint is there at step 7")) return false;
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(waypoint.Position.X + 8f, waypoint.Position.Y, waypoint.Position.Z));
        s.Bot0.MoveTo(new Vector3D(waypoint.Position.X + 7f, waypoint.Position.Y, waypoint.Position.Z));
        var ok = Marked(s, waypoint, "the New Tristram waypoint");
        ok &= Scenarios.Expect(s.WaitUntil(() => waypoint.TryGetDynamicID(player, out var id) &&
                s.Bot0.Client.Inbox.OfType<WaypointActivatedMessage>().Any(m => m.WaypointDyID == id), TimeSpan.FromSeconds(10)),
            "the open waypoint is lit for the hero");

        lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
        var gate = town.GetAllDoors(ActorSno._trout_oldtristram_exit_gate).FirstOrDefault(d => d.Visible);
        ok &= Scenarios.Expect(s.Game.CurrentStep == 28, $"step 28 (at {s.Game.CurrentStep})");
        ok &= Marked(s, gate, "the closed Old Tristram Gate");
        ok &= Scenarios.Expect(Markers(s.Bot0, town.GlobalID).Any(m =>
                m.snoStringList == 52003 && m.Label == StringHashHelper.HashNormal("trOut_OldTristram_Exit_Gate")),
            "its marker says \"Old Tristram Gate\" (string list Gizmos)");
        const int oldRuins = 91133, road = 101351;
        ok &= Scenarios.Expect(town.LevelAreaAt(new Vector3D(1990f, 2770f, 40f)) == oldRuins && town.LevelAreaAt(new Vector3D(1898f, 2788f, 29f)) == road,
            "The Old Ruins end at the gate and the Old Tristram Road begins, as the client names them");
        return ok;
    }

    static bool CathedralEntrance(Options o)
    {
        using var s = Load(o, 23);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var entrance = town.Portals.FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == CathedralLevel1);
        return Marked(s, entrance, "the way into Cathedral Level 1");
    }

    // #366: the checkpoint outside ends "Find Adria's Hut", the hut itself "Search Adria's Hut".
    static bool HutObjectives(Options o)
    {
        using var s = Load(o, 49);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var hole = town.GetActorsBySNO(ActorSno._g_portal_square_blue_cellar).First();
        ClearMonsters(s, hole);
        // Scene trOut_Old_Tristram_E03_S01: its checkpoint and the ground by the hole.
        var checkpoint = new Vector3D(hole.Position.X + 18.2f, hole.Position.Y + 21.7f, hole.Position.Z);
        lock (s.Game.UpdateLock) s.Bot0.Player.ArriveAt(town, new Vector3D(checkpoint.X + 3f, checkpoint.Y + 3f, checkpoint.Z));
        s.WaitUntil(() => s.Game.CurrentStep != 49, TimeSpan.FromSeconds(8));
        Thread.Sleep(2000);
        var ok = Scenarios.Expect(s.Game.CurrentStep == 39, $"at the checkpoint the hut is found but not searched (step {s.Game.CurrentStep})");
        var mark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock) s.Bot0.Player.Teleport(new Vector3D(hole.Position.X + 5f, hole.Position.Y + 5f, hole.Position.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 41, TimeSpan.FromSeconds(8)), $"inside it is searched (step {s.Game.CurrentStep})");
        return ok & Scenarios.Expect(s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == 167051), TimeSpan.FromSeconds(1)),
            "and Leah calls out the hidden cellar at once");
    }

    // #442: a hero who fights among the hut's tables, a few steps past the hole, has searched it too: the data's
    // Trigger_AdriaHut covers the hut, not only the ground by the hole.
    static bool HutSearchedByTheTables(Options o)
    {
        using var s = Load(o, 39);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var hole = town.GetActorsBySNO(ActorSno._g_portal_square_blue_cellar).First();
        ClearMonsters(s, hole);
        var tables = new Vector3D(hole.Position.X - 15f, hole.Position.Y + 2f, hole.Position.Z);
        var mark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock) s.Bot0.Player.Teleport(tables);
        var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 41, TimeSpan.FromSeconds(8)),
            $"by the tables, {MovementHelpers.GetDistance(tables, hole.Position):0} units from the hole, the hut is searched (step {s.Game.CurrentStep})");
        return ok & Scenarios.Expect(s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == 167051), TimeSpan.FromSeconds(3)),
            "and Leah calls out the hidden cellar");
    }

    // #440: the checkpoint's own circle (25 units) reaches as far as the objective's, and every hero gets it.
    static bool HutCheckpoint(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"hut{Guid.NewGuid():N}"), act: 0, quest: Quest, step: 49, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var hole = town.GetActorsBySNO(ActorSno._g_portal_square_blue_cellar).First();
        ClearMonsters(s, hole);
        var checkpoint = town.Actors.Values.OfType<Checkpoint>().OrderBy(c => MovementHelpers.GetDistance(c.Position, hole.Position)).First();
        var ok = true;
        foreach (var bot in s.Bots)
        {
            bot.Protect();
            var mark = bot.Client.MarkInbox();
            bool Told() => bot.Client.MessagesAfter(mark).OfType<PlayEffectMessage>().Any(m => m.Effect == Effect.Checkpoint);
            void Stand(float away)
            {
                lock (s.Game.UpdateLock) bot.Player.ArriveAt(town, new Vector3D(checkpoint.Position.X, checkpoint.Position.Y + away, checkpoint.Position.Z));
                Thread.Sleep(500);
                bot.MoveTo(bot.Player.Position);
            }
            Stand(32f);
            s.WaitUntil(Told, TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(!Told(), $"{bot.Name} is not at the checkpoint from 32 units away");
            Stand(20f);
            ok &= Scenarios.Expect(s.WaitUntil(Told, TimeSpan.FromSeconds(3)), $"{bot.Name} reaches it from 20 units away");
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 39, TimeSpan.FromSeconds(2)), $"as \"Find Adria's Hut\" is done (step {s.Game.CurrentStep})");

        // A savepoint is each hero's own too.
        var save = town.Actors.Values.OfType<Savepoint>().First();
        foreach (var bot in s.Bots)
        {
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) bot.Player.ArriveAt(town, new Vector3D(save.Position));
            Thread.Sleep(500);
            bot.MoveTo(bot.Player.Position);
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<SavePointInfoMessage>().Any(), TimeSpan.FromSeconds(3)),
                $"{bot.Name} reaches the savepoint at {save.Position}");
        }
        return ok;
    }

    // #442: she says it standing, runs to the hole, stops there and only then fades.
    static bool LeahAtTheHole(Options o)
    {
        using var s = Load(o, 49);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var hole = town.GetActorsBySNO(ActorSno._g_portal_square_blue_cellar).First();
        ClearMonsters(s, hole);
        // Where retail's hero comes in, with Leah behind them.
        lock (s.Game.UpdateLock) s.Bot0.Player.ArriveAt(town, new Vector3D(hole.Position.X + 21f, hole.Position.Y + 24f, hole.Position.Z));
        s.WaitUntil(() => s.Game.CurrentStep == 39, TimeSpan.FromSeconds(8));
        Thread.Sleep(2000);
        var since = BotClient.Now;
        lock (s.Game.UpdateLock) s.Bot0.Player.Teleport(new Vector3D(hole.Position.X - 9f, hole.Position.Y + 4f, hole.Position.Z));
        TimeSpan? When(Func<GameMessage, bool> what) => s.Bot0.Client.Since(since).Where(e => what(e.Message)).Select(e => (TimeSpan?)e.At).FirstOrDefault();
        uint id = 0;
        TimeSpan? Speaks() => When(m => m is PlayConvLineMessage line && line.PlayLineParams.SNOConversation == 167051 && (id = line.ActorID) != 0);
        // The hero's teleport brings her along, which makes the client create her again.
        TimeSpan? Gone() => s.Bot0.Client.Since(since).Where(e => e.At > Speaks() && e.Message is ACDDestroyActorMessage left && left.ActorId == id).Select(e => (TimeSpan?)e.At).FirstOrDefault();
        s.WaitUntil(() => Speaks() != null && Gone() != null, TimeSpan.FromSeconds(25));
        var (speaks, gone) = (Speaks(), Gone());
        if (!Scenarios.Expect(speaks != null && gone != null, "she calls out and goes down")) return false;
        var walks = s.Bot0.Client.Since(since).Where(e => e.At > speaks && e.Message is ACDTranslateNormalMessage m && m.ActorId == id && m.Position != null)
            .Select(e => (e.At, Move: (ACDTranslateNormalMessage)e.Message)).ToList();
        if (!Scenarios.Expect(walks.Count > 0, "she runs to the hole")) return false;
        var ok = Scenarios.Expect((walks[0].At - speaks.Value).TotalSeconds > 1.5, $"she says it before she runs ({(walks[0].At - speaks.Value).TotalSeconds:0.0} s)");
        var last = walks[^1];
        var from = walks.Count > 1 ? walks[^2].Move.Position : null;
        var arrives = last.At + TimeSpan.FromSeconds(walks.Count > 1 ? MovementHelpers.GetDistance(from, last.Move.Position) / last.Move.MovementSpeed.Value / 60f : 0);
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(last.Move.Position, hole.Position) < 6f, $"right up to it ({MovementHelpers.GetDistance(last.Move.Position, hole.Position):0.0} units)");
        return ok & Scenarios.Expect(gone > arrives + TimeSpan.FromSeconds(0.1), $"and stops there before she is gone ({(gone.Value - arrives).TotalSeconds:0.00} s)");
    }

    static void ClearMonsters(Session s, Actor around)
    {
        lock (s.Game.UpdateLock)
            foreach (var monster in around.World.Actors.Values.OfType<Monster>()
                         .Where(m => m.Visible && MovementHelpers.GetDistance(m.Position, around.Position) < 90f).ToList())
                monster.Destroy();
    }

    // #366: a pack behind the hut tore its wall down as soon as a hero came near.
    static bool HutWall(Options o)
    {
        Actor Wall(Session s) => s.Game.GetWorld(WorldSno.trout_town).GetActorsBySNO(ActorSno._trout_adria_door_breakable)
            .FirstOrDefault(a => a.Visible && !a.Dead);
        var ok = true;
        using (var s = Load(o, 39))
        {
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var wall = new Vector3D(Wall(s).Position);
            ClearMonsters(s, Wall(s));
            lock (s.Game.UpdateLock)
            {
                s.Bot0.Player.ArriveAt(town, new Vector3D(wall.X + 60f, wall.Y + 15f, wall.Z));
                for (var i = 0; i < 3; i++) town.SpawnMonster(ActorSno._zombieskinny_a, new Vector3D(wall.X - 12f - 3 * i, wall.Y + 2f, wall.Z));
            }
            Thread.Sleep(10000);
            ok &= Scenarios.Expect(Wall(s) != null, "the hut's wall stands with Risen behind it and a hero nearby");
        }
        using (var s = Load(o, 47))
        {
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var wall = Wall(s);
            if (!Scenarios.Expect(wall != null, "it still stands as the hero leaves the cellar")) return false;
            var at = new Vector3D(wall.Position);
            ClearMonsters(s, wall);
            lock (s.Game.UpdateLock) s.Bot0.Player.ArriveAt(town, new Vector3D(at.X + 20f, at.Y - 5f, at.Z));
            // The hero stands still: retail's Risen come all the same.
            var broken = s.WaitUntil(() => Wall(s) == null, TimeSpan.FromSeconds(5));
            int Risen() => town.GetActorsBySNO(ActorSno._zombieskinny_a).Count(a => a.Visible && !a.Dead && MovementHelpers.GetDistance(a.Position, at) < 45f);
            s.WaitUntil(() => Risen() >= 5, TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(broken && Risen() >= 5, $"then Risen break it down (broken {broken}, {Risen()} Risen)");
        }
        return ok;
    }

    static bool Cellar(Options o)
    {
        using var s = Load(o, 51);
        var cellar = s.Game.GetWorld(WorldSno.trout_adriascellar);
        var player = s.Bot0.Player;
        var ladder = new Vector3D(158.2f, 44.6f, 0f);
        lock (s.Game.UpdateLock) player.ArriveAt(cellar, new Vector3D(160.77f, 50f, 0f));
        s.Bot0.MoveTo(new Vector3D(160.7f, 50f, 0f));
        Actor Leah() => cellar.GetActorsBySNO(ActorSno._leah_adriacellar).FirstOrDefault(a => a.Visible && !a.Hidden);
        var ok = Scenarios.Expect(s.WaitUntil(() => Leah() is { } l && MovementHelpers.GetDistance(l.Position, ladder) < 1f, TimeSpan.FromSeconds(15)),
            $"Leah steps to the foot of the ladder (at {Leah()?.Position})");
        ok &= Scenarios.Expect(cellar.CheckLocationForFlag(ladder, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk), "on open floor, not behind the ladder");
        // Retail (four clips): she stays there.
        Thread.Sleep(9000);
        ok &= Scenarios.Expect(Leah() is { } still && MovementHelpers.GetDistance(still.Position, ladder) < 1f, $"and stays there (at {Leah()?.Position})");
        return ok;
    }
}
