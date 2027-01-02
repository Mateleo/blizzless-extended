using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.REST;
using Resource = DiIiS_NA.Core.MPQ.FileFormats.GameBalance.HeroTable.Resource;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem;

// Event trace for the pilot API (test stacks only, [REST] PilotDebug): what heroes did and what it caused, so an agent
// can count casts, projectiles, hits and portal trips instead of reading them off the screen.
public static class PilotTrace
{
    public sealed record Event(long Seq, long Ms, int Tick, string Hero, string Kind, IReadOnlyDictionary<string, object> Data);

    public const int Capacity = 20000;
    static readonly object Gate = new();
    static readonly Queue<Event> Events = new();
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static long _seq;
    static int _enabled = -1;   // -1: not read from the config yet

    public static bool Enabled
    {
        get
        {
            var v = Volatile.Read(ref _enabled);
            if (v < 0)
            {
                var read = RestConfig.Instance.PilotDebug ? 1 : 0;
                var was = Interlocked.CompareExchange(ref _enabled, read, -1);   // a setter that ran first wins
                v = was < 0 ? read : was;
            }
            return v == 1;
        }
        set => Volatile.Write(ref _enabled, value ? 1 : 0);
    }

    // JSON has no NaN or infinity.
    static double Round(double v, int digits) => double.IsFinite(v) ? Math.Round(v, digits) : 0;

    public static long Now => Clock.ElapsedMilliseconds;
    public static long Last { get { lock (Gate) return _seq; } }

    public static void Add(Player hero, string kind, Dictionary<string, object> data)
    {
        if (!Enabled || hero == null) return;
        var e = new Event(0, Now, hero.World?.Game?.TickCounter ?? 0, hero.Toon?.Name ?? $"#{hero.GlobalID}", kind, data);
        lock (Gate)
        {
            Events.Enqueue(e with { Seq = ++_seq });
            while (Events.Count > Capacity) Events.Dequeue();
            System.Threading.Monitor.PulseAll(Gate);
        }
    }

    static Player Owner(Actor actor) => actor switch
    {
        Player p => p,
        Minion { Master: Player p } => p,
        _ => null,
    };

    public static void OnCast(Actor user, int power, Actor target)
    {
        if (!Enabled || user is not Player p) return;
        Add(p, "cast", new() { ["power"] = power, ["name"] = PowerName(power), ["target"] = target?.GlobalID, ["target_sno"] = target?.SNO.ToString() });
    }

    public static void OnProjectile(Projectile projectile)
    {
        if (!Enabled) return;
        PlaythroughWatch.OnProjectile(projectile);
        if (Owner(projectile.Context?.User) is not { } p) return;
        Add(p, "proj", new() { ["power"] = projectile.Context.PowerSNO, ["name"] = PowerName(projectile.Context.PowerSNO), ["sno"] = projectile.SNO.ToString() });
    }

    public static void OnHit(Actor attacker, Actor target, int power, float damage, string outcome)
    {
        if (!Enabled) return;
        var hero = Owner(attacker) ?? target as Player;
        if (hero == null) return;
        if (outcome == "Hit" && damage <= 0) outcome = "NoDamage";
        Add(hero, "hit", new()
        {
            ["dir"] = Owner(attacker) != null ? "out" : "in", ["power"] = power, ["name"] = PowerName(power),
            ["attacker"] = attacker?.GlobalID ?? 0, ["target"] = target.GlobalID, ["target_sno"] = target.SNO.ToString(), ["dmg"] = Round(damage, 1), ["outcome"] = outcome,
        });
    }

    public static void OnResource(Player player, int resource, float from, float to)
    {
        if (!Enabled) return;
        Add(player, "res", new() { ["res"] = ((Resource)resource).ToString(), ["from"] = Round(from, 2), ["to"] = Round(to, 2), ["delta"] = Round(to - from, 2) });
    }

    public static void OnMove(Actor actor, Vector3D to, int animation)
    {
        if (!Enabled || actor is not Player p || to == null) return;
        Add(p, "move", new() { ["anim"] = animation, ["dist"] = Round(PowerMath.Distance2D(p.Position, to), 2), ["x"] = Round(to.X, 1), ["y"] = Round(to.Y, 1) });
    }

    public static void OnInteract(Player player, Actor actor)
    {
        if (!Enabled) return;
        PlaythroughWatch.OnInteract(player, actor);
        Add(player, "interact", new() { ["actor"] = actor.GlobalID, ["sno"] = actor.SNO.ToString(), ["type"] = actor.GetType().Name });
    }

    public static void OnConversation(Player player, int sno, Actor speaker, string type, string source)
    {
        if (!Enabled || player == null) return;
        PlaythroughWatch.OnConversation(player, sno);
        Add(player, "conv", new()
        {
            ["sno"] = sno,
            ["speaker"] = speaker?.GlobalID,
            ["speaker_sno"] = speaker?.SNO.ToString(),
            ["type"] = type,
            ["source"] = source,
        });
    }

    public static void OnWorld(Actor actor, MapSystem.World from, MapSystem.World to)
    {
        if (!Enabled || actor is not Player p) return;
        Add(p, "world", new() { ["from"] = from?.SNO.ToString(), ["to"] = to?.SNO.ToString(), ["x"] = Round(p.Position.X, 1), ["y"] = Round(p.Position.Y, 1) });
    }

    // The client finished loading the hero's world: it can act again.
    public static void OnLoaded(Player p)
    {
        if (Enabled && p.World != null) Add(p, "loaded", new() { ["world"] = p.World.SNO.ToString() });
    }

    public static string PowerName(int power) => PowerLoader.NameOf(power);

    // Events after `since`, optionally of one hero and of some kinds; waits up to `waitMs` for the first match.
    public static (List<Event> Events, long Next, bool Dropped) Query(long since, string hero, ISet<string> kinds, int? power, int waitMs, int limit = 5000)
    {
        // A playthrough finding is the game's, whichever hero it was filed under.
        bool Match(Event e) => e.Seq > since && (hero == null || e.Kind == "finding" || string.Equals(e.Hero, hero, StringComparison.OrdinalIgnoreCase)) &&
                               (kinds == null || kinds.Contains(e.Kind)) &&
                               (power == null || e.Data.TryGetValue("power", out var p) && p is int i && i == power);
        var deadline = Now + Math.Clamp(waitMs, 0, 10000);
        lock (Gate)
        {
            while (!Events.Any(Match) && Now < deadline)
                System.Threading.Monitor.Wait(Gate, (int)Math.Max(1, deadline - Now));
            var dropped = Events.Count > 0 && Events.Peek().Seq > since + 1;
            var found = Events.Where(Match).Take(limit).ToList();
            return (found, found.Count == limit ? found[^1].Seq : _seq, dropped);
        }
    }

    public static Dictionary<string, object> ToDict(Event e)
    {
        var d = new Dictionary<string, object> { ["seq"] = e.Seq, ["ms"] = e.Ms, ["tick"] = e.Tick, ["hero"] = e.Hero, ["kind"] = e.Kind };
        foreach (var (k, v) in e.Data) d[k] = v;
        return d;
    }

    public static void Clear()
    {
        lock (Gate) Events.Clear();
    }
}
