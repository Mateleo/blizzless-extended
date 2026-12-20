using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions
{
	/// <summary>
	/// What the installed game says about a conversation. mpqdata.db copies some of it, with mistakes; the assets decide.
	/// </summary>
	public static class ConversationMetadata
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		private static readonly string[] Locales =
		{
			"enUS", "enGB", "enSG", "deDE", "esES", "esMX", "frFR", "itIT", "koKR", "plPL", "ptBR", "ptPT", "ruRU", "trTR", "zhCN", "zhTW"
		};

		private static readonly ConcurrentDictionary<int, bool> MenuLabels = new();

		/// <summary>The conversation's asset, or null when the game has none with that id.</summary>
		public static Conversation Get(int snoConversation) =>
			MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(snoConversation, out var asset) ? asset.Data as Conversation : null;

		/// <summary>Whether conversations of this type are topics of an NPC's menu. The others are barks, ambient lines and scripted lines.</summary>
		public static bool IsMenuType(ConversationTypes type) =>
			type is ConversationTypes.TalkMenuGossip or ConversationTypes.QuestStandard or ConversationTypes.QuestEvent;

		/// <summary>
		/// Whether the conversation has the text the client shows for it in an NPC's menu. Without one its menu row is empty.
		/// </summary>
		public static bool HasMenuLabel(int snoConversation) => MenuLabels.GetOrAdd(snoConversation, ReadHasMenuLabel);

		private static bool ReadHasMenuLabel(int snoConversation)
		{
			if (!MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(snoConversation, out var asset)) return false;
			foreach (var locale in Locales)
			{
				try
				{
					var strings = MPQStorage.Data.ReadFile($@"{locale}\StringList\Conv_{asset.Name}.stl");
					if (strings == null) continue;
					return HasText(strings, "MenuLabel");
				}
				catch (Exception e) when (e is ArgumentException or IOException)
				{
					Logger.WarnException(e, $"Unreadable string list of conversation {snoConversation} ({locale}):");
				}
			}
			return false;
		}

		/// <summary>
		/// Whether a .stl string list has a non-empty text under <paramref name="label"/>. Offsets in the file count from the
		/// end of its 16-byte header; each 40-byte entry holds (offset, size) of its label at +8 and of its text at +24.
		/// </summary>
		private static bool HasText(byte[] file, string label)
		{
			const int header = 16, entrySize = 40;
			var entries = BitConverter.ToInt32(file, 40) + header;
			var end = entries + BitConverter.ToInt32(file, 44);
			for (var entry = entries; entry + entrySize <= end; entry += entrySize)
				if (Text(file, entry + 8) == label)
					return !string.IsNullOrWhiteSpace(Text(file, entry + 24));
			return false;

			static string Text(byte[] file, int at)
			{
				var size = BitConverter.ToInt32(file, at + 4);
				return size <= 0 ? "" : Encoding.UTF8.GetString(file, BitConverter.ToInt32(file, at) + header, size).TrimEnd('\0');
			}
		}
	}
}
