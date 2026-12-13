using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("levelup", "Levels your character.\nOptionally specify the number of levels: !levelup [count]",
    Account.UserLevels.GM, inGameOnly: true)]
public class LevelUpCommand : CommandGroup
{
    [DefaultCommand(inGameOnly: true)]
    public string LevelUp(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient == null)
            return "You cannot invoke this command from console.";

        if (invokerClient.InGameClient == null)
            return "You can only invoke this command while in-game.";

        var player = invokerClient.InGameClient.Player;
        var amount = 1;

        if (@params != null)
            if (!int.TryParse(@params[0], out amount) || amount < 1)
                return "Invalid amount of levels.";

        for (var i = 0; i < amount && player.ExperienceNext > 0; i++)
            player.UpdateExp(player.ExperienceNext);

        player.Toon.GameAccount.NotifyUpdate();
        return player.Level >= 70 ? $"New paragon level: {player.ParagonLevel}" : $"New level: {player.Toon.Level}";
    }
}