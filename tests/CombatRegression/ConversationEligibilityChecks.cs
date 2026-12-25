using System;
using System.Linq;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;

internal static class ConversationEligibilityChecks
{
    public static void Run(Action<string, Action> check)
    {
        RunMenus(check);
        check("M3 classification keeps AmbientFloat and AmbientGossip out of menus", () =>
        {
            if (ConversationEligibility.Classify(ConversationTypes.AmbientFloat) != ConversationSlot.AmbientFloat)
                throw new Exception("AmbientFloat misclassified");
            if (ConversationEligibility.IsMenuRow(ConversationTypes.AmbientFloat, hasMenuLabel: true))
                throw new Exception("AmbientFloat with stray MenuLabel (e.g. 108687) became a menu row");
            if (ConversationEligibility.IsMenuRow(ConversationTypes.AmbientGossip, hasMenuLabel: true))
                throw new Exception("AmbientGossip became a menu row");
            if (!ConversationEligibility.IsMenuRow(ConversationTypes.TalkMenuGossip, hasMenuLabel: true))
                throw new Exception("Titled TalkMenuGossip missing from menu");
            if (ConversationEligibility.IsMenuRow(ConversationTypes.TalkMenuGossip, hasMenuLabel: false))
                throw new Exception("Untitled TalkMenuGossip became a menu row");
            if (ConversationEligibility.Classify(ConversationTypes.QuestEvent) != ConversationSlot.Menu)
                throw new Exception("QuestEvent must remain eligible as a quest conversation even without MenuLabel");
            if (ConversationEligibility.IsMenuRow(ConversationTypes.QuestEvent, hasMenuLabel: false))
                throw new Exception("Untitled QuestEvent must not render as a menu row");
        });

        check("M3 Act I quest 87700 step 42 eligibility matches retail beats (#239/#234)", () =>
        {
            var step42 = State(act: 0, quest: 87700, step: 42);
            // Corpse-cart guard (CL 18151): 17693 and 136945 eligible, 86674 gated until 87700#46.
            Expect(true, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 17693, 42, 0), step42, "17693 at 87700#42");
            Expect(true, 18151, new(ConversationTypes.AmbientFloat, 0, 87700, 136945, 46, 0), step42, "136945 at 87700#42 (I3=46)");
            Expect(false, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 86674, -1, 0), step42, "86674 blocked at 87700#42");
            // Guard by Haedrig's spot (untagged role): 108687 eligible at 87700#42 despite I3=46.
            Expect(true, -1, new(ConversationTypes.AmbientFloat, 0, 87700, 108687, 46, 0), step42, "108687 at 87700#42 (I3=46)");
            // Malachi (CL 181329): 108743 eligible, 137270 gated until 87700#46, blessing always eligible.
            Expect(true, 181329, new(ConversationTypes.AmbientFloat, 0, 87700, 108743, 46, 0), step42, "108743 at 87700#42 (I3=46)");
            Expect(false, 181329, new(ConversationTypes.AmbientFloat, 0, 87700, 137270, 46, 0), step42, "137270 blocked at 87700#42");
            Expect(true, 181329, new(ConversationTypes.QuestStandard, 0, -1, ConversationEligibility.HealerBlessing, 0, 0), step42, "blessing at 87700#42");
            // Existing #216 villager beats remain exact (136980 plays even with I3=46).
            Expect(true, 86756, new(ConversationTypes.AmbientFloat, 0, 87700, 136980, 46, 0), step42, "136980 at 87700#42 (I3=46)");
            Expect(true, 86756, new(ConversationTypes.AmbientGossip, 0, 87700, 101029, -1, 0), step42, "101029 at 87700#42");
            Expect(true, 221184, new(ConversationTypes.TalkMenuGossip, 0, 87700, 160629, 42, 0), step42, "160629 at 87700#42");
        });

        check("A marker's standing story talk ignores the quest its row was captured in (#306)", () =>
        {
            var cain = State(act: 0, quest: 72095, step: -1, previous: 87700);
            var cart = new ConversationListEntry(ConversationTypes.QuestStandard, 0, 87700, 108672, 46, 0);
            Expect(false, 108677, cart, cain, "Move the Cart without a standing marker");
            Expect(true, 108677, cart, cain with { IsStandingTalk = true }, "Move the Cart while the cart blocks the road");
        });

        check("A list's barks carry into the next quest until a newer one (#338)", () =>
        {
            ConversationListEntry Bark(int sno, int quest) => new(ConversationTypes.AmbientFloat, 0, quest, sno, -1, 0);
            ConversationListEntry[] malachi = { Bark(108743, 87700), Bark(137270, 87700), Bark(141266, 72221), Bark(141268, 117779) };
            void Says(ConversationQuestState state, params int[] retail)
            {
                var got = ConversationEligibility.CurrentBarks(
                    malachi.Where(entry => ConversationEligibility.IsEligible(181329, entry, state)).ToList(), state);
                if (!got.SequenceEqual(retail))
                    throw new Exception($"{state.CurrentQuest}: {string.Join(", ", got)} instead of {string.Join(", ", retail)}");
            }
            Says(State(0, 87700, 50), 108743);
            Says(State(0, 72095, -1, previous: 87700), 137270);
            Says(State(0, 72221, -1, previous: 72095), 141266);
            Says(State(0, 72061, -1, previous: 72221), 141266);
            var villagers = Bark(151107, 87700);
            Expect(false, 79540, villagers, State(0, 72095, -1, previous: 87700), "151107 does not carry over");
        });

        check("The Traveling Scholar has nothing to say as A Shattered Crown begins (#343)", () =>
        {
            ConversationListEntry Gossip(int sno, int quest) => new(ConversationTypes.AmbientGossip, 0, quest, sno, -1, 0);
            Expect(true, 141847, Gossip(141849, 87700), State(0, 87700, 50), "141849 in The Fallen Star");
            Expect(true, 141847, Gossip(141849, 72095), State(0, 72095, -1, previous: 87700), "141849 in The Legacy of Cain");
            Expect(false, 141847, Gossip(141849, 72095), State(0, 72221, 41, previous: 72095), "141849 in A Shattered Crown");
            Expect(false, 141847, Gossip(141854, 72221), State(0, 72221, 41, previous: 72095), "141854 at 72221#41");
            Expect(true, 141847, Gossip(141854, 72221), State(0, 72221, 43, previous: 72095), "141854 at 72221#43");
        });

        check("M3 gated Act I lines unlock at 87700 step 46+ and stay out of Adventure Mode", () =>
        {
            var step46 = State(act: 0, quest: 87700, step: 46);
            Expect(true, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 86674, -1, 0), step46, "86674 at 87700#46");
            Expect(false, 181329, new(ConversationTypes.AmbientFloat, 0, 87700, 137270, 46, 0), step46, "137270 waits for The Legacy of Cain (#338)");

            var adventure = State(act: 3000, quest: -1, step: -1);
            Expect(false, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 17693, 42, 0), adventure, "campaign conv in Adventure Mode");
            Expect(true, 181329, new(ConversationTypes.QuestStandard, 0, -1, ConversationEligibility.HealerBlessing, 0, 0), adventure, "blessing in Adventure Mode");

            var trigger = State(act: 0, quest: 87700, step: 42, triggerSno: 151123);
            Expect(true, 151709, new(ConversationTypes.QuestEvent, 1, 87700, 151123, 46, 0), trigger, "active quest trigger with I0=1");
            Expect(false, 151709, new(ConversationTypes.QuestEvent, 1, 87700, 151167, 46, 0), trigger, "inactive quest trigger with I0=1");
        });
    }

    static void RunMenus(Action<string, Action> check) => check("Leah's and Cain's menus hold what retail offers (#236, #248, #250)", () =>
    {
        ConversationListEntry Topic(int sno, int quest) => new(ConversationTypes.TalkMenuGossip, 0, quest, sno, -1, 0);
        ConversationListEntry QuestRow(int sno, int quest) => new(ConversationTypes.QuestEvent, 1, quest, sno, -1, 0);
        ConversationListEntry[] leah =
        {
            Topic(72416, 87700), Topic(155050, -1), Topic(129872, 72095), Topic(129904, -1), Topic(167540, 72095), Topic(152219, 72095),
            QuestRow(151167, 87700), QuestRow(198588, 72095), QuestRow(198617, 72095)
        };
        ConversationListEntry[] cain =
        {
            Topic(179303, 72095), Topic(73171, 72095), Topic(154319, -1), Topic(154420, -1), Topic(154570, 72221), Topic(175194, -1),
            Topic(175291, -1), QuestRow(198691, 72095)
        };
        Menu("Leah after the inn fight", 151709, leah, State(0, 87700, 50, recent: 151167), 151167);
        // The hut's steps are numbered 28, 49, 39, 41, 51, 43, 45, 47: 47 stands for "49 is done".
        Menu("Leah in Adria's cellar", 166675, leah, State(0, 72095, 47, previous: 87700, recent: 198588) with
            { HasReachedStep = (quest, step) => quest == 87700 || quest == 72095 && step is -1 or 49 or 47 }, 72416, 167540, 198588);
        Menu("Leah in town", 72208, leah, State(0, 72221, -1, previous: 72095, recent: 198617), 155050, 167540, 152219, 198617);
        Menu("Cain in town", 72227, cain, State(0, 72221, 41, previous: 72095, recent: 198691), 73171, 154319, 154570, 175291, 198691);
    });

    static void Menu(string who, int listSno, ConversationListEntry[] entries, ConversationQuestState state, params int[] retail)
    {
        var got = entries.Where(entry => ConversationEligibility.IsEligible(listSno, entry, state)).Select(entry => entry.SNOConversation);
        if (!got.Order().SequenceEqual(retail.Order())) throw new Exception($"{who}: {string.Join(", ", got)} instead of {string.Join(", ", retail)}");
    }

    static ConversationQuestState State(int act, int quest, int step, int triggerSno = -1,
        int previous = -1, params int[] recent) =>
        new(
            act,
            quest,
            step,
            CurrentSideQuest: -1,
            CurrentSideStep: -1,
            PreviousQuest: previous,
            HasReachedStep: (q, s) => q == quest && step >= s || q == previous,
            IsInQuestRange: _ => true,
            IsQuestTrigger: sno => sno == triggerSno,
            IsRecentQuestConversation: sno => Array.IndexOf(recent, sno) >= 0);

    static void Expect(bool want, int listSno, ConversationListEntry entry, ConversationQuestState state, string label)
    {
        var got = ConversationEligibility.IsEligible(listSno, entry, state);
        if (got != want) throw new Exception($"{label}: got {got}, expected {want}");
    }
}
