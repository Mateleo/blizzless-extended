using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Tick;
using Anim = DiIiS_NA.Core.MPQ.FileFormats.Anim;
using AnimationTags = DiIiS_NA.Core.MPQ.FileFormats.AnimationTags;
using NavFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;

namespace HeadlessPlay;

// Watches every position the server sends a bot for an NPC, monster or companion, and keeps where the 2.8.0 client
// draws it: a walk goes from there to the new point at the message's speed. What it reports:
//   snap           a position set (sync, world position, snapped, a new reveal) away from where the client draws it,
//                  with no teleport, change of world or power behind it
//   long-leg       a walk of 15 units or more: the client warps the actor to its end (FUN_1407eb7f0)
//   through-wall   a walk whose straight line leaves the navmesh and comes back on it
//   off-navmesh    a walk that starts on the navmesh and ends off it
//   desync         a new walk while the server's position is away from where the client draws the actor
//   escort-warp    a companion moved without walking while a hero could see it
//   in-place       an actor that stands plays a looping animation that carries a body along (a crawl, a walk, a run)
//   glide          a walk with no moving animation: one the actor's anim set lacks, or one played standing
// Teleports, changes of world and powers' movements are told apart by the server's MovementEvents.
public static class MovementAudit
{
    // Messages newer than the one being read may have moved the server's actor on: later than this, don't compare.
    const int DesyncLagTicks = 6;
    public const float ClientWarp = 15f, SnapSlack = 2.5f, View = 60f, DesyncSlack = 4f, WarpFrom = 5f;
    // Units a tick: how far an actor may have walked while it was not shown.
    const float FastestWalk = 0.5f;
    const long NoteMs = 1500;
    public static readonly string[] Failing = ["snap", "long-leg", "through-wall", "off-navmesh", "desync", "escort-warp", "in-place", "glide"];

    public sealed record Violation(long Seq, string Rule, string Sno, uint Actor, string World, string Scene, Vector3D At, string Detail)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Rule} {Sno} #{Actor} world {World} scene {Scene} at ({At.X:0.#}, {At.Y:0.#}, {At.Z:0.#}): {Detail}");
    }

    static readonly ConcurrentDictionary<uint, (long Ms, MoveCause Cause)> Notes = new();
    static readonly ConcurrentDictionary<uint, (long Ms, long Tick, Vector3D At)> Gone = new();
    static readonly ConcurrentQueue<Violation> Found = new();
    // Who each client id stood for, in the order the client is told.
    static readonly ConcurrentDictionary<(ulong Toon, uint Id), ConcurrentQueue<Actor>> Shown = new();
    static readonly ConcurrentDictionary<string, byte> Keys = new();
    static long _seq;
    public static bool Enabled { get; private set; }

    static long Now => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;

    public static void Install()
    {
        Enabled = true;
        MovementEvents.Observer = OnNote;
        MovementEvents.Shown = (player, actor, id) => Shown.GetOrAdd((player.Toon.PersistentID, id), _ => new()).Enqueue(actor);
    }

    // For a check that moves actors or sends their positions itself, outside the game's lock.
    public static IDisposable Off() => new Pause();

    sealed class Pause : IDisposable
    {
        readonly bool _was = Enabled;
        public Pause() => Enabled = false;
        public void Dispose() => Enabled = _was;
    }

    public static long Mark => Interlocked.Read(ref _seq);

    public static List<Violation> Since(long mark) => Found.Where(v => v.Seq > mark).ToList();

    public static bool IsEscort(Actor actor) => actor is Minion { QuestFollower: true } or Hireling { IsHireling: true };

    static bool Audited(Actor actor) => actor is Living && actor.World != null;

    static uint _staging;

    // A check that places an actor itself teleports it, so clients see the jump, without counting it as the server's warp.
    public static void Stage(Actor actor, Vector3D at)
    {
        _staging = actor.GlobalID;
        try { actor.Teleport(at); }
        finally { _staging = 0; }
    }

    static void OnNote(Actor actor, Vector3D from, Vector3D to, MoveCause cause)
    {
        if (!Audited(actor)) return;
        Notes[actor.GlobalID] = (Now, cause);
        if (_staging == actor.GlobalID || cause is not (MoveCause.CatchUp or MoveCause.Teleport) || !IsEscort(actor) || from == null || to == null) return;
        if (Distance(from, to) <= WarpFrom) return;
        var seen = actor.World.Players.Values.Any(p => p.World == actor.World && actor.IsRevealedToPlayer(p) && Distance(p.Position, from) < View);
        if (seen) Report("escort-warp", actor, from, string.Create(CultureInfo.InvariantCulture,
            $"{cause} of {Distance(from, to):0.#} units in a hero's view, to ({to.X:0.#}, {to.Y:0.#})"));
    }

    static bool Noted(Actor actor, long now) => Notes.TryGetValue(actor.GlobalID, out var note) && now - note.Ms <= NoteMs;

    static bool PowerMoving(Actor actor, long now) =>
        Notes.TryGetValue(actor.GlobalID, out var note) && note.Cause == MoveCause.Power && now - note.Ms <= NoteMs;

    static void Report(string rule, Actor actor, Vector3D at, string detail)
    {
        var world = actor.World;
        var scene = world == null ? "?" : SceneAt(world, at);
        var key = string.Create(CultureInfo.InvariantCulture, $"{rule}|{actor.GlobalID}|{(int)(at.X / 10)}|{(int)(at.Y / 10)}");
        if (!Keys.TryAdd(key, 0)) return;
        Found.Enqueue(new Violation(Interlocked.Increment(ref _seq), rule, actor.SNO.ToString(), actor.GlobalID,
            world?.SNO.ToString() ?? "?", scene, new Vector3D(at), detail));
    }

    static string SceneAt(World world, Vector3D at)
    {
        var scene = world.QuadTree.Query<Scene>(new System.Drawing.RectangleF(at.X - 0.5f, at.Y - 0.5f, 1f, 1f))
            .OrderBy(s => s.Parent == null ? 1 : 0).FirstOrDefault();
        return scene == null ? "none" : $"{scene.SceneSNO.Id}";
    }

    static float Distance(Vector3D a, Vector3D b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static bool Walkable(World world, Vector3D at) =>
        world.CheckLocationForFlag(at, NavFlags.AllowWalk) && !world.CheckLocationForFlag(at, NavFlags.NoNavMeshIntersected);

    sealed class Track
    {
        public Actor Actor;
        public Vector3D From, To;
        public float Speed;
        public long Start;
        public bool Unknown;

        // Where the client draws it at a game tick: the server stamps every packet with its tick.
        public Vector3D At(long tick)
        {
            if (Speed <= 0f || From == null) return To;
            var length = Distance(From, To);
            if (length < 0.001f) return To;
            var walked = MathF.Min(length, Speed * (tick - Start));
            var t = walked / length;
            return new Vector3D(From.X + (To.X - From.X) * t, From.Y + (To.Y - From.Y) * t, From.Z + (To.Z - From.Z) * t);
        }

        public bool Walking(long tick) => Speed > 0f && From != null && Speed * (tick - Start) < Distance(From, To);

        public void Stand(Vector3D at, long tick)
        {
            From = To = new Vector3D(at);
            Speed = 0f;
            Start = tick;
            Unknown = false;
        }
    }

    // One per bot connection: dynamic ids are per player.
    public static Action<GameMessage> For(Bot bot)
    {
        var tracks = new Dictionary<uint, Track>();
        var clock = new long[1];
        foreach (var key in Shown.Keys.Where(k => k.Toon == bot.Toon.PersistentID)) Shown.TryRemove(key, out _);
        return message =>
        {
            if (!Enabled) return;
            if (message is GameTickMessage tickMessage) { clock[0] = tickMessage.Tick; return; }
            try { Observe(bot, tracks, message, clock[0]); }
            catch (Exception) { }
        };
    }

    static void Observe(Bot bot, Dictionary<uint, Track> tracks, GameMessage message, long tick)
    {
        var now = Now;
        switch (message)
        {
            case ACDEnterKnownMessage known:
            {
                Actor actor = null;
                if (Shown.TryGetValue((bot.Toon.PersistentID, known.ActorID), out var shown))
                    while (shown.TryDequeue(out actor) && (int)actor.SNO != known.ActorSNOId) actor = null;
                var player = bot.Player;
                if (player?.World == null || actor == null || !Audited(actor) || known.WorldLocation?.Transform?.Vector3D is not { } at)
                {
                    tracks.Remove(known.ActorID);
                    return;
                }
                var track = new Track { Actor = actor };
                track.Stand(at, tick);
                tracks[known.ActorID] = track;
                if (Gone.TryRemove(actor.GlobalID, out var gone) && now - gone.Ms <= NoteMs && !Noted(actor, now) &&
                    Distance(gone.At, at) > SnapSlack + FastestWalk * Math.Max(0, tick - gone.Tick) && player.World == actor.World && Distance(player.Position, gone.At) < View)
                    Report("snap", actor, at, string.Create(CultureInfo.InvariantCulture,
                        $"revealed again {Distance(gone.At, at):0.#} units from where it went, ({gone.At.X:0.#}, {gone.At.Y:0.#})"));
                return;
            }
            case ACDDestroyActorMessage destroyed:
                if (tracks.Remove(destroyed.ActorId, out var last))
                    Gone[last.Actor.GlobalID] = (now, tick, last.At(tick));
                return;
            case ACDTranslateNormalMessage normal when normal.Position != null:
            {
                if (!tracks.TryGetValue(normal.ActorId, out var track)) return;
                var actor = track.Actor;
                var from = track.At(tick);
                var speed = normal.MovementSpeed ?? 0f;
                var checks = !track.Unknown && !PowerMoving(actor, now) && actor.World != null;
                if (checks && speed <= 0f)
                    Snap(track, normal.Position, from, now, tick, "still walk");
                else if (checks)
                {
                    var leg = Distance(from, normal.Position);
                    if (leg >= ClientWarp)
                        Report("long-leg", actor, from, string.Create(CultureInfo.InvariantCulture,
                            $"walk of {leg:0.#} units to ({normal.Position.X:0.#}, {normal.Position.Y:0.#}) at {speed:0.###}"));
                    Navmesh(actor, from, normal.Position);
                    if (leg > 1f) Gait(actor, from, normal.AnimationTag ?? -1, speed);
                }
                track.From = from;
                track.To = new Vector3D(normal.Position);
                track.Speed = speed;
                track.Start = tick;
                track.Unknown = false;
                if (checks && speed > 0f) Desync(track, now, tick);
                return;
            }
            case SetIdleAnimationMessage idle:
                if (tracks.TryGetValue(idle.ActorID, out var idler) && Tagged(idler.Actor, idle.AnimationSNO) is { } pose && Pace(pose) is > 0f and var idlePace)
                    Report("in-place", idler.Actor, idler.At(tick), string.Create(CultureInfo.InvariantCulture, $"idles on {pose}, which walks at {idlePace:0.###}"));
                return;
            case PlayAnimationMessage played when played.tAnim is { Length: > 0 }:
                if (tracks.TryGetValue(played.ActorID, out var actedBy) && !actedBy.Unknown && !PowerMoving(actedBy.Actor, now) && !actedBy.Walking(tick) &&
                    (AnimationSno)played.tAnim[0].AnimationSNO is var acted && Loops(acted) && Pace(acted) is > 0f and var actedPace)
                    Report("in-place", actedBy.Actor, actedBy.At(tick), string.Create(CultureInfo.InvariantCulture, $"stands playing {acted}, which walks at {actedPace:0.###}"));
                return;
            case ACDTranslateSyncMessage sync when sync.Position != null:
                if (tracks.TryGetValue(sync.ActorId, out var synced)) Snap(synced, sync.Position, synced.At(tick), now, tick, "sync");
                return;
            case ACDTranslateSnappedMessage snapped when snapped.Position != null:
                if (tracks.TryGetValue((uint)snapped.ActorId, out var snappedTrack)) Snap(snappedTrack, snapped.Position, snappedTrack.At(tick), now, tick, "snapped");
                return;
            case ACDWorldPositionMessage position when position.WorldLocation?.Transform?.Vector3D is { } to:
                if (tracks.TryGetValue(position.ActorID, out var placed))
                {
                    if (placed.Actor.World?.GlobalID != position.WorldLocation.WorldID) placed.Stand(to, tick);
                    else Snap(placed, to, placed.At(tick), now, tick, "world position");
                }
                return;
            case ACDTranslateArcMessage arc:
                if (tracks.TryGetValue((uint)arc.ActorId, out var arcing))
                {
                    // Where it comes down is where its next walk starts.
                    arcing.Stand(Land(arc, out _), tick);
                    arcing.Unknown = true;
                }
                return;
            case ACDTranslateFixedMessage fixedMove:
                if (tracks.TryGetValue((uint)fixedMove.ActorId, out var pushed)) pushed.Unknown = true;
                return;
        }
    }

    // A throw under the message's gravity until it falls to the destination's height.
    public static Vector3D Land(ACDTranslateArcMessage arc, out float ticks)
    {
        float v = arc.Velocity.Z, g = arc.Gravity;
        ticks = g >= 0f ? 0f : (-v - MathF.Sqrt(MathF.Max(0f, v * v - 2f * g * (arc.Start.Z - arc.DestinationZ)))) / g;
        return new Vector3D(arc.Start.X + arc.Velocity.X * ticks, arc.Start.Y + arc.Velocity.Y * ticks, arc.DestinationZ);
    }

    // The server's position is read when the bot decodes the walk, some ticks after it was sent: compare it with where
    // the client draws the actor at that same tick. A long lag or a teleport since is not a desync.
    static void Desync(Track track, long now, long tick)
    {
        var actor = track.Actor;
        var game = actor.World?.Game;
        var server = actor.Position;
        if (game == null || server == null || Noted(actor, now)) return;
        var current = game.TickCounter;
        if (current - tick > DesyncLagTicks || current < tick) return;
        var drawn = track.At(current);
        if (Distance(server, drawn) > DesyncSlack)
            Report("desync", actor, drawn, string.Create(CultureInfo.InvariantCulture,
                $"server at ({server.X:0.#}, {server.Y:0.#}), {Distance(server, drawn):0.#} units from the client's, read {current - tick} ticks after it was sent"));
    }

    static AnimationSno? Tagged(Actor actor, int tag) =>
        actor.AnimationSet != null && actor.AnimationSet.Animations.TryGetValue(tag, out var animation) ? animation : null;

    static float Pace(AnimationSno animation) => Anim.PaceOf(animation);

    static bool Loops(AnimationSno animation) =>
        MPQStorage.Data.Assets[SNOGroup.Anim].TryGetValue((int)animation, out var asset) && asset.Data is Anim { PlaybackMode: 2 };

    // Actors whose own walk animation stays in place (ghosts, floating things) glide in retail too, and a fall or a getting up
    // played once slides as far as its scene says.
    static void Gait(Actor actor, Vector3D from, int tag, float speed)
    {
        if (actor.AnimationSet == null || Locomotor.Gait(actor, speed) == -1) return;
        var animation = Tagged(actor, tag);
        if (animation is { } own && (Pace(own) > 0f || !Loops(own) || tag is (int)AnimationTags.Walk or (int)AnimationTags.Run)) return;
        Report("glide", actor, from, string.Create(CultureInfo.InvariantCulture, $"walks at {speed:0.###} with {(animation?.ToString() ?? $"no animation (tag {tag})")}"));
    }

    static void Snap(Track track, Vector3D to, Vector3D drawn, long now, long tick, string how)
    {
        var actor = track.Actor;
        var jump = Distance(drawn, to);
        if (!track.Unknown && jump > SnapSlack && !Noted(actor, now))
            Report("snap", actor, to, string.Create(CultureInfo.InvariantCulture,
                $"{how} {jump:0.#} units from where the client drew it, ({drawn.X:0.#}, {drawn.Y:0.#})"));
        track.Stand(to, tick);
    }

    static void Navmesh(Actor actor, Vector3D from, Vector3D to)
    {
        var world = actor.World;
        var length = Distance(from, to);
        if (length < 0.5f || !Walkable(world, from)) return;
        if (!Walkable(world, to))
        {
            Report("off-navmesh", actor, to, string.Create(CultureInfo.InvariantCulture,
                $"walk from ({from.X:0.#}, {from.Y:0.#}) ends off the navmesh"));
            return;
        }
        var offFor = 0f;
        var step = 0.5f;
        for (var d = step; d < length; d += step)
        {
            var t = d / length;
            var at = new Vector3D(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Z);
            if (Walkable(world, at)) { offFor = 0f; continue; }
            offFor += step;
            if (offFor < 1f) continue;
            Report("through-wall", actor, at, string.Create(CultureInfo.InvariantCulture,
                $"walk ({from.X:0.#}, {from.Y:0.#}) -> ({to.X:0.#}, {to.Y:0.#}) crosses a wall"));
            return;
        }
    }
}
