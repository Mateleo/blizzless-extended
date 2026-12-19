using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.LoginServer.AccountsSystem;

namespace HeadlessPlay;

/// <summary>
/// Bounty achievements (#23). A completed bounty advances the bounty counter (achievement event 412) of every
/// "Complete N Bounties" achievement by one, and the bounty criteria 3367569 by one. Some of these achievements
/// list a quantity-1 criteria (event 550) before their counter; counting on that one granted Complete 240, 2500
/// and 10,000 Bounties on the first bounty. Completes five bounties in an Adventure Mode game, passes what the
/// game server reports to the achievement manager as BattleBackend does, and checks every tier after each bounty
/// and after the account's achievements are reloaded from the database, as at the next login.
/// </summary>
internal static class BountyAchievementChecks
{
    const int BountyCounter = 412;
    const uint BountyCriteria = 3367569;

    // Every achievement with a bounty counter in the 2.8.0 achievements file: A New Start (5), 40-, 120-, 240-,
    // 500-, 1000-, 2500- and 10,000-bounty tiers, and the season journey's five bounties.
    static readonly ulong[] Tiers =
    {
        74987244630001, 74987247914106, 74987246268736, 74987253896193, 74987258968847, 74987244070694,
        74987256379881, 74987251739944, 74987256867455,
    };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"bach{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var account = bot.Toon.GameAccount;
        var counters = Tiers.ToDictionary(a => a, a => AchievementManager.GetCriterias(a).Single(c => c.AdvanceEvent.Id == BountyCounter));
        var bounties = s.Game.QuestManager.Bounties.ToList();
        var ok = Scenarios.Expect(bounties.Count >= 5, $"the Adventure Mode game has {bounties.Count} bounties");
        if (!ok) return false;

        for (var done = 1; done <= 5; done++)
        {
            var reports = HostSetup.Backend.Received.Count;
            // The profile snapshot and the game thread enumerate these lists while achievement tasks record on others (#207).
            IEnumerator<D3.Achievements.AchievementUpdateRecord> achievements = account.Achievements.GetEnumerator();
            IEnumerator<D3.Achievements.CriteriaUpdateRecord> criteria = account.AchievementCriteria.GetEnumerator();
            bounties[done - 1].Complete();
            var counted = $"uoacce|{account.PersistentID}/{BountyCounter}/1/-1/";
            var granted = $"gcrit|{account.PersistentID}/{BountyCriteria}";
            s.WaitUntil(() => HostSetup.Backend.Received.Skip(reports).Any(m => m.StartsWith(counted)) &&
                              HostSetup.Backend.Received.Skip(reports).Any(m => m.StartsWith(granted)), TimeSpan.FromSeconds(5));
            var sent = HostSetup.Backend.Received.Skip(reports).ToList();
            ok &= Scenarios.Expect(sent.Any(m => m.StartsWith(counted)) && sent.Any(m => m.StartsWith(granted)),
                $"bounty {done} ({bounties[done - 1].BountySNOid}): the game server reports the bounty counter and criteria {BountyCriteria} " +
                $"(reports: {string.Join(" ", sent.Take(8))})");
            // Handled as BattleBackend handles them.
            foreach (var m in sent.Where(m => m.StartsWith(counted))) AchievementManager.UpdateAllCounters(bot.Bnet, BountyCounter, 1, -1);
            foreach (var m in sent.Where(m => m.StartsWith(granted))) AchievementManager.GrantCriteria(bot.Bnet, BountyCriteria);
            var n = done;
            var settled = s.WaitUntil(() => Tiers.All(a => Earned(account, a) == ((ulong)n >= counters[a].NecessaryQuantity) &&
                                                           (Earned(account, a) || Quantity(account, counters[a].CriteriaId) == n)) &&
                                            Quantity(account, BountyCriteria) == n, TimeSpan.FromSeconds(10));
            ok &= Scenarios.Expect(settled, $"after {done} bounties: {Describe(account, counters)}; criteria {BountyCriteria} = {Quantity(account, BountyCriteria)}");
            ok &= Scenarios.Expect(Enumerates(achievements) && Enumerates(criteria), $"bounty {done} was recorded without breaking a reader of the lists");
        }

        // The next login rebuilds the records from the database.
        account.Achievements = null;
        account.AchievementCriteria = null;
        ok &= Scenarios.Expect(Tiers.All(a => Earned(account, a) == (counters[a].NecessaryQuantity <= 5) &&
                                              (Earned(account, a) || Quantity(account, counters[a].CriteriaId) == 5)) &&
                               Quantity(account, BountyCriteria) == 5 && Records(account, BountyCriteria) == 1,
            $"reloaded from the database: {Describe(account, counters)}; criteria {BountyCriteria} = {Quantity(account, BountyCriteria)} " +
            $"in {Records(account, BountyCriteria)} record(s)");
        return ok;
    }

    static bool Enumerates<T>(IEnumerator<T> reader)
    {
        try { while (reader.MoveNext()) { } return true; }
        catch (InvalidOperationException) { return false; }
    }

    static bool Earned(GameAccount account, ulong achievement)
    {
        return account.Achievements.Any(a => a.AchievementId == achievement && a.Completion != -1);
    }

    static long Quantity(GameAccount account, ulong criteria)
    {
        return account.AchievementCriteria.Where(c => c.CriteriaId32AndFlags8 == (uint)criteria).Select(c => (long)c.Quantity32).DefaultIfEmpty(-1).Max();
    }

    static int Records(GameAccount account, ulong criteria)
    {
        return account.AchievementCriteria.Count(c => c.CriteriaId32AndFlags8 == (uint)criteria);
    }

    static string Describe(GameAccount account, Dictionary<ulong, D3.AchievementsStaticData.StaticCriteriaDefinition> counters) =>
        string.Join(", ", Tiers.Select(a => $"{counters[a].NecessaryQuantity}:{(Earned(account, a) ? "earned" : Quantity(account, counters[a].CriteriaId).ToString())}"));
}
