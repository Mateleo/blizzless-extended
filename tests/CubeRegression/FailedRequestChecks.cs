using System.Net;
using bgs.protocol;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.ServicesSystem;
using DiIiS_NA.LoginServer.ServicesSystem.Services;
using Google.ProtocolBuffers;
using V1 = bgs.protocol.game_utilities.v1;
using V2 = bgs.protocol.game_utilities.v2.client;

// What a client gets back when the server throws while it handles a request.
static class FailedRequestChecks
{
    public static void Run()
    {
        // This client has no account, so every request that needs one throws.
        var throws = V2.ProcessTaskRequest.CreateBuilder()
            .AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("CustomMessageId")
                .SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetIntValue(0))).Build();
        Expect("a request of the 2.8 client", Answers<GameUtilitiesServiceV2>("ProcessTask", throws.ToByteArray()), 300001);
        Expect("a request over the older service", Answers<GameUtilitiesService>("ProcessClientRequest", V1.ClientRequest.DefaultInstance.ToByteArray()), 300001);
        Expect("a request that cannot be read", Answers<GameUtilitiesServiceV2>("ProcessTask", new byte[] { 0xff }), 300001);
        Expect("a request that works", Answers<GameUtilitiesServiceV2>("ProcessTask", V2.ProcessTaskRequest.DefaultInstance.ToByteArray()), 0);

        var failsToSend = new Wire { FailFirst = true };
        Answers<GameUtilitiesServiceV2>("ProcessTask", V2.ProcessTaskRequest.DefaultInstance.ToByteArray(), failsToSend);
        if (failsToSend.Attempts != 1) throw new Exception($"An answer that failed on its way out was followed by {failsToSend.Attempts - 1} more");
    }

    static void Expect(string what, List<Header> answers, uint status)
    {
        if (answers.Count != 1 || answers[0].Token != 77 || answers[0].ServiceId != BattleClient.SERVICE_REPLY || answers[0].Status != status)
            throw new Exception($"{what} got {answers.Count} answers: {string.Join(", ", answers.Select(a => $"token {a.Token} status {a.Status}"))}");
    }

    static List<Header> Answers<T>(string method, byte[] request, Wire wire = null) where T : IService, new()
    {
        wire ??= new Wire();
        var info = (ServiceAttribute)System.Attribute.GetCustomAttribute(typeof(T), typeof(ServiceAttribute))!;
        var id = BattleClient.GetMethodId(new T().DescriptorForType.Methods.Single(m => m.Name == method));
        var header = Header.CreateBuilder().SetServiceId(0).SetServiceHash(info.Hash).SetMethodId(id).SetToken(77).Build();
        new BattleClient(wire).HandlePacket(new BNetPacket(header, request));
        return wire.Sent;
    }

    sealed class Wire : IBNetTransport
    {
        public readonly List<Header> Sent = new();
        public bool FailFirst;
        public int Attempts;
        public bool Active => false;
        public EndPoint RemoteAddress => null;
        public void SendPacket(BNetPacket packet)
        {
            if (Attempts++ == 0 && FailFirst) throw new IOException("connection lost");
            packet.GetHeader().ToByteArray();
            Sent.Add(packet.GetHeader());
        }
        public Task CloseAsync() => Task.CompletedTask;
    }
}
