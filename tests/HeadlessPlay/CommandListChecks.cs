using System.Reflection;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.LoginServer.AccountsSystem;

namespace HeadlessPlay;

internal static class CommandListChecks
{
    // One command per user level, lowest first.
    static readonly (Account.UserLevels Level, string Command)[] Needs =
    {
        (Account.UserLevels.User, "!openworld"), (Account.UserLevels.Tester, "!heal"), (Account.UserLevels.GM, "!achievement"),
        (Account.UserLevels.Admin, "!game"), (Account.UserLevels.Owner, "!drop"),
    };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"cmds{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var client = s.Bot0.Bnet;
        var group = new CommandManager.CommandsCommandGroup();
        group.Register(typeof(CommandManager.CommandsCommandGroup).GetCustomAttribute<CommandGroupAttribute>());
        var ok = true;
        foreach (var level in Enum.GetValues<Account.UserLevels>())
        {
            client.Account.DBAccount.UserLevel = level;
            var reply = group.Handle("", client);
            var listed = reply.Split(new[] { ' ', ',', '\n', ':' }, StringSplitOptions.RemoveEmptyEntries);
            ok &= Scenarios.Expect(Needs.All(n => listed.Contains(n.Command) == n.Level <= level), $"{level}: {reply}");
        }
        return ok;
    }
}
