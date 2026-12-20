using System;
using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Logging;
using Nini.Config;

namespace DiIiS_NA.Core.Config
{
	public sealed class ConfigurationManager
	{
		private static readonly Logger Logger = LogManager.CreateLogger("ConfM");
		private static readonly IniConfigSource Parser;
		private static readonly string ConfigFile;
		private static bool _fileExists = false;

		static ConfigurationManager()
		{
			try
			{
				ConfigFile = $"{FileHelpers.AssemblyRoot}/{"config.ini"}";
				Parser = new IniConfigSource(ConfigFile);
				_fileExists = true;
			}
			catch (Exception)
			{
				Parser = new IniConfigSource();
				_fileExists = false;
				Logger.Warn("Error loading settings config.ini, will be using default settings.");
			}
			finally
			{
				Parser!.Alias.AddAlias("On", true);
				Parser!.Alias.AddAlias("Off", false);

				Parser!.Alias.AddAlias("MinimumLevel", Logger.Level.Trace);
				Parser!.Alias.AddAlias("MaximumLevel", Logger.Level.Trace);
			}

			Parser.ExpandKeyValues();
		}

		internal static IConfig Section(string section)
		{
			return Parser.Configs[section];
		}

		internal static IConfig AddSection(string section)
		{
			return Parser.AddConfig(section);
		}

		internal static void Save()
		{
			if (_fileExists) Parser.Save();
			else
			{
				Parser.Save(ConfigFile);
				_fileExists = true;
			}
		}
	}
}
