using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.LoginServer.AccountsSystem;

namespace HeadlessPlay;

internal static class AchievementCommandChecks
{
    const ulong InstantKarma = 74987243307079, SeasonalInstantKarma = 74987244398621;

    // Bounty tiers: 1, 5 and 50 bounties.
    static readonly ulong[] BountyTiers = { 74987244630001, 74987247914106, 74987246268736 };

    // "The Mad King's End" is both a campaign achievement and a retired feat of strength.
    static readonly ulong[] MadKingsEnd = { 74987243307093, 74987249381288 };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"achc{Guid.NewGuid():N}"));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var account = bot.Toon.GameAccount;
        var command = new AchievementCommand();
        string Say(string words) => command.Unlock(words.Split(' '), bot.Bnet);

        // The fake backend only records what the game server sends, so what it was asked is applied here.
        List<ulong> Apply(Action type)
        {
            var before = HostSetup.Backend.Received.Count;
            type();
            var prefix = $"grachi|{account.PersistentID}/";
            var granted = HostSetup.Backend.Received.Skip(before).Where(m => m.StartsWith(prefix)).Select(m => ulong.Parse(m[prefix.Length..])).ToList();
            foreach (var id in granted) AchievementManager.GrantAchievement(bot.Bnet, id);
            s.WaitUntil(() => granted.All(id => Earned(account, id)), TimeSpan.FromSeconds(10));
            return granted;
        }

        bot.Bnet.Account.DBAccount.UserLevel = Account.UserLevels.Tester;
        var ok = Scenarios.Expect(Apply(() => CommandManager.TryParse("!achievement Instant Karma", bot.Bnet)).Count == 0, "a Tester can't unlock achievements");

        bot.Bnet.Account.DBAccount.UserLevel = Account.UserLevels.GM;
        var typed = Apply(() => CommandManager.TryParse("!achievement instant karma", bot.Bnet));
        ok &= Scenarios.Expect(typed.SequenceEqual(new[] { InstantKarma }) && Earned(account, InstantKarma) && !Earned(account, SeasonalInstantKarma),
            $"!achievement instant karma unlocks a non-seasonal hero's Instant Karma only ({string.Join(", ", typed)})");

        List<ulong> Awarded() => bot.Client.Inbox.OfType<GenericBlobMessage>().Where(m => m.Id == (int)Opcodes.AchievementAwarded)
            .SelectMany(m => D3.Achievements.AchievementAwardedNotification.ParseFrom(m.Data).AchievementIdsList).ToList();
        s.WaitUntil(() => Awarded().Count > 0, TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(Awarded().SequenceEqual(new[] { InstantKarma }),
            $"the client is told of the award, or its open Achievements panel stays as it was at login ({string.Join(", ", Awarded())})");

        var reply = "";
        ok &= Scenarios.Expect(Apply(() => reply = Say("Instant Karma")).Count == 0 && reply.Contains("already unlocked"), $"a second time: {reply}");
        ok &= Scenarios.Expect(Apply(() => reply = Say("karma")).Count == 0 && reply.Contains($"{InstantKarma}") && reply.Contains($"{SeasonalInstantKarma}: Instant Karma (General > Bosses, seasonal)"),
            $"part of a name only lists: {reply}");
        ok &= Scenarios.Expect(Apply(() => reply = Say("the mad kings end")).Count == 0 && MadKingsEnd.All(id => reply.Contains($"{id}")),
            $"a name two achievements share lists both: {reply}");
        ok &= Scenarios.Expect(Apply(() => reply = Say($"{MadKingsEnd[1]}")).SequenceEqual(new[] { MadKingsEnd[1] }), $"a number unlocks that one: {reply}");
        ok &= Scenarios.Expect(Apply(() => reply = Say("no such deed")).Count == 0 && reply.StartsWith("No achievement"), $"an unknown name: {reply}");
        ok &= Scenarios.Expect(Apply(() => reply = Say("12345")).Count == 0 && reply.StartsWith("No achievement"), $"an unknown number: {reply}");

        var tiers = Apply(() => reply = Say("Batting 500"));
        ok &= Scenarios.Expect(tiers.SequenceEqual(BountyTiers), $"a later tier brings the earlier ones, first to last: {reply}");

        account.Achievements = null;
        account.AchievementCriteria = null;
        ok &= Scenarios.Expect(BountyTiers.Append(InstantKarma).Append(MadKingsEnd[1]).All(id => Earned(account, id)) && !Earned(account, SeasonalInstantKarma),
            "the unlocked achievements are still there after reloading from the database");

        // Everything regular play can earn, 939 in the 2.8.0 file, less the five unlocked above; nothing seasonal.
        var platinumBefore = account.Platinum;
        var told = Awarded().Count;
        var sent = HostSetup.Backend.Received.Count;
        reply = Say("all");
        var bulk = $"grachis|{account.PersistentID}/";
        var all = HostSetup.Backend.Received.Skip(sent).Where(m => m.StartsWith(bulk)).SelectMany(m => m[bulk.Length..].Split(',')).Select(ulong.Parse).ToList();
        ok &= Scenarios.Expect(all.Count == 934 && all.Distinct().Count() == 934 && !all.Contains(InstantKarma) && !all.Contains(SeasonalInstantKarma), $"all: {reply}");
        ok &= Scenarios.Expect(account.Platinum > platinumBefore && reply.Contains($" {account.Platinum - platinumBefore} platinum"),
            $"all pays the platinum it reports ({platinumBefore} -> {account.Platinum})");
        AchievementManager.GrantAchievements(bot.Bnet, all);
        ok &= Scenarios.Expect(s.WaitUntil(() => Awarded().Count == told + 934, TimeSpan.FromSeconds(20)), $"the client is told of all of them ({Awarded().Count - told})");
        ok &= Scenarios.Expect(Say("all").Contains("already unlocked"), "a second time there is nothing left");
        account.Achievements = null;
        ok &= Scenarios.Expect(account.Achievements.Count(a => a.Completion != -1) == 939 && account.Achievements.Select(a => a.AchievementId).Distinct().Count() == account.Achievements.Count,
            $"all are there once after reloading from the database ({account.Achievements.Count(a => a.Completion != -1)})");
        return ok;
    }

    static bool Earned(GameAccount account, ulong achievement) =>
        account.Achievements.Any(a => a.AchievementId == achievement && a.Completion != -1);
}
