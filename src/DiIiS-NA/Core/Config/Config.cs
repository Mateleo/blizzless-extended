using System;
using System.Globalization;
using DiIiS_NA.Core.Logging;

namespace DiIiS_NA.Core.Config
{
	public class Config
	{
		private readonly Logger _logger;
		private readonly string _sectionName;
		private readonly IniSection _section;

		protected Config(string sectionName)
		{
			_sectionName = sectionName;
			_logger = LogManager.CreateLogger($"{GetType().Name}:{sectionName}");
			_section = ConfigurationManager.Section(sectionName) ?? ConfigurationManager.AddSection(sectionName);
		}

		public void Save()
		{
			ConfigurationManager.Save();
		}

		private string Env(string key) =>
			Environment.GetEnvironmentVariable($"DIIIS_{_sectionName.Replace("-", "")}_{key}".ToUpperInvariant());

		protected bool GetBoolean(string key, bool defaultValue) => Env(key) is { } v ? bool.Parse(v) : _section.GetBoolean(key, defaultValue);
		protected double GetDouble(string key, double defaultValue) => Env(key) is { } v ? double.Parse(v, CultureInfo.InvariantCulture) : _section.GetDouble(key, defaultValue);
		protected float GetFloat(string key, float defaultValue) => Env(key) is { } v ? float.Parse(v, CultureInfo.InvariantCulture) : _section.GetFloat(key, defaultValue);
		protected int GetInt(string key, int defaultValue) => Env(key) is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : _section.GetInt(key, defaultValue);
		protected int GetInt(string key, int defaultValue, bool fromAlias) =>
			Env(key) is { } v
				? (fromAlias ? ConfigurationManager.ResolveAlias(v, defaultValue) : int.Parse(v, CultureInfo.InvariantCulture))
				: (fromAlias ? ConfigurationManager.ResolveAlias(key, _section, defaultValue) : _section.GetInt(key, defaultValue));
		protected long GetLong(string key, long defaultValue) => Env(key) is { } v ? long.Parse(v, CultureInfo.InvariantCulture) : _section.GetLong(key, defaultValue);
		protected string GetString(string key, string defaultValue) => Env(key) ?? _section.Get(key, defaultValue);
		protected string[] GetEntryKeys() => _section.GetKeys();
		protected void Set(string key, object value) => _section.Set(key, value);
	}
}
