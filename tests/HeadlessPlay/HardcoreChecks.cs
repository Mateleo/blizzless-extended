using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class HardcoreChecks
{
    public static bool Run(Options o)
    {
        var ok = Purse(o);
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

            ok &= Scenarios.Expect(ToonManager.GetFallenToonsForGameAccount(hard.GameAccount).Count == 0,
                "the hero is not in the Hall of Fallen Heroes before it is archived");
            hard.Archieved = true;
            ok &= Scenarios.Expect(ToonManager.GetFallenToonsForGameAccount(hard.GameAccount).Any(t => t.PersistentID == hard.PersistentID),
                "once archived, the dead hardcore hero is listed in the Hall of Fallen Heroes");
        }
        return ok;
    }

    // Hardcore and softcore heroes of one account have their own gold and stash size, from joining to paying.
    static bool Purse(Options o)
    {
        var account = $"hcgold{Guid.NewGuid():N}";
        var soft = HostSetup.EnsureToon(o, 0, "Wizard", account);
        var hard = HostSetup.EnsureToon(o, 0, "Wizard", account, hardcore: true);
        DBGameAccount Row() => DBSessions.SessionGet<DBGameAccount>(soft.GameAccount.PersistentID);
        var row = Row();
        (row.Gold, row.HardcoreGold, row.StashSize, row.HardcoreStashSize) = (5_000_000, 250_000, 280, 140);
        DBSessions.SessionUpdate(row);

        var ok = true;
        using (var s = new Session(o, new[] { soft }, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var (gold, slots) = (s.Bot0.Player.Inventory.GetGoldAmount(), s.Bot0.Player.Attributes[GameAttributes.Shared_Stash_Slots]);
            ok &= Scenarios.Expect(gold == 5_000_000 && slots == 280, $"a softcore hero joins with the softcore gold and stash ({gold}, {slots} slots)");
        }
        using (var s = new Session(o, new[] { hard }, act: 3000, hardcore: true))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var inventory = player.Inventory;
            var (gold, slots) = (inventory.GetGoldAmount(), player.Attributes[GameAttributes.Shared_Stash_Slots]);
            ok &= Scenarios.Expect(gold == 250_000 && slots == 140, $"a hardcore hero joins with the hardcore gold and stash ({gold}, {slots} slots)");

            s.Bot0.Client.Send(new RequestBuySharedStashSlotsMessage());
            ok &= Scenarios.Expect(s.WaitUntil(() => player.Attributes[GameAttributes.Shared_Stash_Slots] == 210 && Row().HardcoreStashSize == 210, TimeSpan.FromSeconds(5)),
                $"a hardcore hero buys 70 hardcore slots ({Row().HardcoreStashSize})");
            row = Row();
            ok &= Scenarios.Expect(row.HardcoreGold == 50_000 && inventory.GetGoldAmount() == 50_000, $"and pays 200,000 of the hardcore gold ({(long)row.HardcoreGold} saved, {inventory.GetGoldAmount()} shown)");
            ok &= Scenarios.Expect(row.Gold == 5_000_000 && row.StashSize == 280, $"the softcore gold and stash stay as they were ({row.Gold}, {row.StashSize} slots)");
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
