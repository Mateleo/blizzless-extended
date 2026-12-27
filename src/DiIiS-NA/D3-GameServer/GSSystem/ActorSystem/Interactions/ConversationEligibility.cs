using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions
{
	public enum ConversationSlot
	{
		None,
		Menu,
		AmbientGossip,
		AmbientFloat,
	}

	// Retail-pinned unlock/window overrides for rows whose synthesized mpqdata.db SNOQuestActive is too coarse.
	// I3 (StepUIDCurrent) cannot be used as a generic exact step gate: it holds capture-time observation steps
	// (e.g. 136980, 108743, 136945 and 108687 all carry I3=46 while retail plays them at quest 87700 step 42).
	public readonly record struct ConversationGate(int ConversationListSno, int ConversationSno, int MinQuest, int MinStep);

	public sealed record ConversationQuestState(
		int CurrentAct,
		int CurrentQuest,
		int CurrentStep,
		int CurrentSideQuest,
		int CurrentSideStep,
		int PreviousQuest,
		Func<int, int, bool> HasReachedStep,
		Func<int, bool> IsInQuestRange,
		Func<int, bool> IsQuestTrigger,
		Func<int, bool> IsRecentQuestConversation,
		bool IsStandingTalk = false);

	public static class ConversationEligibility
	{
		public const int HealerBlessing = 181330;
		public const int WorthamFerryConversation = 72817;

		private static readonly int[] WorthamFerrySteps = { 20, 59, 11, 16, 63, 65, 67 };

		private static readonly Dictionary<(int ListSno, int ConvSno), ConversationGate> Gates = new()
		{
			// Corpse-cart guard menu row "Leah and Cain" unlocks after Leah's inn intro (87700 step 42 -> 46+).
			[(18151, 86674)] = new(18151, 86674, 87700, 46),
			// Malachi still says Last Rites (108743) at 87700#50; his first prophecy is The Legacy of Cain's (#338).
			[(181329, 137270)] = new(181329, 137270, 72095, -1),
			// The merchant's "I've dug up some new things": silent during The Fallen Star, heard from The Legacy of Cain (#338).
			[(177862, 211399)] = new(177862, 211399, 72095, -1),
			// The Traveling Scholar on seeing Cain: retail does not let him be clicked as A Shattered Crown begins (#343). The step at
			// which it does is not known.
			[(141847, 141854)] = new(141847, 141854, 72221, 43),

			// Leah, on the testers' retail menus (#236, #248, #250): only the quest row at 87700#50, "Tristram" and
			// "Adria's Death" in Adria's cellar (72095#47), "Life with Cain" and "Adria" once Cain is home.
			[(-1, 72416)] = new(-1, 72416, 72095, -1),
			[(-1, 167540)] = new(-1, 167540, 72095, 49),
			[(-1, 155050)] = new(-1, 155050, 72095, 32),
			[(-1, 152219)] = new(-1, 152219, 72095, 32),
			// Callouts the server does not play unlock these two. Retail does not offer them up to 72221#-1; "About the Temple"
			// is about the Drowned Temple.
			[(-1, 129872)] = new(-1, 129872, 72221, 43),
			[(-1, 129904)] = new(-1, 129904, 72738, 38),
			// Cain, not offered yet at 72221#41. The step at which retail adds them is not known.
			[(-1, 179303)] = new(-1, 179303, 72221, 43),
			[(-1, 154420)] = new(-1, 154420, 72221, 43),
			[(-1, 175194)] = new(-1, 175194, 72221, 43),
		};

		// Captain Rumford's rows of The Fallen Star: gone from retail's menu as soon as The Legacy of Cain begins (#299).
		private const int FallenStar = 87700;
		private static readonly int[] FallenStarRows = { 151087, 198503, 198521 };
		// The two villagers by the well, about the militia: silent once The Legacy of Cain begins (#338).
		private const int RumfordVillagers = 151107;

		// Lavail thanks the hero in Bastion's Keep (101758/39). His double in Stonefort holds the same list.
		private static readonly Dictionary<int, WorldSno> TalkWorlds = new() { [160644] = WorldSno.a3dun_hub_keep };

		public static bool IsOfferedIn(WorldSno world, int conversation) => !TalkWorlds.TryGetValue(conversation, out var place) || place == world;

		public static ConversationSlot Classify(ConversationTypes type) => type switch
		{
			ConversationTypes.AmbientFloat => ConversationSlot.AmbientFloat,
			ConversationTypes.AmbientGossip => ConversationSlot.AmbientGossip,
			ConversationTypes.TalkMenuGossip or ConversationTypes.QuestStandard or ConversationTypes.QuestEvent => ConversationSlot.Menu,
			_ => ConversationSlot.None,
		};

		public static bool IsMenuRow(ConversationTypes type, bool hasMenuLabel) =>
			Classify(type) == ConversationSlot.Menu && hasMenuLabel;

		public static bool IsEligible(int conversationListSno, ConversationListEntry entry, ConversationQuestState state)
		{
			if (entry == null) return false;
			if (entry.SNOConversation == HealerBlessing) return true;
			if (entry.SpecialEventFlag != -1 && entry.SpecialEventFlag != state.CurrentAct) return false;

			if (entry.SNOConversation == WorthamFerryConversation && state.CurrentQuest == 73236 &&
				Array.IndexOf(WorthamFerrySteps, state.CurrentStep) >= 0)
				return true;

			if (entry.SNOQuestRange > 0 && !state.IsInQuestRange(entry.SNOQuestRange))
				return false;

			if (state.IsQuestTrigger(entry.SNOConversation)) return true;

			if ((Gates.TryGetValue((conversationListSno, entry.SNOConversation), out var gate) ||
				 Gates.TryGetValue((-1, entry.SNOConversation), out gate)) &&
				!state.HasReachedStep(gate.MinQuest, gate.MinStep))
				return false;

			if (state.IsStandingTalk) return true;
			if (entry.SNOQuestRange == -3 && state.CurrentSideQuest == -1 && state.CurrentSideStep == -1) return true;
			if (entry.SNOQuestActive == -1) return true;
			if (state.CurrentQuest != FallenStar && Array.IndexOf(FallenStarRows, entry.SNOConversation) >= 0) return false;
			if (entry.ConditionReqs == 1) return state.IsRecentQuestConversation(entry.SNOConversation);
			// A quest's topics stay on the menu during the next quest.
			if (entry.Type == ConversationTypes.TalkMenuGossip && entry.SNOQuestActive == state.PreviousQuest) return true;
			// So do its barks (the mayor's and the militia's are still heard in The Legacy of Cain, #338).
			if (entry.Type == ConversationTypes.AmbientFloat && entry.SNOQuestActive == state.PreviousQuest &&
				entry.SNOConversation != RumfordVillagers) return true;
			return entry.SNOQuestActive == state.CurrentQuest || entry.SNOQuestActive == state.CurrentSideQuest;
		}

		// A list's barks follow each other: one carried over from the previous quest gives way to a newer one.
		public static IEnumerable<int> CurrentBarks(IReadOnlyList<ConversationListEntry> eligible, ConversationQuestState state)
		{
			bool Carried(ConversationListEntry entry) => state.PreviousQuest > 0 && entry.SNOQuestActive == state.PreviousQuest;
			var replaced = eligible.Any(entry => entry.SNOQuestActive > 0 &&
				(entry.SNOQuestActive == state.CurrentQuest || entry.SNOQuestActive == state.CurrentSideQuest));
			var newest = replaced ? null : eligible.LastOrDefault(Carried);
			return eligible.Where(entry => !Carried(entry) || entry == newest).Select(entry => entry.SNOConversation);
		}
	}
}
