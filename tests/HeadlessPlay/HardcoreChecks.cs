using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

/// <summary>
/// A hardcore hero that dies in a game is saved as dead (#162): the hero is flagged dead with a time of death and its
/// death counted, so the client can archive it (ArchiveHardcore needs a dead hero) and the Hall of Fallen Heroes lists
/// it. Softcore deaths leave the hero alive.
/// </summary>
internal static class HardcoreChecks
{
    public static bool Run(Options o)
    {
        var ok = true;
        var soft = HostSetup.EnsureToon(o, 0, "Wizard", $"hcsoft{Guid.NewGuid():N}");
        var hard = HostSetup.EnsureToon(o, 0, "Wizard", $"hchard{Guid.NewGuid():N}", hardcore: true);
        ok &= Scenarios.Expect(hard.IsHardcore && !soft.IsHardcore, "test heroes: one hardcore, one softcore");

        using (var s = new Session(o, new[] { soft }, act: 0))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            Kill(s.Bot0);
            Thread.Sleep(1500);
            ok &= Scenarios.Expect(!soft.Dead && !DBSessions.SessionGet<DBToon>(soft.PersistentID).Dead,
                "a softcore death leaves the hero alive");
        }

        using (var s = new Session(o, new[] { hard }, act: 0, hardcore: true))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(s.Game.IsHardcore && !hard.Dead, "the hardcore hero starts alive in a hardcore game");
            Kill(s.Bot0);
            ok &= Scenarios.Expect(s.WaitUntil(() => DBSessions.SessionGet<DBToon>(hard.PersistentID)?.Dead == true, TimeSpan.FromSeconds(10)),
                "a hardcore death saves the hero as dead in the database");
            var db = DBSessions.SessionGet<DBToon>(hard.PersistentID);
            ok &= Scenarios.Expect(hard.Dead && db.TimeDeadHarcode > 0 && db.Deaths >= 1,
                $"the hardcore hero has a time of death and a counted death (time {db.TimeDeadHarcode}, deaths {db.Deaths})");
            ok &= Scenarios.Expect(hard.Profile.HasDeathTime && hard.Profile.DeathTime == (uint)db.TimeDeadHarcode,
                $"the hero profile carries the saved time of death ({(hard.Profile.HasDeathTime ? hard.Profile.DeathTime.ToString() : "none")})");

            // The client archives a fallen hero (Hall of Fallen Heroes); the account lists it there.
            ok &= Scenarios.Expect(ToonManager.GetFallenToonsForGameAccount(hard.GameAccount).Count == 0,
                "the hero is not in the Hall of Fallen Heroes before it is archived");
            hard.Archieved = true;
            ok &= Scenarios.Expect(ToonManager.GetFallenToonsForGameAccount(hard.GameAccount).Any(t => t.PersistentID == hard.PersistentID),
                "once archived, the dead hardcore hero is listed in the Hall of Fallen Heroes");
        }
        return ok;
    }

    static void Kill(Bot bot)
    {
        var p = bot.Player;
        var death = new DeathPayload(null, DamageType.Physical, p, false);
        if (death.Successful) p.Dead = true;
        death.Apply();
    }
}
