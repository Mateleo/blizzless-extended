using System.Collections.Concurrent;
using System.Reflection;
using bgs.protocol.matchmaking.v1;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Objects;
using DiIiS_NA.LoginServer.Toons;
using DotNetty.Transport.Channels.Sockets;
using Google.ProtocolBuffers;
using Google.ProtocolBuffers.Descriptors;

namespace HeadlessPlay;

public static class OfflineBattleClient
{
    public static RecordingBattleClient LogIn(Toon toon)
    {
        var client = LogInAccount(toon.GameAccount.Owner);
        toon.GameAccount.CurrentToon = toon;
        return client;
    }

    public static RecordingBattleClient LogInAccount(Account account, bool active = false)
    {
        var channel = DispatchProxy.Create<ISocketChannel, NullChannel>();
        ((NullChannel)(object)channel).Active = active;
        var client = new RecordingBattleClient(channel) { Account = account };
        account.GameAccount.LoggedInClient = client;
        return client;
    }

    public sealed class RecordingBattleClient : BattleClient, IRpcChannel
    {
        public readonly ConcurrentQueue<uint> MatchmakingResults = new();

        public readonly ConcurrentQueue<(string Method, IMessage Message)> Notifications = new();
        public readonly ConcurrentQueue<uint> LogonResults = new();

        public RecordingBattleClient(ISocketChannel channel) : base(channel, null) { }

        public override void MakeRpc(Action<ulong> rpc)
        {
            try { rpc(0); } catch { }
        }

        public override void MakeTargetedRpc(RPCObject targetObject, Action<ulong> rpc)
        {
            try
            {
                var lid = targetObject != null ? GetRemoteObjectId(targetObject.DynamicId) : 0UL;
                rpc(lid);
            }
            catch { }
        }

        public void ClearNotifications()
        {
            while (Notifications.TryDequeue(out _)) { }
            while (MatchmakingResults.TryDequeue(out _)) { }
        }

        void IRpcChannel.CallMethod(MethodDescriptor method, IRpcController controller, IMessage request, IMessage responsePrototype, Action<IMessage> done)
        {
            Notifications.Enqueue((method.Name, request));
            if (request is MatchmakingResultNotification result) MatchmakingResults.Enqueue(result.Result);
            try { done?.Invoke(responsePrototype); } catch { }
            if (request is bgs.protocol.authentication.v1.LogonResult logon) LogonResults.Enqueue(logon.ErrorCode);
        }
    }

    public class NullChannel : DispatchProxy
    {
        public bool Active;

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod.Name is "get_Active" or "get_Open") return Active;
            var t = targetMethod.ReturnType;
            if (t == typeof(void)) return null;
            if (t == typeof(Task)) return Task.CompletedTask;
            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }
    }

    public class NullContext : DispatchProxy
    {
        static readonly DotNetty.Transport.Channels.IChannel Channel =
            DispatchProxy.Create<DotNetty.Transport.Channels.IChannel, NullChannel>();

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            var t = targetMethod.ReturnType;
            if (t == typeof(DotNetty.Transport.Channels.IChannel)) return Channel;
            if (t == typeof(void)) return null;
            if (t == typeof(Task)) return Task.CompletedTask;
            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }
    }
}
