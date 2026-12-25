using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

// When campaign waypoints open and light up (#364). Retail: the Old Ruins pad lights as the Wretched Queen dies, and only then
// is New Tristram's usable; the only open waypoint of an act stays dark (New Tristram, Hidden Camp).
public static class WaypointUnlockChecks
{
    const int FallenStar = 87700, Town = 0, OldRuins = 1;

    // quest/step at which each waypoint opens by itself ("Waypoint_*" quest ranges, `d3data dump waypoints`), in the order of the
    // map. A quest alone means its end. Null: only a hero stepping on it opens it.
    static readonly Dictionary<int, string[]> Opens = new()
    {
        [0] = ["87700/-1", "87700/55", "72095", "72061/44", "72061/66", null, "72221/37", "117779/3", "72738/26", "72738/14",
            "73236/69", "72546/29", "72546/34", "72546", "72801/2", "72801/7"],
        [100] = ["80322/-1", "78264/9", "93396/58", "93396/46", "74128/54", "78266/4", "78266/26", "57335/24", "57335", "57337/35"],
        [200] = ["93595/-1", "93684/18", "93697/18", "93697/1", "101756/1", "101750/10", "101758/10", "101758/25", "101758/14",
            "101758/29", "101758/1"],
        [300] = ["112498/-1", "112498/-1", "113910/66", "113910/17", "113910/56", "114795/16", "114901/20", "114901/22"],
        // 257120/108 is part of 73 in our script: the next step is 10.
        [400] = ["251355/7", "284683/57", "284683/55", "285098/6", "257120/106", "257120/10", "257120/10", "257120/110", "273790/11",
            "273790/30", "273408/30", "273408/65"],
    };

    public static bool Run(Options o)
    {
        var ok = NewHero(o);
        ok &= Resumed(o, 50, false);
        ok &= Resumed(o, 55, true);
        foreach (var act in Opens.Keys) ok &= Act(o, act);
        return ok;
    }

    static Session Load(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"wp{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        lock (s.Game.UpdateLock) s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    static Waypoint Pad(Session s, int id) => s.Game.GetWorld(WorldSno.trout_town).GetAllWaypoints().First(w => w.WaypointId == id);

    static void StandBy(Session s, Waypoint pad, float away)
    {
        lock (s.Game.UpdateLock)
            s.Bot0.Player.ArriveAt(pad.World, new Vector3D(pad.Position.X + away, pad.Position.Y, pad.Position.Z));
        s.WaitUntil(() => pad.IsRevealedToPlayer(s.Bot0.Player), TimeSpan.FromSeconds(10));
    }

    static bool Lit(Session s, Waypoint pad) => pad.TryGetDynamicID(s.Bot0.Player, out var id) &&
        s.Bot0.Client.Inbox.OfType<WaypointActivatedMessage>().Any(m => m.WaypointDyID == id);

    // The client's own rule (#332): it targets a waypoint while the saved data holds that one and another.
    static bool Usable(Session s, int id) =>
        s.Bot0.Client.Inbox.OfType<HeroStateMessage>().LastOrDefault()?.State.PlayerSavedData.WaypointFlags is { } flags &&
        (flags & 1 << id) != 0 && (flags & ~(1 << id)) != 0;

    static bool Dark(Session s, Waypoint pad, string when)
    {
        Thread.Sleep(1500);
        return Scenarios.Expect(pad.IsRevealedToPlayer(s.Bot0.Player) && !Lit(s, pad) && !Usable(s, pad.WaypointId),
            $"{when}: waypoint {pad.WaypointId} is dark and can't be used (lit {Lit(s, pad)}, usable {Usable(s, pad.WaypointId)})");
    }

    static bool NewHero(Options o)
    {
        using var s = Load(o, 0, FallenStar, -1);
        var ok = true;
        void To(int step) { lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(FallenStar, step); }
        To(42);
        StandBy(s, Pad(s, Town), 25f);
        ok &= Dark(s, Pad(s, Town), "new hero, 87700/42");
        To(50);
        StandBy(s, Pad(s, Town), 1f);
        s.Bot0.MoveTo(new Vector3D(Pad(s, Town).Position));
        ok &= Dark(s, Pad(s, Town), "new hero standing on it, 87700/50");
        To(27);
        StandBy(s, Pad(s, OldRuins), 25f);
        ok &= Dark(s, Pad(s, OldRuins), "new hero, 87700/27");
        To(55);
        ok &= Scenarios.Expect(s.WaitUntil(() => Lit(s, Pad(s, OldRuins)) && Usable(s, OldRuins) && Usable(s, Town), TimeSpan.FromSeconds(5)),
            "87700/55: the Wretched Queen's death lights the Old Ruins waypoint, and New Tristram can be travelled to");
        ok &= Scenarios.Expect(!s.Bot0.Client.Inbox.OfType<WaypointActivatedMessage>().Any(m => m.Announce), "no \"found waypoint\" line");
        StandBy(s, Pad(s, Town), 25f);
        return ok & Scenarios.Expect(s.WaitUntil(() => Lit(s, Pad(s, Town)), TimeSpan.FromSeconds(5)), "87700/55: New Tristram's waypoint is lit");
    }

    static bool Resumed(Options o, int step, bool open)
    {
        using var s = Load(o, 0, FallenStar, step);
        StandBy(s, Pad(s, Town), 25f);
        return open
            ? Scenarios.Expect(s.WaitUntil(() => Lit(s, Pad(s, Town)) && Usable(s, Town), TimeSpan.FromSeconds(5)), $"resumed at 87700/{step}: New Tristram's waypoint is lit and usable")
            : Dark(s, Pad(s, Town), $"resumed at 87700/{step}");
    }

    static bool Act(Options o, int act)
    {
        var expected = Opens[act];
        using var s = Load(o, act, int.Parse(expected[0].Split('/')[0]), -1);
        var game = s.Game;
        // What each waypoint opened on: a step, or the end of the quest left on the way there.
        var opened = new Dictionary<int, string[]>();
        lock (game.UpdateLock)
        {
            var before = $"{game.CurrentQuest}/-1";
            for (var i = 0; i < 300; i++)
            {
                foreach (var id in game.OpenedWaypoints.Where(id => !opened.ContainsKey(id)))
                    opened[id] = [$"{game.CurrentQuest}/{game.CurrentStep}", before];
                if (game.QuestManager.Quests[game.CurrentQuest] is { Completed: true, NextQuest: -1 }) break;
                var quest = game.CurrentQuest;
                game.QuestManager.Advance();
                before = game.CurrentQuest != quest ? $"{quest}" : "";
            }
        }
        bool Right(int id) => expected[id] == null ? !opened.ContainsKey(id) : opened.TryGetValue(id, out var at) && at.Contains(expected[id]);
        var wrong = Enumerable.Range(0, expected.Length).Where(id => !Right(id))
            .Select(id => $"{id} at {(opened.TryGetValue(id, out var at) ? at[0] : "never")}, retail {expected[id] ?? "never"}").ToList();
        return Scenarios.Expect(wrong.Count == 0 && opened.Keys.All(id => id < expected.Length),
            $"act {act}: {expected.Length} waypoints open at retail's quest steps{(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}");
    }
}
