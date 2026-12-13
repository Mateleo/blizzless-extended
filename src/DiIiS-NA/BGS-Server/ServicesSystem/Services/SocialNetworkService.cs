using bgs.protocol;
using bgs.protocol.sns.v1;
using Google.ProtocolBuffers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x51, serviceName: "bnet.protocol.sns.SocialNetworkService")]

    public class SocialNetworkService : bgs.protocol.sns.v1.SocialNetworkService, IServerService
    {
        public override void GetFacebookAccountLinkStatus(IRpcController controller, GetFacebookAccountLinkStatusRequest request, Action<GetFacebookAccountLinkStatusResponse> done)
        {
            done(GetFacebookAccountLinkStatusResponse.DefaultInstance);
        }

        public override void GetFacebookAuthCode(IRpcController controller, GetFacebookAuthCodeRequest request, Action<GetFacebookAuthCodeResponse> done)
        {
            done(GetFacebookAuthCodeResponse.DefaultInstance);
        }

        public override void GetFacebookBnetFriends(IRpcController controller, GetFacebookBnetFriendsRequest request, Action<NoData> done)
        {
            done(NoData.CreateBuilder().Build());
        }

        public override void GetFacebookSettings(IRpcController controller, NoData request, Action<GetFacebookSettingsResponse> done)
        {
            done(GetFacebookSettingsResponse.DefaultInstance);
        }

        public override void GetGoogleAccountLinkStatus(IRpcController controller, GetGoogleAccountLinkStatusRequest request, Action<GetGoogleAccountLinkStatusResponse> done)
        {
            done(GetGoogleAccountLinkStatusResponse.DefaultInstance);
        }

        public override void GetGoogleAuthToken(IRpcController controller, GetGoogleAuthTokenRequest request, Action<GetGoogleAuthTokenResponse> done)
        {
            done(GetGoogleAuthTokenResponse.DefaultInstance);
        }

        public override void GetGoogleSettings(IRpcController controller, NoData request, Action<GetGoogleSettingsResponse> done)
        {
            done(GetGoogleSettingsResponse.DefaultInstance);
        }
    }
}
