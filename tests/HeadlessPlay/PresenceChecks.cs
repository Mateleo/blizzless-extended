using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace HeadlessPlay;

/// <summary>
/// A 2.8.0 client sets its adventure-mode rich presence (in town, adventure, rift) only when it gets a trickle
/// about its own player with type 1 and a level area (#107). The server sent trickles only on actor reveal,
/// with neither. The server sends it when the player joins, after the client has been told it is in Adventure
/// Mode: a party member who joins and stands still used to stay "In Menus" (#169). So no bot moves here.
/// </summary>
internal static class PresenceChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = true;
        foreach (var bot in s.Bots) // the party leader, then the member who joins the running game
        {
            var player = bot.Player;
            bool Own(TrickleMessage m) => m.PlayerIndex == player.PlayerIndex && m.TrickleInfoType == 1;
            var own = bot.Client.WaitFor<TrickleMessage>(Own, TimeSpan.FromSeconds(15));
            if (!Scenarios.Expect(own != null,
                    $"{bot.Name} gets a type 1 trickle about its own player (index {player.PlayerIndex}) without moving"))
            {
                ok = false;
                continue;
            }

            ok &= Scenarios.Expect(own.LevelAreaSNO > 0 && own.ActorId == player.DynamicID(player),
                $"the trickle carries {bot.Name}'s actor and level area ({own.LevelAreaSNO})");
            ok &= Scenarios.Expect(bot.Client.Inbox.TakeWhile(m => !ReferenceEquals(m, own)).Any(m => m is ActTransitionMessage),
                $"{bot.Name}'s trickle follows the Adventure Mode transition");
        }

        return ok;
    }
}
