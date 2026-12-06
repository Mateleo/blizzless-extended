using bgs.protocol.game_utilities.v2.client;
using bgs.protocol.v2;
using D3.GameMessage;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.ServicesSystem;
using DiIiS_NA.LoginServer.ServicesSystem.Services;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class CampaignResetChecks
{
    public static bool Run(Options options)
    {
        var prefix = $"reset{Guid.NewGuid():N}";
        var hero = HostSetup.EnsureToon(options, 0, "Barbarian", prefix);
        var sibling = HostSetup.EnsureToon(options, 0, "Wizard", prefix);
        var stranger = HostSetup.EnsureToon(options, 1, "Monk", prefix);
        foreach (var toon in new[] { hero, sibling, stranger })
        {
            toon.CurrentAct = 400;
            toon.CurrentQuestId = 251355;
            toon.CurrentQuestStepId = 10;
            toon.Settings = toon.Settings.ToBuilder().SetLastPlayedMode(1).SetGameHandicap(2).Build();
            DBSessions.SessionSave(new DBQuestHistory
                { DBToon = toon.DbToon, QuestId = 136656, isCompleted = true });
        }
        DBSessions.SessionSave(new DBQuestHistory { DBToon = hero.DbToon, QuestId = 312429 });

        var client = OfflineBattleClient.LogIn(hero);
        hero.GameAccount.ProgramField.Value = "D3";
        var controller = new HandlerController { Client = client };
        var service = (GameUtilitiesServiceV2)Service.GetByID(0x39);

        bool Reset(ulong id)
        {
            var payload = ResetHeroStoryProgress.CreateBuilder().SetHeroId(id).Build().ToByteString();
            var request = ProcessTaskRequest.CreateBuilder()
                .AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("CustomMessageId")
                    .SetValue(Variant.CreateBuilder().SetIntValue(27)))
                .AddAttribute(bgs.protocol.v2.Attribute.CreateBuilder().SetName("CustomMessage")
                    .SetValue(Variant.CreateBuilder().SetBlobValue(payload)))
                .Build();
            ProcessTaskResponse response = null;
            service.ProcessTask(controller, request, result => response = result);
            var result = response.ResultList.SingleOrDefault(attribute =>
                attribute.Name == "CustomMessage" && attribute.Value.HasBlobValue);
            if (result == null)
                return false;
            var digest = HeroDigestListResponse.ParseFrom(result.Value.BlobValue).DigestListList.Single();
            return digest.HeroId.IdLow == id && digest.LastPlayedAct == 0 &&
                digest.LastPlayedQuest == 87700 && digest.QuestHistoryCount == 0;
        }

        var ok = Scenarios.Expect(!Reset(stranger.PersistentID), "another account's hero cannot be reset");
        ok &= Scenarios.Expect(Reset(hero.PersistentID), "GameUtilities v2 returns the refreshed hero digest");
        var persisted = DBSessions.SessionGet<DBToon>(hero.PersistentID);
        ok &= Scenarios.Expect(persisted.CurrentAct == 0 && persisted.CurrentQuestId == 87700 &&
            persisted.CurrentQuestStepId == -1, "the opening campaign checkpoint persists");
        ok &= Scenarios.Expect(hero.Settings.LastPlayedMode == 0 && hero.Settings.GameHandicap == 2,
            "campaign mode is selected and unrelated hero settings survive");
        ok &= Scenarios.Expect(hero.Digest.HighestUnlockedAct == 0 && hero.Digest.QuestHistoryCount == 0,
            "the refreshed digest reports Act I with cleared campaign history");
        var history = DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == hero.PersistentID);
        ok &= Scenarios.Expect(history.Select(h => h.QuestId).SequenceEqual(new[] { 312429 }),
            "Adventure Mode quest history survives");
        ok &= Scenarios.Expect(new[] { sibling, stranger }.All(t =>
                DBSessions.SessionGet<DBToon>(t.PersistentID).CurrentAct == 400 &&
                DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == t.PersistentID).Count == 1),
            "other heroes retain their saved progress");
        DBSessions.SessionSave(new DBQuestHistory
            { DBToon = hero.DbToon, QuestId = 136656, isCompleted = true });
        ok &= Scenarios.Expect(hero.Digest.HighestUnlockedAct == 100,
            "playing through Act I can unlock Act II again");
        ok &= Scenarios.Expect(Reset(hero.PersistentID) && hero.Digest.QuestHistoryCount == 0,
            "another reset also clears newly recorded campaign history");
        return ok;
    }
}
