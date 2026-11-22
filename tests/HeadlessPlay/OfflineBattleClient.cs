using System.Reflection;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Toons;
using DotNetty.Transport.Channels.Sockets;

namespace HeadlessPlay;

/// <summary>
/// The game server assumes every player is also logged in to the battle server
/// (GameClient.BnetClient). The bot gets a real BattleClient whose socket is a null channel that is
/// never Active, so BattleClient.MakeRpc drops every notification, as it does for a closed connection.
/// </summary>
public static class OfflineBattleClient
{
    public static BattleClient LogIn(Toon toon)
    {
        var channel = DispatchProxy.Create<ISocketChannel, NullChannel>();
        var client = new BattleClient(channel, null) { Account = toon.GameAccount.Owner };
        toon.GameAccount.LoggedInClient = client;
        toon.GameAccount.CurrentToon = toon;
        return client;
    }

    public class NullChannel : DispatchProxy
    {
        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            var t = targetMethod.ReturnType;
            if (t == typeof(void)) return null;
            if (t == typeof(Task)) return Task.CompletedTask;
            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }
    }
}
