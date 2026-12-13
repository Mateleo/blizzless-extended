using bgs.protocol;
using bgs.protocol.challenge.v1;
using Google.ProtocolBuffers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x78, serviceHash: 0xBBDA171F)]
    public class ChallengeService : bgs.protocol.challenge.v1.ChallengeService, IServerService
    {
        public override void ChallengeAnswered(IRpcController controller, ChallengeAnsweredRequest request, Action<ChallengeAnsweredResponse> done)
        {
            done(ChallengeAnsweredResponse.DefaultInstance);
        }

        public override void ChallengeCancelled(IRpcController controller, ChallengeCancelledRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void ChallengePicked(IRpcController controller, ChallengePickedRequest request, Action<ChallengePickedResponse> done)
        {
            done(ChallengePickedResponse.DefaultInstance);
        }

        public override void SendChallengeToUser(IRpcController controller, SendChallengeToUserRequest request, Action<SendChallengeToUserResponse> done)
        {
            done(SendChallengeToUserResponse.DefaultInstance);
        }
    }
}
