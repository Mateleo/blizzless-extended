using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace HeadlessPlay;

/// <summary>
/// A 2.8.0 client sets its adventure-mode rich presence (in town, adventure, rift) only when it gets a trickle
/// about its own player with type 1 and a level area (#107). The server sent trickles only on actor reveal,
/// with neither. The server sends it when the player's movement brings it into a new level area, so the bot
/// takes a step.
/// </summary>
internal static class PresenceChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var at = player.Position;
        s.Bot0.MoveTo(new Vector3D(at.X + 2, at.Y, at.Z));
        var own = s.Bot0.Client.WaitFor<TrickleMessage>(m => m.PlayerIndex == player.PlayerIndex && m.TrickleInfoType == 1,
            TimeSpan.FromSeconds(15));
        var ok = Scenarios.Expect(own != null, $"the bot gets a type 1 trickle about its own player (index {player.PlayerIndex})");
        return ok && Scenarios.Expect(own.LevelAreaSNO > 0 && own.ActorId == player.DynamicID(player),
            $"the trickle carries the bot's actor and level area ({own.LevelAreaSNO})");
    }
}
