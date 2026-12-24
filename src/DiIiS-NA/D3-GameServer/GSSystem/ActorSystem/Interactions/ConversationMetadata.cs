using System.Collections.Concurrent;
using System.Linq;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions
{
	public static class ConversationMetadata
	{
		private static readonly ConcurrentDictionary<int, bool> MenuLabels = new();

		public static Conversation Get(int snoConversation) =>
			MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(snoConversation, out var asset) ? asset.Data as Conversation : null;

		public static bool IsMenuType(ConversationTypes type) =>
			type is ConversationTypes.TalkMenuGossip or ConversationTypes.QuestStandard or ConversationTypes.QuestEvent;

		public static bool HasMenuLabel(int snoConversation) => MenuLabels.GetOrAdd(snoConversation, ReadHasMenuLabel);

		private static bool ReadHasMenuLabel(int snoConversation) =>
			MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(snoConversation, out var asset) &&
			StringLists.Installed($"Conv_{asset.Name}").FirstOrDefault() is { } strings &&
			strings.TryGetValue("MenuLabel", out var label) && !string.IsNullOrWhiteSpace(label);
	}
}
