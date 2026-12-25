using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

// What the client is told about a scripted animation (#368): it returns to the idle only after a stated length, and it takes
// an idle as a tag of the actor's anim set, not as an animation.
internal static class AnimationChecks
{
    const int UntilReplaced = -2, CowerTag = 86016;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: 72095, step: 7, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var world = bot.Player.World;
        Actor king, cain, ram, stone, bridge;
        lock (s.Game.UpdateLock)
        {
            var at = bot.Player.Position;
            king = world.SpawnMonster(ActorSno._skeletonking_ghost, new Vector3D(at.X + 6f, at.Y, at.Z));
            cain = world.SpawnMonster(ActorSno._cain_intro, new Vector3D(at.X - 6f, at.Y, at.Z));
            ram = world.SpawnMonster(ActorSno._x1_pand_batteringram_background, at);
            stone = world.SpawnMonster(ActorSno._x1_openworld_lootrunobelisk_b, at);
            bridge = world.SpawnMonster(ActorSno._test_cainintro_greybox_bridge_trout_tempworking, at);
            foreach (var actor in new[] { king, cain, ram, stone, bridge })
                if (!actor.IsRevealedToPlayer(bot.Player)) actor.Reveal(bot.Player);
        }

        int? Plays(Actor actor, AnimationSno animation)
        {
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) actor.PlayActionAnimation(animation);
            PlayAnimationMessageSpec Heard() => bot.Client.MessagesAfter(mark).OfType<PlayAnimationMessage>()
                .SelectMany(m => m.tAnim).FirstOrDefault(a => a.AnimationSNO == (int)animation);
            s.WaitUntil(() => Heard() != null, TimeSpan.FromSeconds(3));
            return Heard()?.Duration;
        }

        int? Idle(Actor actor, Action change)
        {
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) change();
            SetIdleAnimationMessage Heard() => actor.TryGetDynamicID(bot.Player, out var id)
                ? bot.Client.MessagesAfter(mark).OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id) : null;
            s.WaitUntil(() => Heard() != null, TimeSpan.FromSeconds(3));
            return Heard()?.AnimationSNO;
        }

        var summon = Plays(king, AnimationSno.skeletonking_ghost_summon_short_01);
        var ok = Scenarios.Expect(summon is > 160 and < 180, $"King Leoric's summoning ends after its 170 ticks, and he hovers again ({summon})");
        var parry = Plays(cain, AnimationSno.cain_emote_cower_parry_01);
        ok &= Scenarios.Expect(parry is > 20 and < 45, $"Cain's parry ends after its 32 ticks ({parry})");
        var cower = Plays(cain, AnimationSno.cain_emote_cower_01);
        ok &= Scenarios.Expect(cower == UntilReplaced, $"a looping animation goes on until another one ({cower})");

        var idle = Idle(cain, () => cain.SetIdleAnimation(AnimationSno.cain_emote_cower_01));
        ok &= Scenarios.Expect(idle == CowerTag, $"a scripted idle is sent as its tag, {CowerTag} ({idle})");
        idle = Idle(cain, () =>
        {
            cain.Unreveal(bot.Player);
            cain.Reveal(bot.Player);
        });
        ok &= Scenarios.Expect(idle == CowerTag, $"and again to a hero who comes back ({idle})");

        // The scripts that name an animation for scenery: the ledge of Cain's rescue, Act V's battering ram, the rift stone.
        foreach (var (actor, pose) in new[]
        {
            (bridge, AnimationSno.trdun_cath_cain_intro_bridge_end),
            (ram, AnimationSno.x1_pand_batteringram_background_move_in_and_out_hit_03_dead),
            (stone, AnimationSno.openworld_lootrunobelisk_b_idle),
        })
        {
            var tag = Idle(actor, () => actor.SetIdleAnimation(pose));
            ok &= Scenarios.Expect(tag is { } sent && actor.AnimationSet.Animations.TryGetValue(sent, out var played) && played == pose,
                $"{pose} is sent as a tag of {actor.SNO} ({tag})");
        }
        return ok;
    }
}
