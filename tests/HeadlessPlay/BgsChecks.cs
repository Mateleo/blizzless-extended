using System.Linq;
using bgs.protocol;
using bgs.protocol.account.v1;
using bgs.protocol.channel.v1;
using bgs.protocol.connection.v1;
using bgs.protocol.friends.v1;
using bgs.protocol.game_utilities.v1;
using bgs.protocol.game_utilities.v2.client;
using bgs.protocol.matchmaking.v1;
using bgs.protocol.notification.v1;
using bgs.protocol.presence.v1;
using bgs.protocol.report.v1;
using bgs.protocol.session.v1;
using bgs.protocol.user_manager.v1;
using D3.Account;
using D3.Achievements;
using D3.ChallengeRifts;
using D3.Client;
using D3.CosmeticItems;
using D3.CS;
using D3.GameMessage;
using D3.Guild;
using D3.Hero;
using D3.Leaderboard;
using D3.OnlineService;
using D3.Profile;
using D3.Store;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.ChannelSystem;
using DiIiS_NA.LoginServer.FriendsSystem;
using DiIiS_NA.LoginServer.GuildSystem;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.ServicesSystem;
using DiIiS_NA.LoginServer.ServicesSystem.Services;
using DiIiS_NA.LoginServer.Toons;
using Google.ProtocolBuffers;
using AttributeV1 = bgs.protocol.Attribute;
using AttributeV2 = bgs.protocol.v2.Attribute;
using BgsAccountService = DiIiS_NA.LoginServer.ServicesSystem.Services.AccountService;
using BgsChannelInvitationService = DiIiS_NA.LoginServer.ServicesSystem.Services.ChannelInvitationService;
using BgsChannelOwnerService = DiIiS_NA.LoginServer.ServicesSystem.Services.ChannelOwnerService;
using BgsChannelService = DiIiS_NA.LoginServer.ServicesSystem.Services.ChannelService;
using BgsEntityId = bgs.protocol.EntityId;
using BgsGameAccountHandle = bgs.protocol.account.v1.GameAccountHandle;
using BgsGameRequestService = DiIiS_NA.LoginServer.ServicesSystem.Services.GameRequestService;
using BgsGameUtilitiesService = DiIiS_NA.LoginServer.ServicesSystem.Services.GameUtilitiesService;
using BgsNotificationService = DiIiS_NA.LoginServer.ServicesSystem.Services.NotificationService;
using BgsPresenceService = DiIiS_NA.LoginServer.ServicesSystem.Services.PresenceService;
using BgsReportService = DiIiS_NA.LoginServer.ServicesSystem.Services.ReportService;
using BgsSessionService = DiIiS_NA.LoginServer.ServicesSystem.Services.SessionService;
using BgsUserManagerService = DiIiS_NA.LoginServer.ServicesSystem.Services.UserManagerService;
using D3EntityId = D3.OnlineService.EntityId;
using D3GameAccountHandle = D3.OnlineService.GameAccountHandle;
using HeroDigest = D3.Hero.Digest;
using ServerAccount = DiIiS_NA.LoginServer.AccountsSystem.Account;
using VariantV1 = bgs.protocol.Variant;
using VariantV2 = bgs.protocol.v2.Variant;

namespace HeadlessPlay;

/// <summary>
/// Out-of-game Battle.net (BGS) coverage scenarios exercising production RPC services directly
/// through <see cref="OfflineBattleClient.RecordingBattleClient"/> and <see cref="HandlerController"/>.
/// </summary>
internal static class BgsChecks
{
    private static int _seq;

    private static (ServerAccount Account, OfflineBattleClient.RecordingBattleClient Client) MakeAccount(string prefix)
    {
        var tag = $"{prefix}{Interlocked.Increment(ref _seq)}{Guid.NewGuid().ToString("N")[..4]}";
        var account = AccountManager.CreateAccount($"{tag}@bgs.test", "Headless1", tag);
        if (account == null) throw new InvalidOperationException($"Failed to create account {tag}");
        GameAccount ga = null;
        try { ga = account.GameAccount; } catch { }
        if (ga == null) GameAccountManager.CreateGameAccount(account);
        var client = OfflineBattleClient.LogInAccount(account, active: true);
        return (account, client);
    }

    private static int ClassGbid(ToonClass c) => c switch
    {
        ToonClass.Barbarian => 0x4FB91EE2,
        ToonClass.Crusader => unchecked((int)0xBE27DC19),
        ToonClass.DemonHunter => unchecked((int)0xC88B9649),
        ToonClass.Monk => 0x3DAC15,
        ToonClass.WitchDoctor => 0x343C22A,
        ToonClass.Wizard => 0x1D4681B1,
        ToonClass.Necromancer => unchecked((int)0x8D4D94ED),
        _ => throw new ArgumentException($"no GBID for {c}")
    };

    private static HandlerController Ctrl(BattleClient client) => new() { Client = client };

    private static D3GameAccountHandle D3GaHandle(GameAccount ga) =>
        D3GameAccountHandle.CreateBuilder().SetId((uint)ga.PersistentID).SetProgram(17459).SetRegion(1).Build();

    internal static (ProcessTaskResponse Response, uint Status) CallV2(BattleClient client, int customMessageId, IMessage payload = null)
    {
        var svc = (GameUtilitiesServiceV2)Service.GetByID(0x39);
        var ctrl = Ctrl(client);
        var req = ProcessTaskRequest.CreateBuilder()
            .AddAttribute(AttributeV2.CreateBuilder()
                .SetName("CustomMessageId")
                .SetValue(VariantV2.CreateBuilder().SetIntValue(customMessageId)))
            .AddPayload(AttributeV2.CreateBuilder()
                .SetName("CustomMessage")
                .SetValue(VariantV2.CreateBuilder().SetBlobValue(payload?.ToByteString() ?? ByteString.Empty)))
            .Build();
        ProcessTaskResponse resp = null;
        svc.ProcessTask(ctrl, req, r => resp = r);
        return (resp, ctrl.Status);
    }

    internal static ByteString ResultBlob(ProcessTaskResponse resp, string name = "CustomMessage") =>
        resp?.ResultList.FirstOrDefault(a => a.Name == name)?.Value.BlobValue ?? ByteString.Empty;

    private static D3EntityId CreateHeroViaRpc(BattleClient client, string name, ToonClass cls, bool hardcore = false, bool seasonal = false)
    {
        var req = HeroCreateParams.CreateBuilder()
            .SetName(name)
            .SetGbidClass(ClassGbid(cls))
            .SetIsFemale(false)
            .SetIsHardcore(hardcore)
            .SetIsSeason(seasonal)
            .Build();
        var (resp, status) = CallV2(client, 1, req);
        if (status != 0) return null;
        var blob = ResultBlob(resp);
        if (blob.Length == 0) return null;
        var created = CreateHeroResponse.ParseFrom(blob);
        return D3EntityId.CreateBuilder().SetIdHigh(0).SetIdLow(created.HeroId).Build();
    }

    public static bool Heroes(Options o)
    {
        var ok = true;
        var (acc, client) = MakeAccount("BgsHero");

        // Initial login on empty account (no crash, pushes InitialLoginDataResponse notification).
        client.ClearNotifications();
        var (initResp, initStatus) = CallV2(client, 6, InitialLoginDataRequest.CreateBuilder().SetCountryIdFourcc(0x55534100).Build());
        ok &= Scenarios.Expect(initStatus == 0 && initResp != null, $"InitialLoginDataRequest(6) on empty account succeeds (status {initStatus})");
        ok &= Scenarios.Expect(client.Notifications.Any(n => n.Method == "OnNotificationReceived"),
            "InitialLoginDataRequest(6) pushes InitialLoginDataResponse via NotificationListener");

        // Create all 7 classes (including Necromancer), plus Hardcore and Seasonal variants.
        var classes = new (string Name, ToonClass Cls, bool Hc, bool Season)[]
        {
            ("BgsBarb", ToonClass.Barbarian, false, false),
            ("BgsDH", ToonClass.DemonHunter, false, false),
            ("BgsMonk", ToonClass.Monk, false, false),
            ("BgsWD", ToonClass.WitchDoctor, false, false),
            ("BgsWiz", ToonClass.Wizard, false, false),
            ("BgsCrus", ToonClass.Crusader, false, true),
            ("BgsNecro", ToonClass.Necromancer, true, false),
        };
        var heroIds = new List<D3EntityId>();
        foreach (var c in classes)
        {
            var id = CreateHeroViaRpc(client, c.Name, c.Cls, c.Hc, c.Season);
            ok &= Scenarios.Expect(id != null && id.IdLow != 0, $"CreateHero(1) creates {c.Name} (hc={c.Hc}, season={c.Season})");
            if (id != null) heroIds.Add(id);
        }

        // Verify starting gear DBInventory rows are distinct across heroes (no shared singleton mutation).
        var barbToon = ToonManager.GetToonByLowId(heroIds[0].IdLow);
        var necroToon = ToonManager.GetToonByLowId(heroIds[6].IdLow);
        var barbInv = DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon.Id == barbToon.PersistentID);
        var necroInv = DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon.Id == necroToon.PersistentID);
        ok &= Scenarios.Expect(barbInv.Count > 0 && necroInv.Count > 0 && barbInv.All(b => necroInv.All(n => n.Id != b.Id)),
            $"CreateStartEquipment assigns distinct DBInventory rows per hero (barb={barbInv.Count}, necro={necroInv.Count})");

        // HeroDigestListRequest(0) lists created heroes.
        var digestReq = HeroDigestListRequest.CreateBuilder()
            .SetAccountId(D3GaHandle(acc.GameAccount))
            .AddToonId(heroIds[0].IdLow)
            .Build();
        var (digestResp, _) = CallV2(client, 0, digestReq);
        var digests = HeroDigestListResponse.ParseFrom(ResultBlob(digestResp));
        ok &= Scenarios.Expect(digests.DigestListList.Count == 1 && digests.DigestListList[0].HeroName == "BgsBarb",
            $"HeroDigestListRequest(0) returns BgsBarb digest (count={digests.DigestListList.Count})");

        // SelectHero(3): owned succeeds, non-owned returns error status.
        var (_, selStatus) = CallV2(client, 3, SelectHero.CreateBuilder().SetHeroId(heroIds[5].IdLow).Build());
        ok &= Scenarios.Expect(selStatus == 0 && acc.GameAccount.CurrentToon?.PersistentID == heroIds[5].IdLow,
            $"SelectHero(3) switches CurrentToon to Crusader (status={selStatus})");
        var (_, badSelStatus) = CallV2(client, 3, SelectHero.CreateBuilder().SetHeroId(99999999UL).Build());
        ok &= Scenarios.Expect(badSelStatus != 0, $"SelectHero(3) rejects unknown hero id (status={badSelStatus})");

        // RenameHero(5) updates name and clears NeedRename flag.
        barbToon.DbToon.Flags |= ToonFlags.NeedRename;
        DBSessions.SessionUpdate(barbToon.DbToon);
        var (_, renameStatus) = CallV2(client, 5, RenameHero.CreateBuilder().SetHeroId(heroIds[0].IdLow).SetNewName("RenamedBarb").Build());
        ok &= Scenarios.Expect(renameStatus == 0 && barbToon.Name == "RenamedBarb" && (barbToon.DbToon.Flags & ToonFlags.NeedRename) == 0,
            $"RenameHero(5) renames hero to {barbToon.Name} and clears NeedRename (status={renameStatus})");

        // DeleteHero(2) excludes hero from active list, moves CurrentToon off deleted hero, GetDeletedHero(25) returns it, UndeleteHero(22) restores it.
        var (_, selBarbStatus) = CallV2(client, 3, SelectHero.CreateBuilder().SetHeroId(heroIds[0].IdLow).Build());
        ok &= Scenarios.Expect(selBarbStatus == 0, "SelectHero(3) selects RenamedBarb before delete");
        var (_, delStatus) = CallV2(client, 2, DeleteHero.CreateBuilder().SetHeroId(heroIds[0].IdLow).Build());
        ok &= Scenarios.Expect(delStatus == 0 && !ToonManager.GetToonsForGameAccount(acc.GameAccount).Any(t => t.PersistentID == heroIds[0].IdLow),
            $"DeleteHero(2) removes hero from active list (status={delStatus})");
        ok &= Scenarios.Expect(acc.GameAccount.CurrentToon == null || acc.GameAccount.CurrentToon.PersistentID != heroIds[0].IdLow,
            "DeleteHero(2) switches CurrentToon away from deleted hero");

        var (getDelResp, _) = CallV2(client, 25);
        var deletedDigest = HeroDigest.ParseFrom(ResultBlob(getDelResp));
        ok &= Scenarios.Expect(deletedDigest.HeroId.IdLow == heroIds[0].IdLow && deletedDigest.HeroName == "RenamedBarb",
            $"GetDeletedHero(25) returns deleted hero digest ({deletedDigest.HeroName})");

        var (undelResp, undelStatus) = CallV2(client, 22, UndeleteHero.CreateBuilder().SetUndeleteHeroId(heroIds[0].IdLow).Build());
        ok &= Scenarios.Expect(undelStatus == 0 && ToonManager.GetToonsForGameAccount(acc.GameAccount).Any(t => t.PersistentID == heroIds[0].IdLow),
            $"UndeleteHero(22) restores hero into active list (status={undelStatus})");
        // The real client adds the restored hero from the answer's digest: an empty answer listed it as "Invalid".
        var restoredDigest = undelResp?.ResultList.Any(a => a.Name == "CustomMessage") == true ? HeroDigest.ParseFrom(ResultBlob(undelResp)) : null;
        ok &= Scenarios.Expect(restoredDigest?.HeroId.IdLow == heroIds[0].IdLow && restoredDigest.HeroName == "RenamedBarb" && restoredDigest.Level > 0,
            $"UndeleteHero(22) answers with the restored hero's digest ({restoredDigest?.HeroName ?? "none"}, level {restoredDigest?.Level})");

        // Hardcore death -> ArchiveHardcore(24) -> GetFallenHeros(23) -> DeleteFallenHero(26).
        necroToon.Dead = true;
        necroToon.DbToon.Dead = true;
        DBSessions.SessionUpdate(necroToon.DbToon);
        var (archResp, archStatus) = CallV2(client, 24, ArchiveHardcore.CreateBuilder().SetHeroId(heroIds[6].IdLow).SetEpitaph("Slain in test").Build());
        var archMsg = ArchiveHardcoreResponse.ParseFrom(ResultBlob(archResp));
        ok &= Scenarios.Expect(archStatus == 0 && archMsg.HeroId == heroIds[6].IdLow && necroToon.Archieved,
            $"ArchiveHardcore(24) archives dead hardcore Necromancer (status={archStatus})");
        ok &= Scenarios.Expect(!ToonManager.GetToonsForGameAccount(acc.GameAccount).Any(t => t.PersistentID == heroIds[6].IdLow),
            "Archived hardcore hero is excluded from active hero list");

        var (fallenResp, _) = CallV2(client, 23, GetFallenHeros.CreateBuilder().SetAccountId(D3GaHandle(acc.GameAccount)).Build());
        var fallenProfiles = HeroProfileList.ParseFrom(ResultBlob(fallenResp, "CustomMessage"));
        var fallenDigests = DigestList.ParseFrom(ResultBlob(fallenResp, "CustomMessage2"));
        ok &= Scenarios.Expect(fallenProfiles.HerosCount == 1 && fallenDigests.DigestsCount == 1 && fallenProfiles.GetHeros(0).HeroId.IdLow == heroIds[6].IdLow,
            $"GetFallenHeros(23) returns 1 archived hardcore hero (profiles={fallenProfiles.HerosCount}, digests={fallenDigests.DigestsCount})");

        // Account profile stats: NumFallenHeroes matches actual fallen count, HC paragon/kills populated, living hero has no fake death.
        var dbGa = acc.GameAccount.DBGameAccount;
        dbGa.ParagonLevelHardcore = 42;
        dbGa.HardTotalKilled = 777;
        DBSessions.SessionUpdate(dbGa);
        var (accProfResp, _) = CallV2(client, 14, GetAccountProfile.CreateBuilder().SetAccountId(D3GaHandle(acc.GameAccount)).Build());
        var accProf = AccountProfile.ParseFrom(ResultBlob(accProfResp));
        ok &= Scenarios.Expect(accProf.NumFallenHeroes == 1 && accProf.ParagonLevelHardcore == 42 && accProf.HardcoreMonstersKilled == 777,
            $"GetAccountProfile(14) reports fallen={accProf.NumFallenHeroes}, hcParagon={accProf.ParagonLevelHardcore}, hcKills={accProf.HardcoreMonstersKilled}");

        var (heroProfResp, _) = CallV2(client, 15, GetHeroProfiles.CreateBuilder().SetAccountId(D3GaHandle(acc.GameAccount)).AddHeroIds(heroIds[0].IdLow).Build());
        var heroProfList = HeroProfileList.ParseFrom(ResultBlob(heroProfResp));
        ok &= Scenarios.Expect(heroProfList.HerosCount == 1 && !heroProfList.GetHeros(0).HasDeathTime && !heroProfList.GetHeros(0).HasKillerInfo,
            "GetHeroProfiles(15) omits DeathTime and KillerInfo for living heroes");

        var (_, delFallenStatus) = CallV2(client, 26, DeleteFallenHero.CreateBuilder().SetHeroId(heroIds[6].IdLow).Build());
        var (fallenAfterResp, _) = CallV2(client, 23, GetFallenHeros.CreateBuilder().SetAccountId(D3GaHandle(acc.GameAccount)).Build());
        var fallenAfter = HeroProfileList.ParseFrom(ResultBlob(fallenAfterResp));
        ok &= Scenarios.Expect(delFallenStatus == 0 && fallenAfter.HerosCount == 0,
            $"DeleteFallenHero(26) removes fallen hero (remaining={fallenAfter.HerosCount})");

        // RebirthHeroRequest(33) converts non-seasonal hero to seasonal.
        // The hero's gear is dropped on rebirth (issue #164): a bought backpack item and a loot piece go away,
        // the account's shared stash stays, and the hero is left with its class starter gear.
        var rebirthToon = ToonManager.GetToonByLowId(heroIds[1].IdLow);
        var rebirthStarterCount = DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon.Id == rebirthToon.PersistentID).Count;
        var rebirthGaDb = rebirthToon.GameAccount.DBGameAccount;
        var gearBefore = new[]
        {
            new DBInventory { DBToon = rebirthToon.DbToon, DBGameAccount = rebirthGaDb, EquipmentSlot = 0, LocationX = 3, LocationY = 3, GbId = 1, Count = 1, FirstGem = -1, SecondGem = -1, ThirdGem = -1, Affixes = "", Attributes = "" },
            new DBInventory { DBToon = rebirthToon.DbToon, DBGameAccount = rebirthGaDb, EquipmentSlot = 5, GbId = 2, Count = 1, FirstGem = -1, SecondGem = -1, ThirdGem = -1, Affixes = "", Attributes = "" },
        };
        foreach (var g in gearBefore) DBSessions.SessionSave(g);
        var stashRow = new DBInventory { DBGameAccount = rebirthGaDb, EquipmentSlot = 15, GbId = 3, Count = 1, FirstGem = -1, SecondGem = -1, ThirdGem = -1, Affixes = "", Attributes = "" };
        DBSessions.SessionSave(stashRow);

        var (rebirthResp, rebirthStatus) = CallV2(client, 33, RebirthHeroRequest.CreateBuilder().SetHeroId(heroIds[1].IdLow).SetIsCurrentHero(false).Build());
        var rebirthMsg = RebirthHeroResponse.ParseFrom(ResultBlob(rebirthResp));
        ok &= Scenarios.Expect(rebirthStatus == 0 && rebirthMsg.HasHeroDigest && rebirthMsg.HeroDigest.HeroId.IdLow == heroIds[1].IdLow && ToonManager.GetToonByLowId(heroIds[1].IdLow).DbToon.isSeasoned,
            $"RebirthHero(33) converts hero to seasonal (status={rebirthStatus})");
        var gearAfter = DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon.Id == rebirthToon.PersistentID);
        ok &= Scenarios.Expect(gearAfter.Count == rebirthStarterCount && !gearAfter.Any(i => gearBefore.Any(g => g.Id == i.Id)),
            $"RebirthHero(33) drops the hero's gear and gives the starter gear back (before={rebirthStarterCount + gearBefore.Length}, after={gearAfter.Count})");
        ok &= Scenarios.Expect(DBSessions.SessionGet<DBInventory>(stashRow.Id) != null,
            "RebirthHero(33) leaves the shared stash alone");
        DBSessions.SessionDelete(stashRow);

        // Banner(4), GameAccountSettings(7/8), ToonSettings(9/10), AccountPrefs(16/17), TutorialFlags(18).
        var banner = BannerConfiguration.CreateBuilder()
            .SetBannerShape(12345)
            .SetSigilMain(678)
            .SetSigilAccent(1)
            .SetPatternColor(2)
            .SetBackgroundColor(3)
            .SetSigilColor(4)
            .SetSigilPlacement(5)
            .SetPattern(6)
            .SetUseSigilVariant(false)
            .Build();
        var (_, bannerStatus) = CallV2(client, 4, SaveBannerConfiguration.CreateBuilder().SetBanner(banner).Build());
        ok &= Scenarios.Expect(bannerStatus == 0 && acc.GameAccount.BannerConfiguration.BannerShape == 12345,
            "SaveBannerConfiguration(4) persists banner shape");

        var gaSettings = GameAccountSettings.CreateBuilder().SetUseLastHero(1).SetChatFontSize(18).Build();
        CallV2(client, 8, SetGameAccountSettings.CreateBuilder().SetSettings(gaSettings).Build());
        var (getGaResp, _) = CallV2(client, 7);
        var gotGaSettings = GameAccountSettings.ParseFrom(ResultBlob(getGaResp));
        ok &= Scenarios.Expect(gotGaSettings.UseLastHero == 1 && gotGaSettings.ChatFontSize == 18,
            "Set/GetGameAccountSettings(8/7) round-trips");

        var toonSettings = ToonSettings.CreateBuilder().SetUiFlags(0x5A5A).Build();
        CallV2(client, 10, SetToonSettings.CreateBuilder().SetHeroId(heroIds[0].IdLow).SetSettings(toonSettings).Build());
        var (getToonResp, _) = CallV2(client, 9, GetToonSettings.CreateBuilder().SetHeroId(heroIds[0].IdLow).Build());
        var gotToonSettings = ToonSettings.ParseFrom(ResultBlob(getToonResp));
        ok &= Scenarios.Expect(gotToonSettings.UiFlags == 0x5A5A,
            $"Set/GetToonSettings(10/9) round-trips UiFlags=0x{gotToonSettings.UiFlags:X}");

        var prefs = Preferences.CreateBuilder().SetVersion(42).SetFlags(0x1337).Build();
        CallV2(client, 17, SetAccountPrefs.CreateBuilder().SetPrefs(prefs).Build());
        var (getPrefsResp, _) = CallV2(client, 16);
        var gotPrefs = Preferences.ParseFrom(ResultBlob(getPrefsResp));
        ok &= Scenarios.Expect(gotPrefs.Version == 42 && gotPrefs.Flags == 0x1337,
            "Set/GetAccountPrefs(17/16) round-trips client options");

        var tutFlags = TutorialFlags.CreateBuilder().SetSeenTutorials(ByteString.CopyFrom(new byte[] { 0x01, 0x02, 0x04, 0x08 })).Build();
        var (_, tutStatus) = CallV2(client, 18, tutFlags);
        var reloadedGa = DBSessions.SessionGet<DBGameAccount>(acc.GameAccount.PersistentID);
        ok &= Scenarios.Expect(tutStatus == 0 && reloadedGa?.SeenTutorials != null && reloadedGa.SeenTutorials.SequenceEqual(new byte[] { 0x01, 0x02, 0x04, 0x08 }),
            "SaveTutorialFlags(18) persists tutorial bitmask to database");

        // AccountDigest(11), Cosmetics(19/29), ResetStory(27), NumPlayers(30), HeroAttributes(31), ChallengeRift(32).
        var (accDigResp, _) = CallV2(client, 11);
        ok &= Scenarios.Expect(D3.Account.Digest.ParseFrom(ResultBlob(accDigResp)).Version > 0, "GetAccountDigest(11) returns digest");

        var (cosResp, _) = CallV2(client, 19);
        ok &= Scenarios.Expect(CosmeticItems.ParseFrom(ResultBlob(cosResp)) != null, "GetCosmeticItems(19) returns cosmetics");
        var (_, equipCosStatus) = CallV2(client, 29, EquipCosmeticItem.CreateBuilder().SetHeroId(heroIds[0].IdLow).SetGbid(0).SetCosmeticItemType(0).Build());
        ok &= Scenarios.Expect(equipCosStatus == 0, "EquipCosmeticItem(29) succeeds");

        var (_, resetStoryStatus) = CallV2(client, 27, ResetHeroStoryProgress.CreateBuilder().SetHeroId(heroIds[0].IdLow).Build());
        ok &= Scenarios.Expect(resetStoryStatus == 0, "ResetHeroStoryProgress(27) succeeds");

        var (numPlayersResp, _) = CallV2(client, 30, NumPlayersRequest.CreateBuilder().Build());
        var numPlayers = NumPlayersResponse.ParseFrom(ResultBlob(numPlayersResp));
        ok &= Scenarios.Expect(numPlayers.HasResult, $"NumPlayersRequest(30) returns count ({numPlayers.Result})");

        var (heroAttrResp, _) = CallV2(client, 31, GetHeroAttributesRequest.CreateBuilder().SetHeroId(heroIds[0].IdLow).Build());
        ok &= Scenarios.Expect(BasicAttributeList.ParseFrom(ResultBlob(heroAttrResp)) != null, "GetHeroAttributesRequest(31) returns attribute list");

        var (crResp, _) = CallV2(client, 32, ChallengeRiftFetchHeroData.CreateBuilder().SetChallengeNumber(1).Build());
        var crData = ChallengeRiftFetchHeroDataResponse.ParseFrom(ResultBlob(crResp));
        var nowUnix = (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ok &= Scenarios.Expect(crData.ChallengeEndTimeUnixSeconds > nowUnix,
            $"ChallengeRiftFetchHeroData(32) returns future end time ({crData.ChallengeEndTimeUnixSeconds} > {nowUnix})");

        // Achievements(230), Leaderboards(200/201/202), Store/Collection(210-217), Warden(270/271), Offline-disabled(28/41/290).
        var (achResp, _) = CallV2(client, 230, AchievementsGetSnapshot.CreateBuilder().SetGameAccountId(D3GaHandle(acc.GameAccount)).Build());
        var achSnap = AchievementsSnapshot.ParseFrom(ResultBlob(achResp));
        ok &= Scenarios.Expect(achSnap != null && achSnap.ErrorCode == 0 && achSnap.HasSnapshot, "AchievementsGetSnapshot(230) returns snapshot");

        var (lbListResp, _) = CallV2(client, 200, LeaderboardList.CreateBuilder().SetLeaderboardId(1).SetScopeId(0).SetOffset(0).SetLimit(10).Build());
        ok &= Scenarios.Expect(LeaderboardListResponse.ParseFrom(ResultBlob(lbListResp)) != null, "LeaderboardList(200) returns list response");
        var (lbScoresResp, _) = CallV2(client, 201, LeaderboardFetchScores.CreateBuilder().SetPartitionId(1).SetLeaderboardId(1).SetScopeId(0).AddGameAccountIds((uint)acc.GameAccount.PersistentID).Build());
        ok &= Scenarios.Expect(LeaderboardFetchScoresResponse.ParseFrom(ResultBlob(lbScoresResp)) != null, "LeaderboardFetchScores(201) returns scores cleanly");
        var (lbHeroResp, _) = CallV2(client, 202, LeaderboardGetHeroSnapshot.CreateBuilder().SetPartitionId(1).SetGameAccountId((uint)acc.GameAccount.PersistentID).SetLeaderboardId(1).SetScopeId(0).Build());
        ok &= Scenarios.Expect(LeaderboardGetHeroSnapshotResponse.ParseFrom(ResultBlob(lbHeroResp)) != null, "LeaderboardGetHeroSnapshot(202) returns hero snapshot");

        // Requests that cannot do anything offline (store, region transfer, Warden, web proxy) still get an answer.
        foreach (var (id, label, payload) in new (int, string, IMessage)[]
        {
            (28, "ForceAccountMigration", null),
            (41, "ClientAccountTransferRequest", ClientAccountTransferRequest.CreateBuilder().SetRegion("US").Build()),
            (210, "StoreCategories", null),
            (211, "StoreProducts", null),
            (212, "StorePrimaryCurrency", null),
            (213, "StoreWallet", null),
            (214, "AcknowledgeOrder", null),
            (215, "GetProduct", null),
            (216, "CSPullSnapshot", CSPullSnapshot.CreateBuilder().SetVersion(1).Build()),
            (217, "AcknowledgeEntitlements", null),
            (270, "WardenInit", null),
            (271, "WardenSendData", null),
            (290, "HttpProxyRequest", null),
        })
        {
            var (r, st) = CallV2(client, id, payload);
            ok &= Scenarios.Expect(st == 0 && r != null, $"{label}({id}) returns clean response (status={st})");
        }

        // GameUtilitiesService v1 GetAchievementsFile returns real achievements content handle.
        var v1 = (BgsGameUtilitiesService)Service.GetByID(0x38);
        GetAchievementsFileResponse achFile = null;
        v1.GetAchievementsFile(Ctrl(client), GetAchievementsFileRequest.DefaultInstance, r => achFile = r);
        ok &= Scenarios.Expect(achFile != null && achFile.HasContentHandle && achFile.ContentHandle.Hash.Length == 32,
            "GameUtilitiesService.GetAchievementsFile returns a 32-byte achievements ContentHandle");

        // Fresh account with zero heroes: GetClassInfo highestLevel == 0 for unused class.
        var (emptyAcc, _) = MakeAccount("BgsEmpty");
        ok &= Scenarios.Expect(emptyAcc.GameAccount.Profile.ClassBarbarian.HighestLevel == 0,
            $"Account with no heroes reports ClassBarbarian.HighestLevel=0 (got {emptyAcc.GameAccount.Profile.ClassBarbarian.HighestLevel})");

        return ok;
    }

    public static bool Social(Options o)
    {
        var ok = true;
        var (accA, clientA) = MakeAccount("BgsSocA");
        var (accB, clientB) = MakeAccount("BgsSocB");

        // ConnectionService: Echo & KeepAlive.
        var connSvc = (ConnectionSvc)Service.GetByID(0x00);
        EchoResponse echoResp = null;
        connSvc.Echo(Ctrl(clientA), EchoRequest.CreateBuilder().SetTime(12345).SetPayload(ByteString.CopyFromUtf8("ping")).Build(), r => echoResp = r);
        ok &= Scenarios.Expect(echoResp != null && echoResp.Time == 12345 && echoResp.Payload.ToStringUtf8() == "ping",
            "ConnectionSvc.Echo echoes time and payload");
        NO_RESPONSE keepAlive = null;
        connSvc.KeepAlive(Ctrl(clientA), NoData.DefaultInstance, r => keepAlive = r);
        ok &= Scenarios.Expect(keepAlive != null, "ConnectionSvc.KeepAlive succeeds");

        // AccountService: GetAccountState, GetGameAccountState, GetLicenses, ResolveAccount.
        var accSvc = (BgsAccountService)Service.GetByID(0x02);
        GetAccountStateResponse accState = null;
        accSvc.GetAccountState(Ctrl(clientA), GetAccountStateRequest.CreateBuilder()
            .SetEntityId(accA.BnetEntityId)
            .SetOptions(AccountFieldOptions.CreateBuilder().SetFieldAccountLevelInfo(true)).Build(), r => accState = r);
        ok &= Scenarios.Expect(accState != null && accState.HasState && accState.State.AccountLevelInfo.BattleTag == accA.BattleTagRaw,
            "AccountService.GetAccountState returns account battle tag");

        GetGameAccountStateResponse gaState = null;
        accSvc.GetGameAccountState(Ctrl(clientA), GetGameAccountStateRequest.CreateBuilder()
            .SetGameAccountId(accA.GameAccount.BnetEntityId)
            .SetOptions(GameAccountFieldOptions.CreateBuilder().SetFieldGameLevelInfo(true)).Build(), r => gaState = r);
        ok &= Scenarios.Expect(gaState != null && gaState.HasState && gaState.State.GameLevelInfo.Program == 17459,
            "AccountService.GetGameAccountState returns D3 game level info");

        GetLicensesResponse licResp = null;
        accSvc.GetLicenses(Ctrl(clientA), GetLicensesRequest.CreateBuilder().SetTargetId(accA.BnetEntityId).Build(), r => licResp = r);
        ok &= Scenarios.Expect(licResp != null && licResp.LicensesCount > 0,
            $"AccountService.GetLicenses returns {licResp?.LicensesCount ?? 0} license(s)");

        ResolveAccountResponse resolved = null;
        accSvc.ResolveAccount(Ctrl(clientA), ResolveAccountRequest.CreateBuilder()
            .SetRef(AccountReference.CreateBuilder().SetEmail(accA.Email)).Build(), r => resolved = r);
        ok &= Scenarios.Expect(resolved != null && resolved.HasId && resolved.Id.Id == (uint)accA.PersistentID,
            "AccountService.ResolveAccount resolves by email");

        // SessionService: CreateSession, GetSessionState.
        var sessSvc = (BgsSessionService)Service.GetByID(0x13);
        CreateSessionResponse sessCreated = null;
        sessSvc.CreateSession(Ctrl(clientA), CreateSessionRequest.CreateBuilder()
            .SetIdentity(bgs.protocol.account.v1.Identity.CreateBuilder()
                .SetAccount(AccountId.CreateBuilder().SetId((uint)accA.PersistentID))
                .SetGameAccount(BgsGameAccountHandle.CreateBuilder().SetId((uint)accA.GameAccount.PersistentID).SetProgram(17459).SetRegion(1)))
            .Build(), r => sessCreated = r);
        ok &= Scenarios.Expect(sessCreated != null && !string.IsNullOrEmpty(sessCreated.SessionId),
            $"SessionService.CreateSession returns session id ({sessCreated?.SessionId})");

        GetSessionStateResponse sessState = null;
        sessSvc.GetSessionState(Ctrl(clientA), GetSessionStateRequest.CreateBuilder()
            .SetHandle(BgsGameAccountHandle.CreateBuilder().SetId((uint)accA.GameAccount.PersistentID).SetProgram(17459).SetRegion(1))
            .Build(), r => sessState = r);
        ok &= Scenarios.Expect(sessState != null, "SessionService.GetSessionState completes cleanly");

        // PresenceService: Subscribe, Query, BatchSubscribe, BatchUnsubscribe.
        var presSvc = (BgsPresenceService)Service.GetByID(0x0B);
        NoData presSub = null;
        presSvc.Subscribe(Ctrl(clientA), bgs.protocol.presence.v1.SubscribeRequest.CreateBuilder()
            .SetEntityId(accB.GameAccount.BnetEntityId).SetObjectId(101).Build(), r => presSub = r);
        ok &= Scenarios.Expect(presSub != null, "PresenceService.Subscribe succeeds");

        QueryResponse presQuery = null;
        presSvc.Query(Ctrl(clientA), QueryRequest.CreateBuilder()
            .SetEntityId(accB.GameAccount.BnetEntityId)
            .AddKey(FieldKey.CreateBuilder().SetProgram((uint)FieldKeyHelper.Program.BNet).SetGroup(2).SetField(1))
            .Build(), r => presQuery = r);
        ok &= Scenarios.Expect(presQuery != null && presQuery.FieldCount > 0,
            $"PresenceService.Query returns {presQuery?.FieldCount ?? 0} presence fields");

        BatchSubscribeResponse batchSub = null;
        presSvc.BatchSubscribe(Ctrl(clientA), BatchSubscribeRequest.CreateBuilder()
            .AddEntityId(accB.GameAccount.BnetEntityId).SetObjectId(102).Build(), r => batchSub = r);
        ok &= Scenarios.Expect(batchSub != null && batchSub.SubscribeFailedCount == 0,
            "PresenceService.BatchSubscribe succeeds without subscribe failures");

        NoData batchUnsub = null;
        presSvc.BatchUnsubscribe(Ctrl(clientA), BatchUnsubscribeRequest.CreateBuilder()
            .AddEntityId(accB.GameAccount.BnetEntityId).SetObjectId(102).Build(), r => batchUnsub = r);
        ok &= Scenarios.Expect(batchUnsub != null, "PresenceService.BatchUnsubscribe completes cleanly");

        // FriendsService: Subscribe, SendInvitation, AcceptInvitation, UpdateFriendState(friend_note), GetFriendList, ViewFriends, RemoveFriend.
        var friendSvc = (FriendService)Service.GetByID(0x36);
        bgs.protocol.friends.v1.SubscribeResponse friendSubA = null, friendSubB = null;
        friendSvc.Subscribe(Ctrl(clientA), bgs.protocol.friends.v1.SubscribeRequest.CreateBuilder().SetObjectId(201).Build(), r => friendSubA = r);
        friendSvc.Subscribe(Ctrl(clientB), bgs.protocol.friends.v1.SubscribeRequest.CreateBuilder().SetObjectId(202).Build(), r => friendSubB = r);
        ok &= Scenarios.Expect(friendSubA != null && friendSubB != null, "FriendService.Subscribe succeeds for both clients");

        clientB.ClearNotifications();
        var friendInviteCtrl = Ctrl(clientA);
        var inviteParams = InvitationParams.CreateBuilder()
            .SetExtension(FriendInvitationParams.FriendParams, FriendInvitationParams.CreateBuilder()
                .SetTargetBattleTag(accB.BattleTagRaw).Build())
            .Build();
        friendSvc.SendInvitation(friendInviteCtrl, bgs.protocol.friends.v1.SendInvitationRequest.CreateBuilder()
            .SetTargetId(accB.BnetEntityId).SetParams(inviteParams).Build(), _ => { });
        var receivedInvite = clientB.Notifications
            .Where(n => n.Message is bgs.protocol.friends.v1.InvitationNotification)
            .Select(n => ((bgs.protocol.friends.v1.InvitationNotification)n.Message).Invitation)
            .FirstOrDefault();
        ok &= Scenarios.Expect(friendInviteCtrl.Status == 0 && receivedInvite != null,
            $"FriendService.SendInvitation delivers invitation to target (status={friendInviteCtrl.Status})");

        if (receivedInvite != null)
        {
            friendSvc.AcceptInvitation(Ctrl(clientB), bgs.protocol.friends.v1.AcceptInvitationRequest.CreateBuilder().SetInvitationId(receivedInvite.Id).Build(), _ => { });
            ok &= Scenarios.Expect(FriendManager.AreFriends(accA, accB), "FriendService.AcceptInvitation establishes mutual friendship");

            // Friend note via UpdateFriendState ("friend_note") persists in GetFriendList.
            var noteAttr = AttributeV1.CreateBuilder().SetName("friend_note").SetValue(VariantV1.CreateBuilder().SetStringValue("Best barb")).Build();
            friendSvc.UpdateFriendState(Ctrl(clientA), UpdateFriendStateRequest.CreateBuilder()
                .SetTargetId(accB.BnetEntityId).AddAttribute(noteAttr).Build(), _ => { });

            GetFriendListResponse listResp = null;
            friendSvc.GetFriendList(Ctrl(clientA), GetFriendListRequest.DefaultInstance, r => listResp = r);
            var friendEntry = listResp?.FriendsList.FirstOrDefault(f => f.AccountId.Low == accB.PersistentID);
            var savedNote = friendEntry?.AttributeList.FirstOrDefault(a => a.Name == "friend_note")?.Value.StringValue;
            ok &= Scenarios.Expect(savedNote == "Best barb",
                $"FriendService.UpdateFriendState + GetFriendList persists friend_note (got '{savedNote}')");

            // #163: the note lives in the database, so it survives a server restart (memory dropped, next read loads it).
            FriendManager.DropAttributeCache();
            GetFriendListResponse listAfterRestart = null;
            friendSvc.GetFriendList(Ctrl(clientA), GetFriendListRequest.DefaultInstance, r => listAfterRestart = r);
            var noteAfterRestart = listAfterRestart?.FriendsList.FirstOrDefault(f => f.AccountId.Low == accB.PersistentID)
                ?.AttributeList.FirstOrDefault(a => a.Name == "friend_note")?.Value.StringValue;
            ok &= Scenarios.Expect(noteAfterRestart == "Best barb",
                $"the friend note survives a server restart (got '{noteAfterRestart}')");

            // Editing the note replaces the saved one rather than adding a second.
            friendSvc.UpdateFriendState(Ctrl(clientA), UpdateFriendStateRequest.CreateBuilder().SetTargetId(accB.BnetEntityId)
                .AddAttribute(AttributeV1.CreateBuilder().SetName("friend_note").SetValue(VariantV1.CreateBuilder().SetStringValue("Best barb ever")).Build()).Build(), _ => { });
            FriendManager.DropAttributeCache();
            listAfterRestart = null;
            friendSvc.GetFriendList(Ctrl(clientA), GetFriendListRequest.DefaultInstance, r => listAfterRestart = r);
            var editedAttrs = listAfterRestart?.FriendsList.FirstOrDefault(f => f.AccountId.Low == accB.PersistentID)
                ?.AttributeList.Where(a => a.Name == "friend_note").ToList();
            ok &= Scenarios.Expect(editedAttrs != null && editedAttrs.Count == 1 && editedAttrs[0].Value.StringValue == "Best barb ever",
                $"an edited friend note replaces the saved one across a restart (got {editedAttrs?.Count} notes, '{editedAttrs?.FirstOrDefault()?.Value.StringValue}')");

            ViewFriendsResponse viewResp = null;
            friendSvc.ViewFriends(Ctrl(clientA), ViewFriendsRequest.CreateBuilder().SetTargetId(accB.BnetEntityId).Build(), r => viewResp = r);
            ok &= Scenarios.Expect(viewResp != null && viewResp.FriendsList.Any(f => f.AccountId.Low == accA.PersistentID),
                "FriendService.ViewFriends lists friend's friends");
        }

        // NotificationService: online whisper delivered, unknown target status 4, logged-out target 316802, blocked whisper refused with 403.
        var notifSvc = (BgsNotificationService)Service.GetByID(0x0A);
        clientB.ClearNotifications();
        var onlineWhisperCtrl = Ctrl(clientA);
        NoData onlineWhisperResp = null;
        notifSvc.SendNotification(onlineWhisperCtrl, Notification.CreateBuilder()
            .SetTargetId(accB.BnetEntityId)
            .SetType("WHISPER")
            .AddAttribute(AttributeV1.CreateBuilder().SetName("whisper").SetValue(VariantV1.CreateBuilder().SetStringValue("hello B")))
            .Build(), r => onlineWhisperResp = r);
        ok &= Scenarios.Expect(onlineWhisperResp != null && onlineWhisperCtrl.Status == 0 &&
            clientB.Notifications.Any(n => n.Message is Notification nm && nm.Type == "WHISPER"),
            "NotificationService.SendNotification delivers WHISPER to online target");

        var offlineWhisperCtrl = Ctrl(clientA);
        NoData offlineWhisperResp = null;
        notifSvc.SendNotification(offlineWhisperCtrl, Notification.CreateBuilder()
            .SetTargetId(BgsEntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(99999999))
            .SetType("WHISPER")
            .Build(), r => offlineWhisperResp = r);
        ok &= Scenarios.Expect(offlineWhisperResp != null && offlineWhisperCtrl.Status == 4,
            $"NotificationService.SendNotification answers a WHISPER to an unknown account with status 4 without hanging (status={offlineWhisperCtrl.Status})");

        // A known player who is not logged in: the 2.8 client prints its "player offline" text only for 316802.
        var offTag = $"BgsSocOff{Interlocked.Increment(ref _seq)}{Guid.NewGuid().ToString("N")[..4]}";
        var accOff = AccountManager.CreateAccount($"{offTag}@bgs.test", "Headless1", offTag);
        GameAccount gaOff = null;
        try { gaOff = accOff.GameAccount; } catch { }
        if (gaOff == null) GameAccountManager.CreateGameAccount(accOff);
        var offFriendCtrl = Ctrl(clientA);
        NoData offFriendResp = null;
        notifSvc.SendNotification(offFriendCtrl, Notification.CreateBuilder()
            .SetTargetId(accOff.BnetEntityId)
            .SetType("WHISPER")
            .AddAttribute(AttributeV1.CreateBuilder().SetName("whisper").SetValue(VariantV1.CreateBuilder().SetStringValue("are you there")))
            .Build(), r => offFriendResp = r);
        ok &= Scenarios.Expect(offFriendResp != null && offFriendCtrl.Status == BgsNotificationService.WhisperTargetOffline,
            $"NotificationService.SendNotification answers a WHISPER to a logged-out player with 316802, the client's \"player offline\" code (status={offFriendCtrl.Status})");

        // UserManagerService: Subscribe, AddRecentPlayers, ClearRecentPlayers, BlockPlayer (blocks whisper), UnblockPlayer, BlockPlayerForSession.
        var umSvc = (BgsUserManagerService)Service.GetByID(0x35);
        umSvc.Subscribe(Ctrl(clientB), bgs.protocol.user_manager.v1.SubscribeRequest.CreateBuilder().SetObjectId(301).Build(), _ => { });
        umSvc.AddRecentPlayers(Ctrl(clientB), AddRecentPlayersRequest.CreateBuilder()
            .AddPlayers(RecentPlayer.CreateBuilder().SetEntityId(accA.BnetEntityId).SetProgram("D3")).Build(), _ => { });
        bgs.protocol.user_manager.v1.SubscribeResponse umSubAfterAdd = null;
        umSvc.Subscribe(Ctrl(clientB), bgs.protocol.user_manager.v1.SubscribeRequest.CreateBuilder().SetObjectId(301).Build(), r => umSubAfterAdd = r);
        ok &= Scenarios.Expect(umSubAfterAdd != null && umSubAfterAdd.RecentPlayersList.Any(p => p.EntityId.Low == accA.PersistentID),
            "UserManagerService.AddRecentPlayers persists recent players returned by Subscribe");

        // #163: recent players live in the database, so they survive a server restart.
        UserManager.DropRecentPlayersCache();
        bgs.protocol.user_manager.v1.SubscribeResponse umSubAfterRestart = null;
        umSvc.Subscribe(Ctrl(clientB), bgs.protocol.user_manager.v1.SubscribeRequest.CreateBuilder().SetObjectId(301).Build(), r => umSubAfterRestart = r);
        ok &= Scenarios.Expect(umSubAfterRestart != null && umSubAfterRestart.RecentPlayersList.Any(p => p.EntityId.Low == accA.PersistentID && p.Program == "D3"),
            "the recent players survive a server restart");

        umSvc.ClearRecentPlayers(Ctrl(clientB), ClearRecentPlayersRequest.DefaultInstance, _ => { });
        bgs.protocol.user_manager.v1.SubscribeResponse umSubAfterClear = null;
        umSvc.Subscribe(Ctrl(clientB), bgs.protocol.user_manager.v1.SubscribeRequest.CreateBuilder().SetObjectId(301).Build(), r => umSubAfterClear = r);
        ok &= Scenarios.Expect(umSubAfterClear != null && umSubAfterClear.RecentPlayersCount == 0,
            "UserManagerService.ClearRecentPlayers empties recent players");
        UserManager.DropRecentPlayersCache();
        bgs.protocol.user_manager.v1.SubscribeResponse umSubClearedRestart = null;
        umSvc.Subscribe(Ctrl(clientB), bgs.protocol.user_manager.v1.SubscribeRequest.CreateBuilder().SetObjectId(301).Build(), r => umSubClearedRestart = r);
        ok &= Scenarios.Expect(umSubClearedRestart != null && umSubClearedRestart.RecentPlayersCount == 0,
            "cleared recent players stay cleared after a server restart");

        umSvc.BlockPlayer(Ctrl(clientB), BlockPlayerRequest.CreateBuilder().SetTargetId(accA.BnetEntityId).Build(), _ => { });
        ok &= Scenarios.Expect(UserManager.IsBlocked(accB, accA.PersistentID),
            "UserManagerService.BlockPlayer records blocked player");

        var blockedWhisperCtrl = Ctrl(clientA);
        NoData blockedWhisperResp = null;
        notifSvc.SendNotification(blockedWhisperCtrl, Notification.CreateBuilder()
            .SetTargetId(accB.BnetEntityId).SetType("WHISPER").Build(), r => blockedWhisperResp = r);
        ok &= Scenarios.Expect(blockedWhisperResp != null && blockedWhisperCtrl.Status == 403,
            $"NotificationService refuses WHISPER to blocked target with status 403 (status={blockedWhisperCtrl.Status})");

        umSvc.UnblockPlayer(Ctrl(clientB), UnblockPlayerRequest.CreateBuilder().SetTargetId(accA.BnetEntityId).Build(), _ => { });
        ok &= Scenarios.Expect(!UserManager.IsBlocked(accB, accA.PersistentID),
            "UserManagerService.UnblockPlayer removes block");

        umSvc.BlockPlayerForSession(Ctrl(clientB), BlockPlayerRequest.CreateBuilder().SetTargetId(accA.BnetEntityId).Build(), _ => { });
        ok &= Scenarios.Expect(UserManager.IsBlocked(accB, accA.PersistentID),
            "UserManagerService.BlockPlayerForSession blocks player for session");
        umSvc.UnblockPlayer(Ctrl(clientB), UnblockPlayerRequest.CreateBuilder().SetTargetId(accA.BnetEntityId).Build(), _ => { });

        // Remove friend cleanup.
        friendSvc.RemoveFriend(Ctrl(clientA), RemoveFriendRequest.CreateBuilder().SetTargetId(accB.BnetEntityId).Build(), _ => { });
        ok &= Scenarios.Expect(!FriendManager.AreFriends(accA, accB), "FriendService.RemoveFriend removes friendship");

        // ReportService: registered by hash 0x7CAF61C9, SendReport persists DBReport, SubmitReport succeeds.
        var reportServiceId = Service.GetByHash((uint)StringHashHelper.HashIdentity("bnet.protocol.report.ReportService"));
        ok &= Scenarios.Expect(reportServiceId == 0x3A,
            $"ReportService registered under bnet.protocol.report.ReportService hash (id=0x{reportServiceId:X})");
        var reportSvc = (BgsReportService)Service.GetByID(reportServiceId);
        NoData repDone = null;
        var reportNote = $"bgs-test-report-{Guid.NewGuid():N}";
        reportSvc.SendReport(Ctrl(clientA), SendReportRequest.CreateBuilder()
            .SetReport(Report.CreateBuilder()
                .SetReportType("harassment")
                .AddAttribute(AttributeV1.CreateBuilder().SetName("description").SetValue(VariantV1.CreateBuilder().SetStringValue(reportNote)))
                .AddAttribute(AttributeV1.CreateBuilder().SetName("target").SetValue(VariantV1.CreateBuilder().SetEntityIdValue(accB.GameAccount.BnetEntityId))))
            .Build(), r => repDone = r);
        var savedReports = DBSessions.SessionQueryWhere<DBReport>(r => r.Note == reportNote);
        ok &= Scenarios.Expect(repDone != null && savedReports.Count == 1 && savedReports[0].Type == "harassment",
            $"ReportService.SendReport persists DBReport row (count={savedReports.Count})");

        // The real 2.8 client names the report's comment "ComplaintNote" (packet.log, Report player).
        var clientNote = $"bgs-client-note-{Guid.NewGuid():N}";
        reportSvc.SendReport(Ctrl(clientA), SendReportRequest.CreateBuilder()
            .SetReport(Report.CreateBuilder()
                .SetReportType("harassment")
                .AddAttribute(AttributeV1.CreateBuilder().SetName("ComplaintNote").SetValue(VariantV1.CreateBuilder().SetStringValue(clientNote)))
                .AddAttribute(AttributeV1.CreateBuilder().SetName("target").SetValue(VariantV1.CreateBuilder().SetEntityIdValue(accB.GameAccount.BnetEntityId))))
            .Build(), _ => { });
        ok &= Scenarios.Expect(DBSessions.SessionQueryWhere<DBReport>(r => r.Note == clientNote).Count == 1,
            "ReportService.SendReport saves the client's ComplaintNote as the report's note");

        NoData subRepDone = null;
        reportSvc.SubmitReport(Ctrl(clientA), SubmitReportRequest.CreateBuilder().Build(), r => subRepDone = r);
        ok &= Scenarios.Expect(subRepDone != null, "ReportService.SubmitReport completes cleanly");

        // Friends saw "In Menus" while the account played: joining a game must set the screen to 0 (in game),
        // leaving it back to 1 (menus), and the presence query for D3 group 4 field 2 must follow.
        var ga = accA.GameAccount;
        long Screen() => ga.QueryField(FieldKey.CreateBuilder().SetProgram((uint)FieldKeyHelper.Program.D3).SetGroup(4).SetField(2).Build()).Value.IntValue;
        var joined = (DiIiS_NA.LoginServer.GamesSystem.GameDescriptor)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(DiIiS_NA.LoginServer.GamesSystem.GameDescriptor));
        joined.DynamicId = 0x5C2EE40;
        ga.ScreenStatus = D3.PartyMessage.ScreenStatus.CreateBuilder().SetScreen(1).SetStatus(1).Build();
        ga.EnterGameSession(joined);
        ok &= Scenarios.Expect(ga.ScreenStatus.Screen == 0 && Screen() == 0, $"entering a game session shows the friend in game (screen {Screen()})");
        ga.LeaveGameSession(joined.DynamicId);
        ok &= Scenarios.Expect(ga.ScreenStatus.Screen == 1 && Screen() == 1, $"leaving it shows the friend in menus (screen {Screen()})");

        return ok;
    }

    public static bool Party(Options o)
    {
        var ok = true;
        var (accHost, host) = MakeAccount("BgsPtyH");
        var (accGuest, guest) = MakeAccount("BgsPtyG");
        var (accThird, third) = MakeAccount("BgsPtyT");

        var hostHero = CreateHeroViaRpc(host, "PartyHost", ToonClass.Barbarian);
        var guestHero = CreateHeroViaRpc(guest, "PartyGuest", ToonClass.Wizard);
        var thirdHero = CreateHeroViaRpc(third, "PartyThird", ToonClass.Monk);
        CallV2(host, 3, SelectHero.CreateBuilder().SetHeroId(hostHero.IdLow).Build());
        CallV2(guest, 3, SelectHero.CreateBuilder().SetHeroId(guestHero.IdLow).Build());
        CallV2(third, 3, SelectHero.CreateBuilder().SetHeroId(thirdHero.IdLow).Build());

        // Give host a saved Act 0 quest so we verify Game Settings edits are NOT clobbered back to Act 0!
        accHost.GameAccount.CurrentToon.CurrentAct = 0;
        accHost.GameAccount.CurrentToon.CurrentQuestId = 87700;
        accHost.GameAccount.CurrentToon.CurrentQuestStepId = 46;

        // ChannelOwnerService: CreateChannel, ListChannels, GetChannelInfo.
        var ownerSvc = (BgsChannelOwnerService)Service.GetByID(0x31);
        CreateChannelResponse created = null;
        ownerSvc.CreateChannel(Ctrl(host), CreateChannelRequest.CreateBuilder()
            .SetObjectId(501)
            .SetChannelState(bgs.protocol.channel.v1.ChannelState.CreateBuilder().SetMaxMembers(4).SetMinMembers(1))
            .Build(), r => created = r);
        ok &= Scenarios.Expect(created != null && host.PartyChannel != null,
            $"ChannelOwnerService.CreateChannel creates party channel {created?.ObjectId}");

        var party = host.PartyChannel;

        ListChannelsResponse listed = null;
        ownerSvc.ListChannels(Ctrl(host), ListChannelsRequest.CreateBuilder()
            .SetOptions(ListChannelsOptions.CreateBuilder()
                .SetStartIndex(0)
                .SetMaxResults(20)
                .SetAttributeFilter(AttributeFilter.CreateBuilder().SetOp(AttributeFilter.Types.Operation.MATCH_ALL)))
            .Build(), r => listed = r);
        ok &= Scenarios.Expect(listed != null, "ChannelOwnerService.ListChannels completes cleanly");

        GetChannelInfoResponse info = null;
        ownerSvc.GetChannelInfo(Ctrl(host), GetChannelInfoRequest.CreateBuilder().SetChannelId(party.BnetEntityId).Build(), r => info = r);
        ok &= Scenarios.Expect(info != null && info.HasChannelInfo, "ChannelOwnerService.GetChannelInfo returns party info");

        // ChannelService.UpdateChannelState: Campaign Act/Quest selection preserved when ResumeFromSave is not set.
        var chanSvc = (BgsChannelService)Service.GetByID(0x10);
        var campaignParams = GameCreateParams.CreateBuilder()
            .SetGameType(1)
            .SetCreationFlags(0)
            .SetCampaignOrAdventureMode(CampaignOrAdventureModeCreateParams.CreateBuilder()
                .SetAct(100)
                .SetSnoQuest(80322)
                .SetQuestStepId(-1)
                .SetHandicapLevel(2))
            .Build();
        var updateCtrl = Ctrl(host);
        updateCtrl.LastCallHeader = Header.CreateBuilder().SetServiceId(0x10).SetToken(1).SetObjectId(party.DynamicId).Build();
        chanSvc.UpdateChannelState(updateCtrl, UpdateChannelStateRequest.CreateBuilder()
            .SetStateChange(bgs.protocol.channel.v1.ChannelState.CreateBuilder()
                .AddAttribute(AttributeV1.CreateBuilder()
                    .SetName("D3.Party.GameCreateParams")
                    .SetValue(VariantV1.CreateBuilder().SetMessageValue(campaignParams.ToByteString()))))
            .Build(), _ => { });
        var storedCampaign = GameCreateParams.ParseFrom(party.Attributes["D3.Party.GameCreateParams"].Value.MessageValue);
        ok &= Scenarios.Expect(storedCampaign.CampaignOrAdventureMode.Act == 100 && storedCampaign.CampaignOrAdventureMode.SnoQuest == 80322 && storedCampaign.CampaignOrAdventureMode.HandicapLevel == 2,
            $"UpdateChannelState preserves explicit Campaign Act/Quest (act={storedCampaign.CampaignOrAdventureMode.Act}, quest={storedCampaign.CampaignOrAdventureMode.SnoQuest})");

        // ChannelService.UpdateChannelState: Adventure Mode (Act=3000) preserved and not clobbered back to campaign save.
        var advParams = GameCreateParams.CreateBuilder()
            .SetGameType(1)
            .SetCreationFlags(0)
            .SetCampaignOrAdventureMode(CampaignOrAdventureModeCreateParams.CreateBuilder()
                .SetAct(3000)
                .SetSnoQuest(312429)
                .SetQuestStepId(-1)
                .SetResumeFromSaveHeroId(hostHero)
                .SetHandicapLevel(4))
            .Build();
        chanSvc.UpdateChannelState(updateCtrl, UpdateChannelStateRequest.CreateBuilder()
            .SetStateChange(bgs.protocol.channel.v1.ChannelState.CreateBuilder()
                .AddAttribute(AttributeV1.CreateBuilder()
                    .SetName("D3.Party.GameCreateParams")
                    .SetValue(VariantV1.CreateBuilder().SetMessageValue(advParams.ToByteString()))))
            .Build(), _ => { });
        var storedAdv = GameCreateParams.ParseFrom(party.Attributes["D3.Party.GameCreateParams"].Value.MessageValue);
        ok &= Scenarios.Expect(storedAdv.CampaignOrAdventureMode.Act == 3000 && storedAdv.CampaignOrAdventureMode.HandicapLevel == 4,
            $"UpdateChannelState preserves Adventure Mode Act=3000 (act={storedAdv.CampaignOrAdventureMode.Act}, handicap={storedAdv.CampaignOrAdventureMode.HandicapLevel})");

        // ChannelInvitationService: Subscribe, SendInvitation, AcceptInvitation, ListChannelCount, SuggestInvitation (Ask to Join).
        var invSvc = (BgsChannelInvitationService)Service.GetByID(0x33);
        invSvc.Subscribe(Ctrl(host), bgs.protocol.channel.v1.SubscribeRequest.CreateBuilder().SetObjectId(601).Build(), _ => { });
        invSvc.Subscribe(Ctrl(guest), bgs.protocol.channel.v1.SubscribeRequest.CreateBuilder().SetObjectId(602).Build(), _ => { });
        invSvc.Subscribe(Ctrl(third), bgs.protocol.channel.v1.SubscribeRequest.CreateBuilder().SetObjectId(603).Build(), _ => { });

        guest.ClearNotifications();
        invSvc.SendInvitation(Ctrl(host), bgs.protocol.channel.v1.SendInvitationRequest.CreateBuilder()
            .SetTargetId(accGuest.GameAccount.BnetEntityId)
            .SetParams(InvitationParams.CreateBuilder()
                .SetExtension(ChannelInvitationParams.ChannelParams, ChannelInvitationParams.CreateBuilder()
                    .SetChannelId(party.BnetEntityId).SetServiceType(1).Build()))
            .Build(), _ => { });
        var partyInv = guest.Notifications
            .Where(n => n.Message is InvitationAddedNotification)
            .Select(n => ((InvitationAddedNotification)n.Message).Invitation)
            .FirstOrDefault();
        ok &= Scenarios.Expect(partyInv != null, "ChannelInvitationService.SendInvitation delivers party invite to guest");

        if (partyInv != null)
        {
            AcceptInvitationResponse accInvResp = null;
            invSvc.AcceptInvitation(Ctrl(guest), bgs.protocol.channel.v1.AcceptInvitationRequest.CreateBuilder()
                .SetInvitationId(partyInv.Id).SetObjectId(502).Build(), r => accInvResp = r);
            ok &= Scenarios.Expect(accInvResp != null && party.HasUser(guest),
                $"ChannelInvitationService.AcceptInvitation joins guest to party (members={party.Members.Count})");
        }

        ListChannelCountResponse countResp = null;
        invSvc.ListChannelCount(Ctrl(host), ListChannelCountRequest.CreateBuilder()
            .SetMemberId(accHost.GameAccount.BnetEntityId).SetServiceType(1).Build(), r => countResp = r);
        ok &= Scenarios.Expect(countResp != null && countResp.ChannelCount >= 1,
            $"ChannelInvitationService.ListChannelCount returns {countResp?.ChannelCount ?? 0} channel(s)");

        // Ask-to-join (SuggestInvitation) notifies party leader and calls done cleanly.
        host.ClearNotifications();
        NoData suggestDone = null;
        invSvc.SuggestInvitation(Ctrl(third), SuggestInvitationRequest.CreateBuilder()
            .SetChannelId(party.BnetEntityId)
            .SetTargetId(accThird.GameAccount.BnetEntityId)
            .SetApprovalId(accHost.GameAccount.BnetEntityId)
            .Build(), r => suggestDone = r);
        ok &= Scenarios.Expect(suggestDone != null && host.Notifications.Any(n => n.Message is SuggestionAddedNotification),
            "ChannelInvitationService.SuggestInvitation notifies party leader and calls done");

        // Join third directly via JoinChannel so we have 3 members for leader promote + chat + remove tests.
        JoinChannelResponse join3 = null;
        ownerSvc.JoinChannel(Ctrl(third), JoinChannelRequest.CreateBuilder()
            .SetChannelId(party.BnetEntityId).SetObjectId(503).Build(), r => join3 = r);
        ok &= Scenarios.Expect(join3 != null && party.Members.Count == 3,
            $"ChannelOwnerService.JoinChannel joins 3rd member (members={party.Members.Count})");

        // Public game search (#205): the leader sets D3.Party.SearchForPublicGame.Params, then a remove_reason, then
        // clears it with an empty value. Sent on as an empty message, a member's client took it for a new search by
        // the leader, waited for it forever and refused its own Join Game later with 300005.
        void SetSearch(VariantV1.Builder value) => chanSvc.UpdateChannelState(updateCtrl, UpdateChannelStateRequest.CreateBuilder()
            .SetStateChange(bgs.protocol.channel.v1.ChannelState.CreateBuilder()
                .AddAttribute(AttributeV1.CreateBuilder().SetName("D3.Party.SearchForPublicGame.Params").SetValue(value)))
            .Build(), _ => { });
        bgs.protocol.Attribute LastSearch() => guest.Notifications.Select(n => n.Message).OfType<UpdateChannelStateNotification>()
            .LastOrDefault()?.StateChange.AttributeList.FirstOrDefault(a => a.Name == "D3.Party.SearchForPublicGame.Params");
        guest.ClearNotifications();
        SetSearch(VariantV1.CreateBuilder().SetMessageValue(D3.PartyMessage.SearchForPublicGameParams.CreateBuilder().SetStartTime(1).Build().ToByteString()));
        ok &= Scenarios.Expect(LastSearch() is { Value.HasMessageValue: true } searching &&
            D3.PartyMessage.SearchForPublicGameParams.ParseFrom(searching.Value.MessageValue).StartTime == 1, "the leader's public game search reaches the members");
        SetSearch(VariantV1.CreateBuilder());
        ok &= Scenarios.Expect(LastSearch() is { Value.HasMessageValue: false }, "clearing it reaches the members as an empty value, not an empty search");
        guest.ClearNotifications();
        chanSvc.UpdateChannelState(updateCtrl, UpdateChannelStateRequest.CreateBuilder()
            .SetStateChange(bgs.protocol.channel.v1.ChannelState.CreateBuilder().AddAttribute(AttributeV1.CreateBuilder()
                .SetName("D3.Party.JoinPermission").SetValue(VariantV1.CreateBuilder().SetIntValue(3))))
            .Build(), _ => { });
        ok &= Scenarios.Expect(LastSearch() is { Value.HasMessageValue: false }, "and stays empty in the party state sent with later changes");

        // Party chat SendMessage (normal + empty-attribute safety).
        guest.ClearNotifications();
        var msgCtrl = Ctrl(host);
        msgCtrl.LastCallHeader = Header.CreateBuilder().SetServiceId(0x10).SetToken(2).SetObjectId(party.DynamicId).Build();
        chanSvc.SendMessage(msgCtrl, SendMessageRequest.CreateBuilder()
            .SetMessage(Message.CreateBuilder().AddAttribute(
                AttributeV1.CreateBuilder().SetName("message").SetValue(VariantV1.CreateBuilder().SetStringValue("party hello"))))
            .Build(), _ => { });
        ok &= Scenarios.Expect(guest.Notifications.Any(n => n.Message is SendMessageNotification),
            "ChannelService.SendMessage delivers party chat to members");
        chanSvc.SendMessage(msgCtrl, SendMessageRequest.CreateBuilder().SetMessage(Message.DefaultInstance).Build(), _ => { });

        // Leader promotion via ChannelService.UpdateMemberState.
        guest.ClearNotifications();
        chanSvc.UpdateMemberState(msgCtrl, UpdateMemberStateRequest.CreateBuilder()
            .AddStateChange(bgs.protocol.channel.v1.Member.CreateBuilder()
                .SetIdentity(bgs.protocol.Identity.CreateBuilder().SetGameAccountId(accGuest.GameAccount.BnetEntityId))
                .SetState(MemberState.CreateBuilder().AddRole(2)))
            .Build(), _ => { });
        ok &= Scenarios.Expect(party.Owner == guest && guest.Notifications.Any(n => n.Message is UpdateMemberStateNotification),
            "ChannelService.UpdateMemberState promotes guest to party leader and notifies members");

        // RemoveMember + Dissolve (and double-remove safety).
        var removeCtrl = Ctrl(guest);
        removeCtrl.LastCallHeader = Header.CreateBuilder().SetServiceId(0x10).SetToken(3).SetObjectId(party.DynamicId).Build();
        chanSvc.RemoveMember(removeCtrl, RemoveMemberRequest.CreateBuilder()
            .SetMemberId(accThird.GameAccount.BnetEntityId).SetReason(1).Build(), _ => { });
        ok &= Scenarios.Expect(!party.HasUser(third) && party.Members.Count == 2,
            $"ChannelService.RemoveMember kicks 3rd member (remaining={party.Members.Count})");
        // Double remove must not throw KeyNotFoundException.
        party.RemoveMember(third, Channel.RemoveReason.Kicked);

        // One of the last two leaving (here going offline) keeps the party for the other: a dissolve sent the remaining
        // member an OnLeave, and the real client then dropped out of its game.
        host.ClearNotifications();
        guest.ClearNotifications();
        party.RemoveMember(host, Channel.RemoveReason.Left, wentOffline: true);
        ok &= Scenarios.Expect(!party.HasUser(host) && party.HasUser(guest) && party.Members.Count == 1 && party.Owner == guest &&
                guest.Notifications.Any(n => n.Message is bgs.protocol.channel.v1.MemberRemovedNotification) &&
                !guest.Notifications.Any(n => n.Message is bgs.protocol.channel.v1.LeaveNotification) &&
                host.Notifications.Any(n => n.Message is bgs.protocol.channel.v1.LeaveNotification),
            $"a member leaving a two-member party leaves the other in it, told of the removal and not made to leave (remaining={party.Members.Count}, guest told to leave={guest.Notifications.Any(n => n.Message is bgs.protocol.channel.v1.LeaveNotification)})");

        NoData dissolveDone = null;
        chanSvc.Dissolve(removeCtrl, DissolveRequest.DefaultInstance, r => dissolveDone = r);
        ok &= Scenarios.Expect(dissolveDone != null && party.Members.Count == 0,
            "ChannelService.Dissolve cleanly dissolves party");

        // GameRequestService: JoinGame unknown game sends MatchmakingResultNotification(31001) without hanging.
        var grSvc = (BgsGameRequestService)Service.GetByID(0x57);
        host.ClearNotifications();
        JoinGameResponse joinUnknownResp = null;
        grSvc.JoinGame(Ctrl(host), JoinGameRequest.CreateBuilder()
            .SetGameHandle(GameHandle.CreateBuilder().SetGameInstanceId(99999999))
            .AddPlayer(Player.CreateBuilder().SetGameAccount(BgsGameAccountHandle.CreateBuilder().SetId((uint)accHost.GameAccount.PersistentID).SetProgram(17459).SetRegion(1)))
            .Build(), r => joinUnknownResp = r);
        ok &= Scenarios.Expect(joinUnknownResp != null && host.MatchmakingResults.Contains(31001u),
            "GameRequestService.JoinGame on missing game responds and notifies result 31001");

        // MatchmakingGetStats(250) works for Campaign and Adventure/Bounties filters.
        var (mmCampResp, mmCampStatus) = CallV2(host, 250, MatchmakingGetStats.CreateBuilder()
            .SetPartition(1).SetGameAct(0).SetGameQuest(87700).SetHandicapLevel(0).SetMonsterLevel(1).Build());
        var (mmAdvResp, mmAdvStatus) = CallV2(host, 250, MatchmakingGetStats.CreateBuilder()
            .SetPartition(2).SetGameAct(3000).SetGameQuest(312429).SetHandicapLevel(4).SetMonsterLevel(70).Build());
        ok &= Scenarios.Expect(mmCampStatus == 0 && mmAdvStatus == 0 && mmCampResp != null && mmAdvResp != null,
            "MatchmakingGetStats(250) answers Campaign and Adventure Mode stats queries");

        return ok;
    }

    public static bool Guilds(Options o)
    {
        var ok = true;
        var (accLeader, leader) = MakeAccount("BgsGldL");
        var (accMember, member) = MakeAccount("BgsGldM");
        var lHero = CreateHeroViaRpc(leader, "GuildLead", ToonClass.Crusader);
        var mHero = CreateHeroViaRpc(member, "GuildMem", ToonClass.DemonHunter);
        CallV2(leader, 3, SelectHero.CreateBuilder().SetHeroId(lHero.IdLow).Build());
        CallV2(member, 3, SelectHero.CreateBuilder().SetHeroId(mHero.IdLow).Build());

        var suffix = Guid.NewGuid().ToString("N")[..5];
        var clanName = $"TestClan{suffix}";
        var clanTag = $"T{suffix[..3].ToUpperInvariant()}";

        // Create Clan(120).
        var (createResp, createStatus) = CallV2(leader, 120, GuildCreate.CreateBuilder()
            .SetName(clanName).SetTag(clanTag).SetLanguage(0).SetLookingForMembers(true).Build());
        var clanId = GuildId.ParseFrom(ResultBlob(createResp)).GuildId_;
        ok &= Scenarios.Expect(createStatus == 0 && clanId != 0,
            $"GuildCreate(120) creates clan '{clanName}' [{clanTag}] (id={clanId})");

        // SearchGuilds(190), GetPlayerGuilds(158), GuildGetSummaries(136), GuildGetExtendedInfo(139).
        var (searchResp, _) = CallV2(member, 190, GuildSearch.CreateBuilder().SetName(clanName).SetClanOrGroup(0).SetLocale(0).Build());
        var searchResults = GuildSearchResultList.ParseFrom(ResultBlob(searchResp));
        ok &= Scenarios.Expect(searchResults.ResultsList.Any(g => g.GuildId == clanId),
            $"GuildSearch(190) finds newly created clan (hits={searchResults.ResultsCount})");

        var (myGuildsResp, _) = CallV2(leader, 158, GetPlayerGuilds.CreateBuilder().SetGuildCategory(0).SetTargetId(accLeader.GameAccount.PersistentID).Build());
        var myGuilds = GuildInfoList.ParseFrom(ResultBlob(myGuildsResp));
        ok &= Scenarios.Expect(myGuilds.GuildsList.Any(g => g.GuildId == clanId),
            "GetPlayerGuilds(158) lists leader's clan");

        var (sumResp, _) = CallV2(member, 136, GuildIds.CreateBuilder().AddGuildIds_(clanId).Build());
        var summaries = GuildSummariesResponse.ParseFrom(ResultBlob(sumResp));
        ok &= Scenarios.Expect(summaries.GuildSummariesList.Any(g => g.GuildId == clanId && g.HasSummary && g.Summary.GuildName == clanName),
            "GuildIds(136) resolves clan summary");

        var (extResp, _) = CallV2(member, 139, GuildId.CreateBuilder().SetGuildId_(clanId).Build());
        var extInfo = ExtendedInfo.ParseFrom(ResultBlob(extResp));
        ok &= Scenarios.Expect(extInfo.GuildId == clanId, "GuildGetExtendedInfo(139) returns extended info");

        // GuildInvite(121) null-safety for unknown target, then real invite + AcceptInviteToGuild(122) + GuildFetchRoster(159).
        var (_, badInvStatus) = CallV2(leader, 121, GuildInvite.CreateBuilder().SetGuildId(clanId).SetInviteeId(99999999).Build());
        ok &= Scenarios.Expect(badInvStatus == 0, "GuildInvite(121) handles unknown target without crashing");

        CallV2(leader, 121, GuildInvite.CreateBuilder().SetGuildId(clanId).SetInviteeId(accMember.GameAccount.PersistentID).Build());
        CallV2(member, 122, GuildInviteResponse.CreateBuilder().SetGuildId(clanId).SetResult(true).Build());

        var (rosterResp, _) = CallV2(leader, 159, GuildId.CreateBuilder().SetGuildId_(clanId).Build());
        var roster = MemberList.ParseFrom(ResultBlob(rosterResp));
        ok &= Scenarios.Expect(roster.MembersCount == 2,
            $"GuildInvite(121) + Accept(122) + GuildFetchRoster(159) shows 2 members (count={roster.MembersCount})");

        // MOTD(124), Description(144), News(125/150/154/155), Rank(127/129/130), Note(131), SearchSettings(153), LFM(156).
        CallV2(leader, 124, GuildSetMotd.CreateBuilder().SetGuildId(clanId).SetMotd("Welcome offline").Build());
        CallV2(leader, 144, GuildSetDescription.CreateBuilder().SetGuildId(clanId).SetDescription("Offline test clan").Build());
        var guild = GuildManager.GetGuildById(clanId);
        ok &= Scenarios.Expect(guild.MOTD == "Welcome offline" && guild.Description == "Offline test clan",
            "GuildSetMotd(124) and GuildSetDescription(144) update clan metadata");

        CallV2(leader, 125, GuildSetNews.CreateBuilder()
            .SetGuildId(clanId)
            .SetAccountId(D3GaHandle(accLeader.GameAccount))
            .SetNewsType(0)
            .SetNewsData(ByteString.CopyFromUtf8("First news post"))
            .SetNewsFlags(0)
            .Build());
        var (newsResp, _) = CallV2(leader, 150, GuildFetchNews.CreateBuilder().SetGuildId(clanId).SetNewsTime(0).Build());
        var newsList = NewsList.ParseFrom(ResultBlob(newsResp));
        var post = newsList.NewsPropList.FirstOrDefault(p => p.NewsData.ToStringUtf8() == "First news post");
        ok &= Scenarios.Expect(post != null, $"GuildSetNews(125) + GuildFetchNews(150) persists post (count={newsList.NewsPropCount})");

        if (post != null)
        {
            CallV2(leader, 154, GuildEditNews.CreateBuilder()
                .SetGuildId(clanId).SetNewsId(post.NewsId).SetNewsData(ByteString.CopyFromUtf8("Edited news post")).SetNewsFlags(0).Build());
            var (editedNewsResp, _) = CallV2(leader, 150, GuildFetchNews.CreateBuilder().SetGuildId(clanId).SetNewsTime(0).Build());
            ok &= Scenarios.Expect(NewsList.ParseFrom(ResultBlob(editedNewsResp)).NewsPropList.Any(p => p.NewsData.ToStringUtf8() == "Edited news post"),
                "GuildEditNews(154) updates news contents");

            CallV2(leader, 155, GuildDeleteNews.CreateBuilder().SetGuildId(clanId).SetNewsId(post.NewsId).Build());
            var (deletedNewsResp, _) = CallV2(leader, 150, GuildFetchNews.CreateBuilder().SetGuildId(clanId).SetNewsTime(0).Build());
            ok &= Scenarios.Expect(!NewsList.ParseFrom(ResultBlob(deletedNewsResp)).NewsPropList.Any(p => p.NewsId == post.NewsId),
                "GuildDeleteNews(155) removes news post");
        }

        CallV2(leader, 127, GuildModifyRank.CreateBuilder().SetGuildId(clanId).SetRankId(2).SetName("Veteran").SetPermission(123).Build());
        CallV2(leader, 129, GuildPromoteMember.CreateBuilder().SetGuildId(clanId).SetMemberId((uint)accMember.GameAccount.PersistentID).Build());
        CallV2(leader, 130, GuildDemoteMember.CreateBuilder().SetGuildId(clanId).SetMemberId((uint)accMember.GameAccount.PersistentID).Build());
        CallV2(leader, 131, GuildSetPlayerNote.CreateBuilder().SetGuildId(clanId).SetMemberId((uint)accMember.GameAccount.PersistentID).SetNote("Trusted DPS").Build());
        ok &= Scenarios.Expect(guild.Members[accMember.GameAccount].Note == "Trusted DPS",
            "GuildModifyRank(127)/Promote(129)/Demote(130)/SetPlayerNote(131) update member state");

        CallV2(leader, 153, GuildSetSearchSettings.CreateBuilder().SetGuildId(clanId).SetSearchCategory(2).SetLanguage(1).Build());
        CallV2(leader, 156, GuildSetLFM.CreateBuilder().SetGuildId(clanId).SetLfm(false).Build());
        ok &= Scenarios.Expect(guild.Category == 2 && guild.Language == 1 && !guild.IsLFM,
            "GuildSetSearchSettings(153) and GuildSetLFM(156) update search flags");

        // Transfer leader(145), original leader leaves(132), new leader disbands(134), and same name can be re-created.
        CallV2(leader, 145, GuildSetLeader.CreateBuilder().SetGuildId(clanId).SetMemberId((uint)accMember.GameAccount.PersistentID).Build());
        ok &= Scenarios.Expect(guild.Owner == accMember.GameAccount, "GuildSetLeader(145) transfers clan leadership");

        CallV2(leader, 132, GuildId.CreateBuilder().SetGuildId_(clanId).Build());
        ok &= Scenarios.Expect(!guild.Members.ContainsKey(accLeader.GameAccount) && guild.Members.ContainsKey(accMember.GameAccount),
            "GuildLeave(132) removes leaving member while keeping remaining leader");

        CallV2(member, 134, GuildId.CreateBuilder().SetGuildId_(clanId).Build());
        ok &= Scenarios.Expect(guild.Disbanded, "GuildDisband(134) disbands clan");

        var (recreateResp, _) = CallV2(leader, 120, GuildCreate.CreateBuilder()
            .SetName(clanName).SetTag(clanTag).SetLanguage(0).SetLookingForMembers(true).Build());
        var recreatedId = GuildId.ParseFrom(ResultBlob(recreateResp)).GuildId_;
        ok &= Scenarios.Expect(recreatedId != 0 && recreatedId != clanId,
            $"Disbanded clan name/tag can be re-created cleanly (new id={recreatedId})");

        // Community(138): privacy level(157), enter/exit chat(140/141), suggest/invite list/revoke(148/146/147/152), kick(133).
        var (commResp, _) = CallV2(leader, 138, GroupCreate.CreateBuilder()
            .SetName($"TestComm{suffix}").SetSearchCategory(0).SetLanguage(0).SetPrivacyLevel(1).Build());
        var commId = GuildId.ParseFrom(ResultBlob(commResp)).GuildId_;
        var comm = GuildManager.GetGuildById(commId);
        ok &= Scenarios.Expect(commId != 0 && comm != null && !comm.IsClan,
            $"GroupCreate(138) creates community (id={commId})");

        CallV2(leader, 157, GroupSetPrivacyLevel.CreateBuilder().SetGroupId(commId).SetPrivacyLevel(2).Build());
        ok &= Scenarios.Expect(comm.IsInviteRequired, "GroupSetPrivacyLevel(157) updates community privacy");

        CallV2(member, 148, GuildSuggest.CreateBuilder().SetGuildId(commId).SetOtherAccountId(accMember.GameAccount.PersistentID).Build());
        var (invListResp, _) = CallV2(leader, 146, GuildId.CreateBuilder().SetGuildId_(commId).Build());
        ok &= Scenarios.Expect(InviteList.ParseFrom(ResultBlob(invListResp)) != null, "GuildSuggest(148) + GetInviteList(146) succeed");
        CallV2(leader, 147, GuildCancelInvite.CreateBuilder().SetGuildId(commId).SetAccountId(accMember.GameAccount.PersistentID).Build());
        CallV2(member, 152, GuildCancelInvite.CreateBuilder().SetGuildId(commId).SetAccountId(accMember.GameAccount.PersistentID).Build());

        CallV2(leader, 121, GuildInvite.CreateBuilder().SetGuildId(commId).SetInviteeId(accMember.GameAccount.PersistentID).Build());
        CallV2(member, 122, GuildInviteResponse.CreateBuilder().SetGuildId(commId).SetResult(true).Build());
        CallV2(member, 140, GuildId.CreateBuilder().SetGuildId_(commId).Build());
        ok &= Scenarios.Expect(comm.GroupChatChannel.HasUser(member), "GroupEnterChat(140) joins community chat channel");
        CallV2(member, 141, GuildId.CreateBuilder().SetGuildId_(commId).Build());
        ok &= Scenarios.Expect(!comm.GroupChatChannel.HasUser(member), "GroupExitChat(141) leaves community chat channel");

        CallV2(leader, 133, GuildKickMember.CreateBuilder().SetGuildId(commId).SetMemberId((uint)accMember.GameAccount.PersistentID).Build());
        ok &= Scenarios.Expect(!comm.Members.ContainsKey(accMember.GameAccount), "GuildKickMember(133) removes kicked member");

        return ok;
    }
}
