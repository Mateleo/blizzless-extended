using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

/// <summary>Opens the client's own game reset window, which has no button in the 2.8.0 interface.</summary>
[CommandGroup("openworld", "Adventure Mode: !openworld reset | bounties | rift.\nAsks to start the world over, everyone in town.", Account.UserLevels.User, inGameOnly: true)]
public class OpenWorldCommand : CommandGroup
{
    [Command("reset", "Respawns the world and its bosses.", Account.UserLevels.User, inGameOnly: true)]
    public string Reset(string[] @params, BattleClient invokerClient) => Offer(invokerClient, OpenWorldModes.GameReset);

    [Command("bounties", "Starts over with new bounties.", Account.UserLevels.User, inGameOnly: true)]
    public string Bounties(string[] @params, BattleClient invokerClient) => Offer(invokerClient, OpenWorldModes.Bounty);

    [Command("rift", "Starts over and opens a Nephalem Rift.", Account.UserLevels.User, inGameOnly: true)]
    public string Rift(string[] @params, BattleClient invokerClient) => Offer(invokerClient, OpenWorldModes.NephalemRift);

    private static string Offer(BattleClient client, int mode)
    {
        var player = client.InGameClient.Player;
        return player.World.Game.Modes.Offer(player, mode) ?? "Accept in the window to start over.";
    }
}
