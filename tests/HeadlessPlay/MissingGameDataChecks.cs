using System.Diagnostics;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class MissingGameDataChecks
{
    // Heroes load their class table from the game data, before the start itself asks whether there is any.
    public static bool Run(DiIiS_NA.LoginServer.AccountsSystem.Account account)
    {
        var hero = new DBToon
        {
            Name = "NoData", Class = ToonClass.Barbarian, Level = 1, CurrentQuestId = 87700, CurrentQuestStepId = -1,
            ParagonBonuses = new ushort[16], Lore = [], Stats = "0;0;0;0;0;0",
            DBGameAccount = GameAccountManager.CreateGameAccount(account).DBGameAccount
        };
        DBSessions.SessionSave(hero);
        try
        {
            var start = new ProcessStartInfo("dotnet", Path.Combine(AppContext.BaseDirectory, "Blizzless.dll")) { RedirectStandardInput = true, RedirectStandardOutput = true };
            start.Environment["DIIIS_STORAGE_GAMEDATAPATH"] = "/no-game-here";
            start.Environment["DIIIS_ANSILOG_ENABLED"] = "false";
            start.Environment["DIIIS_CONSOLELOG_ENABLED"] = "true";
            using var server = Process.Start(start);
            using var stuck = new Timer(_ => { try { server.Kill(); } catch (InvalidOperationException) { } }, null, TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
            // On GitHub the console writes colors, also between the words of an exception.
            var log = Regex.Replace(server.StandardOutput.ReadToEnd(), @"\x1B\[[0-9;]*m", "");
            server.WaitForExit();
            var error = log.Split('\n').FirstOrDefault(l => l.Contains("Exception:"))?.Trim() ?? "no exception";
            return Scenarios.Expect(server.ExitCode != 0 && error.Contains("MPQ archives not found") && !log.Contains("server started"),
                $"a server with heroes and no game data stops because the game data is missing (exit code {server.ExitCode}, {error})");
        }
        finally
        {
            DBSessions.SessionDelete(hero);
        }
    }
}
