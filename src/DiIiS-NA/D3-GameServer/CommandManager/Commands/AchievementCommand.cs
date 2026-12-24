using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("achievement",
    "Unlocks an achievement, with the tiers before it: !achievement <name>, for example !achievement Instant Karma\nPart of a name lists the achievements that have it, with the number that unlocks each: !achievement <number>\nEvery achievement at once, without the pop-ups: !achievement all",
    Account.UserLevels.GM, inGameOnly: true)]
public class AchievementCommand : CommandGroup
{
    private const int MaxListed = 10;

    [DefaultCommand(Account.UserLevels.GM, inGameOnly: true)]
    public string Unlock(string[] @params, BattleClient invokerClient)
    {
        var player = invokerClient.InGameClient.Player;
        var wanted = string.Join(' ', @params ?? []).Trim();
        if (wanted == "")
            return "Usage: !achievement <name>, for example !achievement Instant Karma";
        if (player.PlaysChallengeHero)
            return "A Challenge Rift hero can't earn achievements.";

        var season = player.Toon.IsSeasoned ? player.Toon.SeasonCreated : 0;
        if (wanted.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var (count, platinum) = player.GrantAchievementsQuietly(AchievementManager.GetAllAchievements
                .Where(a => AchievementManager.EarnedInSeason(a, 0) || AchievementManager.EarnedInSeason(a, season)).Select(a => a.Id));
            return count == 0 ? "Every achievement is already unlocked." : $"Unlocked {count} achievements, worth {platinum} platinum.";
        }

        if (ulong.TryParse(wanted, out var id) && AchievementNames.Find(id) is { } numbered)
            return Unlock(numbered);

        var named = AchievementNames.Named(wanted);
        if (named.Count > 1)
        {
            // Seasons repeat many regular titles, Instant Karma among them.
            var current = named.Where(a => a.EarnedInSeason(season)).ToList();
            if (current.Count > 0) named = current;
        }
        if (named.Count == 1) return Unlock(named[0]);
        if (named.Count == 0) named = AchievementNames.Containing(wanted);
        return named.Count == 0 ? $"No achievement is called \"{wanted}\"." : List(named);

        string Unlock(NamedAchievement achievement)
        {
            var missing = AchievementManager.WithEarlierTiers(achievement.Definition.Id)
                .Where(tier => !invokerClient.Account.GameAccount.Achievements.Any(a => a.AchievementId == tier && a.Completion != -1)).ToList();
            if (!missing.Contains(achievement.Definition.Id))
                return $"{achievement.Name} is already unlocked.";
            foreach (var tier in missing)
                player.GrantAchievement(tier);
            return $"Unlocked {achievement.Name} ({achievement.Category})" +
                   (missing.Count > 1 ? $" and the {missing.Count - 1} before it: {string.Join(", ", missing.SkipLast(1).Select(tier => AchievementNames.Find(tier).Name))}." : ".");
        }
    }

    private static string List(List<NamedAchievement> found) =>
        "Unlock one with !achievement <number>:\n" +
        string.Join("\n", found.Take(MaxListed).Select(a => $"{a.Definition.Id}: {a.Name} ({a.Category}{(a.EarnedInSeason(0) ? "" : ", seasonal")})")) +
        (found.Count > MaxListed ? $"\n... and {found.Count - MaxListed} more. Type more of the name." : "");
}
