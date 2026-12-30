using DiIiS_NA.GameServer.GSSystem.GameSystem;

namespace HeadlessPlay;

public static class HeroJoinsTwiceChecks
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // The first link is dead but still open, as after a lost Wi-Fi connection, when the player is back.
    public static bool Run(Options o)
    {
        var ok = true;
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
            game.Join(back, TimeSpan.FromSeconds(60));
            ok &= Scenarios.Expect(s.WaitUntil(() => back.InWorld && back.Player != before, Patience), $"{where}: the new connection plays the hero");

            ok &= Scenarios.Expect(s.WaitUntil(() => GameManager.Games.Values.Sum(g => g.Players.Values.Count(p => p.Toon.PersistentID == hero.Toon.PersistentID)) == 1, Patience),
                $"{where}: the hero plays once");
            ok &= Scenarios.Expect(s.WaitUntil(() => !stale.Connected, Patience), $"{where}: the dead link was closed");
            ok &= Scenarios.Expect(back.Player.ExperienceNext == start - step, $"{where}: the hero is back with the experience of before ({back.Player.ExperienceNext}, {start - step} expected)");

            Gain(back, step);
            stale.Close();
            back.Leave();
            ok &= Scenarios.Expect(s.WaitUntil(() => game.Game.Players.Values.All(p => p.Toon.PersistentID != hero.Toon.PersistentID), Patience), $"{where}: the hero left");
            ok &= Scenarios.Expect(s.WaitUntil(() => hero.Toon.ExperienceNext == start - 2 * step, Patience), $"{where}: both gains are saved ({hero.Toon.ExperienceNext}, {start - 2 * step} expected)");
        }
        return ok;
    }

    static void Gain(Bot bot, long amount)
    {
        lock (bot.Game.UpdateLock) bot.Player.UpdateExp(amount);
    }
}
