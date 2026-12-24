using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DiIiS_NA.Core.Logging;

namespace DiIiS_NA.Core.MPQ
{
	public static class StringLists
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		private static readonly string[] Locales =
		{
			"enUS", "enGB", "enSG", "deDE", "esES", "esMX", "frFR", "itIT", "koKR", "plPL", "ptBR", "ptPT", "ruRU", "trTR", "zhCN", "zhTW"
		};

		// The list's texts by label, once for each language this Diablo III install has.
		public static IEnumerable<IReadOnlyDictionary<string, string>> Installed(string name)
		{
			foreach (var locale in Locales)
			{
				Dictionary<string, string> texts = null;
				try
				{
					if (MPQStorage.Data.ReadFile($@"{locale}\StringList\{name}.stl") is { } file)
						texts = Parse(file);
				}
				catch (Exception e) when (e is ArgumentException or IOException)
				{
					Logger.WarnException(e, $"Unreadable string list {name} ({locale}):");
				}
				if (texts != null) yield return texts;
			}
		}

		// Offsets in a .stl file count from the end of its 16-byte header; each 40-byte entry holds (offset, size) of its
		// label at +8 and of its text at +24.
		private static Dictionary<string, string> Parse(byte[] file)
		{
			const int header = 16, entrySize = 40;
			var texts = new Dictionary<string, string>();
			var entries = BitConverter.ToInt32(file, 40) + header;
			var end = entries + BitConverter.ToInt32(file, 44);
			for (var entry = entries; entry + entrySize <= end; entry += entrySize)
				texts.TryAdd(Text(entry + 8), Text(entry + 24));
			return texts;

			string Text(int at)
			{
				var size = BitConverter.ToInt32(file, at + 4);
				return size <= 0 ? "" : Encoding.UTF8.GetString(file, BitConverter.ToInt32(file, at) + header, size).TrimEnd('\0');
			}
		}
	}
}
