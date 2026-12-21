using System;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;

internal static class ConversationEligibilityChecks
{
    public static void Run(Action<string, Action> check)
    {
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

        check("M3 gated Act I lines unlock at 87700 step 46+ and stay out of Adventure Mode", () =>
        {
            var step46 = State(act: 0, quest: 87700, step: 46);
            Expect(true, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 86674, -1, 0), step46, "86674 at 87700#46");
            Expect(true, 181329, new(ConversationTypes.AmbientFloat, 0, 87700, 137270, 46, 0), step46, "137270 at 87700#46");

            var adventure = State(act: 3000, quest: -1, step: -1);
            Expect(false, 18151, new(ConversationTypes.TalkMenuGossip, 0, 87700, 17693, 42, 0), adventure, "campaign conv in Adventure Mode");
            Expect(true, 181329, new(ConversationTypes.QuestStandard, 0, -1, ConversationEligibility.HealerBlessing, 0, 0), adventure, "blessing in Adventure Mode");

            var trigger = State(act: 0, quest: 87700, step: 42, triggerSno: 151123);
            Expect(true, 151709, new(ConversationTypes.QuestEvent, 1, 87700, 151123, 46, 0), trigger, "active quest trigger with I0=1");
            Expect(false, 151709, new(ConversationTypes.QuestEvent, 1, 87700, 151167, 46, 0), trigger, "inactive quest trigger with I0=1");
        });
    }

    static ConversationQuestState State(int act, int quest, int step, int triggerSno = -1) =>
        new(
            act,
            quest,
            step,
            CurrentSideQuest: -1,
            CurrentSideStep: -1,
            HasReachedStep: (q, s) => q == quest && step >= s,
            IsInQuestRange: _ => true,
            IsQuestTrigger: sno => sno == triggerSno);

    static void Expect(bool want, int listSno, ConversationListEntry entry, ConversationQuestState state, string label)
    {
        var got = ConversationEligibility.IsEligible(listSno, entry, state);
        if (got != want) throw new Exception($"{label}: got {got}, expected {want}");
    }
}
