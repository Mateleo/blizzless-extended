using System.Diagnostics;
using System.Runtime.CompilerServices;
using DiIiS_NA.GameServer.ClientSystem.Base;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.LoginServer.GamesSystem;

namespace HeadlessPlay;

public static class HeroJoinsTwiceChecks
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // The first link is dead but still open, as after a lost Wi-Fi connection, when the player is back.
    public static bool Run(Options o)
    {
        var ok = Alone(o) & RefusedJoin(o) & FailedJoin(o) & DeadLink(o);
        foreach (var sameGame in new[] { true, false })
        {
            var where = sameGame ? "same game" : "new game";
            using var s = new Session(o, HostSetup.EnsureToons(o, 2));
            s.JoinAll(TimeSpan.FromSeconds(60));
            var hero = s.Bots[1];
            var start = hero.Toon.ExperienceNext;
            var step = start / 10;
            Gain(hero, step);
            var stale = hero.Client;
            var before = hero.Player;

            using var other = sameGame ? null : new Session(o, new[] { hero.Toon });
            var game = other ?? s;
            var back = other?.Bot0 ?? hero;
            // As the battle.net side does before the client opens the game's socket.
            var listed = (GameDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(GameDescriptor));
            listed.DynamicId = (ulong)game.Game.GameId;
            var account = hero.Toon.GameAccount;
            account.EnterGameSession(listed);
            game.Join(back, TimeSpan.FromSeconds(60));
            ok &= Scenarios.Expect(s.WaitUntil(() => back.InWorld && back.Player != before, Patience), $"{where}: the new connection plays the hero");

            ok &= Scenarios.Expect(s.WaitUntil(() => GameManager.Games.Values.Sum(g => g.Players.Values.Count(p => p.Toon.PersistentID == hero.Toon.PersistentID)) == 1, Patience),
                $"{where}: the hero plays once");
            ok &= Scenarios.Expect(s.WaitUntil(() => !stale.Connected, Patience), $"{where}: the dead link was closed");
            ok &= Scenarios.Expect(back.Player.ExperienceNext == start - step, $"{where}: the hero is back with the experience of before ({back.Player.ExperienceNext}, {start - step} expected)");

            Thread.Sleep(300);
            ok &= Scenarios.Expect(account.CurrentGameSession == listed && account.ScreenStatus.Screen == 0,
                $"{where}: friends see the hero in the game (session {account.CurrentGameSession?.DynamicId.ToString() ?? "none"}, screen {account.ScreenStatus.Screen})");

            Gain(back, step);
            stale.Close();
            back.Leave();
            ok &= Scenarios.Expect(s.WaitUntil(() => game.Game.Players.Values.All(p => p.Toon.PersistentID != hero.Toon.PersistentID), Patience), $"{where}: the hero left");
            ok &= Scenarios.Expect(s.WaitUntil(() => hero.Toon.ExperienceNext == start - 2 * step, Patience), $"{where}: both gains are saved ({hero.Toon.ExperienceNext}, {start - 2 * step} expected)");
            ok &= Scenarios.Expect(account.CurrentGameSession == null && account.ScreenStatus.Screen == 1, $"{where}: after leaving, friends see the hero in the menus");
        }
        return ok;
    }

    // Nobody else keeps the game open while the hero leaves it to join it again. It was paused, too.
    static bool Alone(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"alone{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(60));
        var hero = s.Bot0;
        var before = hero.Player;
        hero.Client.Send(new PauseGameMessage { Id = (int)Opcodes.PauseGameMessage, Field0 = true });
        var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.Paused, Patience), "alone: the hero paused before the link died");

        ok &= HoldJoin(s, () => hero.Join(o.Port), "alone");
        ok &= Scenarios.Expect(s.WaitUntil(() => hero.InWorld && hero.Player != before, Patience), "alone: the new connection plays the hero");
        var tick = s.Game.TickCounter;
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.TickCounter > tick + 60, Patience) && Open(s) && !s.Game.Paused && hero.Client.Connected,
            $"alone: the game goes on (open {Open(s)}, paused {s.Game.Paused}, connected {hero.Client.Connected})");
        hero.Leave();
        return ok & Scenarios.Expect(s.WaitUntil(() => !Open(s), Patience), "alone: the game closes after the hero left for good");
    }

    // The only player leaves while a softcore hero is still joining the hardcore game, which refuses it.
    static bool RefusedJoin(Options o)
    {
        var hard = HostSetup.EnsureToon(o, 0, "Wizard", $"refuser{Guid.NewGuid():N}", hardcore: true);
        var soft = HostSetup.EnsureToon(o, 1, "Monk", $"refused{Guid.NewGuid():N}");
        using var s = new Session(o, new[] { hard, soft }, act: 0, hardcore: true);
        s.Join(s.Bot0, TimeSpan.FromSeconds(60));
        var ok = HoldJoin(s, () => { s.Bots[1].Join(o.Port); s.WaitUntil(() => s.Bots[1].Bnet.InGameClient != null, Patience); s.Bot0.Leave(); }, "refused join");
        return ok & Scenarios.Expect(s.WaitUntil(() => !Open(s), Patience), "refused join: the empty game closes");
    }

    static bool FailedJoin(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"failed{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(60));
        var ok = HoldJoin(s, () => s.Bot0.Join(o.Port), "failed join", () => { s.Game.CurrentStep = -1; s.Game.QuestsOrder = null; });
        return ok & Scenarios.Expect(s.WaitUntil(() => !Open(s) && !s.Bot0.Client.Connected, Patience), "failed join: the empty game closes");
    }

    // The join waits for the starting world, so the game has no players for many ticks.
    static bool HoldJoin(Session s, Action join, string what, Action meanwhile = null)
    {
        lock (s.Game.StartingWorld)
        {
            join();
            var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.Players.IsEmpty, Patience), $"{what}: the game is empty while the hero joins");
            var tick = s.Game.TickCounter;
            ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.TickCounter > tick + 60, Patience) && Open(s), $"{what}: the game stays open meanwhile");
            meanwhile?.Invoke();
            return ok;
        }
    }

    // Nothing reads on the other side any more, and the server's sender is already waiting for it.
    static bool DeadLink(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"dead{Guid.NewGuid():N}"));
        s.Join(s.Bot0, TimeSpan.FromSeconds(60));
        var hero = s.Bots[1];
        s.Join(hero, TimeSpan.FromSeconds(60), receiveBuffer: 16 * 1024);
        var before = hero.Player;
        var link = (Connection)before.InGameClient.Connection;
        hero.Client.Frozen = true;
        for (var i = 0; i < 4; i++) before.InGameClient.SendBytes(new byte[1 << 20]);
        Thread.Sleep(1000);
        var ok = Scenarios.Expect(link.IsOpen() && link.QueuedBytes > 1 << 20, $"dead link: the sender is waiting for it ({link.QueuedBytes} bytes queued)");
        var watch = Stopwatch.StartNew();
        hero.Join(o.Port);
        ok &= Scenarios.Expect(s.WaitUntil(() => hero.InWorld && hero.Player != before, TimeSpan.FromSeconds(60)) && watch.Elapsed.TotalSeconds < 5,
            $"dead link: the hero is back at once ({watch.Elapsed.TotalSeconds:0.0} s)");
        ok &= Scenarios.Expect(s.WaitUntil(() => link.QueuedBytes == 0 && link.Socket == null, Patience), $"dead link: its queue is given back and its socket closed ({link.QueuedBytes} bytes queued)");
        return ok & Scenarios.Expect(s.Game.Players.Count == 2, $"dead link: the hero plays once ({s.Game.Players.Count} players)");
    }

    static bool Open(Session s) => s.Game.Working && GameManager.Games.ContainsKey(s.Game.GameId);

    static void Gain(Bot bot, long amount)
    {
        lock (bot.Game.UpdateLock) bot.Player.UpdateExp(amount);
    }
}
