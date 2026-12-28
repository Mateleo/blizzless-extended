using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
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
        // These name a recipe or a treasure class but leave it empty, and retail shows no box there (Act V video 0:11:55, 1:35:18, 1:42:17, 2:16:05).
        foreach (var (quest, step) in new[] { (251355, 67), (257120, 110), (269552, 27) })
            foreach (var completed in new[] { false, true })
                ok &= Box(o, 400, quest, step, completed ? "on a replay: its treasure class is empty" : "for its empty recipe slots", null, completed: completed, none: true);
        ok &= Scenarios.Expect(!QuestRewards.Of(257120, 108, false).Any && !QuestRewards.Of(257120, 108, true).Any,
            "257120/108, which our script joins to step 73, pays nothing either");
        ok &= EveryRewardedStepIsPlayed(o);
        return ok;
    }

    // #390: events, bounties and rifts pay from the same data.
    public static bool Events(Options o)
    {
        var ok = EventsPayTheirSteps(o);
        ok &= FirstTimeOnce(o);
        ok &= CursedChest(o);
        ok &= AdventureModePaysTheData(o);
        return ok;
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

    static readonly int[] XpTiers70 = { 0, 290000, 870000, 1015000, 1160000, 1450000, 3625000 };
    static readonly int[] GoldTiers70 = { 0, 1418, 7090, 9450, 10630, 11810, 17720 };

    // An event pays, in one box, what its data says: Firestorm (tier 3, Torment I, Act V video 0:22:53) gave 4,060,000 XP and 37,800 gold.
    static bool EventsPayTheirSteps(Options o)
    {
        var ok = true;
        var events = new (int Quest, int Tier)[]
        {
            (154195, 2), (106221, 2), (154436, 2), (168859, 2), (81925, 2), (121745, 2), (120396, 2), (225253, 3), (30857, 3), (158596, 2), (158377, 2),
            (365305, 3), (368306, 3), (369332, 3),
            (84767, 2), (221565, 2), (87614, 2), (148860, 3),
            (322261, 2), (357198, 2), (356582, 2), (348273, 2), (343103, 2), (338054, 2), (321939, 3), (336583, 3), (361550, 3), (356212, 3), (353677, 3), (301058, 3),
        };
        using var s = new Session(o, Heroes(o, "qe"), act: 0, level: 70);
        s.JoinAll(TimeSpan.FromSeconds(90));
        foreach (var (quest, tier) in events) ok &= Event(s, quest, XpTiers70[tier], GoldTiers70[tier], "for a new hero");
        foreach (var quest in new[] { 365751, 368092, 365033 }) ok &= Event(s, quest, XpTiers70[1], GoldTiers70[2], "for a new hero");
        return ok;
    }

    static List<DiIiS_NA.LoginServer.Toons.Toon> Heroes(Options o, string prefix)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"{prefix}{Guid.NewGuid():N}").ToList();
        toons[0].DbToon.Level = 70;
        return toons;
    }

    static bool Event(Session s, int quest, int xp, int gold, string who)
    {
        var bot = s.Bot0;
        var mark = bot.Client.MarkInbox();
        long before, after;
        lock (s.Game.UpdateLock)
        {
            before = bot.Player.Inventory.GetGoldAmount();
            s.Game.QuestManager.LaunchSideQuest(quest, true);
            for (var i = 0; i < 20 && s.Game.CurrentSideQuest == quest; i++) s.Game.QuestManager.SideAdvance();
            after = bot.Player.Inventory.GetGoldAmount();
        }
        s.WaitUntil(() => Boxes(bot, mark).Any(b => b.Reward.SnoQuest == quest), TimeSpan.FromSeconds(3));
        var boxes = Boxes(bot, mark).Where(b => b.Reward.SnoQuest == quest).ToList();
        var modifier = s.Game.XpModifier;
        return Scenarios.Expect(boxes.Count == 1 && Math.Abs((double)boxes[0].Reward.XpGranted - xp * (double)modifier) <= 1 &&
                Math.Abs(boxes[0].Reward.GoldGranted - gold * (double)s.Game.GoldModifier) <= 1 && after - before == boxes[0].Reward.GoldGranted &&
                boxes[0].IsQuestComplete,
            $"event {quest} pays {xp} XP and {gold} gold {who}, times {modifier} (boxes: {string.Join("; ", boxes.Select(b => $"{b.Reward.XpGranted}/{b.Reward.GoldGranted}"))}, gold +{after - before})");
    }

    // Raising Recruits pays tier 2 the first time and tier 1 after that. The client's warning before a campaign reset says that
    // "all quest rewards and first time boss kill rewards will be reset", so after one the first reward comes again.
    static bool FirstTimeOnce(Options o)
    {
        const int recruits = 154195;
        var toons = Heroes(o, "qf");
        bool Play(int tier, string who)
        {
            using var s = new Session(o, toons, act: 0, level: 70);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var ok = Event(s, recruits, XpTiers70[tier], GoldTiers70[tier], who);
            if (tier == 2)
                s.WaitUntil(() => DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == toons[0].PersistentID)
                    .Any(h => h.QuestId == recruits && h.isCompleted), TimeSpan.FromSeconds(5));
            return ok;
        }
        var ok = Play(2, "the first time");
        ok &= Play(1, "the second time");
        ok &= Scenarios.Expect(toons[0].Digest.QuestHistoryList.All(q => q.SnoQuest != recruits), "the hero's digest lists campaign quests only");
        toons[0].ResetCampaignProgress();
        ok &= Play(2, "after a campaign reset");
        return ok;
    }

    static bool AdventureModePaysTheData(Options o)
    {
        using var s = new Session(o, Heroes(o, "qb"), act: 3000, level: 70);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = true;
        var bot = s.Bot0;
        foreach (var bounty in s.Game.QuestManager.Bounties.GroupBy(b => b.Type).Select(g => g.First(b => b.BountySNOid is not (428251 or 445851))))
        {
            var mark = bot.Client.MarkInbox();
            long before, after;
            lock (s.Game.UpdateLock)
            {
                before = bot.Player.Inventory.GetGoldAmount();
                bounty.Complete();
                after = bot.Player.Inventory.GetGoldAmount();
            }
            s.WaitUntil(() => Boxes(bot, mark).Any(b => b.Reward.SnoQuest == bounty.BountySNOid), TimeSpan.FromSeconds(3));
            var boxes = Boxes(bot, mark).Where(b => b.Reward.SnoQuest == bounty.BountySNOid).ToList();
            ok &= Scenarios.Expect(boxes.Count == 1 && boxes[0].Reward.XpGranted == (ulong)(870000 * (double)s.Game.XpModifier) &&
                    boxes[0].Reward.GoldGranted == (int)(7090 * (double)s.Game.GoldModifier) && after - before == boxes[0].Reward.GoldGranted,
                $"{bounty.Type} bounty {bounty.BountySNOid} pays tier 2 (boxes: {string.Join("; ", boxes.Select(b => $"{b.Reward.XpGranted}/{b.Reward.GoldGranted}"))}, gold +{after - before})");
        }
        var unpaid = DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemGenerator.Bounties.Values
            .Where(b => (int)b.BountyData0.Type is 0 or 1 && b.QuestSteps.All(step => step.I3 == 0)).Select(b => b.Header.SNOId).ToList();
        ok &= Scenarios.Expect(unpaid.Count == 0, $"every kill bounty has a reward in the data (none: {string.Join(", ", unpaid)})");

        var riftMark = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            s.Game.ActiveNephalemPortal = s.Game.ActiveNephalemKilledBoss = true;
            bot.Player.Conversations.StartConversation(340878);
        }
        s.WaitUntil(() => Boxes(bot, riftMark).Count > 0, TimeSpan.FromSeconds(45));
        var rift = Boxes(bot, riftMark);
        ok &= Scenarios.Expect(rift.Count == 1 && rift[0].Reward is { SnoQuest: 337492, PlatinumGranted: 1 } reward &&
                reward.XpGranted == (ulong)(XpTiers70[6] * (double)s.Game.XpModifier) && reward.GoldGranted == (int)(GoldTiers70[6] * (double)s.Game.GoldModifier),
            $"closing a Nephalem Rift with Orek pays tier 6 (boxes: {string.Join("; ", rift.Select(b => $"{b.Reward.XpGranted}/{b.Reward.GoldGranted}"))})");
        return ok;
    }

    // Two scripts skipped the step that pays: a cursed chest's "Kill the remaining enemies" and the farmer's thanks.
    static bool CursedChest(Options o)
    {
        const int courtEvent = 365305, farm = 81925;
        using var s = new Session(o, Heroes(o, "qc"), act: 0, level: 70);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (bot, game) = (s.Bot0, s.Game);
        lock (game.UpdateLock)
        {
            var chest = DiIiS_NA.GameServer.GSSystem.ActorSystem.ActorFactory.Create(bot.Player.World, ActorSno._x1_global_chest_cursedchest, new DiIiS_NA.GameServer.Core.Types.TagMap.TagMap());
            chest.EnterWorld(bot.Player.Position);
            game.SideQuestGizmo = chest;
            game.QuestManager.LaunchSideQuest(courtEvent, true);
            game.QuestManager.SideAdvance();
        }
        var mark = bot.Client.MarkInbox();
        var ok = Scenarios.Expect(game.CurrentSideStep == 1, $"{courtEvent}: the chest starts the waves (step {game.CurrentSideStep})");
        DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster Boss() => bot.Player.World.Monsters
            .FirstOrDefault(m => !m.Dead && m.SNO == ActorSno._ghoul_b_speedkill_rare);
        ok &= Scenarios.Expect(s.WaitUntil(() => game.CurrentSideStep == 14 && Boss() != null, TimeSpan.FromSeconds(30)) && Boxes(bot, mark).Count == 0,
            $"{courtEvent}: after the waves the last pack is left, nothing is paid yet (step {game.CurrentSideStep}, boxes {Boxes(bot, mark).Count})");
        lock (game.UpdateLock)
            if (Boss() is { } boss) new DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads.DeathPayload(
                new DiIiS_NA.GameServer.GSSystem.PowerSystem.PowerContext { User = bot.Player, World = bot.Player.World },
                DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.Physical, boss, false).Apply();
        s.WaitUntil(() => Boxes(bot, mark).Count > 0, TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(game.CurrentSideQuest == -1 && Boxes(bot, mark).Count == 1 && Boxes(bot, mark)[0].Reward.GoldGranted == GoldTiers70[3],
            $"{courtEvent}: the last pack's death ends the event and pays it once (boxes {Boxes(bot, mark).Count}, quest {game.CurrentSideQuest})");

        mark = bot.Client.MarkInbox();
        lock (game.UpdateLock)
        {
            game.QuestManager.LaunchSideQuest(farm, true);
            game.QuestManager.SideAdvance();
            game.QuestManager.SideAdvance();
        }
        ok &= Scenarios.Expect(game.CurrentSideStep == 4 && s.WaitUntil(() => game.CurrentSideQuest == -1, TimeSpan.FromSeconds(40)),
            $"{farm}: the event ends with the farmer's thanks (quest {game.CurrentSideQuest}, step {game.CurrentSideStep})");
        s.WaitUntil(() => Boxes(bot, mark).Count > 0, TimeSpan.FromSeconds(3));
        return ok & Scenarios.Expect(Boxes(bot, mark).Count == 1 && Boxes(bot, mark)[0].Reward.GoldGranted == GoldTiers70[2],
            $"{farm}: and pays once (boxes {Boxes(bot, mark).Count})");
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
