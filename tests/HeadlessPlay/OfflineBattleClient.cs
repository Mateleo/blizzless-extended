using System.Collections.Concurrent;
using System.Net;
using bgs.protocol.matchmaking.v1;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Objects;
using DiIiS_NA.LoginServer.Toons;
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
        var client = new RecordingBattleClient(new NullTransport(active)) { Account = account };
        account.GameAccount.LoggedInClient = client;
        return client;
    }

    public sealed class RecordingBattleClient : BattleClient, IRpcChannel
    {
        public readonly ConcurrentQueue<uint> MatchmakingResults = new();
        public readonly ConcurrentQueue<(string Method, IMessage Message)> Notifications = new();
        public readonly ConcurrentQueue<uint> LogonResults = new();

        public RecordingBattleClient(IBNetTransport transport) : base(transport) { }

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

    public sealed class NullTransport : IBNetTransport
    {
        public bool Active { get; set; }
        public EndPoint RemoteAddress => null;
        public NullTransport(bool active = false) => Active = active;
        public void SendPacket(BNetPacket packet) { }
        public Task CloseAsync() { Active = false; return Task.CompletedTask; }
    }
}
