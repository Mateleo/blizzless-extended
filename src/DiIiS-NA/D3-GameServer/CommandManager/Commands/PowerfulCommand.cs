using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("powerful", "Makes your character with absurd amount of damage. Useful for testing.",
    Account.UserLevels.Tester, inGameOnly: true)]
public class PowerfulCommand : CommandGroup
{
    [DefaultCommand(inGameOnly: true)]
    public string Powerful(string[] @params, BattleClient invokerClient)
    {
        var player = invokerClient.InGameClient.Player;
        if (player.Attributes.FixedMap.Contains(FixedAttribute.Powerful))
        {
            player.Attributes.FixedMap.Remove(FixedAttribute.Powerful);
            player.Attributes.BroadcastChangedIfRevealed();
            return "You are no longer powerful.";
        }

        // Huge but finite: float.MaxValue overflowed to infinity in the damage scripts, and infinity minus infinity
        // made the hero's damage NaN (the sheet read "NaN" and monsters never died).
        const float huge = 1e12f;
        player.Attributes.FixedMap.Add(FixedAttribute.Powerful, (attributes) =>
        {
            attributes[GameAttributes.Damage_Delta, 0] = huge;
            attributes[GameAttributes.Damage_Min, 0] = huge;
            attributes[GameAttributes.Damage_Weapon_Delta, 0] = huge;
            attributes[GameAttributes.Damage_Weapon_Min, 0] = huge;
        });
        
        player.Attributes.BroadcastChangedIfRevealed();
        return "You are now powerful.";
    }
}