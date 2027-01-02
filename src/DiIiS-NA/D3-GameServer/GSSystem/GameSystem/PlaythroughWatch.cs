using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using NavFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;
using ObjectiveType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType;
using QuestAsset = DiIiS_NA.Core.MPQ.FileFormats.Quest;
using Rules = DiIiS_NA.GameServer.GSSystem.GameSystem.PlaythroughRules;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem;

// Feeds PlaythroughRules from a running game, under its update lock, on while the event trace is (test stacks and
// HeadlessPlay). Findings are "finding" events of the trace, and kept per game.
public static class PlaythroughWatch
{
    const long Interval = 250;
    static readonly Logger Logger = LogManager.CreateLogger();
    static readonly ConditionalWeakTable<Game, State> Games = new();

    public static bool Enabled => PilotTrace.Enabled;

    sealed class Seen
    {
        public readonly Dictionary<int, (uint World, Vector3D At, bool Active)> Markers = new();
        public int? WaypointFlags;
    }

    sealed class State
    {
        public readonly object Gate = new();
        public readonly Rules Rules = new();
        public readonly List<Rules.Finding> Findings = new();
        public readonly HashSet<int> Conversations = new(), Worlds = new(), LevelAreas = new(), Interacted = new();
        public readonly Dictionary<uint, Seen> Players = new();
        public readonly Dictionary<uint, (Vector3D At, bool Walked)> Actors = new();
        public readonly Dictionary<uint, long> Projectiles = new();
        public long Next;

        public Seen Of(Player p) => Players.TryGetValue(p.GlobalID, out var s) ? s : Players[p.GlobalID] = new Seen();
    }

    static State Of(Game game) => Games.GetValue(game, _ => new State());

    public static IReadOnlyList<Rules.Finding> Findings(Game game)
    {
        var state = Of(game);
        lock (state.Gate) return state.Findings.ToArray();
    }

    static long Now => System.Environment.TickCount64;

    static Rules.Spot Spot(Vector3D p) => p == null ? default : new(p.X, p.Y, p.Z);

    static void Publish(Game game, State state, Rules.Finding f)
    {
        if (f == null) return;
        state.Findings.Add(f);
        Logger.Info($"playthrough finding: {f}");
        PilotTrace.Add(game.Players.Values.FirstOrDefault(), "finding", new()
        {
            ["rule"] = f.Rule, ["quest"] = f.Quest, ["step"] = f.Step, ["sno"] = f.Sno, ["actor"] = f.Actor, ["world"] = f.World,
            ["x"] = Math.Round(f.At.X, 1), ["y"] = Math.Round(f.At.Y, 1), ["z"] = Math.Round(f.At.Z, 1), ["detail"] = f.Detail,
            ["text"] = f.ToString(),
        });
    }

    // A detector must never break the game it watches.
    static void Guarded(Game game, Action<State> observe)
    {
        if (!Enabled || game == null) return;
        var state = Of(game);
        try
        {
            lock (state.Gate) observe(state);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "playthrough watch: ");
        }
    }

    public static void OnMessage(Player player, GameMessage message)
    {
        if (!Enabled) return;
        if (message is not MapMarkerInfoMessage marker) return;
        Guarded(player?.World?.Game, s => s.Of(player).Markers[marker.HashedName] =
            (marker.Place.WorldID, marker.Place.Position, marker.Active));
    }

    public static void OnSavedData(Player player, int waypointFlags) =>
        Guarded(player?.World?.Game, s => s.Of(player).WaypointFlags = waypointFlags);

    public static void OnConversation(Player player, int sno) =>
        Guarded(player?.World?.Game, s => s.Conversations.Add(sno));

    public static void OnInteract(Player player, Actor actor) =>
        Guarded(player?.World?.Game, s => s.Interacted.Add((int)actor.SNO));

    static bool HeroSide(Actor a) => a is Player || a is Minion { Master: Player };

    public static void OnProjectile(Projectile projectile)
    {
        if (!Enabled) return;
        var user = projectile.Context?.User;
        // A hero shoots where the player clicks.
        if (user?.World == null || user is Player || user is Minion { Master: Player, QuestFollower: false }) return;
        var world = user.World;
        Guarded(world.Game, s =>
        {
            bool InReach(Actor a) => !a.Dead && PowerMath.Distance2D(a.Position, user.Position) <= Rules.Limits.EnemyRadius;
            // A monster's summons are Minions too: the side is the master's.
            var enemy = !HeroSide(user)
                ? world.Actors.Values.Any(a => HeroSide(a) && InReach(a))
                : world.Actors.Values.Any(a => a is Monster && a is not Minion && a.Visible && InReach(a));
            Publish(world.Game, s, s.Rules.Launch(world.Game.CurrentQuest, world.Game.CurrentStep, user.SNO.ToString(), user.GlobalID,
                world.SNO.ToString(), Spot(user.Position), projectile.SNO.ToString(), enemy));
        });
    }

    // Before the game advances: did it see what the game data asks of the step?
    public static void OnStepComplete(Game game, int quest, int step, int next) => Guarded(game, s =>
    {
        if (!MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(quest, out var asset) || asset.Data is not QuestAsset data) return;
        var objectives = step == -1 ? data.QuestUnassignedStep.StepObjectiveSets
            : data.QuestSteps.FirstOrDefault(x => x.ID == step)?.StepObjectiveSets;
        if (objectives == null) return;
        Record(game, s);
        var sets = objectives.Select(set => new Rules.DataObjectiveSet(set.FollowUpStepID,
            set.StepObjectives.Select(o => new Rules.DataObjective(o.ObjectiveType, o.SNOName1.Id)).ToList())).ToList();
        var hero = game.Players.Values.FirstOrDefault(p => p.World != null);
        Publish(game, s, s.Rules.Completed(quest, step, next, sets,
            new(s.Conversations, s.Worlds, s.LevelAreas, s.Interacted),
            hero == null ? null : new(hero.GlobalID, hero.World.SNO.ToString(), Spot(hero.Position))));
    });

    static Player[] Heroes(Game game) => game.Players.Values.Where(p => p.World != null && !p.BetweenWorlds &&
        p.InGameClient is { TickingEnabled: true } && !p.Attributes[GameAttributes.Loading] &&
        p.Position != null && (p.Position.X != 0 || p.Position.Y != 0)).ToArray();

    // Loading heroes count: a step often completes on the arrival that is still loading.
    static void Record(Game game, State state)
    {
        foreach (var p in game.Players.Values.Where(p => p.World != null && p.Position != null))
        {
            state.Worlds.Add((int)p.World.SNO);
            if (p.CurrentScene?.Specification?.SNOLevelAreas is { } areas)
                foreach (var area in areas)
                    if (area != -1) state.LevelAreas.Add(area);
        }
    }

    public static void Tick(Game game)
    {
        if (!Enabled) return;
        Guarded(game, s =>
        {
            if (Now < s.Next) return;
            s.Next = Now + Interval;
            var heroes = Heroes(game);
            if (heroes.Length == 0) return;
            Record(game, s);
            foreach (var finding in s.Rules.Sample(Capture(game, s, heroes))) Publish(game, s, finding);
        });
    }

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;

    // These actors are server logic or deliberately withheld from the client by Reveal/OnReveal.
    static bool Unseen(Actor a) => a is Spawner or StartingPoint or Savepoint or Checkpoint
        or ServerProp { ServerOnly: true } or ActorSystem.Environment { ClientBuilt: true }
        or CursedChest { IsCursed: false } or LootContainer { rewardChestAvailable: false }
        || (a.SNO.IsAdventureModeActor() && a.World?.Game.CurrentAct != 3000)
        || (a.SNO.IsUberWorldActor() && a.World is { } w && !w.SNO.IsUberWorld());

    // Beyond the reveal radius the client is not expected to know an actor yet.
    static bool Known(Actor a, Player hero) => a.IsRevealedToPlayer(hero) ||
        PowerMath.Distance2D(a.Position, hero.Position) > Rules.Limits.RevealRadius;

    static Rules.Frame Capture(Game game, State state, Player[] heroes)
    {
        var actors = new List<Rules.ActorView>();
        var objectives = new List<Rules.ObjectiveView>();
        var speakers = new List<Rules.SpeakerNeed>();
        var markers = new List<Rules.Marker>();
        var shots = new List<Rules.Shot>();
        var alive = new HashSet<uint>();
        var triggers = game.QuestProgress.QuestTriggers.ToArray().Where(t => t.Value.Counter < t.Value.Count).ToArray();
        foreach (var inWorld in heroes.GroupBy(h => h.World))
        {
            var world = inWorld.Key;
            var name = world.SNO.ToString();
            // Each hero sees the spirit of their own class only.
            var here = world.Actors.Values.Where(a => a is not A5ClassGhost ghost || inWorld.Any(ghost.IsMeantFor)).ToArray();
            (Player Hero, float Distance) Nearest(Actor a) => inWorld.Where(h => a is not A5ClassGhost ghost || ghost.IsMeantFor(h)).Select(h => (h, PowerMath.Distance2D(h.Position, a.Position)))
                .MinBy(x => x.Item2);
            foreach (var a in here)
            {
                if (a is Player || a is Item || a.Position == null) continue;
                if (a is Projectile)
                {
                    if (!state.Projectiles.TryGetValue(a.GlobalID, out var born)) state.Projectiles[a.GlobalID] = born = Now;
                    alive.Add(a.GlobalID);
                    shots.Add(new(a.GlobalID, a.SNO.ToString(), name, Spot(a.Position), born));
                    continue;
                }
                var (hero, distance) = Nearest(a);
                var npc = a is InteractiveNPC;
                var escort = a is Minion { QuestFollower: true } || a is Hireling { IsHireling: true };
                if (!npc && !escort && distance > 150f) continue;
                var walked = false;
                if (npc || escort)
                {
                    var was = state.Actors.TryGetValue(a.GlobalID, out var known) ? known : (At: new Vector3D(a.Position), Walked: false);
                    walked = was.Walked || PowerMath.Distance2D(was.At, a.Position) > 2f;
                    state.Actors[a.GlobalID] = (was.At, walked);
                }
                actors.Add(new()
                {
                    Id = a.GlobalID, Sno = a.SNO.ToString(), World = name, At = Spot(a.Position), HeroDistance = distance,
                    Shown = Shown(a) && !Unseen(a), Revealed = a.IsRevealedToPlayer(hero), Npc = npc, Escort = escort, Walked = walked,
                    QuestRange = a._questRange?.Header.SNOId,
                    OnNavmesh = !(npc || escort) || (world.CheckLocationForFlag(a.Position, NavFlags.AllowWalk) &&
                        !world.CheckLocationForFlag(a.Position, NavFlags.NoNavMeshIntersected)),
                    Talks = !npc || Talks(a, hero),
                    ListedForTalk = a is InteractiveNPC listed && listed.ListedForTalk && !world.EncounterLocks.IsLocked((int)a.SNO),
                });
            }

            foreach (var (key, trigger) in triggers)
            {
                if (trigger.World is { } only && only != world.SNO) continue;
                bool Matches(Actor a) => Shown(a) && inWorld.Any(a.IsRevealedToPlayer) && trigger.TriggerType switch
                {
                    ObjectiveType.InteractWithActor => (int)a.SNO == key && !a.Attributes[GameAttributes.Disabled] &&
                        !a.Attributes[GameAttributes.Gizmo_Has_Been_Operated] &&
                        (trigger.TargetIds == null || trigger.TargetIds.ContainsKey(a.GlobalID)),
                    ObjectiveType.EnterTrigger => (int)a.SNO == key && trigger.QuestEvent is not LaunchConversation { HasNoIcon: true },
                    ObjectiveType.KillMonster => trigger.Marked && (int)a.SNO == key,
                    ObjectiveType.HadConversation => a is InteractiveNPC n && n.OffersConversation(key),
                    ObjectiveType.EnterLevelArea => a is Portal { Destination: { } to } && to.DestLevelAreaSNO == key,
                    _ => false,
                };
                var targets = here.Where(a => a is not Player && a.Position != null && Matches(a))
                    .Select(a => new Rules.ObjectiveTarget(a.GlobalID, a.SNO.ToString(), Spot(a.Position),
                        a is InteractiveNPC && inWorld.Any(h => a.Attributes[GameAttributes.Conversation_Icon, h.PlayerIndex] != 0)))
                    .ToList();
                if (targets.Count > 0)
                    objectives.Add(new(trigger.TriggerType, key, targets[0].Sno, name, targets));

                if (trigger.TriggerType != ObjectiveType.HadConversation || inWorld.Any(h => h.Conversations.ConversationRunning())) continue;
                if (ConversationMetadata.Get(key) is not { } conversation || !ConversationMetadata.IsMenuType(conversation.ConversationType))
                    continue;
                // Its speaker may stand in another world than the hero's (Leah in the inn).
                var portraying = game.Worlds.ToArray().SelectMany(w => w.Actors.Values.ToArray())
                    .Where(a => (int)a.SNO == conversation.SNOPrimaryNpc && a.Position != null &&
                        (a is not A5ClassGhost ghost || inWorld.Any(ghost.IsMeantFor))).ToList();
                // A follower's lines, and those of a speaker without a conversation list, are started by a script.
                if (!portraying.Any(a => a is InteractiveNPC { HasConversationList: true }) || portraying.Any(a => a is Minion)) continue;
                speakers.Add(new(key, portraying[0].SNO.ToString(), name, portraying.Select(a =>
                {
                    var hero = a.World == world ? Nearest(a).Hero : inWorld.First();
                    return new Rules.SpeakerCandidate(a.GlobalID, a.World.SNO.ToString(), Spot(a.Position), Shown(a),
                        a.World != world || Known(a, hero), a is InteractiveNPC n && n.OffersConversation(key), Talks(a, hero));
                }).ToList()));
            }

            foreach (var hero in inWorld)
                markers.AddRange(state.Of(hero).Markers.Values.Where(m => m.Active && m.World == world.GlobalID)
                    .Select(m => new Rules.Marker(name, Spot(m.At))));
        }
        foreach (var id in state.Projectiles.Keys.Where(id => !alive.Contains(id)).ToList()) state.Projectiles.Remove(id);

        return new()
        {
            Ms = Now, Quest = game.CurrentQuest, Step = game.CurrentStep,
            Heroes = heroes.Select(h => new Rules.Hero(h.GlobalID, h.World.SNO.ToString(), Spot(h.Position), h.WorldEntries)).ToList(),
            Actors = actors, Objectives = objectives, Speakers = speakers, Markers = markers,
            Waypoints = Waypoints(game, state, heroes), Shots = shots,
        };
    }

    static bool Talks(Actor npc, Player hero) => hero.PlayerIndex is >= 0 and < 8 &&
        npc.Attributes[GameAttributes.NPC_Has_Interact_Options, hero.PlayerIndex] && npc.Attributes[GameAttributes.NPC_Is_Operatable];

    // The client targets a waypoint only while its saved data holds that one and, once there is one, another (#332).
    static bool Targetable(int flags, int id, int opened) => (flags & (1 << id)) != 0 && (opened < 2 || (flags & ~(1 << id)) != 0);

    // Campaign only: Adventure Mode opens its whole map. A waypoint is usable once the hero sees it.
    static List<Rules.Waypoint> Waypoints(Game game, State state, Player[] heroes)
    {
        var result = new List<Rules.Waypoint>();
        if (game.CurrentAct == 3000 || GameModsConfig.Instance.Quest.UnlockAllWaypoints) return result;
        foreach (var id in game.OpenedWaypoints.ToArray().Distinct().Where(id => id is >= 0 and < 32))
        {
            var actor = game.Worlds.ToArray().SelectMany(w => w.GetAllWaypoints()).FirstOrDefault(w => w.WaypointId == id);
            var told = heroes.All(h => actor?.IsRevealedToPlayer(h) != true || state.Of(h).WaypointFlags is not { } flags || Targetable(flags, id, game.OpenedWaypoints.Count));
            result.Add(new(id, actor?.World?.SNO.ToString() ?? "?", Spot(actor?.Position), true, told));
        }
        return result;
    }
}
