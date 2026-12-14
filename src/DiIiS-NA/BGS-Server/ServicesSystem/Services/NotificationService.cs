using System;
using bgs.protocol;
using bgs.protocol.notification.v1;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Helpers;
using Google.ProtocolBuffers;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0xa, serviceName: "bnet.protocol.notification.NotificationService")]
    public class NotificationService : bgs.protocol.notification.v1.NotificationService, IServerService
    {
        private static readonly Logger Logger = LogManager.CreateLogger();
        public const uint WhisperTargetOffline = 316802;

        public override void Publish(IRpcController controller, PublishRequest request, Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void SendNotification(IRpcController controller, Notification request, Action<NoData> done)
        {
            var hc = (HandlerController)controller;
            var sender = hc.Client;

            switch (request.GetNotificationType())
            {
                case NotificationTypeHelper.NotificationType.Whisper:
                    var targetAccount = request.TargetId.GetHighIdType() == EntityIdHelper.HighIdType.AccountId
                        ? AccountManager.GetAccountByPersistentID(request.TargetId.Low)?.GameAccount
                        : GameAccountManager.GetAccountByPersistentID(request.TargetId.Low);
                    Logger.Trace(string.Format("NotificationRequest.Whisper by {0} to {1}", sender.Account.GameAccount, targetAccount));

                    if (targetAccount == null)
                    {
                        hc.Status = 4;
                        break;
                    }
                    if (targetAccount.LoggedInClient == null)
                    {
                        // The 2.8 client shows its "WhisperPlayerOffline" text for this code (the whisper callback compares
                        // the status with 0x4D582); any other non-zero code gives "There was an error sending the whisper".
                        hc.Status = WhisperTargetOffline;
                        break;
                    }

                    if (FriendsSystem.UserManager.IsBlocked(targetAccount.Owner, sender.Account.PersistentID))
                    {
                        hc.Status = 403;
                        break;
                    }

                    if (targetAccount == sender.Account.GameAccount)
                    {
                        if (request.AttributeCount > 0)
                            CommandManager.TryParse(request.AttributeList[0].Value.StringValue, sender);
                    }
                    else
                    {
                        var notification = Notification.CreateBuilder(request)
                            .SetSenderId(sender.Account.GameAccount.BnetEntityId)
                            .SetSenderAccountId(sender.Account.BnetEntityId)
                            .Build();

                        targetAccount.LoggedInClient.MakeRpc((lid) =>
                            NotificationListener.CreateStub(targetAccount.LoggedInClient)
                                .OnNotificationReceived(new HandlerController() { ListenerId = lid }, notification, callback => { }));
                    }
                    break;
                default:
                    Logger.Warn("Unhandled notification type: {0}", request.Type);
                    break;
            }
            done(NoData.DefaultInstance);
        }

        public override void Subscribe(IRpcController controller, SubscribeRequest request, Action<NoData> done)
        {
            //throw new NotImplementedException();
            var builder = NoData.CreateBuilder();
            done(builder.Build());
        }

        public override void Unsubscribe(IRpcController controller, UnsubscribeRequest request, Action<NoData> done)
        {
            var builder = NoData.CreateBuilder();
            done(builder.Build());
            //throw new NotImplementedException();
        }
    }
}
