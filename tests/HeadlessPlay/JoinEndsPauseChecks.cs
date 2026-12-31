using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;

namespace HeadlessPlay;

// A pause belongs to a hero who is alone. Whoever joins ends it for good, and the hero who paused is told.
internal static class JoinEndsPauseChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);

    public static bool Run(Options o) => SecondHero(o, true) & SecondHero(o, false) & SameHeroAgain(o, true) & SameHeroAgain(o, false);

    static GameMessage Request(bool hard, bool on) => hard
        ? new PauseGameMessage { Id = (int)Opcodes.PauseGameMessage, Field0 = on }
        : new BoolDataMessage(Opcodes.RequestSoftPauseStateChangeMessage) { Field0 = on };

    static bool Answered(Bot bot, GameMessage mark, bool hard, bool on) => bot.Client.MessagesAfter(mark).Any(m => hard
        ? m is FreezeGameMessage f && f.Field0 == on
        : m is BoolDataMessage { Id: (int)Opcodes.SoftPauseStateMessage } b && b.Field0 == on);

    // Queued actions only run in an update of the game.
    static bool Runs(Session s)
    {
        var updated = false;
        s.Game.EnqueueTickAction(() => updated = true);
        return s.WaitUntil(() => updated, Wait) && !s.Game.Paused && !s.Game.SoftPaused;
    }

    static bool CanMove(Bot bot) => bot.Player is { } p && !p.Attributes[GameAttributes.Disabled] && !p.Attributes[GameAttributes.Immobolize];

    static bool Pause(Session s, bool hard, string what)
    {
        var mark = s.Bot0.Client.MarkInbox();
        s.Bot0.Client.Send(Request(hard, true));
        return Scenarios.Expect(s.WaitUntil(() => (hard ? s.Game.Paused : s.Game.SoftPaused) && Answered(s.Bot0, mark, hard, true), Wait),
            $"{what}: a hero alone stops the game");
    }

    static bool SecondHero(Options o, bool hard)
    {
        var what = hard ? "pause" : "open menu";
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"joinp{Guid.NewGuid():N}"), act: 3000);
        var (first, second) = (s.Bots[0], s.Bots[1]);
        s.Join(first, TimeSpan.FromSeconds(90));
        var ok = Pause(s, hard, what);

        var mark = first.Client.MarkInbox();
        s.Join(second, TimeSpan.FromSeconds(30));
        ok &= Scenarios.Expect(Runs(s), $"{what}: the game runs once a second hero is in it");
        ok &= Scenarios.Expect(s.WaitUntil(() => Answered(first, mark, hard, false) && CanMove(first), Wait), $"{what}: the first hero is told to go on, and can move");

        mark = first.Client.MarkInbox();
        first.Client.Send(Request(hard, false));
        ok &= Scenarios.Expect(s.WaitUntil(() => Answered(first, mark, hard, false), Wait), $"{what}: the first hero's wish to resume is answered");
        mark = first.Client.MarkInbox();
        first.Client.Send(Request(hard, true));
        ok &= Scenarios.Expect(Runs(s) && !Answered(first, mark, hard, true), $"{what}: nobody stops the game of two");

        second.Leave();
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.Players.Count == 1, TimeSpan.FromSeconds(10)) && Runs(s) && CanMove(first), $"{what}: the game still runs after the second hero left");
        ok &= Pause(s, hard, $"{what}, alone again");
        first.Client.Send(Request(hard, false));
        return ok & Scenarios.Expect(Runs(s), $"{what}, alone again: and sets it going");
    }

    // The link is lost without a word, and the hero joins the same game over a new one.
    static bool SameHeroAgain(Options o, bool hard)
    {
        var what = hard ? "back in the paused game" : "back in the game with the open menu";
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"backp{Guid.NewGuid():N}"), act: 3000);
        var hero = s.Bot0;
        s.Join(hero, TimeSpan.FromSeconds(90));
        var ok = Pause(s, hard, what);
        var (before, lost) = (hero.Player, hero.Client);
        hero.Join(o.Port);
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.Players.Values.Any(p => p != before && p.World != null), TimeSpan.FromSeconds(30)), $"{what}: the hero joined again");
        lock (s.Game.Players) { } // the join holds it until the hero may finish loading
        hero.CompleteLoad();
        Thread.Sleep(500);
        lost.Close();
        ok &= Scenarios.Expect(s.WaitUntil(() => !s.Game.Players.Values.Contains(before), TimeSpan.FromSeconds(10)) && Runs(s), $"{what}: the game runs after the old link is gone");
        ok &= Scenarios.Expect(s.WaitUntil(() => CanMove(hero), Wait), $"{what}: the hero can move");
        ok &= Pause(s, hard, $"{what}, once more");
        hero.Client.Send(Request(hard, false));
        return ok & Scenarios.Expect(Runs(s), $"{what}, once more: and sets it going");
    }
}
