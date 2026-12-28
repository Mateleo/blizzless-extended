using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("game", "Game Commands", Account.UserLevels.Admin, inGameOnly: false)]
public class GameCommand : CommandGroup
{
    private static readonly Logger Logger = LogManager.CreateLogger();
    [Command("reload-mods", "Reload all game mods file.", Account.UserLevels.Admin, inGameOnly: false)]
    public void ReloadMods(string[] @params, BattleClient invokerClient)
    {
        var ok = GameModsConfig.ReloadSettings();
        var cfg = GameModsConfig.Instance;
        invokerClient?.SendServerWhisper(ok
            ? $"Game mods reloaded! (Exp={cfg.Rate.Experience}, Gold={cfg.Rate.Gold}, Drop={cfg.Rate.Drop})"
            : "Failed to reload config.mods.json; keeping previous settings. Check server logs.");
    }
}