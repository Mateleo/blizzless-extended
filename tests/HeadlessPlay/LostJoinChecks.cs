using DiIiS_NA.GameServer.ClientSystem;

namespace HeadlessPlay;

internal static class LostJoinChecks
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2));
        s.Join(s.Bot0, Timeout);
        var bot = s.Bots[1];
        GameClient client = null;
        // Enter() adds the player to the game under this lock, so holding it keeps the join half done.
        lock (s.Game.Players)
        {
            bot.Join(o.Port);
            if (!Scenarios.Expect(s.WaitUntil(() => (client = bot.Bnet.InGameClient) is { Player: not null }, Timeout), "the server has begun the join")) return false;
            bot.Client.Close();
            if (!Scenarios.Expect(s.WaitUntil(() => !client.Connection.IsOpen(), Timeout), "the server notices the lost connection before the join goes on")) return false;
            // The removal may finish now or wait for the join; either way the hero must not stay.
            s.WaitUntil(() => client.Connection.Socket == null, TimeSpan.FromSeconds(1));
        }
        lock (s.Game.Players) { }
        var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.Players.Count == 1 && s.Game.Worlds.All(w => !w.Players.Values.Contains(client.Player)), TimeSpan.FromSeconds(5)),
            $"a hero whose connection was lost while joining is not left in the game ({s.Game.Players.Count} players)");
        s.Join(bot, Timeout);
        ok &= Scenarios.Expect(s.Game.Players.Count == 2 && bot.Player.PlayerIndex == 1, $"and can join again, in the same place ({s.Game.Players.Count} players, index {bot.Player.PlayerIndex})");
        return ok;
    }
}
