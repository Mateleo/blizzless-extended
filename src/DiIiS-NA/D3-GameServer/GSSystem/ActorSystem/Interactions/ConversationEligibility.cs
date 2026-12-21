using System;
using System.Collections.Generic;
using DiIiS_NA.Core.MPQ.FileFormats;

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
		Func<int, int, bool> HasReachedStep,
		Func<int, bool> IsInQuestRange,
		Func<int, bool> IsQuestTrigger);

	public static class ConversationEligibility
	{
		public const int HealerBlessing = 181330;
		public const int WorthamFerryConversation = 72817;

		private static readonly int[] WorthamFerrySteps = { 20, 59, 11, 16, 63, 65, 67 };

		private static readonly Dictionary<(int ListSno, int ConvSno), ConversationGate> Gates = new()
		{
			// Corpse-cart guard menu row "Leah and Cain" unlocks after Leah's inn intro (87700 step 42 -> 46+).
			[(18151, 86674)] = new(18151, 86674, 87700, 46),
			// Malachi's first prophecy must not follow Last Rites (108743) during 87700 step 42.
			[(181329, 137270)] = new(181329, 137270, 87700, 46),
		};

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

			if (entry.SNOQuestRange == -3 && state.CurrentSideQuest == -1 && state.CurrentSideStep == -1) return true;
			if (entry.SNOQuestActive == -1) return true;
			if (entry.ConditionReqs == 1) return false;
			return entry.SNOQuestActive == state.CurrentQuest || entry.SNOQuestActive == state.CurrentSideQuest;
		}
	}
}
