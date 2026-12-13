using bgs.protocol;
using bgs.protocol.games.v1;
using Google.ProtocolBuffers;
using System;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x77, serviceName: "bnet.protocol.games.GameMaster")]
    public class GameMasterService : bgs.protocol.games.v1.GameMasterService, IServerService
    {
        public override void CancelGameEntry(IRpcController controller, CancelGameEntryRequest request, Action<CancelGameEntryResponse> done) => done(CancelGameEntryResponse.DefaultInstance);
        public override void ChangeGame(IRpcController controller, ChangeGameRequest request, Action<NoData> done) => done(NoData.DefaultInstance);
        public override void FindGame(IRpcController controller, FindGameRequest request, Action<FindGameResponse> done) => done(FindGameResponse.DefaultInstance);
        public override void GameEnded(IRpcController controller, GameEndedNotification request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
        public override void GetFactoryInfo(IRpcController controller, GetFactoryInfoRequest request, Action<GetFactoryInfoResponse> done) => done(GetFactoryInfoResponse.DefaultInstance);
        public override void GetFindGameRequests(IRpcController controller, GetFindGameRequestsRequest request, Action<GetFindGameRequestsResponse> done) => done(GetFindGameRequestsResponse.DefaultInstance);
        public override void GetGameStats(IRpcController controller, GetGameStatsRequest request, Action<GetGameStatsResponse> done) => done(GetGameStatsResponse.DefaultInstance);
        public override void GetGameStatsBuckets(IRpcController controller, GetGameStatsBucketsRequest request, Action<GetGameStatsBucketsResponse> done) => done(GetGameStatsBucketsResponse.DefaultInstance);
        public override void JoinGame(IRpcController controller, JoinGameRequest request, Action<JoinGameResponse> done) => done(JoinGameResponse.DefaultInstance);
        public override void ListFactories(IRpcController controller, ListFactoriesRequest request, Action<ListFactoriesResponse> done) => done(ListFactoriesResponse.DefaultInstance);
        public override void OnGameCreated(IRpcController controller, GameCreatedNotification request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
        public override void PlayerLeft(IRpcController controller, PlayerLeftNotification request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
        public override void RegisterServer(IRpcController controller, RegisterServerRequest request, Action<NoData> done) => done(NoData.DefaultInstance);
        public override void RegisterUtilities(IRpcController controller, RegisterUtilitiesRequest request, Action<NoData> done) => done(NoData.DefaultInstance);
        public override void RequestGames(IRpcController controller, RequestGamesRequest request, Action<RequestGamesResponse> done) => done(RequestGamesResponse.DefaultInstance);
        public override void SetGameSlots(IRpcController controller, SetGameSlotsRequest request, Action<NoData> done) => done(NoData.DefaultInstance);
        public override void Subscribe(IRpcController controller, SubscribeRequest request, Action<SubscribeResponse> done) => done(SubscribeResponse.DefaultInstance);
        public override void UnregisterServer(IRpcController controller, UnregisterServerRequest request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
        public override void UnregisterUtilities(IRpcController controller, UnregisterUtilitiesRequest request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
        public override void Unsubscribe(IRpcController controller, UnsubscribeRequest request, Action<NO_RESPONSE> done) => done(NO_RESPONSE.DefaultInstance);
    }
}
