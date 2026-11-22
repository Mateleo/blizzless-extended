using System.Collections.Concurrent;
using System.Reflection;
using bgs.protocol.matchmaking.v1;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Toons;
using DotNetty.Transport.Channels.Sockets;
using Google.ProtocolBuffers;
using Google.ProtocolBuffers.Descriptors;

namespace HeadlessPlay;

/// <summary>
/// The game server assumes every player is also logged in to the battle server
/// (GameClient.BnetClient). The bot gets a real BattleClient whose socket is a null channel that is
/// never Active. Notifications the server sends it are recorded instead of written to the socket.
/// </summary>
public static class OfflineBattleClient
{
    public static RecordingBattleClient LogIn(Toon toon)
    {
        var channel = DispatchProxy.Create<ISocketChannel, NullChannel>();
        var client = new RecordingBattleClient(channel) { Account = toon.GameAccount.Owner };
        toon.GameAccount.LoggedInClient = client;
        toon.GameAccount.CurrentToon = toon;
        return client;
    }

    /// <summary>A BattleClient that records the notifications sent to it (MakeRpc) instead of sending them.</summary>
    public sealed class RecordingBattleClient : BattleClient, IRpcChannel
    {
        /// <summary>Result codes of every GameRequestListener.OnMatchmakingResult sent to this client.</summary>
        public readonly ConcurrentQueue<uint> MatchmakingResults = new();

        public RecordingBattleClient(ISocketChannel channel) : base(channel, null) { }

        public override void MakeRpc(Action<ulong> rpc)
        {
            try { rpc(0); } catch { } // as BattleClient.MakeRpc, which swallows a failing notification
        }

        void IRpcChannel.CallMethod(MethodDescriptor method, IRpcController controller, IMessage request, IMessage responsePrototype, Action<IMessage> done)
        {
            if (request is MatchmakingResultNotification result) MatchmakingResults.Enqueue(result.Result);
        }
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
