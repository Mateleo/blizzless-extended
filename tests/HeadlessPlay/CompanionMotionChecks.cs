using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// D11 regressions across Parts A-E:
// A: Leah and other escorts start from their NPC position or beside the hero (never d=0 inside hero) and stay beside them.
// B: Mayor Holus off-screen QuestRange marker swap at 72221/-1 does not fire npc-jump.
// C: EnterTrigger LaunchConversation steps show minimap markers when ConversationIcon != 0 (Acts I-IV), never when HasNoIcon.
// D: Captain Rumford walks back to his gate post at 87700/42 without overshooting or snapping back.
// E: Active hirelings stay on the navmesh while following a walking hero, split client legs, and catch up without getting lost.
internal static class CompanionMotionChecks
{
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);
    static readonly HashSet<int> MarkerHashes = Enumerable.Range(0, 8)
        .Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();

    public static bool Run(Options o) =>
        PartA_LeahJoinAndFollow(o) &
        PartB_MayorOffscreenQuestRangeSwap(o) &
        PartC_ProximityConversationMarkers(o) &
        PartD_RumfordGateReturn(o) &
        PartE_HirelingNavmeshAndCatchUp(o);

    static List<Vector3D> ActiveMarkers(Bot bot, uint worldId)
    {
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (MarkerHashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).Select(m => m.Place.Position).ToList();
    }

    static bool HasMarkerAt(Bot bot, Actor actor) =>
        ActiveMarkers(bot, actor.World.GlobalID).Any(p => MovementHelpers.GetDistance(p, actor.Position) < 2f);

    static void WalkHero(Session s, World world, Vector3D to)
    {
        var player = s.Bot0.Player;
        var path = MovementHelpers.WalkablePath(world, player.Position, MovementHelpers.OnGround(world, to));
        foreach (var corner in path)
        {
            var start = new Vector3D(player.Position);
            var dist = MovementHelpers.GetDistance(start, corner);
            var steps = Math.Max(1, (int)Math.Ceiling(dist / 8f));
            for (var i = 1; i <= steps; i++)
            {
                var t = (float)i / steps;
                var hop = MovementHelpers.OnGround(world, new Vector3D(
                    start.X + (corner.X - start.X) * t,
                    start.Y + (corner.Y - start.Y) * t,
                    start.Z + (corner.Z - start.Z) * t));
                s.Bot0.MoveTo(hop);
                s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, hop) < 3f, TimeSpan.FromSeconds(2));
            }
        }
    }

    static bool PartA_LeahJoinAndFollow(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var ok = true;
            using (var s = new Session(o, HostSetup.EnsureToons(o, 2, $"d11a{Guid.NewGuid():N}"[..20]),
                       act: 0, quest: 72738, step: -1, level: 18))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                var town = s.Game.GetWorld(WorldSno.trout_town);
                var p0 = s.Bot0.Player;
                var p1 = s.Bots[1].Player;
                var townLeah = town.GetActorBySNO(ActorSno._leah, true);
                if (!Expect(townLeah != null, "Part A: town Leah exists at 72738/-1")) return false;
                var leahSpot = new Vector3D(townLeah.Position);

                lock (s.Game.UpdateLock)
                {
                    p0.Attributes[GameAttributes.Invulnerable] = true;
                    p1.Attributes[GameAttributes.Invulnerable] = true;
                    var near = MovementHelpers.OnGround(town, new Vector3D(leahSpot.X + 4.5f, leahSpot.Y - 3.5f, leahSpot.Z));
                    p0.ArriveAt(town, near);
                    p1.ArriveAt(town, new Vector3D(near.X + 5f, near.Y, near.Z));
                }
                s.WaitUntil(() => townLeah.IsRevealedToPlayer(p0) && townLeah.IsRevealedToPlayer(p1), Soon);

                var mark0 = s.Bot0.Client.MarkInbox();
                var mark1 = s.Bots[1].Client.MarkInbox();
                lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();

                Minion escort = null;
                ok &= Expect(s.WaitUntil(() =>
                {
                    escort = town.GetActorsBySNO(ActorSno._leah).OfType<Minion>().FirstOrDefault(m => m.QuestFollower);
                    return escort != null && escort.IsRevealedToPlayer(p0) && escort.IsRevealedToPlayer(p1);
                }, Soon), "Part A: escort Leah spawned and revealed to both players at 72738/86");
                if (escort == null) return false;

                var masterBot = s.Bots.First(b => b.Player == escort.Master);
                var master = masterBot.Player;
                var startDist = MovementHelpers.GetDistance(escort.Position, master.Position);
                var fromTownSpot = MovementHelpers.GetDistance(escort.Position, leahSpot);
                ok &= Expect(startDist > 1.5f && fromTownSpot < 2f,
                    $"Part A: escort Leah starts at town Leah's position, not inside hero (d_hero={startDist:0.0}u, d_town={fromTownSpot:0.0}u)");

                foreach (var (bot, mark) in new[] { (s.Bot0, mark0), (s.Bots[1], mark1) })
                {
                    var known = escort.TryGetDynamicID(bot.Player, out var dyn)
                        ? bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == dyn)
                        : null;
                    var clientDist = known?.WorldLocation?.Transform?.Vector3D is { } kp
                        ? MovementHelpers.GetDistance(kp, master.Position)
                        : -1f;
                    ok &= Expect(clientDist > 1.5f,
                        $"Part A: {bot.Name} client told escort Leah is beside hero on join (client d_hero={clientDist:0.0}u)");
                }

                // Stand still for 3 seconds: escort must not walk into the hero.
                Thread.Sleep(3000);
                ok &= Expect(MovementHelpers.GetDistance(escort.Position, master.Position) > 1.5f,
                    $"Part A: escort Leah stays apart while hero stands ({MovementHelpers.GetDistance(escort.Position, master.Position):0.0}u)");

                // Long same-world teleport (waypoint to Fields of Misery / Old Mill): Leah lands beside hero with fresh goal.
                var scoundrel = town.GetActorBySNO(ActorSno._scoundrelnpc, true);
                var millSpot = MovementHelpers.OnGround(town, new Vector3D(scoundrel.Position.X + 18f, scoundrel.Position.Y - 12f, scoundrel.Position.Z));
                var tpMark = masterBot.Client.MarkInbox();
                lock (s.Game.UpdateLock) master.Teleport(millSpot);
                ok &= Expect(s.WaitUntil(() => escort.IsRevealedToPlayer(master), Soon), "Part A: escort Leah revealed after long teleport");
                var afterTpDist = MovementHelpers.GetDistance(escort.Position, master.Position);
                var goalDist = escort.CurrentDestination != null ? MovementHelpers.GetDistance(escort.CurrentDestination, master.Position) : 999f;
                ok &= Expect(afterTpDist > 1.5f && afterTpDist < 10f && MovementHelpers.IsWalkable(town, escort.Position),
                    $"Part A: after long teleport, Leah lands on walkable floor beside hero (d_hero={afterTpDist:0.0}u)");
                ok &= Expect(goalDist < 15f,
                    $"Part A: after long teleport, Leah's CurrentDestination is updated (d_goal={goalDist:0.0}u)");
                var tpKnown = escort.TryGetDynamicID(master, out var tpDyn)
                    ? masterBot.Client.MessagesAfter(tpMark).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == tpDyn)
                    : null;
                var tpClientDist = tpKnown?.WorldLocation?.Transform?.Vector3D is { } tpPos
                    ? MovementHelpers.GetDistance(tpPos, master.Position)
                    : -1f;
                ok &= Expect(tpClientDist > 1.5f && tpClientDist < 10f,
                    $"Part A: client told Leah is beside hero after long teleport (client d_hero={tpClientDist:0.0}u)");

                // Stand still 3 seconds after teleport: must stay apart and fire no npc-inside-hero.
                Thread.Sleep(3000);
                ok &= Expect(MovementHelpers.GetDistance(escort.Position, master.Position) > 1.5f,
                    $"Part A: Leah stays apart after teleport ({MovementHelpers.GetDistance(escort.Position, master.Position):0.0}u)");

                // World change into trdun_cave_nephalem_01 (where D11 Part E saw _leah off-navmesh at entrance).
                var cave = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_01);
                var startPt = cave.StartingPoints.First().Position;
                lock (s.Game.UpdateLock) master.ChangeWorld(cave, new Vector3D(startPt));
                masterBot.CompleteLoad();
                ok &= Expect(s.WaitUntil(() => escort.World == cave && escort.IsRevealedToPlayer(master), Soon),
                    "Part A: escort Leah follows into trdun_cave_nephalem_01");
                var caveDist = MovementHelpers.GetDistance(escort.Position, master.Position);
                ok &= Expect(caveDist > 1.5f && caveDist < 10f && MovementHelpers.IsWalkable(cave, escort.Position),
                    $"Part A: in cave, Leah lands on walkable floor beside hero (d_hero={caveDist:0.0}u, walkable={MovementHelpers.IsWalkable(cave, escort.Position)})");

                Thread.Sleep(2500);
                var findings = PlaythroughWatch.Findings(s.Game)
                    .Where(f => f.Sno == "_leah" && f.Rule is "npc-inside-hero" or "npc-off-navmesh" or "npc-jump").ToList();
                ok &= Expect(findings.Count == 0,
                    $"Part A: zero Leah movement/overlap findings ({string.Join("; ", findings)})");
            }

            // Resume directly at 72738/86: escort Leah spawns on first step and does not stand inside hero.
            using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d11r{Guid.NewGuid():N}"[..20]),
                       act: 0, quest: 72738, step: 86, level: 18))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                var town = s.Game.GetWorld(WorldSno.trout_town);
                var p0 = s.Bot0.Player;
                s.Bot0.MoveTo(new Vector3D(p0.Position.X + 2f, p0.Position.Y, p0.Position.Z));
                Minion escort = null;
                var spawned = s.WaitUntil(() =>
                {
                    escort = town.GetActorsBySNO(ActorSno._leah).OfType<Minion>().FirstOrDefault(m => m.QuestFollower);
                    return escort != null;
                }, Soon);
                ok &= Expect(spawned && MovementHelpers.GetDistance(escort.Position, p0.Position) > 1.5f,
                    $"Part A resume 72738/86: escort Leah starts apart from hero ({(escort == null ? "missing" : $"{MovementHelpers.GetDistance(escort.Position, p0.Position):0.0}u")})");
            }
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool PartB_MayorOffscreenQuestRangeSwap(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d11b{Guid.NewGuid():N}"[..20]),
                act: 0, quest: 72095, step: 32, level: 7);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var p0 = s.Bot0.Player;
            // Cain's House turn-in spot (~82u from Mayor Holus's cart, off-screen but inside 200u reveal range).
            var cainsHouse = MovementHelpers.OnGround(town, new Vector3D(2943.8f, 2803.8f, 23.9f));
            lock (s.Game.UpdateLock)
            {
                p0.Attributes[GameAttributes.Invulnerable] = true;
                p0.ArriveAt(town, cainsHouse);
            }
            var blockingMayor = town.GetActorsBySNO(ActorSno._tristram_mayor)
                .FirstOrDefault(a => a._questRange?.Header.SNOId == 91615);
            var unblockedMayor = town.GetActorsBySNO(ActorSno._tristram_mayor)
                .FirstOrDefault(a => a._questRange?.Header.SNOId == 116077);
            if (!Expect(blockingMayor != null && unblockedMayor != null, "Part B: both Mayor Holus QuestRange markers exist"))
                return false;

            var ok = Expect(s.WaitUntil(() => blockingMayor.Visible && blockingMayor.IsRevealedToPlayer(p0) && !unblockedMayor.Visible, Soon),
                "Part B: blocking mayor (91615) revealed at 72095/32");
            // Let PlaythroughWatch sample at least twice before transitioning.
            Thread.Sleep(700);
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(72221, -1);

            ok &= Expect(s.WaitUntil(() => !blockingMayor.Visible && unblockedMayor.Visible && unblockedMayor.IsRevealedToPlayer(p0), Soon),
                "Part B: unblocked mayor (116077) revealed at 72221/-1");
            // The server has shown it; the message may still be on its way.
            ok &= Expect(s.WaitUntil(() => unblockedMayor.TryGetDynamicID(p0, out var dyn) &&
                s.Bot0.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().Any(m => m.ActorID == dyn), Soon),
                "Part B: client received ACDEnterKnown for unblocked mayor marker");

            Thread.Sleep(1000);
            var mayorJumps = PlaythroughWatch.Findings(s.Game)
                .Where(f => f.Rule == "npc-jump" && f.Sno == "_tristram_mayor").ToList();
            ok &= Expect(mayorJumps.Count == 0,
                $"Part B: off-screen QuestRange swap reports zero npc-jump ({string.Join("; ", mayorJumps)})");
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool PartC_ProximityConversationMarkers(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var ok = true;

            // Act I 72738/86: Scoundrel (conv 111893, icon=1) marked for both players, after leave/return, and on resume.
            using (var s = new Session(o, HostSetup.EnsureToons(o, 2, $"d11c1{Guid.NewGuid():N}"[..20]),
                       act: 0, quest: 72738, step: 86, level: 18))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                var town = s.Game.GetWorld(WorldSno.trout_town);
                var scoundrel = town.GetActorBySNO(ActorSno._scoundrelnpc, true);
                if (!Expect(scoundrel != null, "Part C: Scoundrel exists at 72738/86")) return false;

                var approach = MovementHelpers.OnGround(town, new Vector3D(scoundrel.Position.X + 35f, scoundrel.Position.Y - 25f, scoundrel.Position.Z));
                lock (s.Game.UpdateLock)
                {
                    foreach (var b in s.Bots)
                    {
                        b.Player.Attributes[GameAttributes.Invulnerable] = true;
                        b.Player.ArriveAt(town, approach);
                    }
                }
                foreach (var b in s.Bots)
                    ok &= Expect(s.WaitUntil(() => scoundrel.IsRevealedToPlayer(b.Player) && HasMarkerAt(b, scoundrel), Soon),
                        $"Part C: 72738/86 sends minimap marker for Scoundrel to {b.Name}");

                // Leave to Inn and return to trout_town: marker still sent on return.
                var inn = s.Game.GetWorld(WorldSno.trout_tristram_inn);
                lock (s.Game.UpdateLock) s.Bot0.Player.ChangeWorld(inn, inn.StartingPoints.First().Position);
                s.Bot0.CompleteLoad();
                s.WaitUntil(() => s.Bot0.Player.World == inn, Soon);
                lock (s.Game.UpdateLock) s.Bot0.Player.ChangeWorld(town, approach);
                s.Bot0.CompleteLoad();
                ok &= Expect(s.WaitUntil(() => s.Bot0.Player.World == town && HasMarkerAt(s.Bot0, scoundrel), Soon),
                    "Part C: 72738/86 restores Scoundrel minimap marker after leaving and returning");

                Thread.Sleep(4500);
                var noMarker = PlaythroughWatch.Findings(s.Game).Where(f => f.Rule == "no-marker" && f.Sno == "_scoundrelnpc").ToList();
                ok &= Expect(noMarker.Count == 0, $"Part C: zero no-marker findings for Scoundrel ({string.Join("; ", noMarker)})");
            }

            // Acts II-IV icon=1 EnterTrigger LaunchConversation targets + Act I 72546/31 icon=0 negative control.
            foreach (var (act, quest, step, worldSno, actorSno, expectMarked, label) in new[]
                     {
                         (100, 78266, 34, WorldSno.a2_swr_fcauseway_01, ActorSno._hakan, true, "Act II 78266/34 Hakan (180063, icon=1)"),
                         (200, 203595, 6, WorldSno.a3dun_keep_hub_inn, ActorSno._leah, true, "Act III 203595/6 Leah (134266, icon=1)"),
                         (300, 114901, 20, WorldSno.a4dun_spire_diabloentrance, ActorSno._tyrael_heaven_spire, true, "Act IV 114901/20 Tyrael (199698, icon=1)"),
                         (0, 72546, 31, WorldSno.a1dun_spidercave_02, ActorSno._a2dun_spider_queen_web_door, false, "Act I 72546/31 web door (191494, icon=0)"),
                     })
            {
                using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d11c{quest}{Guid.NewGuid():N}"[..20]),
                    act: act, quest: quest, step: step, level: 55);
                s.JoinAll(TimeSpan.FromSeconds(90));
                var world = s.Game.GetWorld(worldSno);
                var target = world.GetActorsBySNO(actorSno).FirstOrDefault(a => a.Visible && !a.Hidden);
                if (!Expect(target != null, $"Part C: {label} target exists"))
                {
                    ok = false;
                    continue;
                }
                var stand = world.StartingPoints.FirstOrDefault()?.Position ?? new Vector3D(target.Position.X + 35f, target.Position.Y, target.Position.Z);
                lock (s.Game.UpdateLock)
                {
                    s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
                    s.Bot0.Player.ChangeWorld(world, new Vector3D(stand));
                }
                s.Bot0.CompleteLoad();
                s.WaitUntil(() => s.Bot0.Player.World == world, Soon);
                if (expectMarked)
                    ok &= Expect(s.WaitUntil(() => HasMarkerAt(s.Bot0, target), Soon), $"Part C: {label} has minimap marker");
                else
                {
                    Thread.Sleep(1500);
                    ok &= Expect(!HasMarkerAt(s.Bot0, target), $"Part C: {label} has NO minimap marker");
                }
            }

            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool PartD_RumfordGateReturn(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d11d{Guid.NewGuid():N}"[..20]),
                act: 0, quest: 87700, step: 66, level: 5);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var rumford = town.GetActorsBySNO(ActorSno._captainrumfoord).OfType<Living>().FirstOrDefault(a => a.Visible);
            if (!Expect(rumford != null, "Part D: Captain Rumford exists at 87700/66")) return false;

            // Place Rumford ~24 units up the road (where he chases the last gate wave) and reveal him to the hero.
            var post = new Vector3D(2840.85f, 2933.82f, 23.95f);
            var chased = MovementHelpers.OnGround(town, new Vector3D(2834f, 2956f, 24f));
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                // Clear gate zombies so Rumford immediately walks back to his post when step 42 begins.
                foreach (var m in town.Actors.Values.OfType<Monster>().Where(m => MovementHelpers.GetDistance(m.Position, post) < 80f).ToList())
                    m.Destroy();
                player.ArriveAt(town, MovementHelpers.OnGround(town, new Vector3D(2846f, 2950f, 24f)));
                rumford.Teleport(chased);
            }
            s.WaitUntil(() => rumford.IsRevealedToPlayer(player), Soon);

            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
            // Step to trigger AddOnLoadWorldAction(GuardsReturnToTheGate).
            s.Bot0.MoveTo(MovementHelpers.OnGround(town, new Vector3D(2846f, 2948f, 24f)));

            var minY = rumford.Position.Y;
            var arrived = s.WaitUntil(() =>
            {
                var p = rumford.Position;
                if (p.Y < minY) minY = p.Y;
                return MovementHelpers.GetDistance(p, post) < 1.5f && rumford.Brain?.CurrentAction == null;
            }, TimeSpan.FromSeconds(12));

            var overshoot = post.Y - minY;
            var ok = Expect(arrived, $"Part D: Rumford returned to post ({rumford.Position.X:0.0}, {rumford.Position.Y:0.0})");
            ok &= Expect(overshoot < 2f,
                $"Part D: Rumford never overshoots post while walking back (minY={minY:0.0}, postY={post.Y:0.0}, overshoot={overshoot:0.0}u)");
            var moves = rumford.TryGetDynamicID(player, out var dyn)
                ? s.Bot0.Client.MessagesAfter(mark).OfType<ACDTranslateNormalMessage>().Where(m => m.ActorId == dyn).ToList()
                : new List<ACDTranslateNormalMessage>();
            ok &= Expect(moves.Count > 0 && MovementHelpers.GetDistance(moves[^1].Position, post) < 2f,
                $"Part D: client received Rumford walk message to post ({moves.Count} moves)");

            Thread.Sleep(1000);
            var jumps = PlaythroughWatch.Findings(s.Game)
                .Where(f => f.Rule == "npc-jump" && f.Sno == "_captainrumfoord").ToList();
            ok &= Expect(jumps.Count == 0,
                $"Part D: zero npc-jump findings for Rumford ({string.Join("; ", jumps)})");
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool PartE_HirelingNavmeshAndCatchUp(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var ok = true;
            // Test in both Campaign (Drowned Temple water edge + New Tristram walk) and Adventure Mode.
            foreach (var (act, worldSno, startPos, walkTarget, label) in new[]
                     {
                         (0, WorldSno.trdun_cave_nephalem_03, new Vector3D(262.7f, 274.5f, -76.9f), new Vector3D(288f, 305f, -76.9f), "Campaign Drowned Temple"),
                         (3000, WorldSno.trout_town, new Vector3D(2945f, 2796f, 24f), new Vector3D(2995f, 2785f, 24f), "Adventure Mode New Tristram"),
                     })
            {
                using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d11e{act}{Guid.NewGuid():N}"[..20]), act: act, level: 20);
                s.JoinAll(TimeSpan.FromSeconds(90));
                var player = s.Bot0.Player;
                var world = s.Game.GetWorld(worldSno);
                var start = MovementHelpers.OnGround(world, startPos);
                Scoundrel hireling;
                lock (s.Game.UpdateLock)
                {
                    player.Attributes[GameAttributes.Invulnerable] = true;
                    // Clear nearby monsters so we test pure following/navmesh without combat noise.
                    foreach (var m in world.Actors.Values.OfType<Monster>().Where(m => MovementHelpers.GetDistance(m.Position, start) < 120f).ToList())
                        m.Destroy();
                    if (player.World == world) player.ArriveAt(world, start);
                    else player.ChangeWorld(world, start);
                }
                s.Bot0.CompleteLoad();
                s.WaitUntil(() => player.World == world && !player.BetweenWorlds, Soon);

                lock (s.Game.UpdateLock)
                {
                    player.HirelingScoundrelUnlocked = true;
                    hireling = new Scoundrel(world, ActorSno._hireling_scoundrel, new TagMap());
                    hireling.SetUpAttributes(player);
                    hireling.GBHandle.Type = 4;
                    hireling.GBHandle.GBID = StringHashHelper.HashItemName("Scoundrel");
                    hireling.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
                    hireling.Attributes[GameAttributes.Pet_Type] = 1;
                    hireling.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
                    hireling.Attributes[GameAttributes.Untargetable] = false;
                    hireling.Attributes[GameAttributes.NPC_Is_Escorting] = true;
                    hireling.EnterWorld(MovementHelpers.Beside(world, player.Position));
                    hireling.Brain = new HirelingBrain(hireling, player);
                    player.ActiveHireling = hireling;
                }
                ok &= Expect(s.WaitUntil(() => hireling.IsRevealedToPlayer(player), Soon), $"Part E ({label}): hireling revealed");

                // Stand by the water edge / town for 3s, then walk smoothly to walkTarget, then stand 2s.
                var mark = s.Bot0.Client.MarkInbox();
                Thread.Sleep(3000);
                WalkHero(s, world, walkTarget);
                Thread.Sleep(2500);

                var moves = hireling.TryGetDynamicID(player, out var dyn)
                    ? s.Bot0.Client.MessagesAfter(mark).OfType<ACDTranslateNormalMessage>().Where(m => m.ActorId == dyn).ToList()
                    : new List<ACDTranslateNormalMessage>();
                var allWalkableMoves = moves.All(m => MovementHelpers.IsWalkable(world, m.Position));
                ok &= Expect(allWalkableMoves,
                    $"Part E ({label}): every client move sent for hireling lands on walkable navmesh ({moves.Count} moves)");
                var endDist = MovementHelpers.GetDistance(hireling.Position, player.Position);
                ok &= Expect(endDist > 1.5f && endDist < 12f && MovementHelpers.IsWalkable(world, hireling.Position),
                    $"Part E ({label}): hireling stops beside walking hero on walkable floor (d_hero={endDist:0.0}u, walkable={MovementHelpers.IsWalkable(world, hireling.Position)})");

                // Held in place (a hit's recovery sets the speed to 0): stays where the client shows him, then comes along.
                Vector3D held;
                float walkSpeed;
                lock (s.Game.UpdateLock)
                {
                    (held, walkSpeed) = (new Vector3D(hireling.Position), hireling.WalkSpeed);
                    hireling.Brain.CurrentAction?.Cancel(s.Game.TickCounter);
                    hireling.WalkSpeed = 0f;
                }
                WalkHero(s, world, new Vector3D((start.X + walkTarget.X) / 2, (start.Y + walkTarget.Y) / 2, start.Z)); // within the leash
                var strayed = s.WaitUntil(() => MovementHelpers.GetDistance(hireling.Position, held) > 0.5f, TimeSpan.FromSeconds(0.8));
                ok &= Expect(!strayed && MovementHelpers.GetDistance(player.Position, held) > 12f,
                    $"Part E ({label}): a held hireling stays in place (moved {MovementHelpers.GetDistance(hireling.Position, held):0.0}u, hero {MovementHelpers.GetDistance(player.Position, held):0.0}u away)");
                lock (s.Game.UpdateLock) hireling.WalkSpeed = walkSpeed;
                ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(hireling.Position, player.Position) < 12f, Soon),
                    $"Part E ({label}): and catches up once he can walk");

                // Long teleport: hireling follows beside hero, never lost and never at d=0.
                if (worldSno == WorldSno.trout_town)
                {
                    var far = MovementHelpers.OnGround(world, new Vector3D(2845f, 2935f, 24f));
                    lock (s.Game.UpdateLock)
                    {
                        // In the middle of a walk, whose rest must not pull it back from the hero's side.
                        hireling.Locomotor.Go(start);
                        player.Teleport(far);
                    }
                    ok &= Expect(s.WaitUntil(() => hireling.IsRevealedToPlayer(player), Soon), $"Part E ({label}): hireling revealed after teleport");
                    var farDist = MovementHelpers.GetDistance(hireling.Position, player.Position);
                    ok &= Expect(farDist > 1.5f && farDist < 10f && MovementHelpers.IsWalkable(world, hireling.Position),
                        $"Part E ({label}): hireling arrives beside hero after teleport (d_hero={farDist:0.0}u)");
                }

                var findings = PlaythroughWatch.Findings(s.Game)
                    .Where(f => f.Sno == "_hireling_scoundrel" && f.Rule is "npc-off-navmesh" or "npc-jump" or "npc-inside-hero").ToList();
                ok &= Expect(findings.Count == 0,
                    $"Part E ({label}): zero hireling movement findings ({string.Join("; ", findings)})");
            }
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }
}
