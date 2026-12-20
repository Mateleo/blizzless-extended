using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using ActData = DiIiS_NA.Core.MPQ.FileFormats.Act;
using NavScene = DiIiS_NA.Core.MPQ.FileFormats.Scene;
using ObjectiveType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType;

namespace HeadlessPlay;

/// <summary>
/// Plays the campaign without a script: every loop reads the trigger the current quest step waits for
/// (Game.QuestProgress.QuestTriggers) and performs the matching action. A watchdog stops the run when
/// the quest has not advanced for a while and writes a stall report with a stable signature.
/// No LLM, no per-quest code: new acts only need new generic behaviour, never new scripts.
/// </summary>
internal static class Autopilot
{
    static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(90);

    /// <summary>One thing the current step waits for, as registered by the quest script.</summary>
    sealed record Objective(ObjectiveType Type, int Key, int Counter, int Count)
    {
        public string Describe() => $"{Type switch
        {
            ObjectiveType.HadConversation => "talk",
            ObjectiveType.KillMonster or ObjectiveType.MonsterFromGroup => "kill",
            ObjectiveType.EnterLevelArea => "enter-area",
            ObjectiveType.EnterTrigger => "approach",
            ObjectiveType.InteractWithActor => "use",
            _ => Type.ToString(),
        }} {KeyName()}{(Count > 1 ? $" ({Counter}/{Count})" : "")}";

        public string KeyName() => Type is ObjectiveType.KillMonster or ObjectiveType.MonsterFromGroup or
            ObjectiveType.EnterTrigger or ObjectiveType.InteractWithActor
            ? $"{(ActorSno)Key}" : Key.ToString();
    }

    public static bool Run(Options o)
    {
        var bots = Math.Clamp(o.AutoplayBots, 1, 4);
        var toons = HostSetup.EnsureToons(o, bots, $"auto{Guid.NewGuid():N}"[..20]);
        using var s = new Session(o, toons, act: o.Act, quest: o.AutoplayQuest, step: o.AutoplayStep, level: o.AutoplayLevel);
        s.JoinAll(JoinTimeout);
        var pilot = new Pilot(s, o);
        try { return pilot.Play(); }
        finally { pilot.Stop(); }
    }

    sealed class Pilot
    {
        readonly Session s;
        readonly Options o;
        readonly Game game;
        readonly List<Thread> threads = new();
        volatile bool stopping;
        readonly ConcurrentDictionary<Bot, Marker> markers = new();
        /// <summary>When a scripted camera sequence started; the client has no control until it stops.</summary>
        readonly ConcurrentDictionary<Bot, DateTime> cutscenes = new();
        readonly ConcurrentDictionary<Bot, ConcurrentDictionary<int, DateTime>> conversations = new();
        readonly Dictionary<string, int> failures = new();
        readonly Dictionary<string, string> lastFailure = new();
        string lastNoRoute = ""; // this step's last walk that found no route, for the stall report
        readonly HashSet<uint> exploredScenes = new();
        readonly HashSet<WorldSno> visitedWorlds = new();
        readonly List<string> steps = new();
        readonly StreamWriter report;

        sealed record Marker(uint WorldId, Vector3D Position, DateTime Seen);

        public Pilot(Session session, Options options)
        {
            s = session;
            o = options;
            game = s.Game;
            if (o.AutoplayReport != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(o.AutoplayReport)!);
                report = new StreamWriter(o.AutoplayReport, append: false) { AutoFlush = true };
            }
        }

        // ------------------------------------------------------------------ main loop

        public bool Play()
        {
            s.FastTravelSteps = o.AutoplayFast;
            foreach (var bot in s.Bots)
            {
                if (o.AutoplayGear) AutoplayGear.Equip(s, bot, o.AutoplayLevel);
                if (o.AutoplayAssist) Assist(bot);
                StartDaemon(bot);
                if (bot != s.Bot0) StartFollower(bot);
            }
            Write($"# Autoplay {DateTime.Now:yyyy-MM-dd HH:mm} act {game.CurrentAct}, {s.Bots.Count} bot(s), " +
                $"fast={o.AutoplayFast}, assist={(o.AutoplayAssist ? "god" : "none")}, class {s.Bot0.Toon.Class}");
            var leader = s.Bot0;
            var clock = Stopwatch.StartNew();
            var stepClock = Stopwatch.StartNew();
            var current = (game.CurrentQuest, game.CurrentStep);
            var warningsAtStep = BotLogTarget.WarningCount;
            var lastAction = "start";
            Write($"START {current.CurrentQuest}/{current.CurrentStep}");
            while (true)
            {
                var now = (game.CurrentQuest, game.CurrentStep);
                var loadActions = LoadActionCounts();
                var destinations = PortalDestinations();
                if (now != current)
                {
                    // Worlds the new step prepared on-load actions for: that is where it happens.
                    // A hint stays until a bot has been in that world: later steps often happen there too.
                    stepLoadWorlds = loadActions.Where(kv => kv.Value > lastLoadActions.GetValueOrDefault(kv.Key))
                        .Select(kv => kv.Key).ToHashSet();
                    hintWorlds.UnionWith(stepLoadWorlds);
                    hintWorlds.ExceptWith(visitedWorlds);
                    // Portals the new step rewired (a random crypt entrance becomes the story one).
                    hintExits = destinations.Where(kv => lastDestinations.TryGetValue(kv.Key, out var before) && before != kv.Value)
                        .Select(kv => kv.Key).ToHashSet();
                    if (hintExits.Count > 0) Log.Info($"autoplay {now.CurrentQuest}/{now.CurrentStep} rewired portals: {hintExits.Count}");
                    failedHints.Clear();
                    if (hintWorlds.Count > 0) Log.Info($"autoplay {now.CurrentQuest}/{now.CurrentStep} hints: {string.Join(", ", hintWorlds)}");
                    var warnings = BotLogTarget.WarningCount - warningsAtStep;
                    Write($"OK {current.CurrentQuest}/{current.CurrentStep} -> {now.CurrentQuest}/{now.CurrentStep} " +
                        $"{stepClock.Elapsed.TotalSeconds:0.0}s via {lastAction}{(warnings > 0 ? $" ({warnings} warnings)" : "")}");
                    current = now;
                    stepClock.Restart();
                    stepStarted = DateTime.UtcNow;
                    warningsAtStep = BotLogTarget.WarningCount;
                    failures.Clear();
                    lastFailure.Clear();
                    lastNoRoute = "";
                    // An exit no walk reached is only walled off from where that walk started.
                    failedExits.Clear(); exitFailures.Clear();
                    unreachable.Clear(); pendingVisits.Clear(); bounced.Clear(); lastWaypointHop = null; detoursTried.Clear(); markerSpotsTried.Clear(); markersReached.Clear(); usedTargets.Clear(); dataHints.Clear(); dataHintsFor = null; enterVia = null; enterViaTarget = null; enterViaDone = false;
                }
                lastLoadActions = loadActions;
                lastDestinations = destinations;
                actingStep = now;
                if (o.AutoplayUntil != 0 && game.CurrentQuest == o.AutoplayUntil)
                {
                    Write($"DONE reached quest {o.AutoplayUntil} in {clock.Elapsed.TotalMinutes:0.0} min");
                    return true;
                }
                if (CampaignFinished())
                {
                    Write($"DONE campaign finished at {now.CurrentQuest}/{now.CurrentStep} in {clock.Elapsed.TotalMinutes:0.0} min");
                    return o.AutoplayUntil == 0;
                }
                if (!leader.Client.Connected)
                {
                    Stall("the leader's connection closed: " + leader.Client.CloseReason, warningsAtStep);
                    return false;
                }
                if (stepClock.Elapsed > TimeSpan.FromSeconds(o.AutoplayStallSeconds))
                {
                    Stall($"no quest progress for {o.AutoplayStallSeconds} s", warningsAtStep);
                    return false;
                }
                if (clock.Elapsed > TimeSpan.FromMinutes(o.AutoplayMinutes))
                {
                    Stall($"time limit of {o.AutoplayMinutes} min", warningsAtStep);
                    return false;
                }

                var objectives = Objectives();
                if (leader.Player.Dead) { Thread.Sleep(500); continue; }
                if (cutscenes.TryGetValue(leader, out var since) && DateTime.UtcNow - since < TimeSpan.FromSeconds(90))
                {
                    lastAction = "watch cutscene";
                    Thread.Sleep(500);
                    continue;
                }
                // Let a scripted escort finish before taking the next waypoint.
                // Some scenes wait for player input, so bound the pause.
                if (objectives.Any(x => x.Type == ObjectiveType.EnterLevelArea) &&
                    game.HasActiveScene(leader.Player.World))
                {
                    s.WaitUntil(() => !game.HasActiveScene(leader.Player.World), TimeSpan.FromSeconds(12));
                    if (StepEnded(leader)) continue;
                }
                // A player unlocks the waypoints they walk past. One the bot never stepped on can leave it no way back
                // to that part of a world later (Desolate Sands for the Vault of the Assassin, Caldeum for the sewers).
                if (PickUpWaypoint(leader)) continue;
                // This step's on-load actions run when a player moves in their world. One the bot only passed through
                // (in by a portal, straight out by the next) never ran them, and they often create the objective
                // (the Archives' second centerpiece in a2dun_zolt_level01): go back and take a few steps there.
                // Only once the objective is nowhere to be found: an action left by a step the server skipped
                // (a2dun_cald after 57331/7) would otherwise pull the bot out of the sewers 78264/9 happens in.
                if (objectives.Count > 0 && lastFailure.Values.Any(f => f.StartsWith("no visible")))
                {
                    var counts = LoadActionCounts();
                    var pending = stepLoadWorlds.FirstOrDefault(w => counts.GetValueOrDefault(w) > 0 &&
                        pendingVisits.GetValueOrDefault(w) < 3 && game.Worlds.Any(x => x.SNO == w));
                    if (pending != default)
                    {
                        pendingVisits[pending] = pendingVisits.GetValueOrDefault(pending) + 1;
                        lastAction = $"run the on-load actions of {pending}";
                        var go = Travel(leader, pending);
                        if (go == null && leader.Player.World.SNO == pending)
                        {
                            var p = leader.Player.Position;
                            foreach (var (dx, dy) in new[] { (8f, 0f), (-8f, 0f), (0f, 8f), (0f, -8f) })
                                if (Walk(leader, new Vector3D(p.X + dx, p.Y + dy, p.Z), 3f) == null) break;
                        }
                        Log.Info($"autoplay {now.CurrentQuest}/{now.CurrentStep} on-load actions of {pending}: {go ?? "visited"}, " +
                            $"left {LoadActionCounts().GetValueOrDefault(pending)}");
                        continue;
                    }
                }
                if (objectives.Count == 0)
                {
                    lastAction = "wait (no trigger)";
                    // Timed or scripted steps: stay alive and clear what attacks.
                    if (FightNearby(leader, 30f, TimeSpan.FromSeconds(2))) continue;
                    // A boss fight the boss's own script advances (Diablo's first phase): go and fight it.
                    var boss = FindActors(leader, a => a.World == leader.Player.World && a is Monster && !a.Dead &&
                        (a is DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Boss || a.Attributes[GameAttributes.Quest_Monster]) &&
                        !a.Attributes[GameAttributes.God] && !a.Attributes[GameAttributes.Untargetable]).FirstOrDefault();
                    if (boss == null)
                    {
                        // A step the server advances when a world loads (121792/34 waits for Caldeum after
                        // Kulle's chamber): go back there, even if a bot was there before.
                        // The server runs those actions on player movement: one who arrived by waypoint and stands
                        // still never triggers them, so take a step.
                        if (stepLoadWorlds.Contains(leader.Player.World.SNO) &&
                            LoadActionCounts().GetValueOrDefault(leader.Player.World.SNO) > 0)
                        {
                            lastAction = $"step in {leader.Player.World.SNO} (no trigger)";
                            var p = leader.Player.Position;
                            foreach (var (dx, dy) in new[] { (8f, 0f), (-8f, 0f), (0f, 8f), (0f, -8f) })
                                if (Walk(leader, new Vector3D(p.X + dx, p.Y + dy, p.Z), 3f) == null) break;
                            Thread.Sleep(500);
                            continue;
                        }
                        var back = stepLoadWorlds.FirstOrDefault(w => w != leader.Player.World.SNO && !failedHints.Contains(w));
                        // The server often ends such a step by itself a moment later (57331/7 -> 78264/9 after 0.14 s):
                        // leaving at once took the bot out of the sewers the next step happens in.
                        if (back != default && stepClock.Elapsed > TimeSpan.FromSeconds(3))
                        {
                            lastAction = $"enter {back} (no trigger)";
                            var go = Travel(leader, back);
                            if (go != null) { failedHints.Add(back); Log.Info($"autoplay {now.CurrentQuest}/{now.CurrentStep} no route back to {back}: {go}"); }
                            continue;
                        }
                        Thread.Sleep(500);
                        continue;
                    }
                    lastAction = $"fight {boss.SNO} (no trigger)";
                    var reach = GoTo(leader, boss.World, boss.Position, 8f);
                    if (reach == null || MovementHelpers.GetDistance(leader.Player.Position, boss.Position) < BigReach)
                        Attack(leader, boss, TimeSpan.FromSeconds(10));
                    continue;
                }
                // A trigger stays registered after its count is reached (the next wave or event follows): skip it.
                var open = objectives.Where(x => x.Counter < x.Count).ToList();
                if (open.Count == 0) open = objectives;
                var here = leader.Player.World;
                var objective = open
                    // One that keeps failing yields to the others, even when it is the one here.
                    .OrderBy(x => failures.GetValueOrDefault(Key(x)) >= 3 ? 1 : 0)
                    .ThenBy(x => IsHere(x, here) ? 0 : 1)
                    .ThenBy(x => failures.GetValueOrDefault(Key(x)))
                    .ThenBy(x => Priority(x.Type)).First();
                lastAction = objective.Describe();
                string failure;
                try { failure = Pursue(leader, objective); }
                catch (Exception ex) { failure = $"{ex.GetType().Name}: {ex.Message}"; }
                if (System.Environment.GetEnvironmentVariable("AUTOPLAY_TRACE") == "1")
                    Log.Info($"trace {game.CurrentQuest}/{game.CurrentStep} {objective.Describe()} -> {failure ?? "ok"}; " +
                        $"at {leader.Player.World.SNO} {leader.Player.Position}");
                if (failure != null)
                {
                    var key = Key(objective);
                    failures[key] = failures.GetValueOrDefault(key) + 1;
                    if (lastFailure.GetValueOrDefault(key) != failure)
                        Log.Info($"autoplay {game.CurrentQuest}/{game.CurrentStep} {objective.Describe()}: {failure}");
                    lastFailure[key] = failure;
                    if (failure.Contains("no walkable route")) lastNoRoute = failure;
                    Thread.Sleep(300);
                }
            }
        }

        bool CampaignFinished()
        {
            var quests = game.QuestManager.Quests;
            if (!quests.TryGetValue(game.CurrentQuest, out var q) || !q.Completed || q.NextQuest != -1) return false;
            // Acts I to III end the same way: their last step advances the quest, then changes act (ChangeAct).
            // Act IV's end does not change act (the game ends there, as in the real one; Act V is a new game).
            if (game.CurrentAct == 400) return true;
            var act = game.CurrentAct;
            return !s.WaitUntil(() => game.CurrentAct != act, TimeSpan.FromSeconds(15));
        }

        static string Key(Objective x) => $"{x.Type}:{x.Key}";

        static int Priority(ObjectiveType t) => t switch
        {
            ObjectiveType.KillMonster or ObjectiveType.MonsterFromGroup => 0,
            ObjectiveType.InteractWithActor => 1,
            ObjectiveType.EnterTrigger => 2,
            ObjectiveType.HadConversation => 3,
            _ => 4,
        };

        List<Objective> Objectives()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    return game.QuestProgress.QuestTriggers
                        // Re-entering a one-shot scene cannot advance the remaining objective.
                        .Where(t => t.Value.QuestEvent?.IsConsumed != true)
                        .Select(t => new Objective(t.Value.TriggerType, t.Key, t.Value.Counter, t.Value.Count))
                        .ToList();
                }
                catch (InvalidOperationException) { Thread.Sleep(20); }
            }
            return new List<Objective>();
        }

        string Pursue(Bot bot, Objective x) => x.Type switch
        {
            ObjectiveType.KillMonster or ObjectiveType.MonsterFromGroup => Kill(bot, (ActorSno)x.Key),
            ObjectiveType.InteractWithActor => Interact(bot, (ActorSno)x.Key),
            ObjectiveType.EnterTrigger => Approach(bot, (ActorSno)x.Key),
            ObjectiveType.HadConversation => Talk(bot, x.Key),
            ObjectiveType.EnterLevelArea => EnterArea(bot, x.Key),
            _ => $"no behaviour for {x.Type}",
        };

        // ------------------------------------------------------------------ objectives

        /// <summary>What a kill objective counts: monsters, and breakables such as the Fortress's soul grinder.</summary>
        static bool Killable(Actor a) => a is Monster or DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.DesctructibleLootContainer;

        string Kill(Bot bot, ActorSno sno)
        {
            var targets = FindActors(bot, a => a.SNO == sno && Killable(a) && !a.Dead && !a.Attributes[GameAttributes.God]).ToList();
            var target = targets.FirstOrDefault(a => a.Attributes[GameAttributes.Quest_Monster]) ?? targets.FirstOrDefault();
            // One left here that no walk reaches: fight it from the edge before travelling to another world for one
            // (the bot left Belial's palace, which has no way back, for the last snake-man guard).
            var stuck = bot.Player.World.Actors.Values.FirstOrDefault(a => a.SNO == sno && Killable(a) && !a.Dead &&
                a.Visible && !a.Hidden && !a.Attributes[GameAttributes.God] && unreachable.Contains(a.GlobalID) &&
                !edgeTried.Contains(a.GlobalID));
            if (stuck != null && (target == null || target.World != bot.Player.World))
            {
                edgeTried.Add(stuck.GlobalID);
                var edge = Walk(bot, stuck.Position, BigReach - 5f);
                if (edge == null || MovementHelpers.GetDistance(bot.Player.Position, stuck.Position) < BigReach)
                    return Attack(bot, stuck, TimeSpan.FromSeconds(25));
                return $"no reach to {sno} at {stuck.Position}: {edge}";
            }
            if (target == null) return Missing(bot, sno, $"no living {sno} in the loaded worlds");
            // The last kill here may not have counted yet (death takes a moment): give it time before leaving the
            // world for another one (the bot left Belial's palace for a snake-man in town just before the step moved).
            if (target.World != bot.Player.World)
            {
                var before = (game.CurrentQuest, game.CurrentStep, Counter());
                if (s.WaitUntil(() => (game.CurrentQuest, game.CurrentStep, Counter()) != before, TimeSpan.FromSeconds(4))) return null;
            }
            // Big monsters (the Act III demon hearts) stand on ground nobody can walk: fight from the nearest edge.
            string travel = null;
            var near = bot.Player.World == target.World && MovementHelpers.GetDistance(bot.Player.Position, target.Position) < BigReach;
            foreach (var r in near ? Array.Empty<float>() : new[] { 5f, 15f, 30f })
            {
                travel = GoTo(bot, target.World, target.Position, r);
                if (travel == null || !travel.Contains("no walkable route")) break;
            }
            if (travel != null) return Unreachable(target, travel);
            return Attack(bot, target, TimeSpan.FromSeconds(25));
        }

        string Interact(Bot bot, ActorSno sno)
        {
            // Counted objectives need a different actor each time: skip the ones already operated or used.
            var target = FindActors(bot, a => a.SNO == sno && !a.Dead && !usedTargets.Contains(a.GlobalID) &&
                !a.Attributes[GameAttributes.Gizmo_Has_Been_Operated]).FirstOrDefault();
            if (target == null && usedTargets.Count > 0 && FindActors(bot, a => a.SNO == sno && !a.Dead &&
                    !a.Attributes[GameAttributes.Gizmo_Has_Been_Operated]).Any())
            {
                usedTargets.Clear(); // every candidate was tried once: retry them
                return $"retrying the {sno} already used";
            }
            if (target == null)
            {
                return Missing(bot, sno, $"no visible {sno} in the loaded worlds");
            }
            // Big gizmos stand on their own unwalkable footprint (the Storm Halls centerpiece is 16 units from the
            // nearest walkable cell): use them from the edge, as a player clicking one would.
            string travel = null;
            foreach (var r in new[] { 6f, 15f, 25f })
            {
                travel = GoTo(bot, target.World, target.Position, r);
                if (travel == null || !travel.Contains("no walkable route")) break;
            }
            if (travel != null) return Unreachable(target, travel);
            var before = (game.CurrentQuest, game.CurrentStep, Counter());
            var use = UseActor(bot, target, null);
            if (use != null) return use;
            usedTargets.Add(target.GlobalID);
            return s.WaitUntil(() => (game.CurrentQuest, game.CurrentStep, Counter()) != before, TimeSpan.FromSeconds(4))
                ? null : $"used {sno} at {target.Position} without effect";
        }

        /// <summary>A target that hasn't spawned yet: walk to the spot where a loaded scene's marker set places it.
        /// Null when no loaded scene has such a marker.</summary>
        /// <summary>A target in none of the loaded worlds: its marker in a loaded scene, its tileset, then the
        /// worlds whose scenes place it, then a general search.</summary>
        string Missing(Bot bot, ActorSno sno, string why)
        {
            var toward = TowardsMarker(bot, sno) ?? TowardsTileset(bot, sno);
            if (toward != null) return toward;
            HintsFor(sno);
            dataHints.UnionWith(WorldsPlacing(sno).Where(w => !visitedWorlds.Contains(w)));
            return Search(bot, why);
        }

        string TowardsMarker(Bot bot, ActorSno sno)
        {
            var spots = WorldsByDistance(bot).SelectMany(w => w.Scenes.Values.SelectMany(sc =>
                    Scene.PreCachedMarkers.TryGetValue(sc.SceneSNO.Id, out var markers)
                        ? markers.Where(m => m.Type == DiIiS_NA.Core.MPQ.FileFormats.MarkerType.Actor && m.SNOHandle.Id == (int)sno)
                            .Select(m => (World: w, Position: m.PRTransform.Vector3D + sc.Position))
                        : Enumerable.Empty<(World World, Vector3D Position)>()))
                .Where(x => !markerSpotsTried.Contains((x.World.GlobalID, (int)x.Position.X, (int)x.Position.Y)))
                .ToList();
            if (spots.Count == 0) return null;
            var spot = spots.OrderBy(x => x.World == bot.Player.World ? MovementHelpers.GetDistance(x.Position, bot.Player.Position) : 1e6f).First();
            markerSpotsTried.Add((spot.World.GlobalID, (int)spot.Position.X, (int)spot.Position.Y));
            var go = GoTo(bot, spot.World, spot.Position, 8f);
            return go == null ? $"walked to where a marker places {sno}" : $"walking to the marker for {sno}: {go}";
        }

        /// <summary>Actor names carry their tileset (_a3dunrmpt_signal_fire lives in a3dun_rmpt_level01): take an
        /// unvisited exit of a loaded world into a world of that tileset. Null when there is none.</summary>
        string TowardsTileset(Bot bot, ActorSno sno)
        {
            static string Flat(string name) => name.Replace("_", "").ToLowerInvariant();
            var tileset = sno.ToString().TrimStart('_').Split('_')[0].ToLowerInvariant();
            if (tileset.Length < 6) return null; // too generic ("a3dun", "x1") to point anywhere
            var exit = WorldsByDistance(bot).SelectMany(Exits)
                .Where(e => !visitedWorlds.Contains(e.To) && !failedExits.Contains(e.Actor.GlobalID) &&
                    Flat(e.To.ToString()).StartsWith(tileset) && SeenBy(e, bot.Player))
                .OrderBy(e => e.Actor.World == bot.Player.World ? MovementHelpers.GetDistance(e.Actor.Position, bot.Player.Position) : 1e6f)
                .FirstOrDefault();
            if (exit == null) return null;
            var go = TakePortal(bot, exit);
            if (go != null) FailExit(exit.Actor.GlobalID);
            return go == null ? $"into {exit.To}, the tileset of {sno}" : $"into {exit.To}, the tileset of {sno}: {go}";
        }

        readonly HashSet<(uint, int, int)> markerSpotsTried = new();
        readonly HashSet<(uint, int, int)> markersReached = new();
        (int Counter, DateTime At) progress;
        readonly HashSet<uint> usedTargets = new();

        /// <summary>Worlds with a scene whose marker set places the actor: the world's fixed scene list, its DRLG
        /// tile set (the templates use it), or the DRLG-Emu tiles of a generated world.</summary>
        static IReadOnlyList<WorldSno> WorldsPlacing(ActorSno sno) => worldsPlacing.GetOrAdd(sno, _ =>
        {
            var scenes = Scene.PreCachedMarkers
                .Where(kv => kv.Value.Any(m => m.Type == DiIiS_NA.Core.MPQ.FileFormats.MarkerType.Actor && m.SNOHandle.Id == (int)sno))
                .Select(kv => kv.Key).ToHashSet();
            var worlds = new HashSet<WorldSno>();
            var tileSets = new List<WorldSno>();
            foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Worlds])
                if (asset.Data is DiIiS_NA.Core.MPQ.FileFormats.World data)
                {
                    if (data.SceneParams?.SceneChunks?.Any(c => scenes.Contains(c.SNOHandle.Id)) == true) worlds.Add((WorldSno)id);
                    else if (data.DRLGParams?.Any(d => d.Tiles?.Any(t => scenes.Contains(t.SNOScene)) == true) == true) tileSets.Add((WorldSno)id);
                }
            var session = DiIiS_NA.Core.Storage.DBSessions.WorldSession;
            var containers = session.Query<DiIiS_NA.Core.Storage.WorldSceneBase.Entities.DRLG_Tile>()
                .Where(t => scenes.Contains(t.SNOHandle_Id)).Select(t => t.Head_Container).ToList().ToHashSet();
            foreach (var c in session.Query<DiIiS_NA.Core.Storage.WorldSceneBase.Entities.DRLG_Container>().ToList())
                if (containers.Contains((int)c.Id)) worlds.Add((WorldSno)c.WorldSNO);
            // A tile set only says the scene may be picked, and many caves share one: try those last.
            var ordered = worlds.Concat(tileSets.Where(w => !worlds.Contains(w))).ToList();
            Log.Info($"autoplay {sno} is placed by scenes {string.Join(",", scenes)} in worlds {string.Join(", ", ordered)}");
            return ordered;
        });

        static readonly ConcurrentDictionary<ActorSno, IReadOnlyList<WorldSno>> worldsPlacing = new();

        /// <summary>Worlds whose fixed scene list or DRLG tiles belong to the level area.</summary>
        static IReadOnlyList<WorldSno> WorldsWithArea(int area) => worldsWithArea.GetOrAdd(area, _ =>
        {
            var worlds = new HashSet<WorldSno>();
            foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Worlds])
                if (asset.Data is DiIiS_NA.Core.MPQ.FileFormats.World data &&
                    data.SceneParams?.SceneChunks?.Any(c => c.SceneSpecification?.SNOLevelAreas?.Contains(area) == true) == true)
                    worlds.Add((WorldSno)id);
            var session = DiIiS_NA.Core.Storage.DBSessions.WorldSession;
            var containers = session.Query<DiIiS_NA.Core.Storage.WorldSceneBase.Entities.DRLG_Tile>()
                .Where(t => t.SNOLevelArea == area).Select(t => t.Head_Container).ToList().ToHashSet();
            foreach (var c in session.Query<DiIiS_NA.Core.Storage.WorldSceneBase.Entities.DRLG_Container>().ToList())
                if (containers.Contains((int)c.Id)) worlds.Add((WorldSno)c.WorldSNO);
            Log.Info($"autoplay level area {area} is in worlds {string.Join(", ", worlds)}");
            return worlds.ToList();
        });

        static readonly ConcurrentDictionary<int, IReadOnlyList<WorldSno>> worldsWithArea = new();

        string Approach(Bot bot, ActorSno sno)
        {
            // The Gardens of Hope open a floor's rift to Hell when a corruption there dies (the hellrift one always,
            // the others at random; DeathPayload). Exploring only met them by chance: the second floor took ~10 min.
            if (sno == ActorSno._a4_heaven_gardens_hellportal && !bot.Player.World.Actors.Values.Any(a => a.SNO == sno))
                foreach (var corruption in new[] { ActorSno._a4dun_garden_corruption_hellrift_monster, ActorSno._a4dun_garden_corruption_monster })
                    if (bot.Player.World.Actors.Values.Any(a => a.SNO == corruption && Killable(a) && !a.Dead && !unreachable.Contains(a.GlobalID)))
                    {
                        var hunt = Kill(bot, corruption);
                        return hunt == null ? null : $"opening the rift: {hunt}";
                    }
            // Proximity targets are often invisible markers or not-yet-revealed NPCs.
            // A copy already stood at without effect is the wrong one (the first hell rift when the step wants the second).
            var target = FindActors(bot, a => a.SNO == sno && !usedTargets.Contains(a.GlobalID)).FirstOrDefault() ??
                WorldsByDistance(bot).SelectMany(w => w.Actors.Values.Where(a => a.SNO == sno && !usedTargets.Contains(a.GlobalID) && !unreachable.Contains(a.GlobalID))).FirstOrDefault();
            if (target == null) return Missing(bot, sno, $"no {sno} in the loaded worlds");
            // The server fires proximity triggers within 20 units: decoration on unwalkable ground counts from nearby.
            var travel = GoTo(bot, target.World, target.Position, 2f);
            if (travel != null && travel.Contains("no walkable route")) travel = GoTo(bot, target.World, target.Position, 15f);
            if (travel != null) return Unreachable(target, travel);
            var before = (game.CurrentQuest, game.CurrentStep);
            if (s.WaitUntil(() => (game.CurrentQuest, game.CurrentStep) != before, TimeSpan.FromSeconds(3))) return null;
            // The proximity check runs on movement: step off and back on.
            var p = bot.Player.Position;
            CampaignNavigation.Approach(s, bot, new Vector3D(p.X + 4f, p.Y, p.Z), 2f, out _);
            CampaignNavigation.Approach(s, bot, target.Position, 1.5f, out _);
            if (s.WaitUntil(() => (game.CurrentQuest, game.CurrentStep) != before, TimeSpan.FromSeconds(3))) return null;
            usedTargets.Add(target.GlobalID);
            return $"stood at {sno} ({target.Position}) without effect";
        }

        string Talk(Bot bot, int conversation)
        {
            // A conversation the server started on its own is being answered by the daemon: wait for it.
            // Only early in the step: a conversation the server keeps relaunching must not hold the bot forever.
            if (conversations[bot].TryGetValue(conversation, out var heard) && DateTime.UtcNow - heard < TimeSpan.FromSeconds(20) &&
                DateTime.UtcNow - stepStarted < TimeSpan.FromSeconds(60))
            {
                Thread.Sleep(500);
                return null;
            }
            var npc = FindActors(bot, a => a is InteractiveNPC n && !a.Dead &&
                    n.Conversations.Any(c => c.ConversationSNO == conversation))
                .FirstOrDefault();
            if (npc == null)
            {
                // The conversation's speakers, from the game data.
                // No NPC offers it: the scene likely plays in a world this step prepared (Adria's tower), go there first.
                // Once there, look around it: such scenes start when the player walks in (the tower's, below Y 140).
                if (hintWorlds.Any(w => w != bot.Player.World.SNO && !visitedWorlds.Contains(w) && !failedHints.Contains(w)) ||
                    hintWorlds.Contains(bot.Player.World.SNO) && bot.Player.World.Scenes.Values
                        .Any(sc => sc.Specification != null && !exploredScenes.Contains(sc.GlobalID)))
                    return Search(bot, $"no NPC offers conversation {conversation}");
                var speakers = Speakers(conversation);
                npc = FindActors(bot, a => speakers.Contains((int)a.SNO) && !a.Dead && !usedTargets.Contains(a.GlobalID)).FirstOrDefault();
            }
            if (npc == null)
            {
                // Often started by the step itself after a moment, or by walking near someone.
                Thread.Sleep(1000);
                return conversations[bot].ContainsKey(conversation)
                    ? $"conversation {conversation} was heard without moving the step"
                    : Search(bot, $"no NPC offers conversation {conversation}");
            }
            var travel = GoTo(bot, npc.World, npc.Position, 6f);
            if (travel != null) return Unreachable(npc, travel);
            var asked = DateTime.UtcNow;
            var use = UseActor(bot, npc, conversation);
            if (use != null) return use;
            // Heard after asking: an earlier hearing of the same conversation does not count.
            if (s.WaitUntil(() => conversations[bot].TryGetValue(conversation, out var at) && at >= asked, TimeSpan.FromSeconds(5))) return null;
            // A speaker elsewhere (Adria in the keep, not in her tower's event) is the wrong copy: try others, then search.
            usedTargets.Add(npc.GlobalID);
            return $"{npc.SNO} did not start conversation {conversation}";
        }

        static readonly ConcurrentDictionary<int, int[]> speakers = new();

        static int[] Speakers(int conversation) => speakers.GetOrAdd(conversation, c =>
        {
            if (!MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(c, out var asset)) return Array.Empty<int>();
            var data = (DiIiS_NA.Core.MPQ.FileFormats.Conversation)asset.Data;
            return new[] { data.SNOPrimaryNpc, data.SNOAltNpc1, data.SNOAltNpc2, data.SNOAltNpc3, data.SNOAltNpc4 }
                .Where(x => x > 0).ToArray();
        });

        string EnterArea(Bot bot, int area)
        {
            var player = bot.Player;
            if (Session.LevelAreasAt(player.World, player.Position).Contains(area))
            {
                // Already inside: the trigger fires on entry, so step out of the scene and back in.
                var other = player.World.Scenes.Values.Where(sc => sc.Specification != null &&
                        !sc.Specification.SNOLevelAreas.Contains(area))
                    .OrderBy(sc => MovementHelpers.GetDistance(Center(sc), player.Position)).FirstOrDefault();
                if (other == null) return $"already in level area {area} and no other area in {player.World.SNO}";
                var back = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
                var outward = WalkToScene(bot, other);
                if (outward != null) return "leaving the area to re-enter it: " + outward;
                CampaignNavigation.Approach(s, bot, back, 3f, out var f);
                return f;
            }

            // 1. An unlocked waypoint in that area.
            var waypoint = Waypoints().FirstOrDefault(w => w.Area == area && game.OpenedWaypoints.Contains(w.Index));
            if (waypoint != default) return TeleportToWaypoint(bot, waypoint.Index);

            // 2. A portal that leads into the area.
            var portal = WorldsByDistance(bot).SelectMany(Exits).FirstOrDefault(e => e.Area == area && !failedExits.Contains(e.Actor.GlobalID) && SeenBy(e, bot.Player));
            if (portal != null) return TakePortal(bot, portal);
            // A portal shown only after the quest moved on is revealed again when the hero comes close: step up to it.
            var unseen = Exits(bot.Player.World).Where(e => e.Area == area && !SeenBy(e, bot.Player) && !failedExits.Contains(e.Actor.GlobalID))
                .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, bot.Player.Position)).FirstOrDefault();
            if (unseen != null)
            {
                Trace($"portal {unseen.Actor.SNO} into {area} at {unseen.Actor.Position} is not revealed: walking up to it");
                var near = Walk(bot, unseen.Actor.Position, 5f);
                if (near == null && s.WaitUntil(() => unseen.Actor.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(3)))
                    return TakePortal(bot, unseen);
                FailExit(unseen.Actor.GlobalID);
                return $"portal {unseen.Actor.SNO} into {area} stayed hidden from the hero: {near ?? "standing next to it"}";
            }

            // 2b. A portal into the area that a closed door keeps hidden: open the door, then take it.
            var hidden = WorldsByDistance(bot).SelectMany(w => w.Actors.Values.OfType<Portal>())
                .FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == area && p.Destination.WorldSNO > 0 &&
                    (!p.Visible || p.Hidden) && !failedExits.Contains(p.GlobalID));
            if (hidden != null)
            {
                var near = GoTo(bot, hidden.World, hidden.Position, 10f);
                if (near != null) return $"walking to the hidden way into {area}: {near}";
                OpenDoorsNear(bot, hidden.Position, 12f);
                if (!s.WaitUntil(() => hidden.Visible && !hidden.Hidden, TimeSpan.FromSeconds(6)))
                {
                    FailExit(hidden.GlobalID);
                    return $"{hidden.SNO} to level area {area} stayed hidden after opening the doors near it";
                }
                return TakePortal(bot, new Exit(hidden, (WorldSno)hidden.Destination.WorldSNO, area));
            }

            // 2c. A way into the area right here that no walk reaches yet: the step may still be opening it (the
            // Ancient Waterway's second lever drains the channel over ~20 s). Wait, then retry it once, before leaving
            // by another world (a party run had loaded the Oasis early and left for town by waypoint, #80).
            var walled = Exits(player.World).Where(e => e.Area == area && failedExits.Contains(e.Actor.GlobalID)).ToList();
            if (walled.Count > 0 && openingWaited.Add((game.CurrentQuest, game.CurrentStep, area)))
            {
                var waited = DateTime.UtcNow - stepStarted;
                if (waited < TimeSpan.FromSeconds(25)) Thread.Sleep(TimeSpan.FromSeconds(25) - waited);
                foreach (var e in walled) failedExits.Remove(e.Actor.GlobalID);
                Trace($"way into {area} walled off at the start of the step: waited {Math.Max(25, (int)waited.TotalSeconds)} s, retrying it");
                return null;
            }

            // 3. A loaded world that contains the area (unless already on the way in through another world).
            if (enterVia is { } through && enterViaTarget is { } onto && !enterViaDone)
            {
                if (player.World.SNO != through)
                {
                    var via = Travel(bot, through);
                    if (via == null || !via.StartsWith("no known route")) return via == null ? null : $"into {through}: {via}";
                }
                else
                {
                    // Inside: leave by its exit onto the area's world, exploring until that exit shows.
                    var exit = Exits(player.World).Where(e => e.To == onto && !failedExits.Contains(e.Actor.GlobalID))
                        .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, player.Position)).FirstOrDefault();
                    if (exit != null)
                    {
                        enterViaDone = true;
                        var go = TakePortal(bot, exit);
                        return go == null ? null : $"out of {through} onto {onto}: {go}";
                    }
                    // Filler tiles with nothing walkable are skipped here, not counted as failures.
                    for (var tries = 0; tries < 60; tries++)
                    {
                        var look = player.World.Scenes.Values.Where(sc => sc.Specification != null && !exploredScenes.Contains(sc.GlobalID))
                            .OrderBy(sc => MovementHelpers.GetDistance(Center(sc), player.Position)).FirstOrDefault();
                        if (look == null) break;
                        var walk = WalkToScene(bot, look);
                        if (walk != null && walk.EndsWith("has no walkable cell")) continue;
                        return walk == null ? null : $"looking for the way out of {through}: {walk}";
                    }
                    if (player.World.Scenes.Values.Any(sc => sc.Specification != null && !exploredScenes.Contains(sc.GlobalID))) return null;
                    enterViaDone = true;
                }
            }
            foreach (var world in WorldsByDistance(bot))
            {
                var scene = world.Scenes.Values.Where(sc => sc.Specification?.SNOLevelAreas.Contains(area) == true)
                    .OrderBy(sc => world == player.World ? MovementHelpers.GetDistance(Center(sc), player.Position) : 0f)
                    .FirstOrDefault();
                if (scene == null) continue;
                if (world != player.World)
                {
                    var hop = Travel(bot, world.SNO);
                    if (hop != null) return hop;
                    if (bot.Player.World != world) return null; // one hop at a time
                }
                var walk = WalkToScene(bot, scene);
                if (walk == null || !walk.Contains("no walkable route")) return walk;
                // The area's scene is behind an entrance (a town tile of a dungeon): take the portal beside it.
                var center = Center(scene);
                var entrance = Exits(world)
                    .Where(e => e.To != world.SNO && MovementHelpers.GetDistance(e.Actor.Position, center) < 80f)
                    .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, center)).FirstOrDefault();
                if (entrance == null) return walk;
                var go = TakePortal(bot, entrance);
                // That entrance is on the same cut-off side: come in through its other end instead (the Oasis,
                // reached from the causeway sewers, not across Caldeum).
                if (go != null && go.Contains("no walkable route") && !enterViaDone)
                {
                    enterVia = entrance.To; // keep to it: re-deciding from the next world sent the bot straight back
                    enterViaTarget = world.SNO;
                    var via = Travel(bot, entrance.To);
                    return via == null ? null : $"{walk}; into {entrance.To}, which opens onto the area: {via}";
                }
                return go == null ? null : $"{walk}; entrance beside the area: {go}";
            }

            // 4. The area's world from the act data (waypoint table), then route there.
            var dataWorld = Waypoints().Where(w => w.Area == area).Select(w => (WorldSno?)w.World).FirstOrDefault();
            if (dataWorld is { } w2 && w2 != player.World.SNO) return Travel(bot, w2);
            HintsFor(area);
            dataHints.UnionWith(WorldsWithArea(area).Where(w => !visitedWorlds.Contains(w)));
            return Search(bot, $"level area {area} is not in any loaded world");
        }

        // ------------------------------------------------------------------ travel

        /// <summary>Moves the bot to a position in a world, crossing worlds one hop per call.</summary>
        string GoTo(Bot bot, World world, Vector3D position, float radius)
        {
            if (bot.Player.World != world)
            {
                var hop = Travel(bot, world.SNO);
                if (hop != null) return hop;
                if (bot.Player.World != world) return $"still on the way to {world.SNO}";
            }
            // Actors often stand inside their own unwalkable footprint: accept the nearest reachable spot.
            string failure = null;
            foreach (var r in new[] { radius, radius + 5f, radius + 10f })
            {
                failure = Walk(bot, position, r);
                if (failure == null) return null;
                if (!failure.Contains("no walkable route")) return failure;
            }
            return failure;
        }

        string Walk(Bot bot, Vector3D position, float radius)
        {
            if (CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out var failure)) return null;
            // Closed doors cut the navmesh: open the ones nearby and try again.
            if (OpenDoorsNear(bot) &&
                CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            // Ladders and other same-world portals join parts of a world that no walk connects.
            if (failure != null && failure.Contains("no walkable route") && TakeLadderTowards(bot, position) &&
                CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            // The Pandemonium Fortress's teleport pads join parts of a level no walk connects.
            while (failure != null && failure.Contains("no walkable route") && TakeTeleportPad(bot, position))
                if (CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            // A part of this world reached only through another one (the Ancient Waterway levers, up the side channels' ladders).
            if (failure != null && failure.Contains("no walkable route") && TakeDetourTowards(bot, position) &&
                CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            // Story gizmos (a cathedral door, a lever) open the way or reveal a portal: use each once.
            if (UseGizmosNear(bot, position) &&
                CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            // Cut off from it on foot: a waypoint much nearer to it, or a closed gate further away.
            while (failure != null && failure.Contains("no walkable route") && Unblock(bot, position))
                if (CampaignNavigation.ApproachWithRecovery(s, bot, position, radius, out failure)) return null;
            return $"walk to {position} from {bot.Player.Position}: {failure}";
        }

        /// <summary>One way round a part of the world no walk reaches: an unlocked waypoint of this world much
        /// nearer to the target, else the nearest closed gate not tried yet. True when it did something.</summary>
        bool Unblock(Bot bot, Vector3D target)
        {
            var player = bot.Player;
            var world = player.World;
            var hop = Waypoints().Where(w => w.World == world.SNO && game.OpenedWaypoints.Contains(w.Index))
                .Select(w => (w.Index, Scene: world.Scenes.Values.Where(sc => sc.Specification?.SNOLevelAreas.Contains(w.Area) == true)
                    .OrderBy(sc => MovementHelpers.GetDistance(Center(sc), target)).FirstOrDefault()))
                .Where(x => x.Scene != null)
                .Select(x => (x.Index, Distance: MovementHelpers.GetDistance(Center(x.Scene), target)))
                .Where(x => !triedWaypoints.Contains((Key(target), x.Index)))
                .OrderBy(x => x.Distance).Select(x => (int?)x.Index).FirstOrDefault();
            if (hop is { } index)
            {
                // Each waypoint once per target: a nearer one may still sit in a part no walk joins.
                triedWaypoints.Add((Key(target), index));
                var tp = TeleportToWaypoint(bot, index);
                Trace($"cut off from {target}: waypoint {index} -> {tp ?? "ok"} now at {player.World.SNO} {player.Position}");
                if (tp == null) return true;
            }
            var gate = world.Actors.Values.OfType<Door>()
                .Where(d => !d.isOpened && d.Visible && !d.Hidden && !triedGates.Contains(d.GlobalID) &&
                    MovementHelpers.GetDistance(d.Position, player.Position) < 800f)
                .OrderBy(d => MovementHelpers.GetDistance(d.Position, player.Position)).FirstOrDefault();
            if (gate == null) return false;
            triedGates.Add(gate.GlobalID);
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, gate.Position, 10f, out var f))
            {
                Trace($"cut off from {target}: cannot reach closed {gate.SNO}: {f}");
                return true; // try the next one
            }
            UseActor(bot, gate, null);
            var opened = s.WaitUntil(() => gate.isOpened, TimeSpan.FromSeconds(3));
            Trace($"cut off from {target}: opened {gate.SNO}: {opened}");
            return true;
        }

        readonly HashSet<uint> triedGates = new();
        readonly HashSet<(string, int)> triedWaypoints = new();
        static string Key(Vector3D v) => $"{(int)(v.X / 50)}:{(int)(v.Y / 50)}";

        static void Trace(string line)
        {
            if (System.Environment.GetEnvironmentVariable("AUTOPLAY_TRACE") == "1") Log.Info("trace " + line);
        }

        /// <summary>The quest steps that show an actor with a quest range, for stall reports: " range 1234 [57339/12..57339/29]".</summary>
        static string QuestRangeText(Actor a) => a._questRange == null ? "" :
            $" range {a._questRange.Header.SNOId} " + string.Join(" ", a._questRange.Enitys.Where(e => e != null)
                .Select(e => $"[{e.Start.SNOQuest}/{e.Start.StepID}..{e.End.SNOQuest}/{e.End.StepID}]"));

        readonly HashSet<uint> usedGizmos = new();

        /// <summary>Uses the reachable teleport pad not yet tried for this goal with the shortest way through it (to the pad, then
        /// from the pad to the goal). True when it moved the bot. Nearest-first sent the bot to the far end of the Pandemonium
        /// Fortress when the first pad fell short (273408/36: /tmp/o5/ap/p5, q5a).</summary>
        bool TakeTeleportPad(Bot bot, Vector3D goal)
        {
            var player = bot.Player;
            var pads = player.World.Actors.Values
                .OfType<DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects.ActVFortressPortal>()
                .Where(p => p.Visible && !p.Hidden && !triedPads.Contains((Key(goal), p.GlobalID)))
                .OrderBy(p => MovementHelpers.GetDistance(p.Position, player.Position) + MovementHelpers.GetDistance(p.Position, goal)).ToArray();
            foreach (var pad in pads)
            {
                // A pad out of reach from here stays a candidate: past the next pad it often is in reach, and marking it
                // tried left the bot no way on after the first jump (273408/3: s5a, s5b, u52-u54).
                if (!CampaignNavigation.ApproachWithRecovery(s, bot, pad.Position, 6f, out var padFailure))
                {
                    Trace($"pad at {pad.Position} towards {goal}: {padFailure}");
                    continue;
                }
                triedPads.Add((Key(goal), pad.GlobalID));
                if (!s.WaitUntil(() => pad.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
                {
                    Trace($"pad at {pad.Position} towards {goal}: not revealed to the bot");
                    continue;
                }
                var from = player.Position;
                bot.Use(-1, pad);
                if (s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, from) > 20f, TimeSpan.FromSeconds(5)))
                {
                    // Let the move settle before planning from the landing spot: right after the jump the walk and every
                    // other pad failed within the same second, and the bot fell back to a waypoint (273408/3: s5a, s5b).
                    s.WaitUntil(() => !player.BetweenWorlds && MovementHelpers.GetDistance(player.Position, from) > 20f, TimeSpan.FromSeconds(2));
                    System.Threading.Thread.Sleep(1000);
                    Log.Info($"autoplay took the pad at {pad.Position} to {player.Position} towards {goal}");
                    // The pad landed on only leads back.
                    foreach (var back in pads.Where(p => MovementHelpers.GetDistance(p.Position, player.Position) < 20f))
                        triedPads.Add((Key(goal), back.GlobalID));
                    return true;
                }
            }
            return false;
        }
        readonly HashSet<(string, uint)> triedPads = new();

        bool TakeLadderTowards(Bot bot, Vector3D goal)
        {
            var player = bot.Player;
            var world = player.World;
            var here = MovementHelpers.GetDistance(player.Position, goal);
            var ladders = world.Actors.Values.OfType<Portal>()
                .Where(p => p.Visible && !p.Hidden && p.Destination?.WorldSNO == (int)world.SNO)
                .Select(p => (Portal: p, Landing: world.GetStartingPointById(p.Destination.StartingPointActorTag)?.Position))
                .Where(x => x.Landing != null && MovementHelpers.GetDistance(x.Landing, goal) < here - 20f)
                .OrderBy(x => MovementHelpers.GetDistance(x.Landing, goal)).ToArray();
            foreach (var (ladder, landing) in ladders)
            {
                if (!CampaignNavigation.ApproachWithRecovery(s, bot, ladder.Position, 9f, out _)) continue;
                if (!s.WaitUntil(() => ladder.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5))) continue;
                bot.Use(-1, ladder);
                if (s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, landing) < 15f, TimeSpan.FromSeconds(10)))
                {
                    Log.Info($"autoplay took {ladder.SNO} to {landing} towards {goal}");
                    return true;
                }
            }
            return false;
        }
        /// <summary>Out of this world and back in beside <paramref name="goal"/>: a portal standing near the goal leads to a
        /// world whose way back lands beside it, so enter that world by a portal reachable from here and take its exit back
        /// whose landing is nearest the goal. True when the bot is back in this world within reach of the goal.</summary>
        bool TakeDetourTowards(Bot bot, Vector3D goal)
        {
            if (detouring) return false;
            var player = bot.Player;
            var home = player.World;
            var here = MovementHelpers.GetDistance(player.Position, goal);
            var via = Exits(home).Where(e => e.Actor is Portal && e.To != home.SNO && MovementHelpers.GetDistance(e.Actor.Position, goal) < DetourReach)
                .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, goal)).Select(e => e.To).Distinct()
                .Where(w => detoursTried.Add((Key(goal), w))).ToList();
            detouring = true;
            try
            {
                foreach (var to in via)
                {
                    var entries = Exits(home).Where(e => e.Actor is Portal && e.To == to)
                        .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, player.Position)).ToList();
                    if (!entries.Any(e => TakePortal(bot, e) == null && player.World.SNO == to)) continue;
                    var side = player.World;
                    var backs = Exits(side).Where(e => e.Actor is Portal && e.To == home.SNO)
                        .Select(e => (Exit: e, Landing: home.GetStartingPointById(((Portal)e.Actor).Destination.StartingPointActorTag)?.Position))
                        .OrderBy(x => x.Landing == null ? float.MaxValue : MovementHelpers.GetDistance(x.Landing, goal)).ToList();
                    foreach (var (exit, landing) in backs)
                    {
                        if (landing != null && MovementHelpers.GetDistance(landing, goal) >= DetourReach) continue;
                        if (player.World != side || TakePortal(bot, exit) != null || player.World != home) continue;
                        var near = MovementHelpers.GetDistance(player.Position, goal);
                        Trace($"detour through {to}: back in {home.SNO} at {player.Position}, {near:0} from {goal} (was {here:0})");
                        if (near < DetourReach) return true; // the caller's walk tells whether this is the goal's island
                        break;
                    }
                }
                return false;
            }
            finally { detouring = false; }
        }

        const float DetourReach = 80f; // the side channels' ladders stand about 55 units from the levers
        bool detouring;
        readonly HashSet<(string, WorldSno)> detoursTried = new();
        DateTime stepStarted = DateTime.MinValue; // markers sent at join count for the first step
        HashSet<WorldSno> hintWorlds = new();
        HashSet<WorldSno> stepLoadWorlds = new(); // worlds the current step queued on-load actions for
        // Worlds the game data says hold the objective; weaker than what the step itself prepared.
        HashSet<WorldSno> dataHints = new();
        object dataHintsFor; // the target or level area the hints were gathered for

        /// <summary>Drops hints gathered for another objective of the same step: after the first blood vial, the
        /// caves that place it sent the bot after the second vial in the wrong worlds.</summary>
        void HintsFor(object goal)
        {
            if (Equals(dataHintsFor, goal)) return;
            dataHints.Clear();
            dataHintsFor = goal;
        }
        HashSet<uint> hintExits = new();
        WorldSno? enterVia; // this step: the world through which a cut-off level area is entered
        WorldSno? enterViaTarget; // the area's world, which enterVia opens onto
        bool enterViaDone;
        readonly HashSet<uint> edgeTried = new(); // unreachable kill targets already fought from the edge
        readonly HashSet<uint> revealTried = new(); // exits walked up to so the server reveals (and maybe rewires) them
        Dictionary<uint, (int, int)> lastDestinations = new();

        Dictionary<uint, (int, int)> PortalDestinations()
        {
            var map = new Dictionary<uint, (int, int)>();
            try
            {
                foreach (var world in game.Worlds)
                foreach (var p in world.Actors.Values.OfType<Portal>())
                    if (p.Destination != null) map[p.GlobalID] = (p.Destination.WorldSNO, p.Destination.DestLevelAreaSNO);
            }
            catch (InvalidOperationException) { return lastDestinations; }
            return map;
        }
        Dictionary<WorldSno, int> lastLoadActions = new();

        Dictionary<WorldSno, int> LoadActionCounts()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try { return game.OnLoadWorldActions.ToDictionary(kv => kv.Key, kv => kv.Value.Count); }
                catch (InvalidOperationException) { Thread.Sleep(10); }
            }
            return lastLoadActions;
        }
        readonly HashSet<uint> failedExits = new();
        readonly HashSet<(int, int, int)> openingWaited = new();
        readonly Dictionary<uint, int> exitFailures = new();
        /// <summary>Portal use is occasionally flaky: give up on an exit after its second failure.</summary>
        void FailExit(uint id) { if ((exitFailures[id] = exitFailures.GetValueOrDefault(id) + 1) >= 2) failedExits.Add(id); }
        /// <summary>Targets no walk could reach during this step.</summary>
        readonly HashSet<uint> unreachable = new();

        /// <summary>Whether the objective's target is in this world: work there before travelling.</summary>
        bool IsHere(Objective x, World world) => x.Type switch
        {
            ObjectiveType.KillMonster or ObjectiveType.MonsterFromGroup or ObjectiveType.InteractWithActor or
                ObjectiveType.EnterTrigger => world.Actors.Values.Any(a => (int)a.SNO == x.Key && !a.Dead && !unreachable.Contains(a.GlobalID)),
            ObjectiveType.HadConversation => world.Actors.Values.Any(a => !a.Dead && !unreachable.Contains(a.GlobalID) &&
                (a is InteractiveNPC n && n.Conversations.Any(c => c.ConversationSNO == x.Key) || Speakers(x.Key).Contains((int)a.SNO))),
            ObjectiveType.EnterLevelArea => world.Scenes.Values.Any(sc => sc.Specification?.SNOLevelAreas.Contains(x.Key) == true),
            _ => false,
        };

        string Unreachable(Actor target, string failure)
        {
            // No known route at all: a copy left in a world of the act before (the Act IV hell portal standing in Act
            // III's crater level 2 after the act changed). Look for another one instead.
            if (failure.Contains("no walkable route") || failure.StartsWith("no known route")) unreachable.Add(target.GlobalID);
            return failure;
        }
        readonly HashSet<WorldSno> failedHints = new();

        bool UseGizmosNear(Bot bot, Vector3D goal)
        {
            var player = bot.Player;
            var gizmos = player.World.Actors.Values.OfType<Gizmo>()
                .Where(g => g is not Waypoint && g is not Door && g.Visible && !g.Hidden &&
                    !usedGizmos.Contains(g.GlobalID) && !g.Attributes[GameAttributes.Gizmo_Has_Been_Operated] &&
                    (g.Attributes[GameAttributes.Operatable] || g.Attributes[GameAttributes.Operatable_Story_Gizmo]) &&
                    MovementHelpers.GetDistance(g.Position, player.Position) < 30f)
                .OrderBy(g => MovementHelpers.GetDistance(g.Position, goal)).Take(2).ToArray();
            foreach (var gizmo in gizmos)
            {
                usedGizmos.Add(gizmo.GlobalID);
                CampaignNavigation.Approach(s, bot, gizmo.Position, 8f, out _);
                if (UseActor(bot, gizmo, null) == null) Log.Info($"autoplay used {gizmo.SNO} at {gizmo.Position} to open the way");
                Thread.Sleep(1000);
            }
            return gizmos.Length > 0;
        }

        bool OpenDoorsNear(Bot bot, Vector3D center = null, float range = 60f)
        {
            var player = bot.Player;
            center ??= player.Position;
            var doors = player.World.Actors.Values.OfType<Door>()
                .Where(d => !d.isOpened && d.Visible && !d.Hidden && MovementHelpers.GetDistance(d.Position, center) < range)
                .OrderBy(d => MovementHelpers.GetDistance(d.Position, center)).Take(3).ToArray();
            foreach (var door in doors)
            {
                if (!CampaignNavigation.Approach(s, bot, door.Position, 8f, out _)) continue;
                UseActor(bot, door, null);
                s.WaitUntil(() => door.isOpened, TimeSpan.FromSeconds(2));
            }
            return doors.Any(d => d.isOpened);
        }

        /// <summary>One hop towards a world: a portal of the current world, an unlocked waypoint, or the first
        /// portal of a known chain of loaded worlds.</summary>
        string Travel(Bot bot, WorldSno target)
        {
            var from = bot.Player.World;
            if (from.SNO == target) return null;
            var route = Route(from.SNO, target);
            if (route == null)
            {
                // Unknown: explore a portal to a world nobody has visited yet.
                // Unknown: explore a portal into a world not generated yet, from any world we can get to.
                // Levels of one dungeon share a name (a1dun_spidercave_01, _02): try those first.
                var name = target.ToString();
                var unexplored = game.Worlds.SelectMany(Exits)
                    .Where(e => e.To != e.Actor.World.SNO && !visitedWorlds.Contains(e.To) &&
                        !failedExits.Contains(e.Actor.GlobalID) && SeenBy(e, bot.Player) &&
                        !game.Worlds.Any(w => w.SNO == e.To))
                    .Select(e => (Exit: e, Hops: e.Actor.World == from ? 0 : Route(from.SNO, e.Actor.World.SNO) != null ? 1 : 2,
                        Shared: SharedPrefix(e.To.ToString(), name)))
                    .Where(x => x.Hops < 2)
                    .OrderByDescending(x => x.Shared).ThenBy(x => x.Hops)
                    .ThenBy(x => x.Hops == 0 ? MovementHelpers.GetDistance(x.Exit.Actor.Position, bot.Player.Position) : 0f)
                    .Select(x => x.Exit).FirstOrDefault();
                // Another level of the same dungeon (Cave of the Betrayer level 1 on the way to level 2): take it first.
                if (unexplored != null && SharedPrefix(unexplored.To.ToString(), name) >= name.Length - 2)
                {
                    Trace($"no route to {target}: entering its sibling level {unexplored.To}");
                    return unexplored.Actor.World == from ? TakePortal(bot, unexplored) : Travel(bot, unexplored.Actor.World.SNO);
                }
                // The server sets some exits' real destination when they are revealed (the Act III heart level's
                // way out to Arreat Crater level 2): walk up to the exits here nobody has seen yet first.
                var unseen = Exits(from)
                    .Where(e => !e.Actor.IsRevealedToPlayer(bot.Player) && !revealTried.Contains(e.Actor.GlobalID) &&
                        visitedWorlds.Contains(e.To) && MovementHelpers.GetDistance(e.Actor.Position, bot.Player.Position) < 400f)
                    .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, bot.Player.Position)).FirstOrDefault();
                if (unseen != null)
                {
                    revealTried.Add(unseen.Actor.GlobalID);
                    Trace($"no route to {target}: revealing the exit at {unseen.Actor.Position} in {from.SNO}");
                    return Walk(bot, unseen.Actor.Position, 20f);
                }
                if (unexplored == null) return $"no known route from {from.SNO} to {target}";
                Trace($"no route to {target}: exploring {unexplored.To} from {unexplored.Actor.World.SNO}");
                return unexplored.Actor.World == from ? TakePortal(bot, unexplored) : Travel(bot, unexplored.Actor.World.SNO);
            }
            var (portal, waypoint) = route.Value;
            if (portal != null) return TakePortal(bot, portal);
            // A waypoint lands in the open part of a world, not always joined to the exit the search counts on: in the
            // Gardens of Hope the bot went garden -> keep -> garden for 15 min. Taking a waypoint straight back to where
            // the last one came from, for the same target, switches that target to portals first for this step.
            var to = Waypoints().FirstOrDefault(w => w.Index == waypoint).World;
            if (bot == s.Bot0 && lastWaypointHop is { } h && h.Target == target && h.To == from.SNO && h.From == to && bounced.Add(target))
                Trace($"bounced between {from.SNO} and {to} on the way to {target}: portals first");
            if (bot == s.Bot0) lastWaypointHop = (from.SNO, to, target);
            return TeleportToWaypoint(bot, waypoint);
        }

        readonly HashSet<WorldSno> bounced = new();
        (WorldSno From, WorldSno To, WorldSno Target)? lastWaypointHop;

        static int SharedPrefix(string a, string b)
        {
            var n = 0;
            while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n])) n++;
            return n;
        }

        /// <summary>Breadth-first search over the portals of loaded worlds and the unlocked waypoints. For a target the
        /// bot already bounced on between two waypoints, portals first.</summary>
        (Exit Portal, int Waypoint)? Route(WorldSno from, WorldSno target) => bounced.Contains(target)
            ? Route(from, target, false) ?? Route(from, target, true)
            : Route(from, target, true);

        (Exit Portal, int Waypoint)? Route(WorldSno from, WorldSno target, bool waypoints)
        {
            var worlds = game.Worlds;
            var unlocked = waypoints ? Waypoints().Where(w => game.OpenedWaypoints.Contains(w.Index)).ToArray() : Array.Empty<WaypointRow>();
            var first = new Dictionary<WorldSno, (Exit, int)>();
            var queue = new Queue<WorldSno>();
            var seen = new HashSet<WorldSno> { from };
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var at = queue.Dequeue();
                var edges = new List<(WorldSno To, Exit Portal, int Waypoint)>();
                var world = worlds.FirstOrDefault(w => w.SNO == at);
                if (world != null) edges.AddRange(Exits(world)
                    .Where(e => !failedExits.Contains(e.Actor.GlobalID) && SeenBy(e, s.Bot0.Player))
                    .Select(e => (e.To, e, -1)));
                edges.AddRange(unlocked.Select(w => (w.World, (Exit)null, w.Index)));
                foreach (var (to, portal, waypoint) in edges)
                {
                    if (!seen.Add(to)) continue;
                    first[to] = at == from ? (portal, waypoint) : first[at];
                    if (to == target) return first[to];
                    queue.Enqueue(to);
                }
            }
            return null;
        }

        /// <summary>Anything that moves a player to another world when used.</summary>
        sealed record Exit(Actor Actor, WorldSno To, int Area);

        static readonly System.Reflection.FieldInfo BossWorld = typeof(BossPortal).GetField("DestWorld",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        static readonly System.Reflection.FieldInfo BossArea = typeof(BossPortal).GetField("DestArea",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        const int FerryConversation = 72817;

        static IEnumerable<Exit> Exits(World world)
        {
            foreach (var a in world.Actors.Values)
            {
                if (!a.Visible || a.Hidden) continue;
                if (a is Portal p && (p.Destination is { WorldSNO: > 0 } ? p.Destination : TileDestination(p)) is { WorldSNO: > 0 } d)
                    yield return new Exit(a, (WorldSno)d.WorldSNO, d.DestLevelAreaSNO);
                else if (a is BossPortal b && BossWorld != null)
                    yield return new Exit(a, (WorldSno)(int)BossWorld.GetValue(b), (int)BossArea.GetValue(b));
                // The Tristram ferryman: the server moves the player to Wortham when his conversation ends.
                else if (a is InteractiveNPC npc && npc.Conversations.OfType<DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions.ConversationInteraction>()
                             .Any(c => c.ConversationSNO == FerryConversation))
                    yield return new Exit(a, WorldSno.trout_townattack, 19935);
            }
        }

        /// <summary>A portal of a generated level gets its destination when it is revealed: the exit tile's leads to
        /// the next level, the entrance tile's back to the previous one (Portal.OnReveal). Predict it before then.</summary>
        static DiIiS_NA.GameServer.MessageSystem.Message.Fields.ResolvedPortalDestination TileDestination(Portal p)
        {
            if (p.World.worldData?.DynamicWorld != true) return null;
            var tile = p.World.Scenes.Values.FirstOrDefault(sc => sc.Bounds.Contains(p.Position.X, p.Position.Y))?.TileType;
            return tile switch { 300 => p.World.NextLocation, 200 or 201 => p.World.PrevLocation, _ => null };
        }

        /// <summary>Stacked portals share a spot and the server reveals only the one meant for the player:
        /// an exit near the player that is not revealed to them is not theirs to take.</summary>
        static bool SeenBy(Exit e, DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player) =>
            player == null || e.Actor.World != player.World || e.Actor.IsRevealedToPlayer(player) ||
            MovementHelpers.GetDistance(e.Actor.Position, player.Position) > 60f;

        string TakePortal(Bot bot, Exit exit)
        {
            var portal = exit.Actor;
            if (bot.Player.World != portal.World) return Travel(bot, portal.World.SNO);
            string walk = null;
            foreach (var r in new[] { 5f, 15f, 30f })
            {
                walk = Walk(bot, portal.Position, r);
                if (walk == null || !walk.Contains("no walkable route")) break;
            }
            if (walk != null)
            {
                // Walled off from here (the far mouth of a cave): route by another way next time.
                if (walk.Contains("no walkable route")) FailExit(portal.GlobalID);
                return walk;
            }
            var destination = exit.To;
            var player = bot.Player;
            var from = player.World;
            // A closed door hides the portal behind it (the Ancient Waterway grate): open it first.
            if (!portal.Visible)
                foreach (var door in from.Actors.Values.OfType<Door>().Where(d => !d.isOpened && portal is Portal behind && d.Hides(behind)))
                {
                    UseActor(bot, door, null);
                    s.WaitUntil(() => door.isOpened && portal.Visible, TimeSpan.FromSeconds(4));
                }
            if (!s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            {
                FailExit(portal.GlobalID);
                return $"{portal.SNO} to {exit.To} was not revealed";
            }
            if (StepEnded(bot)) return "the quest step it was for has ended";
            if (portal is InteractiveNPC)
            {
                var talk = UseActor(bot, portal, FerryConversation);
                if (talk != null) return talk;
            }
            else bot.Use(-1, portal);
            if (!s.WaitUntil(() => bot.InWorld && player.World != from,
                    TimeSpan.FromSeconds(exit.Actor is BossPortal ? 30 : portal is InteractiveNPC ? 60 : 10)))
            {
                // A portal refuses to warp while a door beside it is closed.
                var doors = from.Actors.Values.OfType<Door>().Where(d => d.Visible && !d.isOpened &&
                    MovementHelpers.GetDistance(d.Position, portal.Position) < 12f).ToArray();
                foreach (var door in doors) { UseActor(bot, door, null); s.WaitUntil(() => door.isOpened, TimeSpan.FromSeconds(3)); }
                if (doors.Length > 0) bot.Use(-1, portal);
                if (doors.Length == 0 || !s.WaitUntil(() => bot.InWorld && player.World != from, TimeSpan.FromSeconds(10)))
                {
                    FailExit(portal.GlobalID); // a portal that never warps: look for another way
                    return $"used {portal.SNO} to {destination} but stayed in {from.SNO}";
                }
            }
            visitedWorlds.Add(player.World.SNO);
            return null;
        }

        /// <summary>The quest step the leader's current action was planned for. A walk planned for a step that has
        /// ended must not change world: it would leave the place the next step happens in.</summary>
        (int CurrentQuest, int CurrentStep) actingStep;
        bool StepEnded(Bot bot) => bot == s.Bot0 && (game.CurrentQuest, game.CurrentStep) != actingStep;

        readonly HashSet<uint> waypointVisits = new();
        readonly Dictionary<WorldSno, int> pendingVisits = new();

        /// <summary>Walks to the nearest locked waypoint of this world within 300 units, once per waypoint.
        /// True when it tried one.</summary>
        bool PickUpWaypoint(Bot bot)
        {
            var player = bot.Player;
            if (System.Environment.GetEnvironmentVariable("AUTOPLAY_WAYPOINT_PICKUP") == "0") return false;
            var wp = player.World.Actors.Values.OfType<Waypoint>()
                .Where(w => w.WaypointId >= 0 && !game.OpenedWaypoints.Contains(w.WaypointId) && !waypointVisits.Contains(w.GlobalID) &&
                    MovementHelpers.GetDistance(w.Position, player.Position) < 300f)
                .OrderBy(w => MovementHelpers.GetDistance(w.Position, player.Position)).FirstOrDefault();
            if (wp == null) return false;
            waypointVisits.Add(wp.GlobalID);
            // On foot only: a waypoint or portal hop here would take the bot away from the step it is on.
            string failure = null;
            foreach (var r in new[] { 3f, 8f })
                if (CampaignNavigation.ApproachWithRecovery(s, bot, wp.Position, r, out failure)) { failure = null; break; }
            if (failure == null) s.WaitUntil(() => game.OpenedWaypoints.Contains(wp.WaypointId), TimeSpan.FromSeconds(2));
            Log.Info($"autoplay waypoint {wp.WaypointId} in {player.World.SNO}: {failure ?? "reached"}, unlocked={game.OpenedWaypoints.Contains(wp.WaypointId)}");
            return true;
        }

        string TeleportToWaypoint(Bot bot, int index)
        {
            var player = bot.Player;
            var from = (player.World, player.Position);
            if (StepEnded(bot)) return "the quest step it was for has ended";
            // The map lets a player pick any unlocked waypoint, as the 2.8 client does.
            bot.Client.Send(new DWordDataMessage((int)Opcodes.TeleportToWaypoint) { Field0 = index });
            if (!s.WaitUntil(() => bot.InWorld && (player.World != from.World ||
                    MovementHelpers.GetDistance(player.Position, from.Position) > 10f), TimeSpan.FromSeconds(10)))
                return $"waypoint {index} did not move the bot";
            visitedWorlds.Add(player.World.SNO);
            return null;
        }

        readonly record struct WaypointRow(int Index, WorldSno World, int Area);

        WaypointRow[] waypointCache;
        int waypointAct = int.MinValue;

        WaypointRow[] Waypoints()
        {
            if (waypointAct == game.CurrentActSnoId && waypointCache != null) return waypointCache;
            var act = (ActData)MPQStorage.Data.Assets[SNOGroup.Act][game.CurrentActSnoId].Data;
            waypointCache = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1)
                .Select((w, i) => new WaypointRow(i, (WorldSno)w.SNOWorld, w.SNOLevelArea)).ToArray();
            waypointAct = game.CurrentActSnoId;
            return waypointCache;
        }

        string WalkToScene(Bot bot, Scene scene)
        {
            var world = scene.World;
            var b = scene.Bounds;
            var center = Center(scene);
            Vector3D best = null;
            var bestDistance = float.MaxValue;
            for (var x = b.Left + 1.25f; x < b.Right; x += 2.5f)
            for (var y = b.Top + 1.25f; y < b.Bottom; y += 2.5f)
            {
                var p = new Vector3D(x, y, center.Z);
                if (!world.CheckLocationForFlag(p, NavScene.NavCellFlags.AllowWalk)) continue;
                var d = MovementHelpers.GetDistance(p, center);
                if (d < bestDistance) { bestDistance = d; best = p; }
            }
            exploredScenes.Add(scene.GlobalID);
            if (best == null)
            {
                exploredScenes.Add(scene.GlobalID); // nothing to walk to there: do not pick it again
                return $"scene {scene.SceneSNO.Id} has no walkable cell";
            }
            var target = MovementHelpers.OnGround(world, best);
            string failure = null;
            foreach (var r in new[] { 3f, 12f, 30f })
            {
                failure = Walk(bot, target, r);
                if (failure == null || !failure.Contains("no walkable route")) return failure;
            }
            return failure;
        }

        static Vector3D Center(Scene scene) =>
            new(scene.Bounds.X + scene.Bounds.Width / 2f, scene.Bounds.Y + scene.Bounds.Height / 2f, scene.Position.Z);

        /// <summary>Nothing to go for: follow a quest marker, then explore the nearest unexplored scene.</summary>
        string Search(Bot bot, string why)
        {
            var player = bot.Player;
            FightNearby(bot, 25f, TimeSpan.FromSeconds(2));
            // A fresh step often spawns its target after a cinematic or a short script: give it time first.
            if (DateTime.UtcNow - stepStarted < TimeSpan.FromSeconds(20)) { Thread.Sleep(1000); return null; }
            // A world this step prepared for.
            var hint = hintWorlds.FirstOrDefault(w => w != player.World.SNO && !visitedWorlds.Contains(w) && !failedHints.Contains(w));
            if (hint != default)
            {
                var go = Travel(bot, hint);
                if (go != null) failedHints.Add(hint);
                return go == null ? null : $"{why}; to {hint}, prepared by this step: {go}";
            }
            var rewired = game.Worlds.SelectMany(Exits)
                // Only from the world they're in: a dungeon just entered through one gets explored first.
                .Where(e => e.Actor.World == player.World &&
                    hintExits.Contains(e.Actor.GlobalID) && !failedExits.Contains(e.Actor.GlobalID) && !visitedWorlds.Contains(e.To))
                .OrderBy(e => e.Actor.World == player.World ? MovementHelpers.GetDistance(e.Actor.Position, player.Position) : 1e6f)
                .FirstOrDefault();
            if (rewired != null)
            {
                var go = TakePortal(bot, rewired);
                if (go != null) FailExit(rewired.Actor.GlobalID);
                return go == null ? null : $"{why}; portal rewired by this step: {go}";
            }
            // Only a marker placed during this step points at this step's objective.
            // A marker from before an objective of this step was done points at that one (Blood and Sand's first vial).
            var counter = Counter();
            if (counter != progress.Counter) progress = (counter, DateTime.UtcNow);
            if (markers.TryGetValue(bot, out var marker) && marker.Seen >= stepStarted && marker.Seen >= progress.At &&
                !markersReached.Contains((marker.WorldId, (int)marker.Position.X, (int)marker.Position.Y)))
            {
                var world = game.Worlds.FirstOrDefault(w => w.GlobalID == marker.WorldId);
                // Reached once without effect: the marker stays on a done objective (the first of Blood and Sand's
                // two vials) and the rest of the step is elsewhere.
                if (world == player.World && MovementHelpers.GetDistance(player.Position, marker.Position) <= 8f)
                    markersReached.Add((marker.WorldId, (int)marker.Position.X, (int)marker.Position.Y));
                if (world != null && (world != player.World || MovementHelpers.GetDistance(player.Position, marker.Position) > 8f))
                {
                    var go = GoTo(bot, world, marker.Position, 6f);
                    // A walk that "arrives" somewhere else (a portal on the marker bounced the hero back, the hub
                    // portal to Adria's ritual on a save at 273408/65) would be retried forever: drop the marker.
                    if (go == null && (player.World != world || MovementHelpers.GetDistance(player.Position, marker.Position) > 8f))
                        markersReached.Add((marker.WorldId, (int)marker.Position.X, (int)marker.Position.Y));
                    return go == null ? null : $"{why}; quest marker: {go}";
                }
                // Standing on the marker: it usually marks an entrance.
                var entrance = world == null ? null : Exits(world)
                    .Where(e => e.To != world.SNO && MovementHelpers.GetDistance(e.Actor.Position, marker.Position) < 20f)
                    .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, marker.Position)).FirstOrDefault();
                if (entrance != null && world == player.World)
                {
                    var go = TakePortal(bot, entrance);
                    return go == null ? null : $"{why}; entrance at the quest marker: {go}";
                }
            }
            // Look around here first: the unexplored scenes close by.
            var near = player.World.Scenes.Values
                .Where(sc => sc.Specification != null && !exploredScenes.Contains(sc.GlobalID) &&
                    MovementHelpers.GetDistance(Center(sc), player.Position) < 150f)
                .OrderBy(sc => MovementHelpers.GetDistance(Center(sc), player.Position)).FirstOrDefault();
            if (near != null)
            {
                var look = WalkToScene(bot, near);
                return look == null ? null : $"{why}; exploring nearby: {look}";
            }
            // Then a world the game data says holds the objective.
            var dataHint = dataHints.FirstOrDefault(w => w != player.World.SNO && !visitedWorlds.Contains(w) && !failedHints.Contains(w));
            if (dataHint != default)
            {
                var go = Travel(bot, dataHint);
                if (go != null) failedHints.Add(dataHint);
                return go == null ? null : $"{why}; to {dataHint}, which holds the objective: {go}";
            }
            // Then a way into a world not visited yet, nearest first, as a player would look around.
            var unvisited = Exits(player.World)
                .Where(e => e.To != player.World.SNO && !visitedWorlds.Contains(e.To) && !failedExits.Contains(e.Actor.GlobalID) &&
                    e.Actor.IsRevealedToPlayer(player))
                .OrderBy(e => MovementHelpers.GetDistance(e.Actor.Position, player.Position)).FirstOrDefault();
            if (unvisited != null)
            {
                var go = TakePortal(bot, unvisited);
                if (go != null) FailExit(unvisited.Actor.GlobalID);
                return go == null ? null : $"{why}; exploring {unvisited.To}: {go}";
            }
            var scene = player.World.Scenes.Values
                .Where(sc => sc.Specification != null && !exploredScenes.Contains(sc.GlobalID))
                .OrderBy(sc => MovementHelpers.GetDistance(Center(sc), player.Position)).FirstOrDefault();
            if (scene == null)
            {
                // This world is exhausted: go back to a loaded world that still has unvisited exits.
                var open = game.Worlds.FirstOrDefault(w => w != player.World && Exits(w).Any(e =>
                    e.To != w.SNO && !visitedWorlds.Contains(e.To) && !failedExits.Contains(e.Actor.GlobalID)) &&
                    Route(player.World.SNO, w.SNO) != null);
                if (open == null)
                {
                    // Nothing left to explore: clear what still lives, as a player would. Some objectives only
                    // appear when a monster dies (the Act IV hell rift opens from a Gardens of Hope corruption).
                    var foe = FindActors(bot, a => a is Monster && !a.Dead && !a.Attributes[GameAttributes.God] &&
                        !a.Attributes[GameAttributes.Untargetable] && visitedWorlds.Contains(a.World.SNO)).FirstOrDefault();
                    if (foe == null) return $"{why}; every loaded world is fully explored and cleared";
                    var hunt = GoTo(bot, foe.World, foe.Position, 5f);
                    if (hunt != null) return $"{why}; clearing {foe.SNO}: {Unreachable(foe, hunt)}";
                    var fight = Attack(bot, foe, TimeSpan.FromSeconds(25));
                    return fight == null ? null : $"{why}; clearing {foe.SNO}: {fight}";
                }
                var back = Travel(bot, open.SNO);
                return back == null ? null : $"{why}; back to {open.SNO}: {back}";
            }
            var walk = WalkToScene(bot, scene);
            return walk == null ? null : $"{why}; exploring: {walk}";
        }

        // ------------------------------------------------------------------ actions

        string UseActor(Bot bot, Actor actor, int? conversation)
        {
            var player = bot.Player;
            if (!s.WaitUntil(() => actor.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            {
                // The server reveals actors to a player as they move: one that appeared beside a bot standing still
                // (Belial's soulstone after the fight) stays unknown to it until it takes a step, on foot only.
                var p = player.Position;
                foreach (var (dx, dy) in new[] { (6f, 0f), (-6f, 0f), (0f, 6f), (0f, -6f) })
                {
                    CampaignNavigation.ApproachWithRecovery(s, bot, new Vector3D(p.X + dx, p.Y + dy, p.Z), 3f, out _);
                    if (s.WaitUntil(() => actor.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(1))) break;
                }
                if (!actor.TryGetDynamicID(player, out _))
                    return $"{actor.SNO} at {actor.Position} was not revealed (visible={actor.Visible}, hidden={actor.Hidden})";
            }
            actor.TryGetDynamicID(player, out var id);
            var mark = bot.Client.MarkInbox();
            bot.Use(-1, actor);
            if (actor is not InteractiveNPC) return null;
            // An NPC answers with its menu: pick the wanted conversation, else the first one not heard yet.
            var menu = (NPCInteractOptionsMessage)null;
            s.WaitUntil(() => (menu = bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>()
                .LastOrDefault(m => m.ActorID == id)) != null, TimeSpan.FromSeconds(3));
            if (menu == null) return null; // some NPCs talk straight away
            var choice = menu.tNPCInteraction.Where(i => i.ConversationSNO > 0)
                .OrderByDescending(i => i.ConversationSNO == conversation)
                .ThenBy(i => conversations[bot].ContainsKey(i.ConversationSNO))
                .FirstOrDefault();
            if (conversation != null && !menu.tNPCInteraction.Any(i => i.ConversationSNO == conversation))
                Log.Info($"autoplay {actor.SNO}'s menu lacks conversation {conversation}: " +
                    string.Join(", ", menu.tNPCInteraction.Select(i => $"{i.Type}/{i.ConversationSNO}/{i.State}")));
            if (choice == null) return conversation == null ? null : $"{actor.SNO}'s menu offers no conversation";
            bot.Client.Send(new NPCSelectConversationMessage
            {
                Id = (int)Opcodes.NPCSelectConversationMessage,
                ConversationSNO = choice.ConversationSNO,
            });
            return null;
        }

        string Attack(Bot bot, Actor target, TimeSpan timeout)
        {
            var player = bot.Player;
            var clock = Stopwatch.StartNew();
            var swings = 0;
            while (clock.Elapsed < timeout && !target.Dead && !stopping)
            {
                if (player.Dead) return "died while attacking";
                if (target.World == null) return null; // gone from its world (destroyed by a script)
                if (player.World != target.World) return $"left {target.World.SNO} while attacking";
                var distance = MovementHelpers.GetDistance(player.Position, target.Position);
                if (distance > 6f)
                {
                    var walk = Walk(bot, target.Position, 5f);
                    // A big monster on unwalkable ground (Kerwin's Row's death orb): swing from the nearest edge. Get as
                    // close as the ground allows: "within 45" held where the bot stood, 44.6 from the Heart of Sin,
                    // out of melee reach though walkable ground came within 21.
                    if (walk != null && walk.Contains("no walkable route") &&
                        new[] { 15f, 25f, 35f, BigReach }.Any(r => Walk(bot, target.Position, r) == null)) walk = null;
                    if (walk != null && !(walk.Contains("no walkable route") && distance < BigReach)) return walk;
                }
                if (!target.TryGetDynamicID(player, out _)) { Thread.Sleep(200); continue; }
                bot.DrinkPotionIfLow();
                bot.Use(PrimaryPower(player, swings++), target);
                Thread.Sleep(250);
            }
            return target.Dead ? null : $"{target.SNO} survived {swings} attacks " +
                $"(HP {target.Attributes[GameAttributes.Hitpoints_Cur]:0}/{target.Attributes[GameAttributes.Hitpoints_Max_Total]:0})";
        }

        const float BigReach = 45f; // how far from a monster on unwalkable ground the bot still swings at it

        static int PrimaryPower(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player, int swing)
        {
            var slots = player.SkillSet.HotBarSkills;
            return slots.Length > 1 && swing % 3 == 2 && slots[1].SNOSkill > 0 ? slots[1].SNOSkill : slots[0].SNOSkill;
        }

        /// <summary>Attacks hostile monsters near the bot for a while. Returns whether there was anything to fight.</summary>
        bool FightNearby(Bot bot, float range, TimeSpan time)
        {
            var player = bot.Player;
            var clock = Stopwatch.StartNew();
            var fought = false;
            while (clock.Elapsed < time && !stopping && !player.Dead)
            {
                var monster = player.World.Actors.Values.OfType<Monster>()
                    .Where(m => !m.Dead && m.Visible && !m.Hidden && !m.Attributes[GameAttributes.God] &&
                        !m.Attributes[GameAttributes.Untargetable] &&
                        MovementHelpers.GetDistance(m.Position, player.Position) < range &&
                        m.TryGetDynamicID(player, out _))
                    .OrderBy(m => MovementHelpers.GetDistance(m.Position, player.Position)).FirstOrDefault();
                if (monster == null) break;
                fought = true;
                Attack(bot, monster, TimeSpan.FromSeconds(4));
            }
            return fought;
        }

        IEnumerable<Actor> FindActors(Bot bot, Func<Actor, bool> match)
        {
            var player = bot.Player;
            return WorldsByDistance(bot).SelectMany(world => world.Actors.Values
                .Where(a => a.Visible && !a.Hidden && !unreachable.Contains(a.GlobalID) && match(a))
                .OrderBy(a => world == player.World ? MovementHelpers.GetDistance(a.Position, player.Position) : 0f));
        }

        IEnumerable<World> WorldsByDistance(Bot bot)
        {
            var here = bot.Player.World;
            return game.Worlds.OrderBy(w => w == here ? 0 : Route(here.SNO, w.SNO) != null ? 1 : 2);
        }

        int Counter() =>
            game.QuestManager.Quests.TryGetValue(game.CurrentQuest, out var q) &&
            q.Steps.TryGetValue(game.CurrentStep, out var st) ? st.Objectives.Sum(x => x.Counter) : 0;

        // ------------------------------------------------------------------ background work per bot

        void Assist(Bot bot)
        {
            // Same effect as the GM commands !invulnerable and !powerful: quest flow is under test, not balance.
            var attributes = bot.Player.Attributes;
            if (!attributes.FixedMap.Contains(DiIiS_NA.GameServer.GSSystem.ObjectsSystem.FixedAttribute.Invulnerable))
                attributes.FixedMap.Add(DiIiS_NA.GameServer.GSSystem.ObjectsSystem.FixedAttribute.Invulnerable,
                    a => { a[GameAttributes.Invulnerable] = true; });
            if (!attributes.FixedMap.Contains(DiIiS_NA.GameServer.GSSystem.ObjectsSystem.FixedAttribute.Powerful))
                attributes.FixedMap.Add(DiIiS_NA.GameServer.GSSystem.ObjectsSystem.FixedAttribute.Powerful, a =>
                {
                    a[GameAttributes.Damage_Delta, 0] = float.MaxValue;
                    a[GameAttributes.Damage_Min, 0] = float.MaxValue;
                    a[GameAttributes.Damage_Weapon_Delta, 0] = float.MaxValue;
                    a[GameAttributes.Damage_Weapon_Min, 0] = float.MaxValue;
                });
            attributes.BroadcastChangedIfRevealed();
        }

        /// <summary>Answers what a player answers without thinking: conversation lines, boss-encounter prompts,
        /// world loads, death; and keeps the latest quest marker.</summary>
        void StartDaemon(Bot bot)
        {
            var heard = conversations.GetOrAdd(bot, _ => new ConcurrentDictionary<int, DateTime>());
            var questMarker = StringHashHelper.HashItemName("QuestMarker");
            var thread = new Thread(() =>
            {
                var seen = bot.Client.MarkInbox();
                var advanced = new HashSet<(int, int)>();
                DateTime? deadSince = null;
                while (!stopping && bot.Client.Connected)
                {
                    try
                    {
                        foreach (var message in bot.Client.MessagesAfter(seen))
                        {
                            seen = message;
                            switch (message)
                            {
                                case PlayConvLineMessage line:
                                    var conv = line.PlayLineParams.SNOConversation;
                                    heard[conv] = DateTime.UtcNow;
                                    if (advanced.Add((conv, line.PlayLineParams.LineID)))
                                        bot.Client.Send(new AdvanceConvMessage
                                        {
                                            Id = (int)Opcodes.AdvanceConvMessage,
                                            SNOConversation = conv,
                                            PlayLineParamsId = line.PlayLineParams.LineID,
                                        });
                                    break;
                                // A yes/no box (the act change after the caravan talk): the player says yes.
                                case DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player.ConfirmMessage confirm:
                                    bot.Client.Send(new DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player.AcceptConfirmMessage
                                    {
                                        Id = (int)Opcodes.AcceptConfirmMessage,
                                        ActorID = confirm.ActorID,
                                    });
                                    break;
                                case BossEncounterMessage boss when boss.Id is (int)Opcodes.BossJoinEncounterMessage or (int)Opcodes.BossStartEncounterMessage:
                                    bot.Client.Send(new BossEncounterAcceptMessage { Id = boss.Id == (int)Opcodes.BossStartEncounterMessage
                                        ? (int)Opcodes.BossStartAcceptMessage : (int)Opcodes.BossJoinAcceptMessage });
                                    break;
                                case MapMarkerInfoMessage m when m.HashedName == questMarker && m.Active:
                                    markers[bot] = new Marker(m.Place.WorldID, m.Place.Position, DateTime.UtcNow);
                                    break;
                                case DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage cam:
                                    if (cam.Activate) cutscenes[bot] = DateTime.UtcNow; else cutscenes.TryRemove(bot, out _);
                                    break;
                                case { Id: (int)Opcodes.CameraSriptedSequenceStopMessage }:
                                    cutscenes.TryRemove(bot, out _);
                                    break;
                                case EnterWorldMessage enter:
                                    visitedWorlds.Add((WorldSno)enter.WorldSNO);
                                    break;
                            }
                        }
                        var player = bot.Player;
                        if (player != null)
                        {
                            if (player.Attributes[GameAttributes.Loading] && bot.InWorld) bot.CompleteLoad();
                            if (player.Dead)
                            {
                                deadSince ??= DateTime.UtcNow;
                                if (DateTime.UtcNow - deadSince > TimeSpan.FromSeconds(2))
                                {
                                    CampaignNavigation.TryReviveAtCorpse(s, bot);
                                    deadSince = DateTime.UtcNow;
                                }
                            }
                            else deadSince = null;
                        }
                    }
                    catch (Exception ex) { Log.Info($"autoplay daemon {bot.Name}: {ex.GetType().Name}: {ex.Message}"); }
                    Thread.Sleep(100);
                }
            }) { IsBackground = true, Name = $"autoplay-{bot.Name}" };
            threads.Add(thread);
            thread.Start();
        }

        /// <summary>A party member stays with the leader and fights what is near it.</summary>
        void StartFollower(Bot bot)
        {
            var thread = new Thread(() =>
            {
                while (!stopping && bot.Client.Connected)
                {
                    try
                    {
                        var leader = s.Bot0.Player;
                        var player = bot.Player;
                        if (player == null || leader == null || player.Dead || !bot.InWorld) { Thread.Sleep(300); continue; }
                        if (player.World != leader.World)
                        {
                            var hop = Travel(bot, leader.World.SNO);
                            if (hop != null) Thread.Sleep(1000);
                            continue;
                        }
                        if (!FightNearby(bot, 20f, TimeSpan.FromSeconds(2)) &&
                            MovementHelpers.GetDistance(player.Position, leader.Position) > 25f)
                            CampaignNavigation.Approach(s, bot, leader.Position, 10f, out _);
                    }
                    catch (Exception ex) { Log.Info($"autoplay follower {bot.Name}: {ex.GetType().Name}: {ex.Message}"); }
                    Thread.Sleep(300);
                }
            }) { IsBackground = true, Name = $"follow-{bot.Name}" };
            threads.Add(thread);
            thread.Start();
        }

        public void Stop()
        {
            stopping = true;
            foreach (var t in threads) t.Join(TimeSpan.FromSeconds(5));
            report?.Dispose();
        }

        // ------------------------------------------------------------------ reporting

        void Write(string line)
        {
            Log.Info(line);
            report?.WriteLine(line);
        }

        void Stall(string reason, int warningsAtStep)
        {
            var player = s.Bot0.Player;
            var objectives = Objectives();
            var warnings = BotLogTarget.WarningsSince(warningsAtStep);
            var exception = warnings.Select(w => System.Text.RegularExpressions.Regex.Match(w, @"\b(\w+Exception)\b"))
                .FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "-";
            var trigger = objectives.FirstOrDefault();
            var signature = $"{game.CurrentQuest}/{game.CurrentStep}/{(trigger == null ? "none" : $"{trigger.Type}:{trigger.Key}")}/{exception}";
            var b = new StringBuilder();
            b.AppendLine($"STALL {signature}");
            b.AppendLine($"reason: {reason}");
            b.AppendLine($"step: {game.CurrentQuest}/{game.CurrentStep}, act {game.CurrentAct}");
            foreach (var x in objectives)
                b.AppendLine($"waiting for: {x.Describe()}; attempts {failures.GetValueOrDefault(Key(x))}; " +
                    $"last failure: {lastFailure.GetValueOrDefault(Key(x)) ?? "-"}");
            if (objectives.Count == 0) b.AppendLine("waiting for: no trigger registered (timer, event or script)");
            // What the game data itself asks of this step, to compare with the script triggers.
            if (MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(game.CurrentQuest, out var questAsset) &&
                questAsset.Data is DiIiS_NA.Core.MPQ.FileFormats.Quest questData)
                foreach (var o in questData.QuestSteps.Where(q => q.ID == game.CurrentStep)
                             .SelectMany(q => q.StepObjectiveSets).SelectMany(set => set.StepObjectives))
                    b.AppendLine($"  game data objective: {o.ObjectiveType} x{o.CounterTarget} {o.SNOName1.Id}/{o.SNOName2.Id} group={o.Group1Name}");
            // Every actor of an awaited kind (and its variants, e.g. a _prop twin), hidden ones included.
            foreach (var name in objectives.Select(x => Enum.IsDefined(typeof(ActorSno), x.Key) ? ((ActorSno)x.Key).ToString() : null)
                         .Where(n => n != null).Distinct())
            {
                var sno = Enum.Parse<ActorSno>(name!);
                if (!game.Worlds.SelectMany(w => w.Actors.Values).Any(a => a.SNO == sno))
                {
                    // Not spawned anywhere: what the game data says about it and its markers in loaded scenes.
                    var asset = MPQStorage.Data.Assets[SNOGroup.Actor].GetValueOrDefault((int)sno);
                    b.AppendLine($"  objective actor {sno} spawned nowhere; asset {(asset == null ? "missing" : $"{asset.Name} type={(asset.Data as DiIiS_NA.Core.MPQ.FileFormats.ActorData)?.Type}")}");
                    var id = ((int)sno).ToString();
                    var loaded = game.Worlds.SelectMany(w => w.Scenes.Values.Select(sc => (w, sc))).ToLookup(x => x.sc.SceneSNO.Id);
                    foreach (var (sceneId, ms) in Scene.PreCachedMarkers)
                        foreach (var m in ms.Where(m => m.SNOHandle.Id == (int)sno || m.TagMap.ToString().Contains(id)).Take(3))
                            b.AppendLine($"    marker {m.Type} {(ActorSno)m.SNOHandle.Id} in scene {sceneId} " +
                                $"({(loaded.Contains(sceneId) ? string.Join(",", loaded[sceneId].Select(x => $"{x.w.SNO} at {m.PRTransform.Vector3D + x.sc.Position}")) : "not loaded")}) tags {m.TagMap}");
                }
                foreach (var a in game.Worlds.SelectMany(w => w.Actors.Values).Where(a => a.SNO.ToString().StartsWith(name!)).Take(15))
                {
                    b.AppendLine($"  objective actor {a.SNO} in {a.World.SNO} at {a.Position} visible={a.Visible} hidden={a.Hidden} " +
                        $"dead={a.Dead} operated={a.Attributes[GameAttributes.Gizmo_Has_Been_Operated]} type={a.GetType().Name}");
                    // What may wall it off: closed doors and operable gizmos of its world around it.
                    foreach (var g in a.World.Actors.Values.Where(g => g != a && (g is Door { isOpened: false } ||
                                 g is Gizmo && g.Attributes[GameAttributes.Operatable]) &&
                                 MovementHelpers.GetDistance(g.Position, a.Position) < 250f)
                                 .OrderBy(g => MovementHelpers.GetDistance(g.Position, a.Position)).Take(8))
                        b.AppendLine($"    near it: {g.GetType().Name} {g.SNO} at {g.Position} visible={g.Visible} " +
                            $"operatable={g.Attributes[GameAttributes.Operatable]} {MovementHelpers.GetDistance(g.Position, a.Position):0} away");
                }
            }
            if (player != null)
                b.AppendLine($"leader: {player.World?.SNO} areas [{string.Join(",", Session.LevelAreasAt(player.World, player.Position))}] " +
                    $"at {player.Position}, dead={player.Dead}, level {player.Level}");
            if (markers.TryGetValue(s.Bot0, out var marker))
                b.AppendLine($"quest marker: world {marker.WorldId} at {marker.Position}, {(DateTime.UtcNow - marker.Seen).TotalSeconds:0} s ago");
            if (player?.World != null)
                foreach (var a in player.World.Actors.Values.Where(a => a is Portal or Gizmo or BossPortal &&
                             MovementHelpers.GetDistance(a.Position, player.Position) < 150f)
                         .OrderBy(a => MovementHelpers.GetDistance(a.Position, player.Position)).Take(12))
                    b.AppendLine($"  nearby {a.GetType().Name} {a.SNO} at {a.Position} visible={a.Visible} hidden={a.Hidden}" +
                        (a is Portal p ? $" -> {(WorldSno)(p.Destination?.WorldSNO ?? -1)}/{p.Destination?.DestLevelAreaSNO}" : "") +
                        (a is Door d ? $" opened={d.isOpened}" : "") +
                        $" operatable={a.Attributes[GameAttributes.Operatable]} operated={a.Attributes[GameAttributes.Gizmo_Has_Been_Operated]}");
            if (player?.World != null)
            {
                foreach (var d in player.World.Actors.Values.OfType<Door>().Where(d => !d.isOpened)
                             .OrderBy(d => MovementHelpers.GetDistance(d.Position, player.Position)).Take(10))
                    b.AppendLine($"  closed door {d.SNO} at {d.Position} visible={d.Visible} hidden={d.Hidden} " +
                        $"{MovementHelpers.GetDistance(d.Position, player.Position):0} away");
                foreach (var w in Waypoints().Where(w => w.World == player.World.SNO))
                {
                    var sc = player.World.Scenes.Values.FirstOrDefault(sc => sc.Specification?.SNOLevelAreas.Contains(w.Area) == true);
                    b.AppendLine($"  waypoint {w.Index} area {w.Area} unlocked={game.OpenedWaypoints.Contains(w.Index)} " +
                        (sc == null ? "no scene" : $"at {Center(sc)}"));
                }
            }
            // A walk that found no route: map the part of the world joined to its target.
            var cut = System.Text.RegularExpressions.Regex.Match(string.Join("\n", lastFailure.Values.Append(lastNoRoute)),
                @"walk to X:(-?[\d.]+), Y:(-?[\d.]+) Z:(-?[\d.]+)[^\n]*?no walkable route");
            if (player?.World != null && cut.Success)
            {
                var world = player.World;
                var at = new Vector3D(float.Parse(cut.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(cut.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(cut.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture));
                var cells = CampaignNavigation.Region(world, at, 400000);
                b.AppendLine($"  target region: {cells.Count} cells, X {cells.Min(c => c.X):0}..{cells.Max(c => c.X):0}, " +
                    $"Y {cells.Min(c => c.Y):0}..{cells.Max(c => c.Y):0}, nearest to leader " +
                    $"{cells.Min(c => MovementHelpers.GetDistance(c, player.Position)):0}");
                var coarse = cells.Select(c => ((int)(c.X / 10), (int)(c.Y / 10))).ToHashSet();
                bool Near(Vector3D v) { for (var dx = -2; dx <= 2; dx++) for (var dy = -2; dy <= 2; dy++)
                    if (coarse.Contains(((int)(v.X / 10) + dx, (int)(v.Y / 10) + dy))) return true; return false; }
                var areas = cells.Where((c, i) => i % 40 == 0).Select(c => world.Scenes.Values.FirstOrDefault(sc => sc.Bounds.Contains(c.X, c.Y)))
                    .Where(sc => sc != null).Distinct()
                    .SelectMany(sc => sc.Specification?.SNOLevelAreas.Where(a => a > 0) ?? Enumerable.Empty<int>()).Distinct();
                b.AppendLine($"  target region areas: {string.Join(",", areas)}");
                // The straight line from the leader to that part: which scenes have no walkable cell on it.
                var shore = cells.OrderBy(c => MovementHelpers.GetDistance(c, player.Position)).First();
                var runs = new List<string>();
                var steps = (int)(MovementHelpers.GetDistance(shore, player.Position) / 2.5f);
                (string Key, int From) run = ("", 0);
                for (var i = 0; i <= steps; i++)
                {
                    var t = steps == 0 ? 1f : i / (float)steps;
                    var q = new Vector3D(player.Position.X + (shore.X - player.Position.X) * t, player.Position.Y + (shore.Y - player.Position.Y) * t, player.Position.Z);
                    var sc = world.Scenes.Values.FirstOrDefault(x => x.Bounds.Contains(q.X, q.Y));
                    var key = $"{(world.CheckLocationForFlag(q, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) ? "walk" : "BLOCKED")} in scene {sc?.SceneSNO.Id.ToString() ?? "none"}";
                    if (key != run.Key) { if (run.Key != "") runs.Add($"{(i - run.From) * 2.5f:0}u {run.Key}"); run = (key, i); }
                }
                runs.Add($"{(steps + 1 - run.From) * 2.5f:0}u {run.Key}");
                b.AppendLine($"  line to it from the leader: {string.Join(", ", runs)}");
                // The part the waypoints reach, and where it comes closest to the target's part.
                var mainland = new HashSet<(int, int)>();
                foreach (var wp in world.Actors.Values.OfType<Waypoint>())
                {
                    if (Near(wp.Position)) continue;
                    foreach (var c in CampaignNavigation.Region(world, wp.Position, 400000))
                        mainland.Add(((int)(c.X / 10), (int)(c.Y / 10)));
                }
                var gap = cells.Where((c, i) => i % 4 == 0)
                    .Select(c => (c, d: Enumerable.Range(-30, 61).SelectMany(dx => Enumerable.Range(-30, 61).Select(dy => (dx, dy)))
                        .Where(o => mainland.Contains(((int)(c.X / 10) + o.dx, (int)(c.Y / 10) + o.dy)))
                        .Select(o => (float?)MathF.Sqrt(o.dx * o.dx + o.dy * o.dy) * 10f).Min()))
                    .Where(x => x.d != null).OrderBy(x => x.d).FirstOrDefault();
                b.AppendLine(gap.d == null
                    ? $"  mainland ({mainland.Count} coarse cells) is more than 300 units from the target region everywhere"
                    : $"  closest gap: {gap.d:0} units at {gap.c} (scene {world.Scenes.Values.FirstOrDefault(sc => sc.Bounds.Contains(gap.c.X, gap.c.Y))?.SceneSNO.Id})");
                foreach (var a in world.Actors.Values.Where(a => a is Gizmo or Portal &&
                             Near(a.Position) &&
                             (a is Door || a is Portal || a.Attributes[GameAttributes.Operatable])).Take(40))
                    b.AppendLine($"  at its edge: {a.GetType().Name} {a.SNO} at {a.Position} visible={a.Visible} " +
                        (a is Door d ? $"opened={d.isOpened} " : "") + (a is Portal pp ? $"-> {(WorldSno)(pp.Destination?.WorldSNO ?? -1)}/{pp.Destination?.DestLevelAreaSNO} " : "") + $"operatable={a.Attributes[GameAttributes.Operatable]}");
            }
            if (player?.World != null)
                foreach (var pa in game.Worlds.Where(w => w != player.World || true).SelectMany(w => w.Actors.Values.OfType<Portal>()).Where(pa => pa.Destination is { WorldSNO: > 0 } && (pa.World != player.World || pa.Destination.WorldSNO == (int)WorldSno.trout_townattack)))
                    b.AppendLine($"  portal in {pa.World.SNO} {pa.SNO} at {pa.Position} -> {(WorldSno)pa.Destination.WorldSNO}/{pa.Destination.DestLevelAreaSNO} " +
                        $"visible={pa.Visible} hidden={pa.Hidden} failed={failedExits.Contains(pa.GlobalID)}{QuestRangeText(pa)}");
            foreach (var bp in game.Worlds.SelectMany(w => w.Actors.Values.OfType<DiIiS_NA.GameServer.GSSystem.ActorSystem.BossPortal>()))
                b.AppendLine($"  boss portal in {bp.World.SNO} {bp.SNO} at {bp.Position} -> {(BossWorld == null ? "?" : BossWorld.GetValue(bp))} " +
                    $"visible={bp.Visible} hidden={bp.Hidden} revealed={(player != null && bp.IsRevealedToPlayer(player))} failed={failedExits.Contains(bp.GlobalID)}");
            b.AppendLine($"loaded worlds: {string.Join(", ", game.Worlds.Select(w => w.SNO))}");
            b.AppendLine($"unlocked waypoints: {string.Join(",", game.OpenedWaypoints)}");
            b.AppendLine($"server warnings this step: {warnings.Length}");
            foreach (var w in warnings.TakeLast(15)) b.AppendLine("  " + (w.Length > 300 ? w[..300] : w));
            foreach (var line in b.ToString().TrimEnd().Split('\n')) Write(line.TrimEnd());
        }
    }
}
