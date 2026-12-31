using bgs.protocol;
using bgs.protocol.game_utilities.v1;
using bgs.protocol.notification.v1;
using D3.GameMessage;
using D3.Notification;
using D3.OnlineService;
using D3.Profile;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.GuildSystem;
using DiIiS_NA.LoginServer.Toons;
using Google.ProtocolBuffers;
using NHibernate.Criterion;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    public class InitialLoginTask
    {
        private BattleClient Client;

        public InitialLoginTask(BattleClient inClient)
        {
            Client = inClient;
        }

        public void run()
        {
            InitialLoginData.Builder Init = InitialLoginData.CreateBuilder();
            Init.SetOutstandingOrder(D3.Store.Order.CreateBuilder().SetAcknowledged(true).SetErrorCode(0).SetStatus(0)
                .SetTransactionId(0));

            var savedSettings = Client.Account.GameAccount.Settings;
            var GAS = savedSettings.ToBuilder()
                    .ClearHeroListOrder()
                    .SetAccountFlags(savedSettings.AccountFlags | (uint)D3.Account.Digest.Types.Flags.MASTER_DIFFICULTY_UNLOCKED)
                    .SetRmtLastUsedCurrency("PLATINUM")
                    .SetRmtPreferredCurrency("PLATINUM")
                ;
            if (!savedSettings.HasShowDifficultySelector) GAS.SetShowDifficultySelector(false);
            if (!savedSettings.HasUseGameHandicapDeprecated) GAS.SetUseGameHandicapDeprecated(true);
            if (!savedSettings.HasSeasonJourneySeasonNumber) GAS.SetSeasonJourneySeasonNumber(10);
            if (!savedSettings.HasViewedAnniversaryScreenYear) GAS.SetViewedAnniversaryScreenYear(1);
            if (!savedSettings.HasAchievementsTimeLastViewed)
                GAS.SetAchievementsTimeLastViewed(DateTimeExtensions.ToUnixTime(DateTime.UtcNow));
            if (!savedSettings.HasViewedWhatsNewVersion) GAS.SetViewedWhatsNewVersion(20);
            if (!savedSettings.HasViewedWhatsNewSeason) GAS.SetViewedWhatsNewSeason(20);

            Init.SetChatRestrictionContentLicenseId(0);

            Init.SetAchievementsContentHandle(AchievementManager.ContentHandle());
            HeroDigestListResponse.Builder d = HeroDigestListResponse.CreateBuilder();
            var toons = Client.Account.GameAccount.Toons;
            var digestOf = Toon.LoadDigests(toons);
            foreach (Toon t in toons)
            {
                d.AddDigestList(digestOf(t));
                GAS.AddHeroListOrder(t.D3EntityId);
            }

            Init.SetGameAccountSettings(GAS);
            Init.SetHeroDigests(d);
            Init.SetAccountDigest(Client.Account.GameAccount.Digest);

            const int seasonNumber = 1;
            const int seasonState = 1;
            const int leaderboardEra = 1;
            const int anniversaryEventStatus = 1;
            var challengeRiftNumber = GameServer.GSSystem.GameSystem.ChallengeRiftWeek.Current.Number;
            const bool freeToPlay = true;
            const bool storeStatus = true;
            const string catalogDigest = "C42DC6117A7008EDA2006542D6C07EAD096DAD90";
            const string catalogVersion = "633565800390338000";
            const int regionId = 1;

            Init.SetSyncedVars(
                $" OnlineService.Season.Num={seasonNumber}" +
                $" OnlineService.Season.State={seasonState}" +
                $" OnlineService.Leaderboard.Era={leaderboardEra}" +
                $" OnlineService.AnniversaryEvent.Status={anniversaryEventStatus}" +
                $" ChallengeRift.ChallengeNumber={challengeRiftNumber}" +
                $" OnlineService.FreeToPlay={freeToPlay}" +
                $" OnlineService.Store.Status={(storeStatus ? "1" : "0")}" +
                $" OnlineService.Store.ProductCatalogDigest={catalogDigest}" +
                $" OnlineService.Store.ProductCatalogVersion={catalogVersion}" +
                $" OnlineService.Region.Id={regionId}");

            Init.SetSeenTutorials(ByteString.CopyFrom(Client.Account.GameAccount.DBGameAccount.SeenTutorials ?? Array.Empty<byte>()));
            Init.SetMatchmakingPool("Default");

            var guildInfo = D3.Guild.GuildInfoList.CreateBuilder();
            if (Client.Account.GameAccount.Clan != null || Client.Account.GameAccount.Communities.Length > 0)
            {
                if (Client.Account.GameAccount.Clan != null)
                {
                    var clan = Client.Account.GameAccount.Clan;
                    var clanInfo = D3.Guild.GuildInfo.CreateBuilder()
                        .SetGuildId(clan.PersistentId)
                        .SetGuildCategory(0)
                        .SetGuildLeaderId(clan.Owner.PersistentID)
                        .SetName(clan.FullName)
                        .SetSearchable(clan.IsLFM)
                        .SetMemberNewsTime(clan.NewsTime)
                        .AddValidatedMemberIds(Client.Account.GameAccount.PersistentID)
                        .SetRankId(clan.GetRank(Client.Account.GameAccount.PersistentID))
                        .SetTotalMembers((uint)clan.Members.Count);
                    guildInfo.AddGuilds(clanInfo);
                }

                foreach (var community in Client.Account.GameAccount.Communities)
                {
                    var communityInfo = D3.Guild.GuildInfo.CreateBuilder()
                        .SetGuildId(community.PersistentId)
                        .SetGuildLeaderId(community.Owner.PersistentID)
                        .SetGuildCategory(community.Category)
                        .SetName(community.Name)
                        .SetSearchable(community.IsLFM)
                        .SetMemberNewsTime(community.NewsTime)
                        .AddValidatedMemberIds(Client.Account.GameAccount.PersistentID)
                        .SetRankId(community.GetRank(Client.Account.GameAccount.PersistentID))
                        .SetTotalMembers((uint)community.Members.Count);
                    guildInfo.AddGuilds(communityInfo);
                }
            }

            Init.SetGuilds(guildInfo);

            Init.SetGuildInvites(D3.Guild.InviteInfoList.CreateBuilder()
                .AddRangeInvites(Client.Account.GameAccount.GuildInvites));

            Init.AddEras(EraInfo.CreateBuilder().SetId(0).SetNameDeprecated("TestEra"));
            Init.SetLogonTime(DateTime.UtcNow.ToUnixTime());
            Init.SetMissingEntitlements(D3.Store.MissingEntitlements.CreateBuilder()
                .AddEntitlement(D3.Store.MissingEntitlement.CreateBuilder()));

            ContentLicenses.Builder licences = ContentLicenses.CreateBuilder();
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(0).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(1)
                .SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(2).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(3).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(4)
                .SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(5).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(6).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(10).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(15).SetQuantity(1));
            licences.AddLicenses(ContentLicense.CreateBuilder().SetId(20).SetQuantity(1));

            Init.SetContentLicenses(licences);

            InitialLoginDataResponse.Builder res = InitialLoginDataResponse.CreateBuilder();
            res.SetErrorCode(0U)
                .SetServiceId(Client.GuildChannelsRevealed ? 0U : 1U)
                .SetLoginData(Init);

            bgs.protocol.notification.v1.Notification.Builder builder =
                bgs.protocol.notification.v1.Notification.CreateBuilder();
            builder.SetSenderId(bgs.protocol.EntityId.CreateBuilder().SetHigh(0).SetLow(0));
            builder.SetTargetAccountId(Client.Account.BnetEntityId);
            builder.SetTargetId(Client.Account.GameAccount.BnetEntityId);

            builder.SetType("D3.NotificationMessage");
            bgs.protocol.Attribute.Builder messageId = bgs.protocol.Attribute.CreateBuilder();
            messageId.SetName("D3.NotificationMessage.MessageId")
                .SetValue(Variant.CreateBuilder().SetIntValue(1));
            bgs.protocol.Attribute.Builder payload = bgs.protocol.Attribute.CreateBuilder();
            payload.SetName("D3.NotificationMessage.Payload")
                .SetValue(Variant.CreateBuilder().SetMessageValue(res.Build().ToByteString()));
            builder.AddAttribute(messageId);
            builder.AddAttribute(payload);

            Client.MakeRpc((lid) =>
                NotificationListener.CreateStub(Client)
                    .OnNotificationReceived(new HandlerController() { ListenerId = lid }, builder.Build(),
                        callback => { }));

            if (!Client.GuildChannelsRevealed)
            {
                Client.GuildChannelsRevealed = true;
                GuildManager.ReplicateGuilds(Client.Account.GameAccount);
            }
        }
    }

    [Service(serviceID: 0x38, serviceName: "bnet.protocol.game_utilities.GameUtilities"),]
    public class GameUtilitiesService : bgs.protocol.game_utilities.v1.GameUtilitiesService, IServerService
    {
        private static readonly Logger Logger = LogManager.CreateLogger();
        public static ulong counter { get; set; }

        public override void ProcessClientRequest(IRpcController controller, ClientRequest request,
            Action<ClientResponse> done)
        {
            ClientResponse.Builder builder = ClientResponse.CreateBuilder();
            var attr = bgs.protocol.Attribute.CreateBuilder();
            int messageId = (int)request.GetAttribute(1).Value.IntValue;

#if DEBUG
            if (messageId != 270)
                Logger.Debug($"$[olive]$ProcessClientRequest({messageId})$[/]$");
#endif
            switch (((HandlerController)controller).Client.Account.GameAccount.ProgramField.Value)
            {
                case "D3":
                    switch (messageId)
                    {
                        case 0:
                            ByteString digest = OnHeroDigestListRequest(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(digest));
                            break;
                        case 1:
                            ByteString hero = OnHeroCreateParams(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (hero != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(hero));
                            else
                                ((HandlerController)controller).Status = 17;
                            break;
                        case 2:
                            ByteString hero1 = OnHeroDeleteParams(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (hero1 != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(hero1));
                            else
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 3:
                            ByteString switchHero = SwitchCharRequest(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (switchHero != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(switchHero));
                            else
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 4:
                            SaveBanner(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            var attrId = bgs.protocol.Attribute.CreateBuilder()
                                .SetName("CustomMessageId")
                                .SetValue(Variant.CreateBuilder().SetIntValue(5).Build())
                                .Build();
                            builder.AddAttribute(attrId);
                            break;
                        case 5:
                            if (!OnRenameHero(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue))
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 6:
                            ByteString loginData = OnInitialLoginDataRequest(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(loginData));
                            break;
                        case 7:
                            var getAccountSettings = GetGameAccountSettings(((HandlerController)controller).Client);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(getAccountSettings)
                                .Build());
                            break;
                        case 8:
                            var setAccountSettings = SetGameAccountSettings(
                                D3.GameMessage.SetGameAccountSettings.ParseFrom(request.GetAttribute(2).Value
                                    .MessageValue), ((HandlerController)controller).Client);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(setAccountSettings)
                                .Build());
                            break;
                        case 9:
                            ByteString toonSettings = OnGetToonSettings(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(toonSettings));
                            break;
                        case 10:
                            ByteString setToonSettings = OnSetToonSettings(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(setToonSettings));
                            break;
                        case 11:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                ((HandlerController)controller).Client.Account.GameAccount.Digest.ToByteString()));
                            break;
                        case 14:
                            var getprofile1 = CollectProfiles(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(getprofile1));
                            break;
                        case 15:
                            var heroprofs = GetHeroProfs(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(heroprofs));
                            break;
                        case 16:
                            ByteString prefs = OnGetAccountPrefs(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(prefs));
                            break;
                        case 17:
                            ByteString setPrefs = OnSetAccountPrefs(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(setPrefs));
                            break;
                        case 18:
                            OnSaveTutorialFlags(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ByteString.Empty));
                            break;
                        case 19:
                            ByteString CurrentToon = GetCollectionAccout(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(CurrentToon));
                            break;
                        case 22:
                            // The 2.8 client adds the restored hero to its list from this answer, the hero's digest,
                            // and asks for nothing else: an empty answer listed it as "Invalid", no answer not at all.
                            ByteString restored = OnUndeleteHero(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (restored != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(restored));
                            else
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 23:
                            var herodeadprofs = GetDeadedHeroProfs(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(herodeadprofs));

                            var attr2 = bgs.protocol.Attribute.CreateBuilder();
                            var heroAddedDigests = GetDeadedHeroDigests(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr2.SetValue(Variant.CreateBuilder().SetMessageValue(heroAddedDigests));
                            attr2.SetName("CustomMessage2");
                            builder.AddAttribute(attr2);
                            break;
                        case 24:
                            ByteString archived = OnArchiveHardcore(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (archived != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(archived));
                            else
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 25:
                            ByteString deletedDigest = OnGetDeletedHero(((HandlerController)controller).Client);
                            if (deletedDigest != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(deletedDigest));
                            break;
                        case 26:
                            if (!OnDeleteFallenHero(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue))
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 27:
                            var reset = ResetStoryProgress(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (reset != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(reset));
                            break;
                        case 28:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ByteString.Empty));
                            break;
                        case 29:
                            ByteString Current1 = SetCollection(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(Current1));
                            break;
                        case 30:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(OnGetNumPlayers()));
                            break;
                        case 31:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                OnGetHeroAttributes(((HandlerController)controller).Client,
                                    request.GetAttribute(2).Value.MessageValue)));
                            break;
                        case 32:
                            ByteString ChallengeRift = GetChallengeRift(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ChallengeRift));
                            break;
                        case 33:
                            ByteString RebirthResponse = RebirthMethod(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (RebirthResponse != null)
                                attr.SetValue(Variant.CreateBuilder().SetMessageValue(RebirthResponse));
                            else
                                ((HandlerController)controller).Status = 300001;
                            break;
                        case 41:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(TransferAccountResponse.CreateBuilder()
                                .SetLocalAccountId(D3.OnlineService.GameAccountHandle.CreateBuilder()
                                    .SetId((uint)((HandlerController)controller).Client.Account.GameAccount.PersistentID)
                                    .SetProgram(17459).SetRegion(1))
                                .SetToken(0)
                                .SetStatus(1)
                                .Build().ToByteString()));
                            break;
                        case 120:
                            ByteString CreatedGuild = CreateGuild(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(CreatedGuild));
                            break;
                        case 121:
                            ByteString GSuggest = GuildInvit(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(GSuggest).Build());
                            break;
                        case 122:
                            ByteString InvitedToGuild = AcceptInviteToGuild(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(InvitedToGuild));
                            break;
                        case 124:
                            GuildSetMOTD(((HandlerController)controller).Client,
                                GuildSetMotd.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 125:
                            GuildSetNews(((HandlerController)controller).Client,
                                D3.GameMessage.GuildSetNews.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 127:
                            GuildModifyRankHandler(((HandlerController)controller).Client,
                                GuildModifyRank.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 129:
                            var promote = GuildPromoteMember(((HandlerController)controller).Client,
                                D3.GameMessage.GuildPromoteMember.ParseFrom(request.GetAttribute(2).Value
                                    .MessageValue));
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(promote).Build());
                            break;
                        case 130:
                            var demote = GuildDemoteMember(((HandlerController)controller).Client,
                                D3.GameMessage.GuildDemoteMember.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(demote).Build());
                            break;
                        case 131:
                            GuildSetMemberNoteHandler(((HandlerController)controller).Client,
                                GuildSetPlayerNote.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 132:
                            ByteString ExitFrGuild = ExitFromGuild(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ExitFrGuild));
                            break;
                        case 133:
                            GuildKickMemberP(((HandlerController)controller).Client,
                                GuildKickMember.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 134:
                            GuildDisband(((HandlerController)controller).Client,
                                GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 136:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                GetGuildSummaries(GuildIds.ParseFrom(request.GetAttribute(2).Value.MessageValue))));
                            break;
                        case 138:
                            ByteString createCommunity = CreateCommunity(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(createCommunity));
                            break;
                        case 139:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                GetGuildExtendedInfo(GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue))));
                            break;
                        case 140:
                            GroupEnterChat(((HandlerController)controller).Client,
                                GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 141:
                            GroupExitChat(((HandlerController)controller).Client,
                                GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 144:
                            GuildSetDescription(((HandlerController)controller).Client,
                                D3.GameMessage.GuildSetDescription.ParseFrom(request.GetAttribute(2).Value
                                    .MessageValue));
                            break;
                        case 145:
                            GuildSetLeaderHandler(((HandlerController)controller).Client,
                                GuildSetLeader.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 146:
                            var inviteList = GetInviteList(((HandlerController)controller).Client,
                                GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(inviteList).Build());
                            break;
                        case 147:
                            GuildCancelInvite(((HandlerController)controller).Client,
                                D3.GameMessage.GuildCancelInvite.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 148:
                            ByteString guildSuggest = GuildSuggest(((HandlerController)controller).Client,
                                D3.GameMessage.GuildSuggest.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(guildSuggest));
                            break;
                        case 149:
                            GuildSuggestionResponse(((HandlerController)controller).Client,
                                D3.GameMessage.GuildSuggestionResponse.ParseFrom(request.GetAttribute(2).Value
                                    .MessageValue));
                            break;
                        case 150:
                            ByteString news = GuildFetchNews(((HandlerController)controller).Client,
                                D3.GameMessage.GuildFetchNews.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(news).Build());
                            break;
                        case 152:
                            GuildCancelInvite(((HandlerController)controller).Client,
                                D3.GameMessage.GuildCancelInvite.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 153:
                            GuildSetSearchSettingsHandler(((HandlerController)controller).Client,
                                GuildSetSearchSettings.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 154:
                            GuildEditNewsHandler(((HandlerController)controller).Client,
                                GuildEditNews.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 155:
                            GuildDeleteNewsHandler(((HandlerController)controller).Client,
                                GuildDeleteNews.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 156:
                            GuildLFM(((HandlerController)controller).Client,
                                GuildSetLFM.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 157:
                            GroupSetPrivacyHandler(((HandlerController)controller).Client,
                                GroupSetPrivacyLevel.ParseFrom(request.GetAttribute(2).Value.MessageValue));
                            break;
                        case 158:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                GetPlayerGuildsHandler(GetPlayerGuilds.ParseFrom(request.GetAttribute(2).Value.MessageValue))));
                            break;
                        case 159:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(
                                GuildFetchRosterHandler(GuildId.ParseFrom(request.GetAttribute(2).Value.MessageValue))));
                            break;
                        case 190:
                            ByteString guildSearch = SearchGuilds(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(guildSearch));
                            break;
                        case 200:
                            ByteString rating = GetRating(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            if (rating != null) attr.SetValue(Variant.CreateBuilder().SetMessageValue(rating));
                            break;
                        case 201:
                            ByteString ratingAlt = GetRatingAlt(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ratingAlt));
                            break;
                        case 202:
                            ByteString personalRating = GetRatingPersonal(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(personalRating));
                            break;
                        case 210:
                            ByteString storeResponse = CurrentStore(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(storeResponse));
                            break;
                        case 211:
                            ByteString storeResponse1 = CurrentStore1(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(storeResponse1));
                            break;
                        case 212:
                            ByteString currentWalletResponse = CurrentWallet(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(currentWalletResponse));
                            break;
                        case 213:
                            ByteString currentPrimaryWalletResponse = CurrentPrimaryWallet(
                                ((HandlerController)controller).Client, request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(currentPrimaryWalletResponse));
                            break;
                        case 214:
                        case 215:
                        case 217:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ByteString.Empty));
                            break;
                        case 216:
                            ByteString test = TestRequest(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(test));
                            break;
                        case 230:
                            var GetAchievementsSnapshot = CollectAchivementsSnapshot(
                                ((HandlerController)controller).Client, request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(GetAchievementsSnapshot));
                            break;
                        case 250:
                            ByteString SwitchParams = SwitchParameters(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(SwitchParams));
                            break;
                        case 270:
                            ByteString TestResponse = SendWarden3Custom(((HandlerController)controller).Client,
                                request.GetAttribute(2).Value.MessageValue);
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(TestResponse));
                            break;
                        case 271:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ByteString.Empty));
                            break;
                        case 290:
                            attr.SetValue(Variant.CreateBuilder().SetMessageValue(ByteString.Empty));
                            break;
                        default:
                            Logger.Warn("GameUtilities: no handler for client request {0} from {1}.", messageId,
                                ((HandlerController)controller).Client.Account?.GameAccount?.CurrentToon?.Name);
                            break;
                    }
                    if (messageId != 270)
                        Logger.Debug("GameUtilities client request {0}{1}", messageId, attr.HasValue ? "" : " (no payload in the answer)");

                    if (attr.HasValue)
                    {
                        attr.SetName("CustomMessage");
                        builder.AddAttribute(attr);
                    }

                    break;
            }

            done(builder.Build());

            if (messageId == 6)
            {
                var LogTask = new InitialLoginTask(((HandlerController)controller).Client);
                LogTask.run();
            }
        }

        #region Service Methods

        public override void GetAchievementsFile(IRpcController controller, GetAchievementsFileRequest request,
            Action<GetAchievementsFileResponse> done)
        {
            var h = AchievementManager.ContentHandle();
            var bgsHandle = bgs.protocol.ContentHandle.CreateBuilder()
                .SetRegion(0x5553)
                .SetUsage(0x61636875)
                .SetHash(ByteString.CopyFrom(Convert.FromHexString(h.Hash)))
                .SetProtoUrl(h.ProtoUrl)
                .Build();
            done(GetAchievementsFileResponse.CreateBuilder().SetContentHandle(bgsHandle).Build());
        }

        public override void GetAllValuesForAttribute(IRpcController controller,
            GetAllValuesForAttributeRequest request, Action<GetAllValuesForAttributeResponse> done)
        {
            done(GetAllValuesForAttributeResponse.DefaultInstance);
        }

        public override void GetPlayerVariables(IRpcController controller, GetPlayerVariablesRequest request,
            Action<GetPlayerVariablesResponse> done)
        {
            done(GetPlayerVariablesResponse.DefaultInstance);
        }

        public override void OnGameAccountOffline(IRpcController controller, GameAccountOfflineNotification request,
            Action<NO_RESPONSE> done)
        {
            done(NO_RESPONSE.DefaultInstance);
        }

        public override void OnGameAccountOnline(IRpcController controller, GameAccountOnlineNotification request,
            Action<NO_RESPONSE> done)
        {
            done(NO_RESPONSE.DefaultInstance);
        }

        public override void PresenceChannelCreated(IRpcController controller, PresenceChannelCreatedRequest request,
            Action<NoData> done)
        {
            done(NoData.DefaultInstance);
        }

        public override void ProcessServerRequest(IRpcController controller, ServerRequest request,
            Action<ServerResponse> done)
        {
            done(ServerResponse.DefaultInstance);
        }

        #endregion

        #region Diablo 3

        #region Rating system

        private ByteString GetRatingPersonal(BattleClient client, ByteString data)
        {
            var request = LeaderboardGetHeroSnapshot.ParseFrom(data);
            var response = LeaderboardGetHeroSnapshotResponse.CreateBuilder();
            bool season = false;
            bool hardcore = false;
            ToonClass neededClass = 0;
            switch (request.LeaderboardId)
            {
                case 1:
                    break;
                case 2:
                    neededClass = ToonClass.Barbarian;
                    break;
                case 3:
                    neededClass = ToonClass.Crusader;
                    break;
                case 4:
                    neededClass = ToonClass.DemonHunter;
                    break;
                case 5:
                    neededClass = ToonClass.Monk;
                    break;
                case 6:
                    neededClass = ToonClass.WitchDoctor;
                    break;
                case 7:
                    neededClass = ToonClass.Wizard;
                    break;
                case 8:
                    neededClass = ToonClass.Necromancer;
                    break;

                case 10:
                    break;
                case 11:
                    break;
                case 12:
                    break;
                case 30:
                    break;
                case 31:
                    break;
                case 32:
                    break;
                case 33:
                    break;
                default:
                    break;
            }

            switch (request.ScopeId)
            {
                case 3: break;
                case 2:
                    hardcore = true;
                    break;
                case 5:
                    season = true;
                    break;
                case 4:
                    season = true;
                    hardcore = true;
                    break;
            }

            var gameAccount = GameAccountManager.GetAccountByPersistentID(request.GameAccountId);
            if (gameAccount == null)
                return response.Build().ToByteString();
            var heroes = ToonManager.GetToonsForGameAccount(gameAccount);
            Toon hero = null;
            byte upLevel = 0;
            int idx = -1;
            if (heroes.Count > 0)
            {
                for (int i = 0; i < heroes.Count; i++)
                {
                    if (season && !heroes[i].IsSeasoned) continue;
                    if (hardcore && !heroes[i].IsHardcore) continue;
                    if (heroes[i].Class != neededClass && (uint)neededClass != 0) continue;
                    if (upLevel > heroes[i].Level) continue;
                    upLevel = heroes[i].Level;
                    idx = i;
                }

                if (idx > -1)
                    hero = heroes[idx];
            }

            if (hero != null)
            {
                var Snapshot = D3.Leaderboard.HeroSnapshot.CreateBuilder()
                    .SetHeroId(hero.D3EntityId)
                    .AddCosmeticItems(D3.Leaderboard.HeroCosmeticItem.CreateBuilder().SetCosmeticVisualInventorySlot(1)
                        .SetGbid(hero.Cosmetic1))
                    .AddCosmeticItems(D3.Leaderboard.HeroCosmeticItem.CreateBuilder().SetCosmeticVisualInventorySlot(2)
                        .SetGbid(hero.Cosmetic2))
                    .AddCosmeticItems(D3.Leaderboard.HeroCosmeticItem.CreateBuilder().SetCosmeticVisualInventorySlot(3)
                        .SetGbid(hero.Cosmetic3))
                    .AddCosmeticItems(D3.Leaderboard.HeroCosmeticItem.CreateBuilder().SetCosmeticVisualInventorySlot(4)
                        .SetGbid(hero.Cosmetic4));
                var skills = hero.DbActiveSkills;
                if (skills != null)
                {
                    Snapshot.SetActiveSkills(SkillsWithRunes.CreateBuilder()
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill0).SetRuneType(skills.Rune0))
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill1).SetRuneType(skills.Rune1))
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill2).SetRuneType(skills.Rune2))
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill3).SetRuneType(skills.Rune3))
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill4).SetRuneType(skills.Rune4))
                            .AddRunes(SkillWithRune.CreateBuilder().SetSkill(skills.Skill5).SetRuneType(skills.Rune5)))
                        .SetActiveTraits(PassiveSkills.CreateBuilder().AddSnoTraits(skills.Passive0)
                            .AddSnoTraits(skills.Passive1).AddSnoTraits(skills.Passive2)
                            .AddSnoTraits(skills.Passive3));
                }

                foreach (var item in hero.Profile.Equipment.ItemsList)
                {
                    int pos = 0;
                    switch ((item.ItemSlot - 272) / 16)
                    {
                        case 1:
                            pos = 0;
                            break;
                        case 2:
                            pos = 1;
                            break;
                        case 3:
                            pos = 5;
                            break;
                        case 4:
                            pos = 4;
                            break;
                        case 5:
                            pos = 3;
                            break;
                        case 7:
                            pos = 2;
                            break;
                        case 8:
                            pos = 6;
                            break;
                        case 9:
                            pos = 7;
                            break;
                        default:
                            int s = (item.ItemSlot - 272) / 16;
                            pos = 9;
                            break;
                    }

                    Snapshot.AddEquippedItems(D3.Leaderboard.HeroEquippedItem.CreateBuilder()
                        .SetGenerator(item.Generator)
                        .SetVisualInventorySlot(pos)
                    );
                }

                ;

                response.SetSnapshot(Snapshot);
            }

            return response.Build().ToByteString();
        }

        private ByteString GetRatingAlt(BattleClient client, ByteString data)
        {
            var request = LeaderboardFetchScores.ParseFrom(data);
            var response = LeaderboardFetchScoresResponse.CreateBuilder();
            bool season = false;
            bool hardcore = false;
            ToonClass neededClass = ToonClass.Unknown;
            switch (request.LeaderboardId)
            {
                case 1:
                    break;
                case 2:
                    neededClass = ToonClass.Barbarian;
                    break;
                case 3:
                    neededClass = ToonClass.Crusader;
                    break;
                case 4:
                    neededClass = ToonClass.DemonHunter;
                    break;
                case 5:
                    neededClass = ToonClass.Monk;
                    break;
                case 6:
                    neededClass = ToonClass.WitchDoctor;
                    break;
                case 7:
                    neededClass = ToonClass.Wizard;
                    break;
                case 8:
                    neededClass = ToonClass.Necromancer;
                    break;

                case 10:
                    break;
                case 11:
                    break;
                case 12:
                    break;
                case 30:
                case 31:
                case 32:
                case 33:
                default:
                    break;
            }

            switch (request.ScopeId)
            {
                case 3: break;
                case 2:
                    hardcore = true;
                    break;
                case 5:
                    season = true;
                    break;
                case 4:
                    season = true;
                    hardcore = true;
                    break;
            }

            foreach (var gameAccountId in request.GameAccountIdsList)
            {
                GameAccount gameAccount2 = GameAccountManager.GetAccountByPersistentID(gameAccountId);
                if (gameAccount2 == null) continue;

                var Heroes = ToonManager.GetToonsForGameAccount(gameAccount2);
                Toon Hero = null;
                byte upLevel = 0;
                int idx = -1;
                if (Heroes.Count > 0)
                {
                    for (int i = 0; i < Heroes.Count; i++)
                    {
                        if (season && !Heroes[i].IsSeasoned) continue;
                        if (hardcore && !Heroes[i].IsHardcore) continue;
                        if (Heroes[i].Class != neededClass && neededClass != ToonClass.Unknown) continue;
                        if (upLevel > Heroes[i].Level) continue;
                        upLevel = Heroes[i].Level;
                        idx = i;
                    }

                    if (idx > -1)
                        Hero = Heroes[idx];
                }

                if (Hero != null)
                    try
                    {
                        Account account = AccountManager.GetAccountByPersistentID(gameAccount2.AccountId);
                        if (account == null) continue;
                        var member = D3.Leaderboard.Member.CreateBuilder()
                            .SetAccountId(gameAccount2.AccountId)
                            .SetHeroSeasonCreated((uint)Hero.SeasonCreated)
                            .SetBattleTag(account.BattleTagName)
                            .SetHeroAltLevel((uint)gameAccount2.DBGameAccount.ParagonLevel)
                            .SetHeroFlags((uint)Hero.Flags)
                            .SetHeroLevel((uint)Hero.Level)
                            .SetHeroGbidClass((uint)Hero.ClassId)
                            .SetHeroName(Hero.Name)
                            .SetHeroSnapshotAvailable(true)
                            .SetHeroVisualEquipment(Hero.Digest.VisualEquipment);
                        if (gameAccount2.Clan != null)
                        {
                            member.SetClanId(gameAccount2.Clan.GuildId.GuildId_).SetClanTag(gameAccount2.Clan.Prefix)
                                .SetClanName(gameAccount2.Clan.Name);
                        }

                        response
                            .AddEntry(D3.Leaderboard.Score.CreateBuilder()
                                .SetGameAccountId(gameAccount2.AccountId)
                                .SetScore_((ulong)Hero.Level +
                                           (ushort)gameAccount2.DBGameAccount.ParagonLevel)
                                .SetScoreBand(5)
                                .SetLeaderboardId(request.LeaderboardId)
                                .SetScopeId(request.ScopeId)
                                .SetTimestamp(DateTimeExtensions.ToUnixTime(DateTime.UtcNow))
                                .SetMetadata(D3.Leaderboard.Metadata.CreateBuilder()
                                    .SetAct1TimeMs(0)
                                    .SetAct2TimeMs(0)
                                    .SetAct3TimeMs(0)
                                    .SetAct4TimeMs(0)
                                    .SetAct5TimeMs(0)
                                    .SetLevelSeed(0)
                                    .SetCheated(false)
                                    .AddTeamMember(member)
                                    .SetChallengeData(D3.Leaderboard.WeeklyChallengeData.CreateBuilder()
                                        .SetBnetAccountId(unchecked((uint)account.BnetEntityId.Low))
                                        .SetGameAccountId(GameAccountHandle.CreateBuilder()
                                            .SetId(unchecked((uint)gameAccount2.BnetEntityId.Low)).SetProgram(17459)
                                            .SetRegion(1))
                                        .SetHeroSnapshot(D3.Hero.SavedDefinition.CreateBuilder().SetVersion(905)
                                            .SetDigest(Hero.Digest)
                                            .SetSavedAttributes(D3.AttributeSerializer.SavedAttributes.CreateBuilder()))
                                        .SetAccountSnapshot(D3.Account.SavedDefinition.CreateBuilder().SetVersion(905)
                                            .SetDigest(gameAccount2.Digest))
                                        .SetRiftSnapshot(D3.Leaderboard.RiftSnapshot.CreateBuilder()
                                            .SetRiftSeed(2342341)
                                            .SetRiftTier(1)
                                            .SetSnoDungeonFinder(1)
                                            .SetSnoBoss(1)
                                            .SetDeprecatedCompletionSeconds(10)
                                            .SetNumDeaths(1)))
                                ));
                    }
                    catch (Exception ex)
                    {
                        Logger.ErrorException(ex, "Error while creating leaderboard entry");
                    }
            }

            return response.Build().ToByteString();
        }

        // The 2.8.0 client asks for 1000 or 1004 entries from offset 0 and shows them in the order they arrive.
        private const uint MaxLeaderboardEntries = 1004;

        internal ByteString GetRating(BattleClient client, ByteString data)
        {
            LeaderboardList request = LeaderboardList.ParseFrom(data);
            bool season = false;
            bool hardcore = false;
            ToonClass neededClass = ToonClass.Unknown;
            switch (request.LeaderboardId)
            {
                case 1:
                    break;
                case 2:
                    neededClass = ToonClass.Barbarian;
                    break;
                case 3:
                    neededClass = ToonClass.Crusader;
                    break;
                case 4:
                    neededClass = ToonClass.DemonHunter;
                    break;
                case 5:
                    neededClass = ToonClass.Monk;
                    break;
                case 6:
                    neededClass = ToonClass.WitchDoctor;
                    break;
                case 7:
                    neededClass = ToonClass.Wizard;
                    break;
                case 8:
                    neededClass = ToonClass.Necromancer;
                    break;

                case 10:
                    break;
                case 11:
                    break;
                case 12:
                    break;
                case 30:
                case 31:
                case 32:
                case 33:
                default:
                    break;
            }

            switch (request.ScopeId)
            {
                case 3: break;
                case 2:
                    hardcore = true;
                    break;
                case 5:
                    season = true;
                    break;
                case 4:
                    season = true;
                    hardcore = true;
                    break;
            }

            var result = LeaderboardListResponse.CreateBuilder()
                    .SetLimit(request.Limit)
                    .SetOffset(request.Offset)
                    .SetVersion(request.Version)
                ;

            List<ulong> accountIds;
            int total;
            Dictionary<ulong, DBGameAccount> rows;
            HashSet<ulong> soloRiftAccounts;
            Dictionary<ulong, List<Toon>> toonsOf;
            var heroes = new Dictionary<ulong, Toon>();
            Func<Toon, D3.Hero.Digest> digestOf;
            try
            {
                (accountIds, total) = ToonManager.GetLeaderboardAccounts(season, hardcore, neededClass, request.Offset,
                    Math.Min(request.Limit, MaxLeaderboardEntries));
                var ids = accountIds.ToArray();
                rows = DBSessions.SessionQueryWhere<DBGameAccount>(a => a.Id.IsIn(ids)).ToDictionary(a => a.Id);
                soloRiftAccounts = DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id.IsIn(ids) && t.HighestSoloRift > 0)
                    .Select(t => t.DBGameAccount.Id).ToHashSet();
                toonsOf = ToonManager.GetToonsByGameAccount(ids);
                foreach (var (accountId, toons) in toonsOf)
                {
                    var best = toons.Where(t => (!season || t.IsSeasoned) && (!hardcore || t.IsHardcore) &&
                                                (neededClass == ToonClass.Unknown || t.Class == neededClass))
                        .OrderBy(t => t.Level).LastOrDefault();
                    if (best != null) heroes.Add(accountId, best);
                }
                digestOf = Toon.LoadDigests(heroes.Values);
            }
            catch (Exception e)
            {
                // Without a payload the client shows its leaderboard error. Without any answer it keeps waiting.
                Logger.WarnException(e, "Could not read the leaderboard.");
                return null;
            }

            foreach (var accountId in accountIds)
            {
                if (heroes.TryGetValue(accountId, out var hero))
                    try
                    {
                        var row = rows[accountId];
                        GameAccount gameAccount = GameAccountManager.GetGameAccountByDBGameAccount(row);
                        Account account = AccountManager.GetAccountByPersistentID(gameAccount.AccountId);
                        var digest = digestOf(hero);
                        var clan = gameAccount.Clan;
                        var member = D3.Leaderboard.Member.CreateBuilder()
                            .SetAccountId((uint)gameAccount.D3GameAccountId.IdLow)
                            .SetHeroSeasonCreated((uint)hero.SeasonCreated)
                            .SetBattleTag(account.BattleTagName)
                            .SetHeroAltLevel((uint)row.ParagonLevel)
                            .SetHeroFlags((uint)hero.Flags)
                            .SetHeroLevel((uint)hero.Level)
                            .SetHeroGbidClass((uint)hero.ClassId)
                            .SetHeroName(hero.Name)
                            .SetHeroSnapshotAvailable(true)
                            .SetHeroVisualEquipment(digest.VisualEquipment);
                        if (clan != null)
                        {
                            member.SetClanId(clan.GuildId.GuildId_).SetClanTag(clan.Prefix)
                                .SetClanName(clan.Name);
                        }

                        result
                            .AddEntry(D3.Leaderboard.Slot.CreateBuilder()
                                .SetGameAccountId(gameAccount.AccountId)
                                .SetScore((ulong)hero.Level +
                                          (ulong)row.ParagonLevel)
                                .SetTimestamp(DateTime.UtcNow.ToUnixTime())
                                .SetMetadata(D3.Leaderboard.Metadata.CreateBuilder()
                                    .SetAct1TimeMs(0)
                                    .SetAct2TimeMs(0)
                                    .SetAct3TimeMs(0)
                                    .SetAct4TimeMs(0)
                                    .SetAct5TimeMs(0)
                                    .SetLevelSeed(1)
                                    .SetChallengeData(D3.Leaderboard.WeeklyChallengeData.CreateBuilder()
                                        .SetBnetAccountId(unchecked((uint)account.BnetEntityId.Low))
                                        .SetGameAccountId(GameAccountHandle.CreateBuilder()
                                            .SetId(unchecked((uint)gameAccount.BnetEntityId.Low)).SetProgram(17459)
                                            .SetRegion(1))
                                        .SetHeroSnapshot(D3.Hero.SavedDefinition.CreateBuilder().SetVersion(905)
                                            .SetDigest(digest)
                                            .SetSavedAttributes(D3.AttributeSerializer.SavedAttributes.CreateBuilder()))
                                        .SetAccountSnapshot(D3.Account.SavedDefinition.CreateBuilder().SetVersion(905)
                                            .SetDigest(gameAccount.BuildDigest(row,
                                                (gameAccount.CurrentToon ?? toonsOf[accountId][0]).D3EntityId,
                                                soloRiftAccounts.Contains(accountId)))
                                        )
                                        .SetRiftSnapshot(D3.Leaderboard.RiftSnapshot.CreateBuilder()
                                            .SetRiftSeed(2342341)
                                            .SetRiftTier(1)
                                            .SetSnoDungeonFinder(1)
                                            .SetSnoBoss(1)
                                            .SetNumDeaths(1)
                                            .SetCompletionMilliseconds(5000)
                                            .SetDeprecatedCompletionSeconds(500)
                                            .AddFloors(D3.Leaderboard.RiftFloor.CreateBuilder().SetSnoWorld(-1)
                                                .SetPopulationHash(10))
                                        )
                                    )
                                    .SetCheated(false)
                                    .AddTeamMember(member)
                                ));
                    }
                    catch
                    {
                    }
            }

            result.SetLimit(request.HasLimit ? request.Limit : 1004).SetTotalLeaderboardEntries((uint)total);
            return result.Build().ToByteString();
        }

        #endregion

        #region Character List Request

        internal ByteString OnHeroDigestListRequest(BattleClient client, ByteString data)
        {
            HeroDigestListRequest request = HeroDigestListRequest.ParseFrom(data);
            HeroDigestListResponse.Builder builder = HeroDigestListResponse.CreateBuilder();
            var toons = request.ToonIdList.Select(id => ToonManager.GetToonByLowId(id)).Where(t => t != null).ToList();
            var digestOf = Toon.LoadDigests(toons);
            foreach (var toon in toons)
                builder.AddDigestList(digestOf(toon));

            return builder.Build().ToByteString();
        }

        #endregion

        #region Create/Delete/Switch Character

        private ByteString OnHeroCreateParams(BattleClient client, ByteString data)
        {
            HeroCreateParams createParams = HeroCreateParams.ParseFrom(data);
            if (string.IsNullOrWhiteSpace(createParams.Name))
                return null;

            var newToon = ToonManager.CreateNewToon(createParams.Name.Trim(), createParams.GbidClass,
                createParams.IsFemale ? ToonFlags.Female : ToonFlags.Male, 1, createParams.IsHardcore,
                client.Account.GameAccount, createParams.IsSeason ? 1 : 0);
            return CreateHeroResponse.CreateBuilder().SetHeroId(newToon.D3EntityId.IdLow).Build().ToByteString();
        }

        private ByteString OnHeroDeleteParams(BattleClient client, ByteString data)
        {
            var deleteParams = DeleteHero.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(deleteParams.HeroId);
            if (toon == null || toon.Deleted || toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return null;

            ToonManager.DeleteToon(toon);
            client.Account.GameAccount.NotifyUpdate();
            return ByteString.Empty;
        }

        private ByteString SwitchCharRequest(BattleClient client, ByteString data)
        {
            var request = GetToonSettings.ParseFrom(data);

            var oldToon = client.Account.GameAccount.CurrentToon;
            var newToon = ToonManager.GetToonByLowId(request.HeroId);
            if (newToon == null || newToon.Deleted || newToon.Archieved ||
                newToon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return null;

            if (oldToon != newToon)
            {
                client.Account.GameAccount.CurrentToon = newToon;
                client.Account.GameAccount.NotifyUpdate();
            }

            var response = SelectHero.CreateBuilder().SetHeroId(request.HeroId);
            return response.Build().ToByteString();
        }

        private bool OnRenameHero(BattleClient client, ByteString data)
        {
            var request = RenameHero.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon == null || toon.Deleted || toon.Archieved ||
                toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return false;

            var newName = request.NewName?.Trim();
            if (string.IsNullOrWhiteSpace(newName))
                return false;

            toon.Rename(newName);
            return true;
        }

        private void OnSaveTutorialFlags(BattleClient client, ByteString data)
        {
            var request = TutorialFlags.ParseFrom(data);
            if (request.HasSeenTutorials)
                client.Account.GameAccount.SeenTutorials = request.SeenTutorials.ToByteArray();
        }

        private ByteString OnUndeleteHero(BattleClient client, ByteString data)
        {
            var request = UndeleteHero.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.UndeleteHeroId);
            if (toon == null || !toon.Deleted || toon.Archieved ||
                toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return null;

            if (request.HasReplaceHeroId && request.ReplaceHeroId != 0 && request.ReplaceHeroId != request.UndeleteHeroId)
            {
                var replace = ToonManager.GetToonByLowId(request.ReplaceHeroId);
                if (replace != null && !replace.Deleted && replace.GameAccount.PersistentID == client.Account.GameAccount.PersistentID)
                    ToonManager.DeleteToon(replace);
            }

            toon.Deleted = false;
            client.Account.GameAccount.NotifyUpdate();
            return toon.Digest.ToByteString();
        }

        private ByteString OnGetDeletedHero(BattleClient client)
        {
            var deleted = ToonManager.GetDeletedToon(client.Account.GameAccount);
            return deleted != null ? deleted.Digest.ToByteString() : null;
        }

        private ByteString OnArchiveHardcore(BattleClient client, ByteString data)
        {
            var request = ArchiveHardcore.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon == null || toon.Deleted || toon.Archieved || !toon.IsHardcore || !toon.Dead ||
                toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return null;

            toon.Archieved = true;
            if (client.Account.GameAccount.CurrentToon?.PersistentID == toon.PersistentID)
                client.Account.GameAccount.CurrentToon = client.Account.GameAccount.Toons.FirstOrDefault();
            client.Account.GameAccount.NotifyUpdate();
            return ArchiveHardcoreResponse.CreateBuilder().SetHeroId(toon.D3EntityId.IdLow).Build().ToByteString();
        }

        private bool OnDeleteFallenHero(BattleClient client, ByteString data)
        {
            var request = DeleteFallenHero.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon == null || !toon.Archieved || toon.DbToon.ChallengeHero ||
                toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return false;

            toon.Archieved = false;
            toon.Deleted = true;
            return true;
        }

        private ByteString OnGetNumPlayers()
        {
            int count = PlayerManager.OnlinePlayers.Count;
            return NumPlayersResponse.CreateBuilder().SetResult(count).Build().ToByteString();
        }

        private ByteString OnGetHeroAttributes(BattleClient client, ByteString data)
        {
            var request = GetHeroAttributesRequest.ParseFrom(data);
            var list = D3.Hero.BasicAttributeList.CreateBuilder();
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon != null)
            {
                list.AddAttributes(D3.AttributeSerializer.SavedAttribute.CreateBuilder().SetKey(153).SetValue(toon.Level));
            }
            return list.Build().ToByteString();
        }

        #endregion

        #region Login initialization

        private ByteString OnInitialLoginDataRequest(BattleClient client, ByteString data)
        {
            var req = InitialLoginDataRequest.ParseFrom(data);

            InitialLoginDataQueuedResponse.Builder res = InitialLoginDataQueuedResponse.CreateBuilder();
            res.SetServiceId(1)
                .SetTimeoutTickInterval(2000);

            return res.Build().ToByteString();
        }

        #endregion

        #region Banner editing

        private bool SaveBanner(BattleClient client, ByteString data)
        {
            Logger.Debug("SaveBannerConfiguration()");
            var bannerConfig = SaveBannerConfiguration.ParseFrom(data);

            if (client.Account.GameAccount.BannerConfigurationField.Value == bannerConfig.Banner)
                return false;
            else
            {
                client.Account.GameAccount.BannerConfiguration = bannerConfig.Banner;
                client.Account.GameAccount.NotifyUpdate();
            }

            return true;
        }

        #endregion

        #region Guild system

        private ByteString CreateGuild(BattleClient client, ByteString data)
        {
            GuildCreate request = GuildCreate.ParseFrom(data);
            var guild = GuildManager.CreateNewGuild(client.Account.GameAccount, request.Name, request.Tag, true, 0,
                request.LookingForMembers, request.Language);
            if (guild != null)
            {
                return guild.GuildId.ToByteString();
            }
            else
                return ByteString.Empty;
        }

        private ByteString SearchGuilds(BattleClient client, ByteString data)
        {
            GuildSearch request = GuildSearch.ParseFrom(data);
            Logger.MethodTrace(request.ToString());
            var builder = D3.Guild.GuildSearchResultList.CreateBuilder();

            List<Guild> allGuilds = request.ClanOrGroup == 1 ? GuildManager.GetCommunities() : GuildManager.GetClans();
            foreach (var guild in allGuilds)
            {
                if (guild.Disbanded) continue;
                if (request.HasName && !guild.Name.ToLower().Contains(request.Name.ToLower())) continue;

                var guildData = D3.Guild.GuildSearchResult.CreateBuilder()
                    .SetGuildId(guild.PersistentId)
                    .SetGuildName(guild.FullName)
                    .SetCategory(guild.Category)
                    .SetRequiresInvite(guild.IsInviteRequired)
                    .SetTotalMembers((uint)guild.Members.Count)
                    .SetLastActivity(guild.NewsTime)
                    .SetLastOfficerActivity(guild.NewsTime)
                    .SetLanguage(guild.Language);

                if (guild.Prefix != "")
                    guildData.SetGuildTag(guild.Prefix);

                builder.AddResults(guildData);
            }

            return builder.Build().ToByteString();
        }

        private ByteString AcceptInviteToGuild(BattleClient client, ByteString data)
        {
            GuildInviteResponse request = GuildInviteResponse.ParseFrom(data);

            var guild = GuildManager.GetGuildById(request.GuildId);
            var gameAccount = client.Account.GameAccount;
            if (guild != null)
            {
                if (request.Result == false)
                {
                    gameAccount.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                }
                else
                {
                    if (gameAccount.GuildInvites.Any(i => i.GuildId == guild.PersistentId) || !guild.IsClan)
                    {
                        gameAccount.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                        guild.AddMember(gameAccount);
                    }
                }
            }

            return ByteString.Empty;
        }

        private void AcceptInviteToGuild(BattleClient client, GuildInviteResponse request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            var gameAccount = client.Account.GameAccount;
            if (guild != null)
            {
                if (request.Result == false)
                {
                    gameAccount.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                }
                else
                {
                    if (gameAccount.GuildInvites.Any(i => i.GuildId == guild.PersistentId) || !guild.IsClan)
                    {
                        gameAccount.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                        guild.AddMember(gameAccount);
                    }
                }
            }
        }

        private void GuildKickMemberP(BattleClient client, GuildKickMember request)
        {
            Logger.MethodTrace(request.ToString());

            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.Owner != null && client.Account.GameAccount.PersistentID == guild.Owner.PersistentID)
            {
                var gameAccount = GameAccountManager.GetAccountByPersistentID(request.MemberId);
                guild.RemoveMember(gameAccount);
            }
        }

        private void GuildDisband(BattleClient client, GuildId request)
        {
            Logger.MethodTrace(request.ToString());

            var guild = GuildManager.GetGuildById(request.GuildId_);
            if (guild != null && guild.Owner != null && client.Account.GameAccount.PersistentID == guild.Owner.PersistentID)
            {
                guild.Disband();
            }
        }

        private ByteString ExitFromGuild(BattleClient client, ByteString data)
        {
            var request = GuildId.ParseFrom(data);
            var guild = GuildManager.GetGuildById(request.GuildId_);
            var gameAccount = client.Account.GameAccount;
            if (guild != null && guild.HasMember(gameAccount))
            {
                if (guild.Owner != null && guild.Owner.PersistentID == gameAccount.PersistentID)
                {
                    var nextLeader = guild.Members.Keys.FirstOrDefault(m => m.PersistentID != gameAccount.PersistentID);
                    if (nextLeader != null)
                        guild.SetLeader(nextLeader);
                    else
                    {
                        guild.Disband();
                        return ByteString.Empty;
                    }
                }
                guild.RemoveMember(gameAccount);
            }
            return ByteString.Empty;
        }

        private void GuildModifyRankHandler(BattleClient client, GuildModifyRank request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
                guild.SetPermissions(request.RankId, request.Name, request.Permission);
        }

        private void GuildSetMemberNoteHandler(BattleClient client, GuildSetPlayerNote request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            var target = GameAccountManager.GetAccountByPersistentID(request.MemberId);
            if (guild != null && target != null && guild.HasMember(client.Account.GameAccount) && guild.HasMember(target))
                guild.SetMemberNote(target, request.Note ?? "");
        }

        private ByteString GetGuildSummaries(GuildIds request)
        {
            var response = GuildSummariesResponse.CreateBuilder();
            foreach (var gid in request.GuildIds_List)
            {
                var guild = GuildManager.GetGuildById(gid);
                var entry = GuildSummaryResolution.CreateBuilder().SetGuildId(gid);
                if (guild != null && !guild.Disbanded)
                    entry.SetErrorCode(0).SetSummary(guild.Summary);
                else
                    entry.SetErrorCode(1);
                response.AddGuildSummaries(entry);
            }
            return response.Build().ToByteString();
        }

        private ByteString GetGuildExtendedInfo(GuildId request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId_);
            if (guild == null || guild.Disbanded)
                return D3.Guild.ExtendedInfo.DefaultInstance.ToByteString();

            var info = D3.Guild.ExtendedInfo.CreateBuilder()
                .SetGuildId(guild.PersistentId)
                .SetDescription(guild.Description ?? "")
                .SetLeaderId(guild.Owner?.PersistentID ?? 0);
            foreach (var pair in guild.Members)
                if (pair.Value.Rank <= 2)
                    info.AddOfficers(pair.Key.PersistentID);
            return info.Build().ToByteString();
        }

        private void GroupEnterChat(BattleClient client, GuildId request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId_);
            if (guild == null || guild.Disbanded || guild.IsClan) return;
            if (!guild.GroupChatChannel.HasUser(client))
                guild.GroupChatChannel.AddMember(client);
        }

        private void GroupExitChat(BattleClient client, GuildId request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId_);
            if (guild == null || guild.IsClan) return;
            if (guild.GroupChatChannel.HasUser(client))
                guild.GroupChatChannel.RemoveMember(client, ChannelSystem.Channel.RemoveReason.Left);
        }

        private void GuildSetLeaderHandler(BattleClient client, GuildSetLeader request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            var target = GameAccountManager.GetAccountByPersistentID(request.MemberId);
            if (guild != null && target != null && guild.Owner != null && guild.Owner.PersistentID == client.Account.GameAccount.PersistentID)
                guild.SetLeader(target);
        }

        private void GuildSetSearchSettingsHandler(BattleClient client, GuildSetSearchSettings request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild == null || !guild.HasMember(client.Account.GameAccount)) return;
            guild.Category = request.SearchCategory;
            guild.Language = request.Language;
            var dbGuild = guild.DBGuild;
            dbGuild.Category = (int)request.SearchCategory;
            dbGuild.Language = (int)request.Language;
            DBSessions.SessionUpdate(dbGuild);
            guild.UpdateChannelAttributes();
        }

        private void GuildEditNewsHandler(BattleClient client, GuildEditNews request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild == null || !guild.HasMember(client.Account.GameAccount)) return;
            var news = DBSessions.SessionGet<DBGuildNews>(request.NewsId);
            if (news == null || news.DBGuild.Id != guild.PersistentId) return;
            news.Data = request.NewsData.ToByteArray();
            news.Time = DateTime.Now.ToBlizzardEpoch();
            DBSessions.SessionUpdate(news);
            guild.NewsTime = news.Time;
            guild.UpdateChannelAttributes();
        }

        private void GuildDeleteNewsHandler(BattleClient client, GuildDeleteNews request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild == null || !guild.HasMember(client.Account.GameAccount)) return;
            var news = DBSessions.SessionGet<DBGuildNews>(request.NewsId);
            if (news == null || news.DBGuild.Id != guild.PersistentId) return;
            DBSessions.SessionDelete(news);
            guild.NewsTime = DateTime.Now.ToBlizzardEpoch();
            guild.UpdateChannelAttributes();
        }

        private void GroupSetPrivacyHandler(BattleClient client, GroupSetPrivacyLevel request)
        {
            var guild = GuildManager.GetGuildById(request.GroupId);
            if (guild == null || !guild.HasMember(client.Account.GameAccount)) return;
            guild.IsInviteRequired = request.PrivacyLevel != 0;
            var dbGuild = guild.DBGuild;
            dbGuild.IsInviteRequired = guild.IsInviteRequired;
            DBSessions.SessionUpdate(dbGuild);
            guild.UpdateChannelAttributes();
        }

        private ByteString GetPlayerGuildsHandler(GetPlayerGuilds request)
        {
            var list = D3.Guild.GuildInfoList.CreateBuilder();
            var ga = GameAccountManager.GetAccountByPersistentID(request.TargetId);
            if (ga == null) return list.Build().ToByteString();

            var guilds = request.GuildCategory == 0
                ? (ga.Clan != null ? new[] { ga.Clan } : System.Array.Empty<Guild>())
                : ga.Communities.ToArray();

            foreach (var g in guilds)
            {
                if (g.Disbanded) continue;
                var info = D3.Guild.GuildInfo.CreateBuilder()
                    .SetGuildId(g.PersistentId)
                    .SetGuildCategory(g.Category)
                    .SetGuildLeaderId(g.Owner?.PersistentID ?? 0)
                    .SetName(g.FullName)
                    .SetSearchable(g.IsLFM)
                    .SetRequiresInvite(g.IsInviteRequired)
                    .SetMemberNewsTime(g.NewsTime)
                    .AddValidatedMemberIds(ga.PersistentID)
                    .SetRankId(g.GetRank(ga.PersistentID))
                    .SetTotalMembers((uint)g.Members.Count);
                if (!string.IsNullOrEmpty(g.Prefix)) info.SetTag(g.Prefix);
                list.AddGuilds(info);
            }
            return list.Build().ToByteString();
        }

        private ByteString GuildFetchRosterHandler(GuildId request)
        {
            var roster = D3.Guild.MemberList.CreateBuilder();
            var guild = GuildManager.GetGuildById(request.GuildId_);
            if (guild != null && !guild.Disbanded)
            {
                foreach (var pair in guild.Members)
                {
                    roster.AddMembers(D3.Guild.Member.CreateBuilder()
                        .SetAccountId(pair.Key.PersistentID)
                        .SetRankId((uint)pair.Value.Rank)
                        .SetNote(pair.Value.Note ?? "")
                        .SetNewsTime(guild.NewsTime)
                        .SetAchievementPoints(pair.Key.AchievementPoints));
                }
            }
            return roster.Build().ToByteString();
        }

        private ByteString GuildFetchNews(BattleClient client, GuildFetchNews request)
        {
            Logger.MethodTrace(request.ToString());
            var builder = D3.Guild.NewsList.CreateBuilder();

            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null)
            {
                var guild_news = DBSessions.SessionQueryWhere<DBGuildNews>(n => n.DBGuild.Id == guild.PersistentId);
                foreach (var news in guild_news)
                {
                    if (news.Time < request.NewsTime) continue;
                    var post = D3.Guild.News.CreateBuilder().SetNewsId(news.Id).SetAccountId(news.DBGameAccount.Id)
                        .SetNewsType((uint)news.Type).SetNewsTime(news.Time);
                    if (news.Type < 2 || news.Type == 8)
                        post.SetNewsData(ByteString.CopyFrom(news.Data));
                    builder.AddNewsProp(post);
                }

                return builder.Build().ToByteString();
            }
            else
                return ByteString.Empty;
        }

        private ByteString GuildPromoteMember(BattleClient client, GuildPromoteMember request)
        {
            Logger.MethodTrace(request.ToString());

            var guild = GuildManager.GetGuildById(request.GuildId);
            var account = GameAccountManager.GetAccountByPersistentID(request.MemberId);
            if (guild != null && guild.HasMember(account) && guild.HasMember(client.Account.GameAccount))
            {
                guild.PromoteMember(account);
                var builder = D3.Guild.Member.CreateBuilder()
                    .SetAccountId(account.PersistentID)
                    .SetRankId(guild.GetRank(account.PersistentID))
                    .SetNote(guild.GetMemberNote(account.PersistentID))
                    .SetNewsTime(guild.NewsTime)
                    .SetAchievementPoints(account.AchievementPoints);
                return builder.Build().ToByteString();
            }
            else
                return ByteString.Empty;
        }

        private ByteString GuildDemoteMember(BattleClient client, GuildDemoteMember request)
        {
            Logger.MethodTrace(request.ToString());

            var guild = GuildManager.GetGuildById(request.GuildId);
            var account = GameAccountManager.GetAccountByPersistentID(request.MemberId);
            if (guild != null && guild.HasMember(account) && guild.HasMember(client.Account.GameAccount))
            {
                guild.DemoteMember(account);
                var builder = D3.Guild.Member.CreateBuilder()
                    .SetAccountId(account.PersistentID)
                    .SetRankId(guild.GetRank(account.PersistentID))
                    .SetNote(guild.GetMemberNote(account.PersistentID))
                    .SetNewsTime(guild.NewsTime)
                    .SetAchievementPoints(account.AchievementPoints);
                return builder.Build().ToByteString();
            }
            else
                return ByteString.Empty;
        }

        private ByteString InviteToGuild(BattleClient client, ByteString data)
        {
            GuildInvite request = GuildInvite.ParseFrom(data);

            ;
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null)
            {
                var gameAccount = GameAccountManager.GetAccountByPersistentID(request.InviteeId);
                gameAccount.InviteToGuild(guild, client.Account.GameAccount);
            }

            return ByteString.Empty;
        }

        private void GuildSetMOTD(BattleClient client, GuildSetMotd request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
            {
                guild.MOTD = request.Motd;
                var dbGuild = guild.DBGuild;
                dbGuild.MOTD = request.Motd;
                DBSessions.SessionUpdate(dbGuild);
                guild.AddNews(client.Account.GameAccount, 5);
            }
        }

        private void GuildSetNews(BattleClient client, GuildSetNews request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
            {
                guild.AddNews(client.Account.GameAccount, 8, request.NewsData.ToByteArray());
            }
        }

        private ByteString GuildInvit(BattleClient client, ByteString data)
        {
            var test = GuildInvite.ParseFrom(data);
            var guild = GuildManager.GetGuildById(test.GuildId);
            if (guild != null)
            {
                GameAccount gameAccount = null;
                if (test.HasInviteeId && test.InviteeId != 0)
                    gameAccount = GameAccountManager.GetAccountByPersistentID(test.InviteeId);
                if (gameAccount == null && test.HasBattleTagOrEmail)
                {
                    var acc = AccountManager.GetAccountByBattletag(test.BattleTagOrEmail)
                        ?? AccountManager.GetAccountByEmail(test.BattleTagOrEmail);
                    if (acc != null)
                        gameAccount = GameAccountManager.GetAccountByPersistentID(acc.CurrentGameAccountId);
                }
                gameAccount?.InviteToGuild(guild, client.Account.GameAccount);
            }

            return ByteString.Empty;
        }

        private ByteString GuildSuggest(BattleClient client, GuildSuggest request)
        {
            var gameAccount = GameAccountManager.GetAccountByPersistentID(request.OtherAccountId);

            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.IsLFM)
            {
                guild.AddSuggestion(gameAccount, client.Account.GameAccount);
                gameAccount.InviteToGuild(guild, client.Account.GameAccount);
                return D3.Guild.InviteInfo.CreateBuilder()
                    .SetGuildId(guild.PersistentId)
                    .SetGuildName(guild.Name)
                    .SetInviterId(client.Account.GameAccount.PersistentID)
                    .SetCategory(guild.Category)
                    .SetInviteType(1U)
                    .SetExpireTime(3600).Build().ToByteString();
            }

            return ByteString.Empty;
        }

        private void GuildSetDescription(BattleClient client, GuildSetDescription request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
            {
                guild.Description = request.Description;
                var dbGuild = guild.DBGuild;
                dbGuild.Description = request.Description;
                DBSessions.SessionUpdate(dbGuild);
                guild.AddNews(client.Account.GameAccount, 6);
            }
        }

        private void GuildSuggestionResponse(BattleClient client, GuildSuggestionResponse request)
        {
            var builder = D3.GameMessage.GuildSuggestionResponse.CreateBuilder();
            var gameAccount = GameAccountManager.GetAccountByPersistentID(request.InviteeId);

            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null)
            {
                guild.RemoveSuggestion(gameAccount);
                gameAccount.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                if (request.Result)
                    gameAccount.InviteToGuild(guild, client.Account.GameAccount);
            }
        }

        private ByteString GetInviteList(BattleClient client, GuildId guild_id)
        {
            var builder = D3.Guild.InviteList.CreateBuilder();

            var guild = GuildManager.GetGuildById(guild_id.GuildId_);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
            {
                foreach (var invite in guild.GuildSuggestions)
                    builder.AddInvites(invite);
                return builder.Build().ToByteString();
            }
            else
                return ByteString.Empty;
        }

        private void GuildCancelInvite(BattleClient client, GuildCancelInvite request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null)
            {
                var gameAccount = GameAccountManager.GetAccountByPersistentID(request.AccountId);
                gameAccount?.GuildInvites.RemoveAll(i => i.GuildId == guild.PersistentId);
                guild.GuildSuggestions.RemoveAll(i => i.AccountId == request.AccountId);
            }
        }

        private void GuildLFM(BattleClient client, GuildSetLFM request)
        {
            var guild = GuildManager.GetGuildById(request.GuildId);
            if (guild != null && guild.HasMember(client.Account.GameAccount))
            {
                guild.IsLFM = request.Lfm;
                var dbGuild = guild.DBGuild;
                dbGuild.IsLFM = request.Lfm;
                DBSessions.SessionUpdate(dbGuild);
                guild.UpdateChannelAttributes();
            }
        }

        private ByteString CreateCommunity(BattleClient client, ByteString data)
        {
            var request = GroupCreate.ParseFrom(data);
            Logger.MethodTrace(request.ToString());

            var guild = GuildManager.CreateNewGuild(client.Account.GameAccount, request.Name, "", false,
                request.SearchCategory, false, request.Language);
            if (guild != null)
            {
                return guild.GuildId.ToByteString();
            }
            else
                return ByteString.Empty;
        }

        #endregion

        #region Account statistics

        private ByteString CollectProfiles(BattleClient client, ByteString data)
        {
            var request = GetAccountProfile.ParseFrom(data);
            var account = GameAccountManager.GetAccountByPersistentID(request.AccountId.Id);
            if (account == null)
                return AccountProfile.DefaultInstance.ToByteString();
            return account.Profile.ToByteString();
        }

        internal static ByteString CollectAchivementsSnapshot(BattleClient client, ByteString data)
        {
            var request = AchievementsGetSnapshot.ParseFrom(data);
            var targetAccount = (request.HasGameAccountId
                ? GameAccountManager.GetAccountByPersistentID(request.GameAccountId.Id)
                : null) ?? client.Account.GameAccount;
            var snapshot = D3.Achievements.Snapshot.CreateBuilder();

            foreach (var achievement in targetAccount.Achievements)
                snapshot.AddAchievementSnapshot(achievement);

            foreach (var criteria in targetAccount.AchievementCriteria)
                snapshot.AddCriteriaSnapshot(criteria);

            return AchievementsSnapshot.CreateBuilder().SetErrorCode(0).SetGameAccountId(request.GameAccountId)
                .SetSnapshot(snapshot).Build().ToByteString();
        }

        #endregion

        #region Collection and store

        private ByteString GetCollectionAccout(BattleClient client, ByteString data) => CosmeticCollection().ToByteString();

        public static D3.CosmeticItems.CosmeticItems CosmeticCollection()
        {
            var C = D3.CosmeticItems.CosmeticItems.CreateBuilder();

            #region All items

            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587061)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587101)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2586361111)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2350702305)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693639)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693641)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693643)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693642)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693644)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2608693640)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587063)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587102)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315589)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315590)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315591)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315593)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315592)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)789315594)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3111787208)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3115028404)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1666320302)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587062)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1834718654)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147387)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147388)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147389)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147391)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147390)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)949147392)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824271)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824272)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824273)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824275)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824274)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)466824276)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281823)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281824)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281825)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281827)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281826)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914281828)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587099)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592463)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592464)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592465)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592467)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592466)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)409592468)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020310)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020311)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020312)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020313)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020314)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)586020315)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954790)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954791)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954792)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954794)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954793)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2174954795)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4111980878)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587128)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587066)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)423580970)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1094085036)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)604200072)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557709)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557710)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557711)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557713)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557712)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2129557714)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2350702306)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764818)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114304450)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764851)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114305539)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764884)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114306628)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764917)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114307717)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764950)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114308806)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263764983)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114309895)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263765016)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114310984)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263765049)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)114312073)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)263765082)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1103438361)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587097)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245886)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245888)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245890)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245889)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245891)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2914245887)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587127)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887075)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887077)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887079)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887078)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887080)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)360887076)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587068)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587094)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587095)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587069)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587067)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587093)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587098)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911879)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911880)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911881)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911883)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911882)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1898911884)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1079851844)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587126)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587064)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137118)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137119)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137120)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137122)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137121)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3661137123)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4140821779)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2001444264)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587100)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587096)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2819867039)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2102838278)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3526887646)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2923223637)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)567166426)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3358761128)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3620943091)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388178)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2767458423)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1336361309)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)988742338)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388177)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)167459531)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1497375554)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1209305989)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)937125523)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1369935753)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3922872439)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)471039389)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1404174869)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3620943090)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388175)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2327409917)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3153829279)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)909568905)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3258626648)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4084520547)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1336361310)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1404174868)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1404174867)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3620943089)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1508058349)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1967180567)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3132731524)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2767458419)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1508058348)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)347688656)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1514497706)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1377380860)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2767458418)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3430307999)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2401672920)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3870322527)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2767458421)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)517654224)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3094528011)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1168709051)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1729774130)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3919201454)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388174)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2431587065)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1920516661)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3536793764)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2647152737)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2768450096)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388179)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3475456761)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)95923716)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)291388176)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)471039390)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2767458422)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3620943088)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3372877841)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1464422747)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)567892925)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2222542490)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834904)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834901)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890384)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834903)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1464422100)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834905)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2653514096)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)208405024)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3890992984)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1464439640)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1081301157)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1081297790)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)550271606)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)262300867)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2479192435)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)546207131)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)211305012)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890379)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3273442495)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890378)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1335990173)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834906)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)208454467)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2552747379)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2764892181)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2029657407)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)702834902)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2840660586)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3297867693)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2222725144)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)721772994)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890383)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890380)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890381)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2036418836)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)550271607)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1905890382)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1185806158)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2590476058)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)726768249)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)671128753)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4188235898)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1030142027)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2015178386)));

            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1428615110)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)895083523)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3194995136)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3484863475)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)522011784)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)938178597)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)566077307)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)28429688)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)177825848)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)177825849)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)177825850)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2113242414)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)218434287)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)590649887)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4211285172)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)127020830)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2644729685)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)177825852)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1156357301)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3269693700)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)895493953)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1375359175)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3829241798)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)671111717)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1769352763)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2575751604)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)4233838312)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2645002203)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)177825851)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)455845058)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3124785508)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2732665546)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1329910150)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3359438927)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2885511819)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)3532272868)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)2626988266)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)28430311)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)1114884937)));
            C.AddCosmeticItems_(D3.CosmeticItems.CosmeticItem.CreateBuilder()
                .SetGbid(unchecked((int)938200550)));

            #endregion

            return C.Build();
        }

        private ByteString CurrentPrimaryWallet(BattleClient client, ByteString data)
        {
            var test = D3.Store.GetPrimaryCurrency.ParseFrom(data);
            var testresp = D3.Store.GetPrimaryCurrencyResponse.CreateBuilder().SetCurrency(3600);
            var test1 = D3.Store.GetPaymentMethods.ParseFrom(data);

            var testresp2 = D3.Store.GetPaymentMethodsResponse.CreateBuilder()
                    .AddWallets(D3.Store.Wallet.CreateBuilder().SetPrimary(true).SetWalletId(840)
                        .SetWalletName("US Dollar").SetFixedPointBalance(50))
                ;
            return testresp2.Build().ToByteString();
        }

        private ByteString CurrentWallet(BattleClient client, ByteString data)
        {
            var test = D3.Store.GetPaymentMethods.ParseFrom(data);
            var request = D3.Store.GetCurrency.ParseFrom(data);

            var testresp = D3.Store.GetPrimaryCurrencyResponse.CreateBuilder().SetCurrency(3600);

            return testresp.Build().ToByteString();
        }

        private ByteString CurrentStore(BattleClient client, ByteString data)
        {
            var test = D3.Store.GetProductCategories.ParseFrom(data);
            var responseCategoriese = D3.Store.GetProductCategoriesResponse.CreateBuilder();
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(0)
                .SetNewestProductTime(0x6E1199DE92C0000));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(10)
                .SetNewestProductTime(0x72A0D8B7AD90000));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(11)
                .SetNewestProductTime(0x725C16B88870000));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(12)
                .SetNewestProductTime(0));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(13)
                .SetNewestProductTime(0));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(14)
                .SetNewestProductTime(0));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(15)
                .SetNewestProductTime(0));
            responseCategoriese.AddCategories(D3.Store.ProductCategory.CreateBuilder().SetCategory(16)
                .SetNewestProductTime(0));

            return responseCategoriese.Build().ToByteString();
        }

        private ByteString CurrentStore1(BattleClient client, ByteString data)
        {
            var request = D3.Store.GetProductList.ParseFrom(data);
            var store = D3.Store.GetProductListResponse.CreateBuilder();
            if (request.Category == 0)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder()
                                .SetGbid(unchecked((int)2036418836)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(50000000)
                            .SetFixedPointRetailPrice(50000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(4))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder()
                                .SetGbid(unchecked((int)3194995136)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(1).SetBundleLabel("")
                        .SetProductId(130002))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1514497706)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(70000000)
                            .SetFixedPointRetailPrice(80000000))
                        .SetCategory(11).SetFeatured(2).SetBundleLabel("")
                        .SetProductId(11000))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2431587061)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(2000000)
                            .SetFixedPointRetailPrice(5000000))
                        .SetCategory(12).SetFeatured(3).SetBundleLabel("")
                        .SetProductId(12000))
                    ;
            }

            #region Platinum

            if (request.Category == 1)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(500))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(15).SetFixedPointCost(50000)
                            .SetFixedPointRetailPrice(50000))
                        .SetCategory(1).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(11383))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(1000))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(15).SetFixedPointCost(80000)
                            .SetFixedPointRetailPrice(80000))
                        .SetCategory(1).SetFeatured(1).SetBundleLabel("")
                        .SetProductId(11384))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(5000))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(15).SetFixedPointCost(299900)
                            .SetFixedPointRetailPrice(350000))
                        .SetCategory(1).SetFeatured(1).SetBundleLabel("")
                        .SetProductId(11385))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(10000))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(15).SetFixedPointCost(499900)
                            .SetFixedPointRetailPrice(499900))
                        .SetCategory(1).SetFeatured(1).SetBundleLabel("")
                        .SetProductId(11386))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(50000))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(15).SetFixedPointCost(0)
                            .SetFixedPointRetailPrice(990000))
                        .SetCategory(1).SetFeatured(1).SetBundleLabel("")
                        .SetProductId(11387))
                    ;
            }

            #endregion

            #region Wings

            if (request.Category == 10)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890383))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(1))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890380))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(2))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890381))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(3))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(2036418836))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(50000000)
                            .SetFixedPointRetailPrice(50000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(4))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(550271607))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(5))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1185806158))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(1).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(6))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2590476058)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(7))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(671128753))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(8))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)4188235898)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(9))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1030142027)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(10))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(721772994))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(11))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(567892925))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(12))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1464422747))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(13))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890384))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(14))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1081297790))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(15))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890379))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(16))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1905890378))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(17))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2764892181)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(18))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(2029657407))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(19))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(721772994))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(10).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(20));
            }

            #endregion

            #region Pets

            if (request.Category == 11)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1514497706)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(70000000)
                            .SetFixedPointRetailPrice(80000000))
                        .SetCategory(11).SetBundleLabel("")
                        .SetProductId(11000));
            }

            #endregion

            #region Framework

            if (request.Category == 12)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2431587061)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(2000000)
                            .SetFixedPointRetailPrice(5000000))
                        .SetCategory(12).SetBundleLabel("")
                        .SetProductId(12000))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)604200072)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(3000000)
                            .SetFixedPointRetailPrice(5000000))
                        .SetCategory(12).SetBundleLabel("")
                        .SetProductId(12001))
                    ;
            }

            #endregion

            #region Flags

            if (request.Category == 13)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1428615110))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130000))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(895083523))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130001))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3194995136)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130002))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3484863475)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130003))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(522011784))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130004))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(938178597))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130005))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(566077307))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130006))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(28429688))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130007))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(177825848))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130008))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(177825849))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130009))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(177825850))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130010))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(2113242414))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130011))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(218434287))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130012))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(590649887))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130013))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(895083523))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130014))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)4211285172)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130015))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(127020830))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130016))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2644729685)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130017))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(177825852))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130018))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1156357301))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130019))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3269693700)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130020))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(895493953))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130021))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetGbid(1375359175))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130022))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3269693700)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130023))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3829241798)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130024))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)671111717)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130025))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1769352763)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130026))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2575751604)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130027))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)4233838312)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130028))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2645002203)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130029))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)177825851)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130030))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)455845058)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130031))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3124785508)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130032))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2732665546)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130033))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1329910150)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130034))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3359438927)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130035))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2885511819)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130036))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)3532272868)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130037))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)2626988266)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130038))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)28430311)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130039))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(
                            D3.Store.ProductEntitlement.CreateBuilder().SetGbid(unchecked((int)1114884937)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130040))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder()
                            .SetGbid(unchecked((int)938200550)))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(15000000)
                            .SetFixedPointRetailPrice(15000000))
                        .SetCategory(13).SetFeatured(0).SetBundleLabel("")
                        .SetProductId(130041))
                    ;
            }

            #endregion

            #region Boosts

            if (request.Category == 14)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(16))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(60000000)
                            .SetFixedPointRetailPrice(60000000))
                        .SetCategory(14).SetDurationSecs(2592000)
                        .SetProductId(12101))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(16))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(0)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(14).SetDurationSecs(604800)
                        .SetProductId(12102))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(17))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(60000000)
                            .SetFixedPointRetailPrice(60000000))
                        .SetCategory(14).SetDurationSecs(2592000)
                        .SetProductId(12103))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(17))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(14).SetDurationSecs(604800)
                        .SetProductId(12104))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(18))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(60000000)
                            .SetFixedPointRetailPrice(60000000))
                        .SetCategory(14).SetDurationSecs(2592000)
                        .SetProductId(12105))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(18))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(14).SetDurationSecs(604800)
                        .SetProductId(12106))
                    ;
            }

            #endregion

            #region Hero Cells

            if (request.Category == 15)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(11)
                            .SetMaxStackCount(10))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(100000000)
                            .SetFixedPointRetailPrice(100000000))
                        .SetCategory(15)
                        .SetProductId(15000))
                    ;
            }

            #endregion

            #region Stash Tabs

            if (request.Category == 16)
            {
                store
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(14)
                            .SetMaxStackCount(5))
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetPlatinumAmount(0))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(20000000)
                            .SetFixedPointRetailPrice(20000000))
                        .SetCategory(16)
                        .AddMaxContentlicensesAllowed(D3.Store.ContentLicenseRestriction.CreateBuilder()
                            .SetContentLicenseId(14).SetCount(0))
                        .SetProductId(160))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(14)
                            .SetMaxStackCount(5))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(40000000)
                            .SetFixedPointRetailPrice(40000000))
                        .SetCategory(16)
                        .AddMaxContentlicensesAllowed(D3.Store.ContentLicenseRestriction.CreateBuilder()
                            .SetContentLicenseId(14).SetCount(1))
                        .AddMinContentlicensesRequired(D3.Store.ContentLicenseRestriction.CreateBuilder()
                            .SetContentLicenseId(14).SetCount(1))
                        .SetProductId(161))
                    .AddProducts(D3.Store.Product.CreateBuilder()
                        .AddEntitlements(D3.Store.ProductEntitlement.CreateBuilder().SetContentLicenseId(14)
                            .SetMaxStackCount(5))
                        .AddPrices(D3.Store.ProductPrice.CreateBuilder().SetCurrency(26).SetFixedPointCost(80000000)
                            .SetFixedPointRetailPrice(80000000))
                        .SetCategory(16)
                        .AddMinContentlicensesRequired(D3.Store.ContentLicenseRestriction.CreateBuilder()
                            .SetContentLicenseId(14).SetCount(2))
                        .SetProductId(162))
                    ;
            }

            #endregion

            store
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("GBP").SetId(826).SetSymbol("GBP")
                    .SetName("Pound Sterling"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("NZD").SetId(554).SetSymbol("NZD")
                    .SetName("New Zealand Dollar"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("CLP").SetId(152).SetSymbol("CLP")
                    .SetName("Chilean Peso"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("TPT").SetId(16).SetSymbol("NT$")
                    .SetName("TPT"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("CAD").SetId(124).SetSymbol("CAD")
                    .SetName("Canadian Dollar"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("KRW").SetId(410).SetSymbol("KRW")
                    .SetName("Won"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("USD").SetId(840).SetSymbol("USD")
                    .SetName("US Dollar"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("JPY").SetId(392).SetSymbol("JPY")
                    .SetName("Yen"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("MXN").SetId(484).SetSymbol("MXN")
                    .SetName("Mexican Peso"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("BRL").SetId(986).SetSymbol("BRL")
                    .SetName("Brazilian Real"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("AUD").SetId(36).SetSymbol("AUD")
                    .SetName("Australian Dollar"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("CAD").SetId(124).SetSymbol("CAD")
                    .SetName("Canadian Dollar"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("EUR").SetId(978).SetSymbol("EUR")
                    .SetName("Euro"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("ARS").SetId(32).SetSymbol("ARS")
                    .SetName("Argentine Peso"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("RUB").SetId(643).SetSymbol("RUB")
                    .SetName("Russian Ruble"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("CPT").SetId(15).SetSymbol("¥").SetName("CPT"))
                .AddCurrencies(D3.Store.Currency.CreateBuilder().SetCode("XDC").SetId(26).SetSymbol("$")
                    .SetName("D3 Platinum"))
                ;
            return store.Build().ToByteString();
        }

        private ByteString SetCollection(BattleClient client, ByteString data)
        {
            var request = EquipCosmeticItem.ParseFrom(data);

            switch (request.CosmeticItemType)
            {
                case 1:
                    client.Account.GameAccount.CurrentToon.Cosmetic1 = request.Gbid;
                    break;
                case 2:
                    client.Account.GameAccount.CurrentToon.Cosmetic2 = request.Gbid;
                    break;
                case 3:
                    client.Account.GameAccount.CurrentToon.Cosmetic3 = request.Gbid;
                    break;
                case 4:
                    client.Account.GameAccount.CurrentToon.Cosmetic4 = request.Gbid;
                    break;
            }

            var RangeCosmetic = new[]
            {
                D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(client.Account.GameAccount.CurrentToon.Cosmetic1)
                    .Build(),
                D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(client.Account.GameAccount.CurrentToon.Cosmetic2)
                    .Build(),
                D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(client.Account.GameAccount.CurrentToon.Cosmetic3)
                    .Build(),
                D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(client.Account.GameAccount.CurrentToon.Cosmetic4)
                    .Build(),
            };

            client.Account.GameAccount.CurrentToon.StateChanged();

            var NewVisual = D3.Hero.VisualEquipment.CreateBuilder()
                .AddRangeVisualItem(
                    client.Account.GameAccount.CurrentToon.HeroVisualEquipmentField.Value.VisualItemList)
                .AddRangeCosmeticItem(RangeCosmetic).Build();

            client.Account.GameAccount.CurrentToon.HeroVisualEquipmentField.Value = NewVisual;
            client.Account.GameAccount.ChangedFields.SetPresenceFieldValue(client.Account.GameAccount.CurrentToon
                .HeroVisualEquipmentField);
            client.Account.GameAccount.NotifyUpdate();

            return NewVisual.ToByteString();
        }

        private ByteString StoreRequest(BattleClient client, ByteString data)
        {
            var req = GetHeroIds.ParseFrom(data);

            var Status = CheatModifyStoreState.CreateBuilder().SetEnable(false);
            return Status.Build().ToByteString();
        }

        private ByteString TestRequest(BattleClient client, ByteString data)
        {
            var req = CSPullSnapshot.ParseFrom(data);

            var HeroDigestList = D3.Hero.DigestList.CreateBuilder();
            foreach (Toon t in client.Account.GameAccount.Toons) HeroDigestList.AddDigests(t.Digest);
            var Snap = D3.CS.HeroesList.CreateBuilder().SetCurrentSeasonNum(1).SetCurrentSeasonState(1)
                .SetDigests(HeroDigestList);
            return Snap.Build().ToByteString();
        }

        #endregion

        #region Changing session parameters

        private ByteString SwitchParameters(BattleClient client, ByteString data)
        {
            var request = MatchmakingGetStats.ParseFrom(data);

            var back = GamesSystem.GameFactoryManager.GetStatsBucketWithFilter(request);

            var response = MatchmakingGetStatsResponse.CreateBuilder().AddStatsBucket(back);
            return response.Build().ToByteString();
        }

        #endregion

        private ByteString OnGetToonSettings(BattleClient client, ByteString data)
        {
            var request = GetToonSettings.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon == null || toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return D3.Client.ToonSettings.DefaultInstance.ToByteString();
            return toon.Settings.ToByteString();
        }

        private ByteString OnSetToonSettings(BattleClient client, ByteString data)
        {
            var request = SetToonSettings.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(request.HeroId);
            if (toon == null || toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return ByteString.Empty;

            var settings = request.Settings;
            if (!settings.HasLastPlayedMode && toon.Settings.HasLastPlayedMode)
                settings = settings.ToBuilder().SetLastPlayedMode(toon.Settings.LastPlayedMode).Build();

            Logger.Debug("SetToonSettings() for {0}: last played mode {1}", toon.Name,
                request.Settings.HasLastPlayedMode ? request.Settings.LastPlayedMode.ToString() : "not sent");
            toon.Settings = settings;
            return ByteString.Empty;
        }

        private ByteString CurrentToon(BattleClient client, ByteString data)
        {
            SelectHero req = SelectHero.ParseFrom(data);
            D3.Client.ToonSettings.Builder res = D3.Client.ToonSettings.CreateBuilder();
            return req.ToByteString();
        }

        private ByteString GetHeroProfs(BattleClient client, ByteString data)
        {
            var testRequest = GetHeroProfiles.ParseFrom(data);

            var profileList = HeroProfileList.CreateBuilder();
            if (testRequest.HeroIdsCount > 0)
            {
                foreach (var hero in testRequest.HeroIdsList)
                {
                    var toon = ToonManager.GetToonByLowId(hero);
                    if (toon != null && !toon.Deleted && !toon.Dead)
                        profileList.AddHeros(toon.Profile);
                }
            }
            else
            {
                var gameAccount = GameAccountManager.GetAccountByPersistentID(testRequest.AccountId.Id);
                if (gameAccount != null)
                {
                    foreach (var hero in gameAccount.Toons)
                    {
                        if (!hero.Dead)
                            profileList.AddHeros(hero.Profile);
                    }
                }
            }

            return profileList.Build().ToByteString();
        }

        private ByteString GetDeadedHeroDigests(BattleClient client, ByteString data)
        {
            var request = GetFallenHeros.ParseFrom(data);
            var gameAccount = request.HasAccountId
                ? GameAccountManager.GetAccountByPersistentID(request.AccountId.Id)
                : client.Account.GameAccount;
            var HeroDigestList = D3.Hero.DigestList.CreateBuilder();
            if (gameAccount != null)
            {
                foreach (Toon t in ToonManager.GetFallenToonsForGameAccount(gameAccount))
                    HeroDigestList.AddDigests(t.Digest);
            }

            return HeroDigestList.Build().ToByteString();
        }

        private ByteString GetDeadedHeroProfs(BattleClient client, ByteString data)
        {
            var testRequest = GetFallenHeros.ParseFrom(data);
            var profileList = HeroProfileList.CreateBuilder();
            var gameAccount = testRequest.HasAccountId
                ? GameAccountManager.GetAccountByPersistentID(testRequest.AccountId.Id)
                : client.Account.GameAccount;
            if (gameAccount != null)
            {
                foreach (var hero in ToonManager.GetFallenToonsForGameAccount(gameAccount))
                    profileList.AddHeros(hero.Profile);
            }

            return profileList.Build().ToByteString();
        }

        private ByteString SelectToon(BattleClient Client, ByteString data)
        {
            var request = HeroDigestListRequest.ParseFrom(data);
            var builder = HeroDigestListResponse.CreateBuilder();
            foreach (var toon in request.ToonIdList)
                builder.AddDigestList(ToonManager.GetToonByLowId(toon).Digest);

            return builder.Build().ToByteString();
        }

        private ByteString SendWarden3Custom(BattleClient client, ByteString data)
        {
            byte[] response270 = { 8, 137, 249, 159, 185, 12, 16, 136, 14 };
            return ByteString.CopyFrom(response270);
        }

        private ByteString GetAchievements(BattleClient client, ByteString data)
        {
            var HeroDigestList = D3.Hero.DigestList.CreateBuilder();
            foreach (Toon t in client.Account.GameAccount.Toons) HeroDigestList.AddDigests(t.Digest);
            var Snap = D3.CS.HeroesList.CreateBuilder().SetCurrentSeasonNum(1).SetCurrentSeasonState(1)
                .SetDigests(HeroDigestList);

            return Snap.Build().ToByteString();
        }

        private ByteString RebirthMethod(BattleClient client, ByteString data)
        {
            RebirthHeroRequest Request = RebirthHeroRequest.ParseFrom(data);
            var toon = ToonManager.GetToonByLowId(Request.HeroId);
            if (toon == null || toon.Deleted || toon.Archieved ||
                toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                return null;

            toon.RebirthToSeason(1);
            return RebirthHeroResponse.CreateBuilder().SetHeroDigest(toon.Digest).Build().ToByteString();
        }

        private ByteString GetChallengeRift(BattleClient client, ByteString data)
        {
            ChallengeRiftFetchHeroData.ParseFrom(data);
            var week = GameServer.GSSystem.GameSystem.ChallengeRiftWeek.Current;
            var build = week.Build;
            var classGbid = build.Class switch
            {
                ToonClass.Barbarian => 0x4FB91EE2,
                ToonClass.Crusader => unchecked((int)0xBE27DC19),
                ToonClass.DemonHunter => unchecked((int)0xC88B9649),
                ToonClass.Monk => 0x3DAC15,
                ToonClass.WitchDoctor => 0x343C22A,
                ToonClass.Wizard => 0x1D4681B1,
                ToonClass.Necromancer => unchecked((int)0x8D4D94ED),
                _ => 0
            };
            int Gbid(GameServer.GSSystem.PlayerSystem.EquipmentSlotId slot) => build.ItemGbid(slot);

            var visual = D3.Hero.VisualEquipment.CreateBuilder();
            foreach (var slot in new[]
                     {
                         GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Helm, GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Chest,
                         GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Feet, GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Hands,
                         GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Main_Hand, GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Off_Hand,
                         GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Shoulders, GameServer.GSSystem.PlayerSystem.EquipmentSlotId.Legs
                     })
                visual.AddVisualItem(D3.Hero.VisualItem.CreateBuilder().SetGbid(Gbid(slot)).SetDyeType(0).SetEffectLevel(0));
            for (var i = 0; i < 4; i++)
                visual.AddCosmeticItem(D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(-1));

            var heroId = 0x7FFF0000UL + (ulong)week.Number;
            var response = ChallengeRiftFetchHeroDataResponse.CreateBuilder()
                .SetAltLevel(GameServer.GSSystem.GameSystem.ChallengeRifts.HeroParagon)
                .SetBattleTag($"Challenge {week.Number}#0000")
                .SetHeroDigest(D3.Hero.Digest.CreateBuilder()
                    .SetVersion(905)
                    .SetHeroId(D3.OnlineService.EntityId.CreateBuilder().SetIdHigh(0).SetIdLow(heroId))
                    .SetHeroName(build.HeroName)
                    .SetGbidClass(classGbid)
                    .SetLevel(70)
                    .SetPlayerFlags((uint)(build.Female ? ToonFlags.Female : ToonFlags.Male))
                    .SetVisualEquipment(visual)
                    .SetLastPlayedAct(0)
                    .SetHighestUnlockedAct(3000)
                    .SetLastPlayedQuest(-1)
                    .SetLastPlayedQuestStep(-1)
                    .SetTimePlayed(0)
                    .SetPvpRank(1)
                    .SetSeasonCreated(0)
                    .SetHighestSoloRiftCompleted((uint)build.Tier))
                .SetRewardGbid(GameServer.GSSystem.GameSystem.ChallengeRifts.RewardBagGbid)
                .SetTargetMillisecond((uint)build.TargetMs)
                .SetChallengeEndTimeUnixSeconds((uint)week.EndUtc.ToUnixTime());

            var equipment = D3.Items.ItemList.CreateBuilder();
            var itemId = 1UL;
            foreach (var (slot, name) in build.Items)
            {
                var gbid = Core.Helpers.Hash.StringHashHelper.HashItemName(name);
                equipment.AddItems(D3.Items.SavedItem.CreateBuilder()
                    .SetId(ItemId.CreateBuilder().SetIdHigh(0).SetIdLow(itemId++))
                    .SetOwnerEntityId(D3.OnlineService.EntityId.CreateBuilder().SetIdHigh(0).SetIdLow(heroId))
                    .SetHirelingClass(0)
                    .SetItemSlot(272 + (int)slot * 16)
                    .SetSquareIndex(0)
                    .SetUsedSocketCount(0)
                    .SetGenerator(D3.Items.Generator.CreateBuilder()
                        .SetSeed((uint)unchecked(week.Seed + gbid))
                        .SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGameBalanceType(2).SetGbid(gbid))
                        .SetFlags(436491)
                        .SetDurability(257)
                        .SetStackSize(0)
                        .SetItemQualityLevel(9)
                        .SetItemBindingLevel(2)
                        .SetMaxDurability(257)
                        .SetLegendaryItemLevel(70)
                        .SetSeasonCreated(0)));
            }

            var skills = SkillsWithRunes.CreateBuilder();
            foreach (var (skill, rune) in build.Skills)
                skills.AddRunes(SkillWithRune.CreateBuilder().SetSkill(skill).SetRuneType(rune));
            var passives = PassiveSkills.CreateBuilder();
            foreach (var passive in build.Passives) passives.AddSnoTraits(passive);
            var powers = LegendaryPowers.CreateBuilder();
            foreach (var power in build.CubePowers)
                powers.AddGbidLegendaryPowers(Core.Helpers.Hash.StringHashHelper.HashItemName(power));
            response.SetHeroProfile(HeroProfile.CreateBuilder()
                .SetEquipment(equipment)
                .SetSnoActiveSkills(skills)
                .SetSnoTraits(passives)
                .SetLegendaryPowers(powers));

            #region Etalon

            #endregion

            return response.Build().ToByteString();
        }

        private ByteString ResetStoryProgress(BattleClient client, ByteString data)
        {
            try
            {
                var request = ResetHeroStoryProgress.ParseFrom(data);
                var toon = request.HasHeroId ? ToonManager.GetToonByLowId(request.HeroId) : null;
                if (toon == null || toon.DbToon.Deleted ||
                    toon.GameAccount.PersistentID != client.Account.GameAccount.PersistentID)
                    return null;

                var gameClient = client.InGameClient;
                if (gameClient?.Game?.Players.ContainsKey(gameClient) == true)
                    return null;

                toon.ResetCampaignProgress();
                return HeroDigestListResponse.CreateBuilder().AddDigestList(toon.Digest).Build().ToByteString();
            }
            catch (Exception ex)
            {
                Logger.WarnException(ex, "Could not reset hero story progress.");
                return null;
            }
        }

        private static byte[] StringToByteArray(string hex)
        {
            return Enumerable.Range(0, hex.Length)
                .Where(x => x % 2 == 0)
                .Select(x => Convert.ToByte(hex.Substring(x, 2), 16))
                .ToArray();
        }

        private ByteString GetGameAccountSettings(BattleClient client)
        {
            Logger.Debug("GetGameAccountSettings()");

            var gameAccount = client.Account.GameAccount;
            return gameAccount.Settings.ToByteString();
        }

        private ByteString SetGameAccountSettings(SetGameAccountSettings settings, BattleClient client)
        {
            Logger.Debug("SetGameAccountSettings(): {0}", settings.Settings.ToString().Replace('\n', ' '));

            client.Account.GameAccount.Settings = settings.Settings;
            return ByteString.Empty;
        }

        private ByteString OnGetAccountPrefs(BattleClient client, ByteString data)
        {
            var prefs = client.Account.GameAccount.DBGameAccount.UIPrefs;
            return prefs is { Length: > 0 } ? ByteString.CopyFrom(prefs) : ByteString.Empty;
        }

        private ByteString OnSetAccountPrefs(BattleClient client, ByteString data)
        {
            var request = SetAccountPrefs.ParseFrom(data);
            Logger.Debug("SetAccountPrefs(): {0}", request.Prefs.ToString().Replace('\n', ' '));
            client.Account.GameAccount.Preferences = request.Prefs;
            return ByteString.Empty;
        }

        #endregion
    }
}
