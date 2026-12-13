using System;
using Google.ProtocolBuffers;
using bgs.protocol;
using bgs.protocol.account.v1;
using DiIiS_NA.LoginServer.Base;


namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x2, serviceHash: 0x62DA0891)]

    public class AccountService : bgs.protocol.account.v1.AccountService, IServerService
    {
        

        public override void GetAccountState(IRpcController controller, GetAccountStateRequest request, Action<GetAccountStateResponse> done)
        {

            GetAccountStateResponse.Builder builder = GetAccountStateResponse.CreateBuilder();
            var AccState = AccountState.CreateBuilder();

            if (request.EntityId.Low == ((HandlerController) controller).Client.Account.BnetEntityId.Low)
            {
                if (request.Options.FieldPrivacyInfo)
                {
                    var prv = PrivacyInfo.CreateBuilder();
                    prv.SetIsUsingRid(true);
                    prv.SetIsVisibleForViewFriends(true);
                    prv.SetIsHiddenFromFriendFinder(false);
                    AccState.SetPrivacyInfo(prv);
                    prv.SetGameInfoPrivacy(PrivacyInfo.Types.GameInfoPrivacy.PRIVACY_EVERYONE);
                }
                if (request.Options.FieldAccountLevelInfo)
                {
                    AccountLevelInfo.Builder level = AccountLevelInfo.CreateBuilder();
                   
                    level.AddLicenses(new AccountLicense.Builder().SetId(167));
                    level.AddLicenses(new AccountLicense.Builder().SetId(168));
                    level.AddLicenses(new AccountLicense.Builder().SetId(0));
                    level.AddLicenses(new AccountLicense.Builder().SetId(1));
                    level.AddLicenses(new AccountLicense.Builder().SetId(2));
                    level.AddLicenses(new AccountLicense.Builder().SetId(4));
                    level.AddLicenses(new AccountLicense.Builder().SetId(10));
                    level.AddLicenses(new AccountLicense.Builder().SetId(15));
                    level.AddLicenses(new AccountLicense.Builder().SetId(20));

                    level.SetDefaultCurrency(5395778);
                    level.SetCountry("RUS");
                    level.SetPreferredRegion(1);
                    level.SetFullName("Name LastName");
                    level.SetBattleTag(((HandlerController) controller).Client.Account.BattleTagRaw);
                    level.SetAccountPaidAny(true);
                    level.SetEmail(((HandlerController) controller).Client.Account.Email).SetHeadlessAccount(false);

                    AccState.SetAccountLevelInfo(level);

                    builder.SetTags(AccountFieldTags.CreateBuilder().SetAccountLevelInfoTag(3827081107));
                }
            }

            builder.SetState(AccState);
            done(builder.Build());
        }

        public override void GetAuthorizedData(IRpcController controller, GetAuthorizedDataRequest request, Action<GetAuthorizedDataResponse> done)
        {
            var Data = AuthorizedData.CreateBuilder();//.SetData("a");
            //Data.AddLicense(17459); // Diablo 3
            //Data.AddLicense(21298); // Starcraft 2 Wings of Liberty
            //Data.AddLicense(5730135); // World of Warcraft without last update
            var builder = GetAuthorizedDataResponse.CreateBuilder().AddData(Data);
            done(builder.Build());
        }

        public override void GetCAISInfo(IRpcController controller, GetCAISInfoRequest request, Action<GetCAISInfoResponse> done)
        {
            done(GetCAISInfoResponse.DefaultInstance);
        }

        public override void GetGameAccountState(IRpcController controller, GetGameAccountStateRequest request, Action<GetGameAccountStateResponse> done)
        {
            var client = ((HandlerController)controller).Client;
            var builder = GetGameAccountStateResponse.CreateBuilder();
            var state = GameAccountState.CreateBuilder();
            var ga = request.HasGameAccountId
                ? AccountsSystem.GameAccountManager.GetAccountByPersistentID(request.GameAccountId.Low)
                : client?.Account?.GameAccount;
            if (ga != null && request.HasOptions && request.Options.FieldGameLevelInfo)
            {
                state.SetGameLevelInfo(GameLevelInfo.CreateBuilder()
                    .SetIsTrial(false)
                    .SetIsLifetime(true)
                    .SetIsRestricted(false)
                    .SetIsBeta(false)
                    .SetName(ga.Owner.BattleTagRaw)
                    .SetProgram(17459));
            }
            builder.SetState(state);
            done(builder.Build());
        }

        public override void GetGameSessionInfo(IRpcController controller, GetGameSessionInfoRequest request, Action<GetGameSessionInfoResponse> done)
        {
            done(GetGameSessionInfoResponse.DefaultInstance);
        }

        public override void GetGameTimeRemainingInfo(IRpcController controller, GetGameTimeRemainingInfoRequest request, Action<GetGameTimeRemainingInfoResponse> done)
        {
            done(GetGameTimeRemainingInfoResponse.DefaultInstance);
        }

        public override void GetLicenses(IRpcController controller, GetLicensesRequest request, Action<GetLicensesResponse> done)
        {
            var builder = GetLicensesResponse.CreateBuilder();
            foreach (uint id in new uint[] { 0, 1, 2, 4, 10, 15, 20, 167, 168 })
                builder.AddLicenses(AccountLicense.CreateBuilder().SetId(id));
            done(builder.Build());
        }

        public override void GetSignedAccountState(IRpcController controller, GetSignedAccountStateRequest request, Action<GetSignedAccountStateResponse> done)
        {
            done(GetSignedAccountStateResponse.CreateBuilder().SetToken("eyJ0eXAiOiJKV1QiLCJlbnYiOiJwcm9kLmV1IiwiYWxnIjoiUlMyNTYiLCJraWQiOiJmMDE5NzgzMi0zMWMwLTQzN2MtOTc2NC1iMzliOTM5MDJlNWMiLCJrdHkiOiJSU0EifQ").Build());
        }

        public override void ResolveAccount(IRpcController controller, ResolveAccountRequest request, Action<ResolveAccountResponse> done)
        {
            var builder = ResolveAccountResponse.CreateBuilder();
            AccountsSystem.Account account = null;
            if (request.HasRef)
            {
                if (request.Ref.HasId)
                    account = AccountsSystem.AccountManager.GetAccountByPersistentID(request.Ref.Id);
                else if (request.Ref.HasEmail)
                    account = AccountsSystem.AccountManager.GetAccountByEmail(request.Ref.Email);
                else if (request.Ref.HasBattleTag)
                    account = AccountsSystem.AccountManager.GetAccountByBattletag(request.Ref.BattleTag);
            }
            if (account != null)
                builder.SetId(AccountId.CreateBuilder().SetId((uint)account.PersistentID));
            done(builder.Build());
        }

        public override void Subscribe(IRpcController controller, SubscriptionUpdateRequest request, Action<SubscriptionUpdateResponse> done)
        {
            var builder = SubscriptionUpdateResponse.CreateBuilder();
            foreach (var r in request.RefList)
                builder.AddRef(r);
            done(builder.Build());
        }

        public override void Unsubscribe(IRpcController controller, SubscriptionUpdateRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

    }
}
