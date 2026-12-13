using bgs.protocol;
using bgs.protocol.matchmaking.v1;
using D3.OnlineService;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.GamesSystem;
using DiIiS_NA.LoginServer.Helpers;
using Google.ProtocolBuffers;
using System;
using System.Linq;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x57, serviceName: "bnet.protocol.matchmaking.GameRequest")]
    public class GameRequestService : bgs.protocol.matchmaking.v1.GameRequestService, IServerService
    {
        public static ulong Counter = 1;
        public override void CancelMatchmaking(IRpcController controller, CancelMatchmakingRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }
        private static readonly DiIiS_NA.Core.Logging.Logger Logger = DiIiS_NA.Core.Logging.LogManager.CreateLogger();

        // Two callers: a party member's Resume Game asks to rejoin the party game itself (#123), and a party leader
        // pulls a member who just joined the party into the leader's game, naming that member in PlayerList.
        public override void JoinGame(IRpcController controller, JoinGameRequest request, Action<JoinGameResponse> done)
        {
            var client = ((HandlerController) controller).Client;
            var joiners = request.PlayerList
                .Select(player => GameAccountManager.GetAccountByPersistentID(player.GameAccount.Id)?.LoggedInClient)
                .Where(c => c != null)
                .Distinct()
                .ToList();
            if (joiners.Count == 0) joiners.Add(client);
            var id = RequestId.CreateBuilder().SetId(Counter++).Build();
            done(JoinGameResponse.CreateBuilder().SetRequestId(id).Build());

            var gameId = request.HasGameHandle ? request.GameHandle.GameInstanceId : 0;
            var game = GameFactoryManager.FindGameByDynamicId(gameId);
            if (game == null || game.GameCreateParams == null)
            {
                Logger.Warn("JoinGame: {0} asked for unknown game {1}", client.Account?.GameAccount?.CurrentToon?.Name, gameId);
                var failed = MatchmakingResultNotification.CreateBuilder()
                    .SetRequestId(id)
                    .SetResult(31001)
                    .Build();
                foreach (var joiner in joiners)
                    joiner.MakeRpc((lid) => GameRequestListener.CreateStub(joiner)
                        .OnMatchmakingResult(new HandlerController() { ListenerId = lid }, failed, callback => { }));
                return;
            }
            if (!GameFactoryManager.HasFreePlayerSlot(game))
            {
                foreach (var joiner in joiners)
                    GameFactoryManager.SendGameFull(joiner, id.Id);
                return;
            }

            game.JoinGame(joiners, game.DynamicId);
            var gameCreateParams = bgs.protocol.v2.Attribute.CreateBuilder().SetName("GameCreateParams")
                .SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetBlobValue(game.GameCreateParams.ToByteString()))
                .Build();
            SendMatchmakingResult(joiners, id, game, gameCreateParams, client, 0);
        }

        /// <summary>Tells each client the game server address and game to enter.</summary>
        private static void SendMatchmakingResult(System.Collections.Generic.IEnumerable<DiIiS_NA.LoginServer.Battle.BattleClient> clients,
            RequestId id, GameDescriptor game, bgs.protocol.v2.Attribute gameCreateParams,
            DiIiS_NA.LoginServer.Battle.BattleClient matchmaker, int delayMs)
        {
            string gameServerIp = Program.GameServerIp;
            if (GameServer.NATConfig.Instance.Enabled)
                gameServerIp = Program.PublicGameServerIp;
            uint gameServerPort = (uint)DiIiS_NA.GameServer.GameServerConfig.Instance.Port; // same value GameServer.Run() listens on

            MatchmakingResultNotification.Builder notification = MatchmakingResultNotification.CreateBuilder();
            ConnectInfo.Builder connectInfo = ConnectInfo.CreateBuilder();
            connectInfo.SetAddress(Address.CreateBuilder().SetAddress_(gameServerIp).SetPort(gameServerPort));
            connectInfo.AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("Token").SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetUintValue(0xEEF4364684EE186E))); // FIXME
            connectInfo.AddAttribute(gameCreateParams);

            GameHandle.Builder gh = GameHandle.CreateBuilder();
            gh.SetMatchmaker(MatchmakerHandle.CreateBuilder()
                                .SetId((uint)matchmaker.Account.GameAccount.BnetEntityId.Low)
                                .SetAddr(HostProxyPair.CreateBuilder()
                                            .SetHost(ProcessId.CreateBuilder().SetLabel(1250).SetEpoch(1499729350))
                                            .SetProxy(ProcessId.CreateBuilder().SetLabel(0xaa82dfd9).SetEpoch(1497363883))));
            gh.SetGameServer(HostProxyPair.CreateBuilder()
                                .SetHost(ProcessId.CreateBuilder().SetLabel(1277).SetEpoch(1499729371))
                                .SetProxy(ProcessId.CreateBuilder().SetLabel(0xf511871c).SetEpoch(1497363865)));
            gh.SetGameInstanceId((uint)game.BnetEntityId.Low);

            connectInfo.AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("SGameId").SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetIntValue((long)game.BnetEntityId.Low)));
            connectInfo.AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("SWorldId").SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetIntValue((long)71150))); // FIXME

            notification.SetRequestId(id);
            notification.SetResult(0);
            notification.SetConnectInfo(connectInfo);
            notification.SetGameHandle(gh);

            var results = clients.Select(queued =>
            {
                var handle = bgs.protocol.account.v1.GameAccountHandle.CreateBuilder()
                    .SetId((uint)queued.Account.GameAccount.BnetEntityId.Low).SetProgram(0x00004433).SetRegion(1).Build();
                var memberInfo = connectInfo.Clone()
                    .AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("GameAccount").SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetBlobValue(handle.ToByteString())));
                return (queued, result: notification.Clone().SetConnectInfo(memberInfo).Build());
            }).ToList();

            System.Threading.Tasks.Task.Delay(delayMs).ContinueWith(delegate {
                foreach (var (queued, result) in results)
                    queued.MakeRpc((lid) => GameRequestListener.CreateStub(queued).OnMatchmakingResult(new HandlerController() { ListenerId = lid }, result, callback => { }));
            });
        }
        public override void QueueMatchmaking(IRpcController controller, QueueMatchmakingRequest request, Action<QueueMatchmakingResponse> done)
        {
            #region Game initialization

            var id = RequestId.CreateBuilder().SetId(Counter); Counter++;

            done(QueueMatchmakingResponse.CreateBuilder().SetRequestId(id).Build());
            #endregion
            string requestType = "";
            string serverPool = "";
            bgs.protocol.v2.Attribute attributeOfServer = null;
            GameCreateParams gameCreateParams = null;

            int difficulty = 0;
            int currentAct = 0;
            int currentQuest = 0;
            int currentStep = 0;
            foreach (var attr in request.Options.CreationProperties.AttributeList)
            {
                switch (attr.Name)
                {
                    case "GameCreateParams":
                        gameCreateParams = GameCreateParams.ParseFrom(attr.Value.BlobValue);
                        attributeOfServer = attr;
                        break;
                    case "ServerPool":
                        serverPool = attr.Value.StringValue;
                        break;
                    case "request_type":
                        requestType = attr.Value.StringValue;
                        break;
                }
            }

            difficulty = gameCreateParams.CampaignOrAdventureMode.HandicapLevel;
            currentAct = gameCreateParams.CampaignOrAdventureMode.Act;
            currentQuest = gameCreateParams.CampaignOrAdventureMode.SnoQuest;
            currentStep = gameCreateParams.CampaignOrAdventureMode.QuestStepId;

            #region Put in queue
            QueueWaitTimes.Builder timers = QueueWaitTimes.CreateBuilder();
            timers.SetMinWait(0).SetMaxWait(120).SetAvgWait(60).SetStdDevWait(0);

            var initiator = ((HandlerController) controller).Client;
            var member = bgs.protocol.account.v1.GameAccountHandle.CreateBuilder();
            member.SetId((uint)initiator.Account.GameAccount.BnetEntityId.Low).SetProgram(0x00004433).SetRegion(1);

            // Everyone the leader queued (the party, from Options.PlayerList) has to be told about the queue and
            // the result: a party member who only sees D3.Party.EnterGame.Members waits in "already in progress"
            // for these notifications and never enters the leader's game otherwise.
            var queuedClients = request.Options.PlayerList
                .Select(player => GameAccountManager.GetAccountByPersistentID(player.GameAccount.Id)?.LoggedInClient)
                .Where(c => c != null)
                .Append(initiator)
                // The 2.8 client lists only the leader in PlayerList (the party roster follows later in
                // D3.Party.EnterGame.Members), so take the leader's party members from the party channel.
                .Concat(initiator.PartyChannel != null && !initiator.PartyChannel.IsChatChannel
                    ? initiator.PartyChannel.Members.Keys.Where(c => c.Account?.GameAccount != null)
                    : Enumerable.Empty<DiIiS_NA.LoginServer.Battle.BattleClient>())
                .Distinct()
                .ToList();

            QueueEntryNotification.Builder qen = QueueEntryNotification.CreateBuilder();
            qen.SetRequestId(id).SetWaitTimes(timers).SetRequestInitiator(member);
            foreach (var queued in queuedClients)
                qen.AddMember(bgs.protocol.account.v1.GameAccountHandle.CreateBuilder()
                    .SetId((uint)queued.Account.GameAccount.BnetEntityId.Low).SetProgram(0x00004433).SetRegion(1));
            var queueEntry = qen.Build();
            foreach (var queued in queuedClients)
                queued.MakeRpc((lid) => GameRequestListener.CreateStub(queued).OnQueueEntry(new HandlerController() { ListenerId = lid }, queueEntry, callback => { }));
            #endregion

            #region Update Queue
            QueueUpdateNotification.Builder qun = QueueUpdateNotification.CreateBuilder();
            qun.SetRequestId(id)
                .SetWaitTimes(timers)
                .SetIsMatchmaking(true);
            var queueUpdate = qun.Build();
            foreach (var queued in queuedClients)
                queued.MakeRpc((lid) => GameRequestListener.CreateStub(queued).OnQueueUpdate(new HandlerController() { ListenerId = lid }, queueUpdate, callback => { }));
            #endregion


            var gameFound = GameFactoryManager.FindGame(((HandlerController) controller).Client, request, ++GameFactoryManager.RequestIdCounter);
            var clients = (from player in request.Options.PlayerList select GameAccountManager.GetAccountByPersistentID(player.GameAccount.Id) into gameAccount where gameFound != null select gameAccount.LoggedInClient).ToList();

            if ((((HandlerController)controller).Client).CurrentChannel != null)
            {
                 var channelStatePermission = bgs.protocol.channel.v1.ChannelState.CreateBuilder()
                    .AddAttribute(bgs.protocol.Attribute.CreateBuilder()
                    .SetName("D3.Party.JoinPermissionPreviousToLock")
                    .SetValue(Variant.CreateBuilder().SetIntValue(1).Build())
                    .Build()).Build();

                var notificationPermission = bgs.protocol.channel.v1.UpdateChannelStateNotification.CreateBuilder()
                    .SetAgentId((((HandlerController) controller).Client).Account.GameAccount.BnetEntityId)
                    .SetStateChange(channelStatePermission)
                    .Build();

                var joinNotification = bgs.protocol.channel.v1.JoinNotification.CreateBuilder().SetChannelState(channelStatePermission).Build();

                (((HandlerController) controller).Client).MakeTargetedRpc((((HandlerController) controller).Client).CurrentChannel, (lid) => bgs.protocol.channel.v1.ChannelListener.CreateStub((((HandlerController) controller).Client)).OnUpdateChannelState(new HandlerController() { ListenerId = lid }, notificationPermission, callback => { }));
            }            
            if (gameFound == null)
                return;
            if (gameFound.Started)
                gameFound.JoinGame(queuedClients, gameFound.DynamicId);
            else
                gameFound.StartGame(queuedClients, gameFound.DynamicId);
            
            var notificationFound = bgs.protocol.notification.v1.Notification.CreateBuilder()
                .SetSenderId(bgs.protocol.EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.GameAccountId).SetLow(0).Build())
                .SetTargetId((((HandlerController) controller).Client).Account.GameAccount.BnetEntityId)
                .SetType("GQ_ENTRY");
            var attrF = bgs.protocol.Attribute.CreateBuilder()
                .SetName("game_request_id")
                .SetValue(Variant.CreateBuilder().SetUintValue(gameFound.RequestId).Build());
            notificationFound.AddAttribute(attrF);

            (((HandlerController) controller).Client).MakeRpc((lid) =>
                bgs.protocol.notification.v1.NotificationListener.CreateStub((((HandlerController) controller).Client)).OnNotificationReceived(new HandlerController() { ListenerId = lid }, notificationFound.Build(), callback => { }));


            // The game's params, not the request's: a resumed game starts from the hero's save (GameDescriptor).
            if (gameFound.GameCreateParams != null)
                attributeOfServer = bgs.protocol.v2.Attribute.CreateBuilder().SetName("GameCreateParams")
                    .SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetBlobValue(gameFound.GameCreateParams.ToByteString()))
                    .Build();
            SendMatchmakingResult(queuedClients, id.Build(), gameFound, attributeOfServer, ((HandlerController) controller).Client, 2000);
        }
    }
}
