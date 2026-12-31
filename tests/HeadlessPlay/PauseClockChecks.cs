using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Tick;

namespace HeadlessPlay;

// While a lone player pauses the game or has a menu open, the game's clock stands still, as the client's own does.
internal static class PauseClockChecks
{
    const int ColdPower = 79528, RiftTalk = 330142;
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    public static bool Run(Options o) => Alone(o) & Joined(o) & Lost(o);

    static GameMessage Request(bool hard, bool on) => hard
        ? new PauseGameMessage { Id = (int)Opcodes.PauseGameMessage, Field0 = on }
        : new BoolDataMessage(Opcodes.RequestSoftPauseStateChangeMessage) { Field0 = on };

    static bool Stopped(Game game, bool hard) => hard ? game.Paused : game.SoftPaused;

    static bool Alone(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"pclk{Guid.NewGuid():N}"), act: 3000, level: 70);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return Pause(s, false) & Pause(s, true);
    }

    static bool Pause(Session s, bool hard)
    {
        const int Seconds = 5;
        var (bot, game, name) = (s.Bot0, s.Game, hard ? "pause" : "open menu");
        var player = bot.Player;
        SecondsTickTimer rift;
        var revived = false;
        lock (game.UpdateLock)
        {
            rift = game.TiredRiftTimer = new SecondsTickTimer(game, 900);
            player.World.BuffManager.AddBuff(player, player, new CooldownBuff(ColdPower, 30f));
            player.World.BuffManager.AddBuff(player, player, new MovementBuff(0.1f, new SecondsTickTimer(game, 4f)));
            player.Conversations.StartConversation(RiftTalk);
            player.AddTimedAction(3f, _ => revived = true);
        }
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(Request(hard, true));
        var ok = Scenarios.Expect(s.WaitUntil(() => Stopped(game, hard), Wait), $"{name}: the game stands still");
        Thread.Sleep(200);
        var (tick, idle) = (game.TickCounter, bot.Client.MarkInbox());
        Thread.Sleep(Seconds * 1000);
        var passed = (game.TickCounter - tick) / 60f;
        ok &= Scenarios.Expect(!bot.Client.MessagesAfter(idle).Any(m => m is GameTickMessage), $"{name}: the client is sent no ticks");
        var early = revived;
        bot.Client.Send(Request(hard, false));
        ok &= Scenarios.Expect(s.WaitUntil(() => !Stopped(game, hard) && game.TickCounter > tick, Wait), $"{name}: the game goes on");
        Thread.Sleep(300);
        lock (game.UpdateLock)
        {
            var on = (game.TickCounter - tick) / 60f;
            var cooling = Math.Max(0, player.Attributes[GameAttributes.Power_Cooldown, ColdPower] - game.TickCounter) / 60f;
            var left = (rift.TimeoutTick - game.TickCounter) / 60f;
            var (buff, talking) = (player.World.BuffManager.HasBuff<MovementBuff>(player), player.Conversations.IsOpen(RiftTalk));
            ok &= Scenarios.Expect(buff && talking && passed == 0 && on < 1f && !revived && cooling > 28f && left > 898f,
                $"{name} of {Seconds} s: the clock went on by {passed:0.0} s, a cooldown of 30 s has {cooling:0.0} s left, a rift clock of 900 s {left:0.0} s, " +
                $"a buff of 4 s is {(buff ? "still on" : "gone")}, the conversation is {(talking ? "still open" : "over")}, " +
                $"a revival due in 3 s {(early ? "came during the pause" : revived ? "came at once" : "is still due")}");
            game.TiredRiftTimer = null;
            player.World.BuffManager.RemoveBuffs(player, typeof(CooldownBuff));
            player.World.BuffManager.RemoveBuffs(player, typeof(MovementBuff));
            player.Conversations.Stop(RiftTalk);
        }
        return ok & Scenarios.Expect(s.WaitUntil(() => revived, Wait), $"{name}: what was due comes afterwards");
    }

    // A second hero who joins ends the standstill of an open menu, and the clock goes on from where it stood.
    static bool Joined(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"pjoin{Guid.NewGuid():N}"), act: 3000);
        s.Join(s.Bots[0], TimeSpan.FromSeconds(90));
        s.Bots[0].Client.Send(Request(false, true));
        var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.SoftPaused, Wait), "joining: the game stands still for the first hero");
        s.Join(s.Bots[1], TimeSpan.FromSeconds(30));
        var tick = s.Game.TickCounter;
        var updated = false;
        s.Game.EnqueueTickAction(() => updated = true);
        return ok & Scenarios.Expect(s.WaitUntil(() => updated && s.Game.TickCounter > tick + 30, Wait) && !s.Game.SoftPaused,
            "joining: a second hero sets the game and its clock going again");
    }

    // A connection that breaks during a pause still ends the game.
    static bool Lost(Options o)
    {
        var ok = true;
        foreach (var hard in new[] { false, true })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"plost{Guid.NewGuid():N}"), act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var game = s.Game;
            s.Bot0.Client.Send(Request(hard, true));
            ok &= s.WaitUntil(() => Stopped(game, hard), Wait);
            s.Bot0.Client.Close();
            ok &= Scenarios.Expect(s.WaitUntil(() => !game.Working, TimeSpan.FromSeconds(20)), $"lost: the game ends when its {(hard ? "paused" : "waiting")} hero is cut off");
        }
        return ok;
    }
}
