using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;

namespace HeadlessPlay;

/// <summary>
/// The real client's Resume Game starts a hero in the mode saved in its ToonSettings (last_played_mode) and never
/// saves one itself. A new hero played only in Adventure mode had none, so after a server restart it resumed in the
/// campaign at Act V's first quest (act 400, quest 251355). The server now records the mode of every game a hero
/// enters, in memory and in the database.
/// </summary>
internal static class LastPlayedModeChecks
{
    public static bool Run(Options o)
    {
        var hero = HostSetup.EnsureToon(o, 0, "Wizard", $"mode{Guid.NewGuid():N}");
        var ok = Scenarios.Expect(!hero.Settings.HasLastPlayedMode, "a new hero has no last played mode");

        foreach (var (act, mode, label) in new[] { (3000, 1u, "adventure"), (0, 0u, "campaign"), (3000, 1u, "adventure again") })
        {
            using (var s = new Session(o, new[] { hero }, act: act))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                ok &= Scenarios.Expect(s.WaitUntil(() => hero.Settings.HasLastPlayedMode && hero.Settings.LastPlayedMode == mode,
                        TimeSpan.FromSeconds(5)),
                    $"{label} game (act {act}): the hero's last played mode is {mode} (got {(hero.Settings.HasLastPlayedMode ? hero.Settings.LastPlayedMode.ToString() : "none")})");
                ok &= Scenarios.Expect(s.WaitUntil(() => SavedMode(hero.PersistentID) == mode, TimeSpan.FromSeconds(10)),
                    $"{label} game: last played mode {mode} saved in the database (got {SavedMode(hero.PersistentID)?.ToString() ?? "none"})");
            }
        }

        // An adventure game must not save its open-world quest (312429) as the hero's campaign position: Game Settings >
        // Campaign then showed "!!Missing!! - 312430" on the real client instead of the hero's campaign quest.
        var db = hero.DbToon;
        lock (db) { db.CurrentAct = 0; db.CurrentQuestId = 72061; db.CurrentQuestStepId = 44; }
        DBSessions.SessionUpdate(db);
        using (var s = new Session(o, new[] { hero }, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            s.Game.QuestManager.SaveQuestProgress(false);
            s.Game.QuestManager.SaveQuestProgress(true);
            Thread.Sleep(2000); // the saves are queued on the game's database session
            var saved = DBSessions.SessionGet<DBToon>(hero.PersistentID);
            ok &= Scenarios.Expect(db.CurrentQuestId == 72061 && db.CurrentQuestStepId == 44 && saved?.CurrentQuestId == 72061,
                $"an adventure game keeps the hero's campaign quest 72061/44 (memory {db.CurrentQuestId}/{db.CurrentQuestStepId}, database {saved?.CurrentQuestId})");
        }
        ok &= Scenarios.Expect(hero.Digest.LastPlayedQuest == 72061 && hero.Digest.LastPlayedQuestStep == 44,
            $"the hero digest names the campaign quest 72061/44 (got {hero.Digest.LastPlayedQuest}/{hero.Digest.LastPlayedQuestStep})");

        // A hero saved with the open-world quest before that fix is offered The Fallen Star, not every quest done.
        lock (db) { db.CurrentAct = 3000; db.CurrentQuestId = 312429; db.CurrentQuestStepId = 1; }
        var digest = hero.Digest;
        var fallen = digest.QuestHistoryList.FirstOrDefault(q => q.SnoQuest == 87700);
        ok &= Scenarios.Expect(digest.LastPlayedQuest == 87700 && digest.LastPlayedQuestStep == -1 &&
                fallen != null && fallen.HasHighestPlayedQuestStep && digest.QuestHistoryList.All(q => q.SnoQuest != 312429),
            $"a hero saved at the open-world quest 312429 shows The Fallen Star in the digest (got {digest.LastPlayedQuest}/{digest.LastPlayedQuestStep}, Fallen Star open {fallen?.HasHighestPlayedQuestStep})");
        return ok;
    }

    static uint? SavedMode(ulong id)
    {
        var bytes = DBSessions.SessionGet<DBToon>(id)?.Settings;
        if (bytes is not { Length: > 0 }) return null;
        var settings = D3.Client.ToonSettings.ParseFrom(bytes);
        return settings.HasLastPlayedMode ? settings.LastPlayedMode : null;
    }
}
