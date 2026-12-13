using bgs.protocol;
using bgs.protocol.channel.v2.membership;
using Google.ProtocolBuffers;
using System;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x26, serviceHash: 2119327385)]
    public class ChannelMembershipService_ : ChannelMembershipService, IServerService
    {
        public override void GetState(IRpcController controller, GetStateRequest request, Action<GetStateResponse> done) => done(GetStateResponse.DefaultInstance);
        public override void Subscribe(IRpcController controller, SubscribeRequest request, Action<SubscribeResponse> done) => done(SubscribeResponse.DefaultInstance);
        public override void Unsubscribe(IRpcController controller, UnsubscribeRequest request, Action<NoData> done) => done(NoData.DefaultInstance);
    }
}
