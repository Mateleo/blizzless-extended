using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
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
    private const int CrawlLoop = 90112, CrawlDead = 69952;

    private static readonly ActorSno[] Crows =
    {
        ActorSno._raven_pecking_fliesaway, ActorSno._raven_perched_fliesaway, ActorSno._caout_raven_perched_fliesaway,
        ActorSno._ravenflock_5birds_a_fliesaway, ActorSno._ravenflock_5birds_b_fliesaway, ActorSno._trout_wilderness_sub80_prespawn_ravens
    };

    public static bool Run(Options o) => ProximityGizmos(o) & DyingGuard(o);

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
        var triggered = actors.Where(a => ids.ContainsKey(a) && a.ActorData.Sphere.Radius * a.Scale > 2f && a.AnimationSet != null).ToList();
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
        return ok;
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
        var alive = bot.Client.MessagesAfter(entered).OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.AnimationSNO;
        var ok = Scenarios.Expect(alive == CrawlLoop, $"he crawls (pose {alive})");

        IEnumerable<GameMessage> Seen(GameMessage since) => bot.Client.MessagesAfter(since);
        int Spoken(GameMessage since) => Seen(since).OfType<PlayConvLineMessage>().Count(m => m.PlayLineParams.SNOConversation == GuardLastWords);
        PlayAnimationMessage Collapse(GameMessage since) => Seen(since).OfType<PlayAnimationMessage>()
            .FirstOrDefault(m => m.ActorID == id && m.tAnim[0].AnimationSNO == (int)AnimationSno.omninpc_male_hth_crawl_death_01);
        int Gold() => level.Actors.Values.OfType<Item>().Count(item => item.Position.DistanceSquared(ref beside) < 30f * 30f);

        var mark = bot.Client.MarkInbox();
        bot.MoveTo(new Vector3D(beside.X - 1f, beside.Y, beside.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => Spoken(mark) > 0, TimeSpan.FromSeconds(5)), "he says his last words");
        ok &= Scenarios.Expect(Collapse(mark) == null && Gold() == 0, "he lives while he speaks");
        ok &= Scenarios.Expect(s.WaitUntil(() => Collapse(mark) != null, TimeSpan.FromSeconds(20)), "he collapses once the line is over");
        ok &= Scenarios.Expect(!player.Conversations.IsOpen(GuardLastWords), "the line is over by then");
        ok &= Scenarios.Expect(Collapse(mark)?.tAnim[0].Duration is >= 225 and <= 240, $"the collapse has its length ({Collapse(mark)?.tAnim[0].Duration} ticks)");
        ok &= Scenarios.Expect(Gold() == 0, "nothing drops before he lies still");
        ok &= Scenarios.Expect(s.WaitUntil(() => Gold() == 1, TimeSpan.FromSeconds(8)), $"his gold drops ({Gold()})");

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
