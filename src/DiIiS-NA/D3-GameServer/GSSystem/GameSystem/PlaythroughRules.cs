using System;
using System.Collections.Generic;
using System.Linq;
using ObjectiveType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem;

// The playthrough bug detectors: pure rules over what PlaythroughWatch samples, so each has a bad and a clean unit test.
public sealed class PlaythroughRules
{
    public readonly record struct Spot(float X, float Y, float Z)
    {
        public float Distance(Spot o) => MathF.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
    }

    public sealed record Finding(string Rule, int Quest, int Step, string Sno, uint Actor, string World, Spot At, string Detail)
    {
        public override string ToString() => FormattableString.Invariant(
            $"{Rule} at {Quest}/{Step}: {Sno} #{Actor} in {World} ({At.X:0.#}, {At.Y:0.#}, {At.Z:0.#}): {Detail}");
    }

    // Entries: how often the hero came into a world. A trip through a portal and back can be over between two samples.
    public sealed record Hero(uint Id, string World, Spot At, int Entries = 0);

    // Revealed: to the hero nearest to it in its world. Talks: that hero can interact with it (an NPC's menu or line).
    public sealed record ActorView
    {
        public uint Id { get; init; }
        public string Sno { get; init; }
        public string World { get; init; }
        public Spot At { get; init; }
        public float HeroDistance { get; init; }
        public bool Shown { get; init; } = true;
        public bool Revealed { get; init; } = true;
        public bool Npc { get; init; }
        public bool Escort { get; init; }
        public bool OnNavmesh { get; init; } = true;
        public bool Walked { get; init; }
        public int? QuestRange { get; init; }
        public bool Talks { get; init; } = true;
        // Placed with an active quest range and a conversation list that has menu rows: retail lets the hero talk to it.
        public bool ListedForTalk { get; init; }
    }

    // An open objective and the visible actors in the hero's world that satisfy it.
    public sealed record ObjectiveView(ObjectiveType Type, int Key, string Sno, string World, IReadOnlyList<ObjectiveTarget> Targets);
    public sealed record ObjectiveTarget(uint Id, string Sno, Spot At, bool SelfMarked);

    // A HadConversation objective an NPC must be there for: the actors that portray its speaker.
    public sealed record SpeakerNeed(int Conversation, string Sno, string World, IReadOnlyList<SpeakerCandidate> Candidates);
    public sealed record SpeakerCandidate(uint Id, string World, Spot At, bool Shown, bool Revealed, bool Offers, bool Talks);

    public sealed record Marker(string World, Spot At);
    public sealed record Waypoint(int Id, string World, Spot At, bool Opened, bool SentActive);
    public sealed record Shot(uint Id, string Sno, string World, Spot At, long BornMs);

    public sealed record Frame
    {
        public long Ms { get; init; }
        public int Quest { get; init; }
        public int Step { get; init; }
        public IReadOnlyList<Hero> Heroes { get; init; } = [];
        public IReadOnlyList<ActorView> Actors { get; init; } = [];
        public IReadOnlyList<ObjectiveView> Objectives { get; init; } = [];
        public IReadOnlyList<SpeakerNeed> Speakers { get; init; } = [];
        public IReadOnlyList<Marker> Markers { get; init; } = [];
        public IReadOnlyList<Waypoint> Waypoints { get; init; } = [];
        public IReadOnlyList<Shot> Shots { get; init; } = [];
    }

    // What one step's completion can be checked against (everything the game saw, since it began).
    public sealed record StepFacts(IReadOnlySet<int> Conversations, IReadOnlySet<int> Worlds, IReadOnlySet<int> LevelAreas,
        IReadOnlySet<int> Interacted);

    public sealed record DataObjective(ObjectiveType Type, int Sno);
    public sealed record DataObjectiveSet(int FollowUp, IReadOnlyList<DataObjective> Objectives);

    // Known and explained: a finding matching one of these is dropped. Keep each with its reason.
    static readonly (string Rule, int Quest, int? Step, string Sno)[] Allowed =
    {
        // Leah waits in the Slaughtered Calf, a world built when a hero enters it; her town copy is hidden until then.
        ("needed-npc", 87700, 42, "_leah"),
        // Cain is behind the ledge: retail lets nobody talk to him before the rescue (retail-parity, Cain's rescue).
        ("npc-not-interactable", 72095, 11, "_cain_intro"),
    };

    public static class Limits
    {
        public const long Npc = 5000, IdleNpc = 8000, Marker = 4000, Waypoint = 3000, Unrevealed = 3000, Stand = 1500, OffMesh = 1500;
        public const long ShotLifetime = 12000;
        public const float MarkerRadius = 8f, Jump = 20f, Inside = 1f, HeroRelocated = 25f, CatchUp = 40f, RevealRadius = 40f, ScreenRadius = 60f;
        public const float EnemyRadius = 90f;
        public const int IdleShots = 3;
    }

    readonly Dictionary<string, long> _since = new();
    readonly HashSet<string> _reported = new();
    readonly Dictionary<string, (long Ms, ActorView Actor)> _people = new();
    readonly HashSet<uint> _overlapping = new(), _heroCaused = new();
    readonly Dictionary<string, int> _idleShots = new();
    Dictionary<uint, Hero> _heroes = new();
    long _lastMs;

    // Story versions of one person carry different actor SNOs.
    static readonly Dictionary<string, string> Persons = new()
    {
        ["_leah_adriacellar"] = "_leah", ["_leah_in_wortham"] = "_leah", ["_caindungeon"] = "_cain", ["_cain_intro"] = "_cain",
    };

    bool Report(List<Finding> into, string key, Finding finding)
    {
        if (Allowed.Any(a => a.Rule == finding.Rule && a.Quest == finding.Quest && (a.Step == null || a.Step == finding.Step) &&
                a.Sno == finding.Sno))
            return false;
        if (!_reported.Add(key)) return false;
        into.Add(finding);
        return true;
    }

    bool Held(string key, long now, long duration, HashSet<string> alive)
    {
        alive.Add(key);
        if (!_since.TryGetValue(key, out var start)) _since[key] = start = now;
        return now - start >= duration;
    }

    public List<Finding> Sample(Frame f)
    {
        var found = new List<Finding>();
        var alive = new HashSet<string>();
        var gap = _lastMs == 0 ? 0 : f.Ms - _lastMs;
        if (gap > 2000) { _since.Clear(); _people.Clear(); }
        Movement(f, gap, found, alive);
        Npcs(f, found, alive);
        Objectives(f, found, alive);
        Waypoints(f, found, alive);
        Unrevealed(f, found, alive);
        Shots(f, found);
        foreach (var key in _since.Keys.Where(k => !alive.Contains(k)).ToList()) _since.Remove(key);
        _heroes = f.Heroes.ToDictionary(h => h.Id);
        _lastMs = f.Ms;
        return found;
    }

    void Movement(Frame f, long gap, List<Finding> found, HashSet<string> alive)
    {
        var relocated = f.Heroes.Any(h => !_heroes.TryGetValue(h.Id, out var was) || was.World != h.World || was.Entries != h.Entries ||
            was.At.Distance(h.At) > Limits.HeroRelocated);
        var still = f.Heroes.Where(h => _heroes.TryGetValue(h.Id, out var was) && was.World == h.World && was.At.Distance(h.At) < 0.3f)
            .ToList();
        var people = f.Actors.Where(a => a.Shown && a.Revealed && (a.Npc || a.Escort))
            .GroupBy(a => (a.World, Person: Persons.GetValueOrDefault(a.Sno, a.Sno)));
        // Once no hero is left in a world, nobody sees where its people go: whoever comes back a moment later finds them elsewhere.
        foreach (var left in _heroes.Values.Select(h => h.World).Where(w => f.Heroes.All(h => h.World != w)).ToHashSet())
            foreach (var key in _people.Keys.Where(k => k.StartsWith($"{left}|")).ToList()) _people.Remove(key);
        var seen = new HashSet<string>();
        foreach (var group in people)
        {
            var key = $"{group.Key.World}|{group.Key.Person}";
            // One person at a time: a guard squad shares its SNO and cannot be told apart.
            if (group.Count() != 1) continue;
            var a = group.Single();
            seen.Add(key);
            if (_people.TryGetValue(key, out var was) && gap is > 0 and <= 700 && !relocated)
            {
                var moved = was.Actor.At.Distance(a.At);
                var limit = Math.Max(Limits.Jump, 40f * gap / 1000f);
                // A follower left far behind catches up in one step, as in retail.
                // Two distinct QuestRange markers swapping off-screen (e.g. Mayor Holus's cart after 72095) are not a visible jump.
                var offscreenRangeSwap = was.Actor.Id != a.Id &&
                    was.Actor.QuestRange != null && a.QuestRange != null && was.Actor.QuestRange != a.QuestRange &&
                    was.Actor.HeroDistance > Limits.ScreenRadius && a.HeroDistance > Limits.ScreenRadius;
                if (moved > limit && !(a.Escort && f.Heroes.Any(h => h.World == a.World && h.At.Distance(was.Actor.At) > Limits.CatchUp)) && !offscreenRangeSwap)
                    Report(found, $"jump|{key}|{f.Quest}|{f.Step}", new("npc-jump", f.Quest, f.Step, a.Sno, a.Id, a.World, a.At,
                        FormattableString.Invariant($"moved {moved:0.#} units at once, from ({was.Actor.At.X:0.#}, {was.Actor.At.Y:0.#})")));
            }
            _people[key] = (f.Ms, a);
        }
        foreach (var key in _people.Keys.Where(k => !seen.Contains(k) && f.Ms - _people[k].Ms > 1000).ToList()) _people.Remove(key);

        // A hero that walks or teleports onto a follower is not the follower's doing.
        foreach (var a in f.Actors.Where(a => a.Escort))
        {
            var overlaps = f.Heroes.Any(h => h.World == a.World && h.At.Distance(a.At) < Limits.Inside);
            if (!overlaps) _heroCaused.Remove(a.Id);
            else if (!_overlapping.Contains(a.Id) && f.Heroes.Any(h => h.World == a.World && h.At.Distance(a.At) < Limits.Inside &&
                         _heroes.TryGetValue(h.Id, out var was) && (was.World != h.World || was.At.Distance(h.At) > 2f)))
                _heroCaused.Add(a.Id);
            if (overlaps) _overlapping.Add(a.Id);
            else _overlapping.Remove(a.Id);
        }

        foreach (var a in f.Actors.Where(a => a.Shown && a.Revealed && (a.Escort || a.Npc)))
        {
            if (a.Escort && !_heroCaused.Contains(a.Id) && still.Any(h => h.World == a.World && h.At.Distance(a.At) < Limits.Inside) &&
                Held($"inside|{a.Id}", f.Ms, Limits.Stand, alive))
                Report(found, $"inside|{a.Sno}|{f.Quest}|{f.Step}", new("npc-inside-hero", f.Quest, f.Step, a.Sno, a.Id, a.World, a.At,
                    "stands inside the hero"));
            // Markers put standing NPCs behind counters and on carts: only one that walks must stay on the navmesh.
            if (!a.OnNavmesh && (a.Escort || a.Walked) && Held($"mesh|{a.Id}", f.Ms, Limits.OffMesh, alive))
                Report(found, $"mesh|{a.Sno}|{f.Quest}|{f.Step}", new("npc-off-navmesh", f.Quest, f.Step, a.Sno, a.Id, a.World, a.At,
                    "walked off the navmesh (into or through a wall)"));
        }
    }

    void Npcs(Frame f, List<Finding> found, HashSet<string> alive)
    {
        foreach (var need in f.Speakers)
        {
            var key = $"speaker|{need.Conversation}|{need.World}";
            var best = need.Candidates.FirstOrDefault(c => c.Shown && c.Revealed && c.Offers && c.Talks);
            if (best != null || need.Candidates.Count == 0) continue;
            var c = need.Candidates.OrderByDescending(x => x.Offers).ThenByDescending(x => x.Shown).First();
            if (Held(key, f.Ms, Limits.Npc, alive))
                Report(found, $"{key}|{f.Quest}|{f.Step}", new("needed-npc", f.Quest, f.Step, need.Sno, c.Id, c.World, c.At,
                    $"conversation {need.Conversation} is awaited but its speaker is " + (!c.Shown ? "hidden" : !c.Revealed ? "never revealed" :
                        !c.Offers ? "not offering it" : "not interactable")));
        }
        foreach (var a in f.Actors.Where(a => a.ListedForTalk && a.Shown && a.Revealed && !a.Talks))
            if (Held($"idle|{a.Id}", f.Ms, Limits.IdleNpc, alive))
                Report(found, $"idle|{a.Sno}|{a.World}|{f.Quest}|{f.Step}", new("npc-not-interactable", f.Quest, f.Step, a.Sno, a.Id, a.World,
                    a.At, "its quest range is active and it has talk conversations, but none can be started here"));
    }

    void Objectives(Frame f, List<Finding> found, HashSet<string> alive)
    {
        foreach (var o in f.Objectives.Where(o => o.Targets.Count > 0))
        {
            var key = $"marker|{o.Type}|{o.Key}|{o.World}";
            if (o.Targets.Any(t => t.SelfMarked || f.Markers.Any(m => m.World == o.World && m.At.Distance(t.At) <= Limits.MarkerRadius)))
                continue;
            var t = o.Targets[0];
            if (Held(key, f.Ms, Limits.Marker, alive))
                Report(found, $"{key}|{f.Quest}|{f.Step}", new("no-marker", f.Quest, f.Step, t.Sno, t.Id, o.World, t.At,
                    $"target of the {o.Type} objective has no minimap marker"));
        }
    }

    void Waypoints(Frame f, List<Finding> found, HashSet<string> alive)
    {
        foreach (var w in f.Waypoints.Where(w => w.Opened && !w.SentActive))
            if (Held($"waypoint|{w.Id}", f.Ms, Limits.Waypoint, alive))
                Report(found, $"waypoint|{w.Id}", new("waypoint-inactive", f.Quest, f.Step, "_waypoint", (uint)w.Id, w.World, w.At,
                    $"waypoint {w.Id} can be travelled to but the client was never told enough to target it"));
    }

    void Unrevealed(Frame f, List<Finding> found, HashSet<string> alive)
    {
        foreach (var a in f.Actors.Where(a => a.Shown && !a.Revealed && a.HeroDistance <= Limits.RevealRadius))
            if (Held($"unrevealed|{a.Id}", f.Ms, Limits.Unrevealed, alive))
                Report(found, $"unrevealed|{a.Sno}|{a.World}|{f.Quest}", new("never-revealed", f.Quest, f.Step, a.Sno, a.Id, a.World, a.At,
                    FormattableString.Invariant($"visible {a.HeroDistance:0} units from the hero but never revealed to the client")));
    }

    void Shots(Frame f, List<Finding> found)
    {
        foreach (var s in f.Shots.Where(s => f.Ms - s.BornMs >= Limits.ShotLifetime))
            Report(found, $"shot|{s.Sno}|{s.World}|{f.Quest}|{f.Step}", new("projectile-never-ends", f.Quest, f.Step, s.Sno, s.Id, s.World, s.At,
                $"alive for {(f.Ms - s.BornMs) / 1000} s"));
    }

    // A launch by an actor that has nobody to shoot at.
    public Finding Launch(int quest, int step, string source, uint id, string world, Spot at, string projectile, bool hasEnemy)
    {
        if (hasEnemy) return null;
        var key = $"noenemy|{source}|{world}|{quest}|{step}";
        // One late arrow at a foe that just fell is not a loop.
        _idleShots[key] = _idleShots.GetValueOrDefault(key) + 1;
        if (_idleShots[key] < Limits.IdleShots) return null;
        var found = new List<Finding>();
        Report(found, key, new("attack-without-target", quest, step, source, id, world, at,
            $"launched {Limits.IdleShots} {projectile} with no enemy within {Limits.EnemyRadius:0}"));
        return found.FirstOrDefault();
    }

    // The step advanced to `next` while no objective set the data defines for it can have been met.
    public Finding Completed(int quest, int step, int next, IReadOnlyList<DataObjectiveSet> sets, StepFacts facts, Hero hero)
    {
        var leading = sets.Where(s => s.FollowUp == next).ToList();
        if (leading.Count == 0) leading = sets.ToList();
        if (leading.Count == 0) return null;
        var missing = new List<string>();
        foreach (var set in leading)
        {
            var unmet = set.Objectives.Where(o => !Met(o, facts)).ToList();
            if (unmet.Count == 0) return null;
            missing.Add(string.Join(" and ", unmet.Select(o => $"{o.Type} {o.Sno}")));
        }
        var found = new List<Finding>();
        Report(found, $"early|{quest}|{step}", new("step-without-condition", quest, step, "-", hero?.Id ?? 0, hero?.World ?? "?",
            hero?.At ?? default, $"completed (next {next}) without {string.Join(" or ", missing.Distinct())}"));
        return found.FirstOrDefault();
    }

    // Objectives this cannot judge (event and trigger ones, unnamed targets) count as met.
    static bool Met(DataObjective o, StepFacts facts) => o.Sno < 0 || o.Type switch
    {
        ObjectiveType.HadConversation => facts.Conversations.Contains(o.Sno),
        ObjectiveType.EnterWorld => facts.Worlds.Contains(o.Sno),
        ObjectiveType.EnterLevelArea => facts.LevelAreas.Contains(o.Sno),
        ObjectiveType.InteractWithActor => facts.Interacted.Contains(o.Sno),
        _ => true,
    };
}
