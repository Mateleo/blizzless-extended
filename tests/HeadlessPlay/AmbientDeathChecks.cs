using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;

namespace HeadlessPlay;

// Ambient actors with one scripted end: crows that fly off for good, masonry that falls and leaves its wreck (#367).
internal static class AmbientDeathChecks
{
    private const int DeadPose = 69712;

    private static readonly ActorSno[] Crows =
    {
        ActorSno._raven_pecking_fliesaway, ActorSno._raven_perched_fliesaway, ActorSno._caout_raven_perched_fliesaway,
        ActorSno._ravenflock_5birds_a_fliesaway, ActorSno._ravenflock_5birds_b_fliesaway, ActorSno._trout_wilderness_sub80_prespawn_ravens
    };

    public static bool Run(Options o) => ProximityGizmos(o);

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
}
