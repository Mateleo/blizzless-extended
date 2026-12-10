using DiIiS_NA.Core.MPQ;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("encounter", "Offers a boss encounter to the party, as using its boss portal does.\nUsage: !encounter <snoBossEncounter> (Cain intro 168925, Leoric 159592, Butcher 158915)",
    Account.UserLevels.GM, inGameOnly: true)]
public class EncounterCommand : CommandGroup
{
    [DefaultCommand(inGameOnly: true)]
    public string Offer(string[] @params, BattleClient invokerClient)
    {
        if (@params is not { Length: 1 } || !int.TryParse(@params[0], out var sno) ||
            !MPQStorage.Data.Assets[SNOGroup.BossEncounter].ContainsKey(sno))
            return "Usage: !encounter <snoBossEncounter>";
        var game = invokerClient.InGameClient.Game;
        game.CurrentEncounter.Activated = true;
        game.CurrentEncounter.SnoId = sno;
        game.ResetBossVote();
        foreach (var plr in game.Players.Values)
            plr.InGameClient.SendMessage(new BossEncounterMessage(Opcodes.BossJoinEncounterMessage)
            {
                PlayerIndex = plr.PlayerIndex,
                snoEncounter = sno
            });
        return $"Offered encounter {MPQStorage.Data.Assets[SNOGroup.BossEncounter][sno].Name} [{sno}]";
    }
}
