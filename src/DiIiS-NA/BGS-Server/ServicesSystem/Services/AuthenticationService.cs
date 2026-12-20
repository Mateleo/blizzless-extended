using System;
using bgs.protocol;
using bgs.protocol.authentication.v1;
using bgs.protocol.challenge.v1;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using Google.ProtocolBuffers;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x1, serviceHash: 233634817)]
    public class AuthenticationService : bgs.protocol.authentication.v1.AuthenticationService, IServerService
    {
        private static readonly Logger Logger = LogManager.CreateLogger();

        public static int CounterLogged = 0;
        public static bool switcher = false;

        public override void GenerateSSOToken(IRpcController controller, GenerateSSOTokenRequest request, Action<GenerateSSOTokenResponse> done)
        {
            done(GenerateSSOTokenResponse.DefaultInstance);
        }

        public override void GenerateWebCredentials(IRpcController controller, GenerateWebCredentialsRequest request, Action<GenerateWebCredentialsResponse> done)
        {
            uint Product = request.Program;
            string a = ByteString.CopyFromUtf8("CN-97e2280792852a25e356fc9897f8bcd5-525139407").ToStringUtf8();

            var Response = GenerateWebCredentialsResponse.CreateBuilder().SetWebCredentials(ByteString.CopyFromUtf8(a));
            done(Response.Build());
        }

        public override void Logon(IRpcController controller, LogonRequest request, Action<NoData> done)
        {

            int VersionRetail = 81850;
            int VersionPTR = 79151;
            string version = "";
            int a = request.ApplicationVersion;
            Logger.Info("----------------------------------------------------------------");
            string game = "-----";
            switch (request.Program.ToLower())
            {
                case "d3": game = "Diablo 3"; break;
                case "osi": game = "Diablo 2 Ressurected"; break;
                case "odin": game = "Call of Duty: Warzone"; break;
                case "pro": game = "Overwatch"; break;
                case "proc": game = "Overwatch Tournament"; break;
                case "app": game = "Battle.net Launcher"; break;
                case "s2": game = "Starcraft 2"; break;
                case "hero": game = "Heroes of the Storm"; break;
                case "fen": game = "Diablo IV"; break;
            }
            if (request.ApplicationVersion == 0)
            {
                var parts = request.Version.Split('"');
                if (parts.Length > 1)
                    version = parts[1];
            }
            else
                version = request.ApplicationVersion.ToString();
            Logger.Info("Game: {0} | Version: {1} | Platform: {2} | Locale: {3}", game, version, request.Platform, request.Locale);
            if (request.Program.ToLower() == "d3")
                if (request.ApplicationVersion != VersionRetail & request.ApplicationVersion != VersionPTR)
                {
                    var ercomplete = LogonResult.CreateBuilder().SetErrorCode(28);
                }
            switch (request.Locale)
            {
                case "deDE": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.DE_DE; break;
                case "enGB": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.EN_GB; break;
                case "enSG": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.EN_SG; break;
                case "enUS": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.EN_US; break;
                case "esES": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.ES_ES; break;
                case "esMX": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.ES_MX; break;
                case "frFR": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.FR_FR; break;
                case "itIT": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.IT_IT; break;
                case "koKR": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.KO_KR; break;
                case "plPL": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.PL_PL; break;
                case "ptBR": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.PT_BR; break;
                case "ptPT": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.PT_PT; break;
                case "ruRU": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.RU_RU; break;
                case "trTR": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.TR_TR; break;
                case "zhCN": ((HandlerController)controller).Client.ClientLanguage = BattleClient.ClientLocale.ZH_CN; break;
            }
            done(NoData.CreateBuilder().Build());
            var builder = ChallengeExternalRequest.CreateBuilder();
            var complete = LogonResult.CreateBuilder();
            switch (request.Program.ToLower())
            {
                case "d3":
                    {
                        #region Authentication procedure through WEB
                        if (request.HasCachedWebCredentials)
                            VerifyWebCredentials(controller, VerifyWebCredentialsRequest.CreateBuilder().SetWebCredentials(request.CachedWebCredentials).Build(), callback => { });
                        builder.SetPayloadType("web_auth_url");
                        if (REST.RestConfig.Instance.Public)
                            builder.SetPayload(ByteString.CopyFromUtf8(
                                $"http://{REST.RestConfig.Instance.PublicIP}:{REST.RestConfig.Instance.Port}/battlenet/login"));
                        else
                            builder.SetPayload(ByteString.CopyFromUtf8(
                                $"http://{Program.RestServerIp}:{REST.RestConfig.Instance.Port}/battlenet/login"));

                        ((HandlerController)controller).Client.MakeRpc((lid) => ChallengeListener.CreateStub(((HandlerController)controller).Client).OnExternalChallenge(controller, builder.Build(), callback => { }));
                        #endregion
                    }
                    break;
                default:
                    Logger.Error("Authorization not implemented for Game: $[red]${0}$[/]$ ({1})", game, request.Program.ToLower());
                    break;
            }

        }

        public override void ModuleMessage(IRpcController controller, ModuleMessageRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void ModuleNotify(IRpcController controller, ModuleNotification request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void SelectGameAccount(IRpcController controller, SelectGameAccountRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void SelectGameAccountDEPRECATED(IRpcController controller, EntityId request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void VerifyWebCredentials(IRpcController controller, VerifyWebCredentialsRequest request, Action<NoData> done)
        {
            done(NoData.CreateBuilder().Build());
            #region Authentication complete

            ((HandlerController)controller).Client.Account = AccountManager.GetAccountBySaltTicket(request.WebCredentials.ToStringUtf8());

            if (((HandlerController)controller).Client.Account == null)
            {
                var complete = LogonResult.CreateBuilder().SetErrorCode(2);
                ((HandlerController)controller).Client.MakeRpc((lid) => AuthenticationListener.CreateStub(((HandlerController)controller).Client).OnLogonComplete(controller, complete.Build(), callback => { }));
                ((HandlerController)controller).Client.SocketConnection.CloseAsync();
                ((HandlerController)controller).Client.Connect.CloseAsync();
            }
            else
            {
                Logger.Info(
                    $"Client connected - {((HandlerController)controller).Client.Account.DBAccount.BattleTagName}#{((HandlerController)controller).Client.Account.HashCode}");
                var complete = LogonResult.CreateBuilder()
                    .SetAccountId(((HandlerController)controller).Client.Account.BnetEntityId)
                    .SetEmail(((HandlerController)controller).Client.Account.Email)
                    .SetBattleTag(((HandlerController)controller).Client.Account.BattleTagRaw)
                    .AddAvailableRegion(1)
                    .SetConnectedRegion(1)
                    .SetGeoipCountry("RU")
                    .SetRestrictedMode(false)
                    .SetErrorCode(0)
                    .AddGameAccountId(((HandlerController)controller).Client.Account.GameAccount.BnetEntityId);
                ((HandlerController)controller).Client.Account.GameAccount.LoggedInClient = ((HandlerController)controller).Client;
                ((HandlerController)controller).Client.MakeRpc((lid) => AuthenticationListener.CreateStub(((HandlerController)controller).Client).OnLogonComplete(controller, complete.Build(), callback => { }));

                PlayerManager.PlayerConnected(((HandlerController)controller).Client);

                var selectedGameAccount = GameAccountSelectedRequest.CreateBuilder().SetResult(0).SetGameAccountId(((HandlerController)controller).Client.Account.GameAccount.BnetEntityId);
                ((HandlerController)controller).Client.MakeRpc((lid) =>
                    AuthenticationListener.CreateStub(((HandlerController)controller).Client).OnGameAccountSelected(new HandlerController() { ListenerId = lid }, selectedGameAccount.Build(), callback => { }));
            }
            #endregion
        }
    }
}
