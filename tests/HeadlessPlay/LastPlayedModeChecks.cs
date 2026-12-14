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
