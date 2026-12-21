using System;
using System.IO;
using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Logging;

namespace DiIiS_NA.Core.Config
{
	public sealed class ConfigurationManager
	{
		private static readonly Logger Logger = LogManager.CreateLogger("ConfM");
		private static readonly IniDocument Parser;
		private static readonly string ConfigFile;
		private static bool _fileExists;

		public static string ConfigDirectory
		{
			get
			{
				var overrideDir = Environment.GetEnvironmentVariable("DIIIS_CONFIG_DIR");
				return !string.IsNullOrWhiteSpace(overrideDir) ? Path.GetFullPath(overrideDir) : FileHelpers.AssemblyRoot;
			}
		}

		static ConfigurationManager()
		{
			ConfigFile = Path.Combine(ConfigDirectory, "config.ini");
			try
			{
				Parser = IniDocument.Load(ConfigFile);
				_fileExists = true;
			}
			catch (Exception)
			{
				Parser = new IniDocument();
				_fileExists = false;
				Logger.Warn("Error loading settings config.ini, will be using default settings.");
			}

			foreach (Logger.Level level in Enum.GetValues(typeof(Logger.Level)))
				Parser.AddAlias(level.ToString(), (int)level);
		}

		internal static IniSection Section(string section) => Parser[section];

		internal static IniSection AddSection(string section) => Parser.AddSection(section);

		internal static int ResolveAlias(string key, IniSection section, int defaultValue) =>
			section.GetIntOrAlias(key, defaultValue, Parser.Aliases);

		internal static int ResolveAlias(string raw, int defaultValue) =>
			Parser.ResolveAlias(raw, defaultValue);

		internal static void Save()
		{
			Parser.Save(ConfigFile);
			_fileExists = true;
		}

		public static bool FileExists => _fileExists;
	}
}
