using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using static DiIiS_NA.GameServer.GSSystem.GameSystem.PlaythroughRules;
using ObjectiveType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType;

// Each playthrough detector on the shape of the bug it is for, and on the same scene without the bug.
static class PlaythroughRuleChecks
{
    const string Town = "trout_town";
    static readonly Spot Origin = new(100, 100, 0);
    static readonly Hero Selka = new(1, Town, Origin);

    static Spot At(float dx) => new(100 + dx, 100, 0);
    static ActorView Leah(float x = 10) => new() { Id = 2, Sno = "_leah", World = Town, At = At(x), HeroDistance = x, Escort = true };

    // The same scene sampled every 250 ms for `seconds`; frame(i) builds it.
    static List<Finding> Run(Func<int, Frame> frame, double seconds = 15)
    {
        var rules = new PlaythroughRules();
        var found = new List<Finding>();
        for (var i = 0; i <= seconds * 4; i++)
            found.AddRange(rules.Sample(frame(i) with { Ms = 1000 + i * 250, Quest = 72095, Step = 28 }));
        return found;
    }

    static List<Finding> Still(Frame frame, double seconds = 15) => Run(_ => frame, seconds);

    static Frame Of(params ActorView[] actors) => new() { Heroes = [Selka], Actors = actors };

    static void Only(List<Finding> found, string rule, string sno = null)
    {
        if (found.Count != 1 || found[0].Rule != rule || sno != null && found[0].Sno != sno)
            throw new Exception($"expected one {rule}, got: {string.Join("; ", found)}");
    }

    static void None(List<Finding> found)
    {
        if (found.Count != 0) throw new Exception("expected no finding, got: " + string.Join("; ", found));
    }

    public static void Run(Action<string, Action> check)
    {
        check("playthrough: a step completing without its data condition is found", () =>
        {
            var sets = new[] { new DataObjectiveSet(49, [new(ObjectiveType.HadConversation, 166678)]) };
            var facts = new StepFacts(new HashSet<int>(), new HashSet<int>(), new HashSet<int>(), new HashSet<int>());
            var rules = new PlaythroughRules();
            if (rules.Completed(72095, 28, 49, sets, facts, Selka)?.Rule != "step-without-condition") throw new Exception("not found");
            if (new PlaythroughRules().Completed(72095, 28, 49, sets, facts with { Conversations = new HashSet<int> { 166678 } }, Selka) != null)
                throw new Exception("flagged with its conversation heard");
            var either = new[] { sets[0], new DataObjectiveSet(49, [new(ObjectiveType.EventReceived, -1)]) };
            if (new PlaythroughRules().Completed(72095, 28, 49, either, facts, Selka) != null)
                throw new Exception("flagged although one set cannot be judged");
            var enter = new[] { new DataObjectiveSet(51, [new(ObjectiveType.EnterWorld, 62751)]) };
            if (new PlaythroughRules().Completed(72095, 41, 51, enter, facts with { Worlds = new HashSet<int> { 62751 } }, Selka) != null)
                throw new Exception("flagged with the hero in the world");
        });
        check("playthrough: an NPC that jumps is found, a walking one is not", () =>
        {
            Only(Run(i => Of(Leah(i < 4 ? 10 : 40)), 3), "npc-jump", "_leah");
            None(Run(i => Of(Leah(10 + i * 3)), 5));
            // The hero takes a waypoint and the follower comes along.
            None(Run(i => new Frame { Heroes = [Selka with { At = At(i < 4 ? 0 : 200) }], Actors = [Leah(i < 4 ? 10 : 210)] }, 3));
            // The hero goes through a portal and straight back: the follower is beside the hero again, not where it was left.
            None(Run(i => i == 4 ? new Frame { Heroes = [Selka with { World = "trout_cellar" }], Actors = [Leah() with { World = "trout_cellar" }] }
                : i == 5 ? Of() : Of(Leah(i < 4 ? 10 : 40)), 3)); // shown a moment after the hero
            // The same trip, over between two samples.
            None(Run(i => new Frame { Heroes = [Selka with { Entries = i < 4 ? 1 : 3 }], Actors = [Leah(i < 4 ? 10 : 40)] }, 3));
            // A hero too fast for the follower: 38 units behind in one sample, caught up beyond 40 before the next.
            Frame Running(int hero, float leah) => new() { Heroes = [Selka with { At = At(hero) }], Actors = [Leah(leah) with { HeroDistance = hero - leah }] };
            None(Run(i => i < 4 ? Running(38, 0) : Running(50, 38), 3));
            Only(Run(i => i < 4 ? Running(20, 0) : Running(32, 30), 3), "npc-jump", "_leah");
            // Two distinct QuestRange markers swapping off-screen (Mayor Holus 91615 -> 116077 at 72221/-1) is not a visible jump.
            ActorView Mayor(int i, float dist) => i < 4
                ? new() { Id = 10, Sno = "_tristram_mayor", World = Town, At = At(dist), HeroDistance = dist, Npc = true, QuestRange = 91615 }
                : new() { Id = 11, Sno = "_tristram_mayor", World = Town, At = At(dist + 34), HeroDistance = dist + 34, Npc = true, QuestRange = 116077 };
            None(Run(i => Of(Mayor(i, 77)), 3));
            // The same QuestRange swap in view of the hero, or the same actor jumping off-screen, is still found.
            Only(Run(i => Of(Mayor(i, 20)), 3), "npc-jump", "_tristram_mayor");
            Only(Run(i => Of(new ActorView { Id = 10, Sno = "_tristram_mayor", World = Town, At = At(i < 4 ? 80 : 114), HeroDistance = i < 4 ? 80 : 114, Npc = true, QuestRange = 91615 }), 3), "npc-jump", "_tristram_mayor");
        });
        check("playthrough: an escort inside the hero is found", () =>
        {
            // The follower moves into the standing hero.
            Only(Run(i => Of(Leah(i < 4 ? 4 : 0.2f))), "npc-inside-hero");
            // The hero walks or teleports onto the follower: not its doing.
            None(Run(i => new Frame { Heroes = [Selka with { At = At(i < 4 ? 8 : 4) }], Actors = [Leah(4)] }));
            None(Still(Of(Leah(4))));
        });
        check("playthrough: a walking NPC off the navmesh is found, one placed off it is not", () =>
        {
            Only(Still(Of(Leah() with { OnNavmesh = false })), "npc-off-navmesh");
            None(Still(Of(Leah() with { Escort = false, Npc = true, OnNavmesh = false })));
        });
        check("playthrough: an allowlisted case is dropped, the same elsewhere is not", () =>
        {
            var hidden = Of() with
            {
                Speakers = [new(151123, "_leah", Town, [new(2, Town, At(10), false, true, true, true)])],
            };
            var rules = new PlaythroughRules();
            var found = new List<Finding>();
            for (var i = 0; i <= 40; i++) found.AddRange(rules.Sample(hidden with { Ms = 1000 + i * 250, Quest = 87700, Step = 42 }));
            None(found);
            Only(Still(hidden), "needed-npc", "_leah");
        });
        check("playthrough: an awaited speaker that is hidden is found", () =>
        {
            Frame Speaker(bool shown, bool talks) => new()
            {
                Heroes = [Selka],
                Speakers = [new(166678, "_leah", Town, [new(2, Town, At(5), shown, true, true, talks)])],
            };
            Only(Still(Speaker(false, true)), "needed-npc");
            Only(Still(Speaker(true, false)), "needed-npc");
            None(Still(Speaker(true, true)));
        });
        check("playthrough: a listed NPC nobody can talk to is found", () =>
        {
            var holus = new ActorView { Id = 3, Sno = "_tristram_mayor", World = Town, At = At(20), HeroDistance = 20, Npc = true, ListedForTalk = true };
            Only(Still(Of(holus with { Talks = false })), "npc-not-interactable");
            None(Still(Of(holus)));
        });
        check("playthrough: an objective target without a minimap marker is found", () =>
        {
            Frame Gate(bool marker, bool self = false) => new()
            {
                Heroes = [Selka],
                Objectives = [new(ObjectiveType.EnterTrigger, 1, "_gate", Town, [new(4, "_gate", At(30), self)])],
                Markers = marker ? [new(Town, At(30))] : [],
            };
            Only(Still(Gate(false)), "no-marker", "_gate");
            None(Still(Gate(true)));
            None(Still(Gate(false, self: true)));
        });
        check("playthrough: a usable waypoint never sent as active is found", () =>
        {
            Frame Waypoint(bool sent) => new() { Heroes = [Selka], Waypoints = [new(1, Town, Origin, true, sent)] };
            Only(Still(Waypoint(false)), "waypoint-inactive");
            None(Still(Waypoint(true)));
        });
        check("playthrough: a visible prop never revealed to the hero near it is found", () =>
        {
            var anvil = new ActorView { Id = 5, Sno = "_anvil", World = Town, At = At(12), HeroDistance = 12 };
            Only(Still(Of(anvil with { Revealed = false })), "never-revealed", "_anvil");
            None(Still(Of(anvil)));
            None(Still(Of(anvil with { Revealed = false, HeroDistance = 80 })));
            None(Still(Of(anvil with { Revealed = false, Shown = false })));
        });
        check("playthrough: a projectile that never ends, or is shot at nobody, is found", () =>
        {
            Only(Run(_ => new Frame { Heroes = [Selka], Shots = [new(6, "_arrow", Town, Origin, 1000)] }), "projectile-never-ends", "_arrow");
            None(Run(i => new Frame { Heroes = [Selka], Shots = [new(6, "_arrow", Town, Origin, 1000)] }, 3));
            var rules = new PlaythroughRules();
            Finding Shoot(string source, bool enemy) => rules.Launch(72095, 39, source, 7, Town, At(3), "_arrow", enemy);
            if (Shoot("_archer", false) != null || Shoot("_archer", false) != null) throw new Exception("one stray shot flagged");
            if (Shoot("_archer", false)?.Rule != "attack-without-target") throw new Exception("not found");
            if (Shoot("_archer", false) != null) throw new Exception("reported twice");
            for (var i = 0; i < 5; i++)
                if (Shoot("_archer2", true) != null) throw new Exception("flagged with an enemy");
        });
    }
}
