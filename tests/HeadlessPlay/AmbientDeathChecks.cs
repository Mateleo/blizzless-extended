using System.Reflection;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

// Ambient actors with one scripted end: crows that fly off for good, masonry that falls and leaves its wreck (#367), and the
// dying guard of Cathedral Level 1 (#363).
internal static class AmbientDeathChecks
{
    // Tags of the animation set: the client ignores an animation's own number as an idle.
    private const int DeadPose = 69712;
    private const int GuardLastWords = 157896;
    private const int CrawlLoop = 90112, CrawlIdle = 90144, CrawlDead = 69952;

    private static readonly ActorSno[] Crows =
    {
        ActorSno._raven_pecking_fliesaway, ActorSno._raven_perched_fliesaway, ActorSno._caout_raven_perched_fliesaway,
        ActorSno._ravenflock_5birds_a_fliesaway, ActorSno._ravenflock_5birds_b_fliesaway, ActorSno._trout_wilderness_sub80_prespawn_ravens
    };

    public static bool Run(Options o) => ProximityGizmos(o) & TriggerDistances(o) & DyingGuard(o);

    static bool ProximityGizmos(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"amb{Guid.NewGuid():N}"), act: 0, quest: 87700, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = player.World;
        var spot = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
        var away = new Vector3D(spot.X + 600f, spot.Y, spot.Z);

        // Every gizmo of the kind in the data, whatever the act.
        var actors = new List<Actor>();
        foreach (var sno in MPQStorage.Data.Assets[SNOGroup.Actor].Values
                     .Where(a => a.Data is ActorData d && d.Type == ActorType.Gizmo && d.TagMap != null && d.TagMap.ContainsKey(ActorKeys.GizmoGroup) &&
                                 d.TagMap[ActorKeys.GizmoGroup] == GizmoGroup.ProximityTriggered)
                     .Select(a => (ActorSno)a.SNOId).Order())
        {
            var actor = ActorFactory.Create(world, sno, new TagMap());
            if (actor == null || actor.GetType().Name != "ProximityTriggeredGizmo") continue;
            actor.AdjustPosition = false;
            actor.EnterWorld(spot);
            actors.Add(actor);
        }
        var ok = Scenarios.Expect(Crows.All(sno => actors.Any(a => a.SNO == sno)), $"{actors.Count} proximity gizmos of all acts stand by the hero, crows among them");

        player.Teleport(away);
        player.Teleport(spot);
        s.WaitUntil(() => actors.All(a => a.TryGetDynamicID(player, out _)), TimeSpan.FromSeconds(5));
        var ids = actors.Where(a => a.TryGetDynamicID(player, out _)).ToDictionary(a => a, a => a.DynamicID(player));
        var mark = bot.Client.MarkInbox();
        for (var i = 0; i < 4; i++)
        {
            bot.MoveTo(new Vector3D(spot.X + i % 2, spot.Y, spot.Z));
            Thread.Sleep(100);
        }

        bool HasPose(Actor a, int tag) => a.AnimationSet != null && a.AnimationSet.Animations.TryGetValue(tag, out var sno) &&
            MPQStorage.Data.Assets[SNOGroup.Anim].ContainsKey((int)sno);
        var triggered = actors.Where(a => ids.ContainsKey(a) && a.ActorData.Sphere.Radius * a.Scale > 2f && a.AnimationSet != null && !Repeats(a)).ToList();
        ok &= Scenarios.Expect(Crows.All(sno => triggered.Any(a => a.SNO == sno)), $"the hero comes close enough to set off {triggered.Count} of them, crows among them");
        var leaving = triggered.Where(a => !HasPose(a, DeadPose)).ToList();
        var staying = triggered.Except(leaving).ToList();

        s.WaitUntil(() => leaving.All(a => a.World == null), TimeSpan.FromSeconds(9));
        var left = leaving.Where(a => a.World != null).Select(a => a.SNO).ToList();
        ok &= Scenarios.Expect(left.Count == 0, $"the {leaving.Count} without a dead pose are gone once their animation ends (still there: {string.Join(", ", left)})");
        var messages = bot.Client.MessagesAfter(mark).ToList();
        foreach (var crow in Crows)
        {
            var actor = actors.First(a => a.SNO == crow);
            if (!ids.TryGetValue(actor, out var id)) continue;
            var flight = messages.OfType<PlayAnimationMessage>().FirstOrDefault(m => m.ActorID == id)?.tAnim[0];
            ok &= Scenarios.Expect(flight?.Duration is >= 130 and <= 175, $"{crow} flies off for the length of its animation ({flight?.Duration} ticks)");
            ok &= Scenarios.Expect(!messages.OfType<SetIdleAnimationMessage>().Any(m => m.ActorID == id), $"{crow} is given no pose to come back to");
        }

        var lost = staying.Where(a => a.World == null).Select(a => a.SNO).ToList();
        ok &= Scenarios.Expect(staying.Count > 40 && lost.Count == 0, $"the {staying.Count} with a dead pose stay as wreckage (gone: {string.Join(", ", lost)})");

        // Wreckage lasts while the client holds the end of the collapse; a hero who comes back is sent it again.
        bool Held(IEnumerable<GameMessage> seen, uint id) => seen.OfType<PlayAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.tAnim[0].Duration == -2;
        var fallen = staying.Where(a => HasPose(a, AnimationSetKeys.DeathDefault.ID)).ToList();
        var brief = fallen.Where(a => !Held(messages, ids[a])).Select(a => a.SNO).ToList();
        ok &= Scenarios.Expect(fallen.Count > 40 && brief.Count == 0, $"the collapse of {fallen.Count} is held at its end (not held: {string.Join(", ", brief)})");
        player.Teleport(away);
        s.WaitUntil(() => fallen.All(a => !a.TryGetDynamicID(player, out _)), TimeSpan.FromSeconds(5));
        mark = bot.Client.MarkInbox();
        player.Teleport(spot);
        s.WaitUntil(() => fallen.All(a => a.TryGetDynamicID(player, out _)), TimeSpan.FromSeconds(5));
        Thread.Sleep(500);
        messages = bot.Client.MessagesAfter(mark).ToList();
        var whole = fallen.Where(a => !a.TryGetDynamicID(player, out var id) || !Held(messages, id)).Select(a => a.SNO).ToList();
        ok &= Scenarios.Expect(whole.Count == 0, $"they lie in ruins for a hero who comes back (whole: {string.Join(", ", whole)})");
        return ok;
    }

    static float ActorTag(Actor a, TagKeyFloat key) => a.ActorData.TagMap.ContainsKey(key) ? a.ActorData.TagMap[key] : 0f;
    static int ActorTag(Actor a, TagKeyInt key) => a.ActorData.TagMap.ContainsKey(key) ? a.ActorData.TagMap[key] : -1;
    static bool Repeats(Actor a) => ActorTag(a, ActorKeys.TriggerOneShot) == 0 && ActorTag(a, ActorKeys.TriggerCooldown) > 0;

    // Each goes off at its type's distance (65817), or its marker's own (528384), and not before.
    static bool TriggerDistances(Options o)
    {
        const float markerDistance = 22f;
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"trg{Guid.NewGuid():N}"), act: 0, quest: 87700, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = player.World;
        var spot = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);

        var expected = new Dictionary<Actor, float>();
        foreach (var sno in MPQStorage.Data.Assets[SNOGroup.Actor].Values
                     .Where(a => a.Data is ActorData d && d.Type == ActorType.Gizmo && d.TagMap != null && d.TagMap.ContainsKey(ActorKeys.GizmoGroup) &&
                                 d.TagMap[ActorKeys.GizmoGroup] == GizmoGroup.ProximityTriggered)
                     .Select(a => (ActorSno)a.SNOId).Order())
            foreach (var tagged in new[] { false, true })
            {
                var tags = new TagMap();
                if (tagged) tags.Add(MarkerKeys.TriggerDistance, new TagMapEntry(1, MarkerKeys.TriggerDistance.ID, BitConverter.SingleToInt32Bits(markerDistance), null));
                var actor = ActorFactory.Create(world, sno, tags);
                if (actor == null || actor.GetType().Name != "ProximityTriggeredGizmo" || actor.AnimationSet == null ||
                    ActorTag(actor, ActorKeys.TriggerShape) == 1 || ActorTag(actor, ActorKeys.TriggerDistance) <= 0f) continue;
                var distance = tagged ? markerDistance : ActorTag(actor, ActorKeys.TriggerDistance);
                if (distance > 75f || !actor.AnimationSet.Animations.ContainsKey(AnimationSetKeys.DeathDefault.ID)) continue;
                actor.AdjustPosition = false;
                actor.EnterWorld(new Vector3D(spot.X + distance + 4f, spot.Y, spot.Z));
                expected.Add(actor, distance);
            }
        var repeating = expected.Keys.Where(Repeats).ToList();
        var ok = Scenarios.Expect(expected.Count > 120 && repeating.Count == 8,
            $"{expected.Count} proximity gizmos stand 4 yards out of their own reach, {repeating.Count} that repeat among them");
        var away = new Vector3D(spot.X + 600f, spot.Y, spot.Z);
        player.Teleport(away);
        player.Teleport(spot);
        s.WaitUntil(() => expected.Keys.All(a => a.TryGetDynamicID(player, out _)), TimeSpan.FromSeconds(5));
        var ids = expected.Keys.ToDictionary(a => a, a => a.DynamicID(player));

        HashSet<Actor> GoneOff(GameMessage since)
        {
            var played = bot.Client.MessagesAfter(since).OfType<PlayAnimationMessage>().Select(m => m.ActorID).ToHashSet();
            return expected.Keys.Where(a => played.Contains(ids[a])).ToHashSet();
        }

        var mark = bot.Client.MarkInbox();
        Step(-1f);
        Step(1f);
        var early = GoneOff(mark).Select(a => a.SNO).ToList();
        ok &= Scenarios.Expect(early.Count == 0, $"none goes off before that (early: {string.Join(", ", early)})");
        Step(6f);
        s.WaitUntil(() => GoneOff(mark).Count == expected.Count, TimeSpan.FromSeconds(3));
        var late = expected.Keys.Except(GoneOff(mark)).Select(a => $"{a.SNO} at {expected[a]}").ToList();
        ok &= Scenarios.Expect(late.Count == 0, $"all go off within it (silent: {string.Join(", ", late)})");

        // The rocks of Stinging Winds and the bug nests of Pandemonium come again once their cooldown is over.
        Thread.Sleep(500);
        mark = bot.Client.MarkInbox();
        Step(5f);
        Step(6f);
        ok &= Scenarios.Expect(GoneOff(mark).Count == 0, "none goes off twice in a row");
        foreach (var (actor, field) in repeating.Select(a => (a, a.GetType().GetField("_readyAtTick", BindingFlags.NonPublic | BindingFlags.Instance))))
        {
            var left = ((int)field.GetValue(actor) - s.Game.TickCounter) / 60f;
            var cooldown = ActorTag(actor, ActorKeys.TriggerCooldown);
            ok &= Scenarios.Expect(left > cooldown - 10f && left <= cooldown, $"{actor.SNO} is ready again {cooldown} s later ({left:0} s left)");
            field.SetValue(actor, 0);
        }
        Step(5f);
        Step(6f);
        ok &= Scenarios.Expect(repeating.All(a => a.World != null) && GoneOff(mark).SetEquals(repeating), $"then those {repeating.Count} go off again, and only those");
        return ok;

        void Step(float x)
        {
            bot.MoveTo(new Vector3D(spot.X + x, spot.Y, spot.Z));
            s.WaitUntil(() => MathF.Abs(player.Position.X - spot.X - x) < 0.1f, TimeSpan.FromSeconds(2));
            Thread.Sleep(200);
        }
    }

    static bool DyingGuard(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"grd{Guid.NewGuid():N}"), act: 0, quest: 72095, step: 11, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var level = player.World.Game.GetWorld(WorldSno.a1trdun_level01);
        // He is put there as the first hero walks in the level.
        var arrival = level.StartingPoints.First().Position;
        var entered = bot.Client.MarkInbox();
        player.ChangeWorld(level, arrival);
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld, TimeSpan.FromSeconds(10));
        bot.MoveTo(new Vector3D(arrival.X + 1f, arrival.Y, arrival.Z));
        s.WaitUntil(() => level.GetActorBySNO(ActorSno._tristramguard_c_unarmed) != null, TimeSpan.FromSeconds(10));
        var guard = level.GetActorBySNO(ActorSno._tristramguard_c_unarmed);
        if (!Scenarios.Expect(guard != null, "a dying guard lies on Cathedral Level 1")) return false;

        var beside = new Vector3D(guard.Position.X + 6f, guard.Position.Y, guard.Position.Z);
        player.Teleport(beside);
        s.WaitUntil(() => guard.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10));
        foreach (var monster in level.Actors.Values.OfType<Monster>().Where(m => m.Position.DistanceSquared(ref beside) < 150f * 150f).ToList()) monster.Destroy();
        foreach (var item in level.Actors.Values.OfType<Item>().ToList()) item.Destroy();
        guard.TryGetDynamicID(player, out var id);
        int? alive = null;
        s.WaitUntil(() => (alive = bot.Client.MessagesAfter(entered).OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.AnimationSNO) == CrawlIdle, TimeSpan.FromSeconds(5));
        var ok = Scenarios.Expect(alive == CrawlIdle, $"he lies still before he speaks (pose {alive})");

        IEnumerable<GameMessage> Seen(GameMessage since) => bot.Client.MessagesAfter(since);
        int Spoken(GameMessage since) => Seen(since).OfType<PlayConvLineMessage>().Count(m => m.PlayLineParams.SNOConversation == GuardLastWords);
        PlayAnimationMessage Collapse(GameMessage since) => Seen(since).OfType<PlayAnimationMessage>()
            .FirstOrDefault(m => m.ActorID == id && m.tAnim[0].AnimationSNO == (int)AnimationSno.omninpc_male_hth_crawl_death_01);
        int Gold() => level.Actors.Values.OfType<Item>().Count(item => item.Position.DistanceSquared(ref beside) < 30f * 30f);

        var mark = bot.Client.MarkInbox();
        bot.MoveTo(new Vector3D(beside.X - 1f, beside.Y, beside.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => Spoken(mark) > 0, TimeSpan.FromSeconds(5)), "he says his last words");
        ok &= Scenarios.Expect(Collapse(mark) == null && Gold() == 0, "he lives while he speaks");
        var lay = new Vector3D(guard.Position);
        ok &= Scenarios.Expect(s.WaitUntil(() => Collapse(mark) != null, TimeSpan.FromSeconds(20)), "he collapses once the line is over");
        ok &= Scenarios.Expect(!player.Conversations.IsOpen(GuardLastWords), "the line is over by then");
        // Retail: the crawl's own pace (0.018 units a tick) for the 341 ticks of his line.
        var crawl = Seen(mark).OfType<ACDTranslateNormalMessage>().Where(m => m.ActorId == id).ToList();
        var crawled = MovementHelpers.GetDistance(lay, guard.Position);
        ok &= Scenarios.Expect(crawl.Count > 0 && crawl.All(m => m.AnimationTag == CrawlLoop && m.MovementSpeed is > 0.015f and < 0.025f) && crawled is > 1.5f and < 9f,
            $"he crawls along the floor while he speaks ({crawled:0.0} units in {crawl.Count} walks at {crawl.FirstOrDefault()?.MovementSpeed:0.000})");
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(guard.Position, player.Position) < MovementHelpers.GetDistance(lay, player.Position), "towards the hero");
        var fell = new Vector3D(guard.Position);
        ok &= Scenarios.Expect(Collapse(mark)?.tAnim[0].Duration is >= 225 and <= 240, $"the collapse has its length ({Collapse(mark)?.tAnim[0].Duration} ticks)");
        ok &= Scenarios.Expect(Gold() == 0, "nothing drops before he lies still");
        ok &= Scenarios.Expect(s.WaitUntil(() => Gold() == 1, TimeSpan.FromSeconds(8)), $"his gold drops ({Gold()})");
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(fell, guard.Position) < 0.1f, "he stays where he fell");

        // By way of town: the level's layout is random, so no place in it is sure to be out of his sight.
        var town = level.Game.GetWorld(WorldSno.trout_town);
        player.ChangeWorld(town, town.StartingPoints.First().Position);
        bot.CompleteLoad();
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.InWorld && !guard.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10)), "the hero leaves him");
        mark = bot.Client.MarkInbox();
        player.ChangeWorld(level, beside);
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld && guard.TryGetDynamicID(player, out id), TimeSpan.FromSeconds(10));
        for (var i = 0; i < 4; i++)
        {
            bot.MoveTo(new Vector3D(beside.X - i % 2, beside.Y, beside.Z));
            Thread.Sleep(500);
        }
        var pose = Seen(mark).OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.AnimationSNO;
        ok &= Scenarios.Expect(pose == CrawlDead, $"a hero who comes back finds him dead (pose {pose})");
        ok &= Scenarios.Expect(!Seen(mark).OfType<PlayAnimationMessage>().Any(m => m.ActorID == id) && Spoken(mark) == 0 && Gold() <= 1,
            "he neither crawls, speaks nor drops gold again");
        return ok;
    }
}
