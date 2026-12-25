using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using D3.Quests;

namespace HeadlessPlay;

// #366: retail pays, and shows the Quest Complete box, at each campaign step whose data names a reward: many in the middle
// of a quest, some quests nothing at their end. The amounts are tiers of the hero's level, smaller when repeated.
internal static class QuestRewardChecks
{
    const int LegacyOfCain = 72095, BrokenBlade = 72738, Level = 7;

    public static bool Run(Options o)
    {
        // Talk to Leah in the Hidden Cellar, level 7, Normal: a returning hero's box on retail reads 700 XP and 182 gold (tier 1), a new hero gets tier 3.
        var ok = Box(o, 0, LegacyOfCain, 45, "in the middle of a quest", (2450, 1220));
        ok &= Box(o, 0, LegacyOfCain, 45, "to a hero who completed the quest before", (700, 182), completed: true);
        ok &= Box(o, 0, LegacyOfCain, 32, "at the end of a quest, with an item", null, item: true);
        ok &= Box(o, 0, 72061, 21, "for the Skeleton King", null);
        ok &= Box(o, 0, BrokenBlade, 56, "at the end of a quest that pays nothing there", null, none: true);
        return EveryRewardedStepIsPlayed(o) && ok;
    }

    static bool Box(Options o, int act, int quest, int step, string what, (int Xp, int Gold)? amounts, bool completed = false,
        bool item = false, bool none = false)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"qr{Guid.NewGuid():N}");
        toons[0].DbToon.Level = Level;
        if (completed)
            DBSessions.SessionSave(new DBQuestHistory { DBToon = toons[0].DbToon, QuestId = quest, QuestStep = -1, isCompleted = true });
        using var s = new Session(o, toons, act: act, quest: quest, step: step);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var mark = bot.Client.MarkInbox();
        long gold;
        int items;
        lock (s.Game.UpdateLock)
        {
            gold = player.Inventory.GetGoldAmount();
            items = player.Inventory.GetBackPackItems().Count;
            s.Game.QuestManager.Advance();
        }
        s.WaitUntil(() => Boxes(bot, mark).Count > 0, TimeSpan.FromSeconds(3));
        var boxes = Boxes(bot, mark);
        if (none) return Scenarios.Expect(boxes.Count == 0, $"{quest}/{step}: no box {what} ({boxes.Count})");

        var reward = boxes.FirstOrDefault()?.Reward;
        var got = player.Inventory.GetGoldAmount() - gold;
        var ok = Scenarios.Expect(boxes.Count == 1 && reward.SnoQuest == quest && got == reward.GoldGranted &&
                (amounts is not { } a || (reward.XpGranted == (ulong)a.Xp && reward.GoldGranted == a.Gold)),
            $"{quest}/{step}: one Quest Complete box {what} (boxes {boxes.Count}, XP {reward?.XpGranted}, gold {reward?.GoldGranted}, " +
            $"gold in the purse +{got}, expected {amounts})");
        if (item)
            ok &= Scenarios.Expect(reward?.HasItemGranted == true && player.Inventory.GetBackPackItems().Count == items + 1 &&
                    player.Inventory.GetBackPackItems().Any(i => i.GBHandle.GBID == reward.ItemGranted.GbHandle.Gbid),
                $"{quest}/{step}: the item in the box is in the backpack");
        return ok;
    }

    static List<QuestStepComplete> Boxes(Bot bot, GameMessage mark) =>
        bot.Client.MessagesAfter(mark).OfType<QuestStepCompleteMessage>().Select(m => m.QuestStepComplete).ToList();

    // A step the scripts skip would take its reward with it.
    static bool EveryRewardedStepIsPlayed(Options o)
    {
        var ok = true;
        foreach (var act in new[] { 0, 100, 200, 300, 400 })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"qr{act}{Guid.NewGuid():N}"), act: act);
            var missed = new List<string>();
            var paid = 0;
            foreach (var (id, quest) in s.Game.QuestManager.Quests)
            {
                var played = new HashSet<int>();
                for (var at = -1; quest.Steps.TryGetValue(at, out var step) && played.Add(at); at = step.NextStep) { }
                var data = (DiIiS_NA.Core.MPQ.FileFormats.Quest)MPQStorage.Data.Assets[SNOGroup.Quest][id].Data;
                foreach (var step in data.QuestSteps.Where(step => step.I3 > 0 || step.I4 > 0 || (int)step.Enum1 == 3))
                    if (played.Contains(step.ID)) paid++;
                    else missed.Add($"{id}/{step.ID}");
            }
            ok &= Scenarios.Expect(paid > 0 && missed.Count == 0, $"act {act / 100 + 1}: the scripts play all {paid + missed.Count} rewarded steps (missing: {string.Join(", ", missed)})");
        }
        return ok;
    }
}
