using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DiIiS_NA.Core.Config
{
	public sealed class IniSection
	{
		private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

		public string Name { get; }

		public IniSection(string name)
		{
			Name = name;
		}

		public string[] GetKeys() => _values.Keys.ToArray();

		public string Get(string key, string defaultValue = null) =>
			_values.TryGetValue(key, out var value) ? value : defaultValue;

		public void Set(string key, object value) =>
			_values[key] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

		public bool GetBoolean(string key, bool defaultValue)
		{
			var raw = Get(key);
			if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
			if (bool.TryParse(raw, out var b)) return b;
			if (raw.Equals("on", StringComparison.OrdinalIgnoreCase) || raw == "1") return true;
			if (raw.Equals("off", StringComparison.OrdinalIgnoreCase) || raw == "0") return false;
			throw new FormatException($"Invalid boolean '{raw}' for key '{key}' in section [{Name}].");
		}

		public int GetInt(string key, int defaultValue)
		{
			var raw = Get(key);
			return string.IsNullOrWhiteSpace(raw) ? defaultValue : int.Parse(raw, CultureInfo.InvariantCulture);
		}

		public long GetLong(string key, long defaultValue)
		{
			var raw = Get(key);
			return string.IsNullOrWhiteSpace(raw) ? defaultValue : long.Parse(raw, CultureInfo.InvariantCulture);
		}

		public float GetFloat(string key, float defaultValue)
		{
			var raw = Get(key);
			return string.IsNullOrWhiteSpace(raw) ? defaultValue : float.Parse(raw, CultureInfo.InvariantCulture);
		}

		public double GetDouble(string key, double defaultValue)
		{
			var raw = Get(key);
			return string.IsNullOrWhiteSpace(raw) ? defaultValue : double.Parse(raw, CultureInfo.InvariantCulture);
		}

		public int GetIntOrAlias(string key, int defaultValue, IReadOnlyDictionary<string, int> aliases)
		{
			var raw = Get(key);
			if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
			if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric)) return numeric;
			if (aliases != null && aliases.TryGetValue(raw, out var aliased)) return aliased;
			throw new FormatException($"Invalid value '{raw}' for key '{key}' in section [{Name}].");
		}
	}

	public sealed class IniDocument
	{
		private readonly Dictionary<string, IniSection> _sections = new(StringComparer.OrdinalIgnoreCase);
		private readonly List<string> _order = new();
		private readonly Dictionary<string, int> _aliases = new(StringComparer.OrdinalIgnoreCase);

		public IniSection this[string name] => _sections.TryGetValue(name, out var section) ? section : null;

		public void AddAlias(string name, int value) => _aliases[name] = value;

		public int ResolveAlias(string raw, int defaultValue)
		{
			if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
			if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numeric)) return numeric;
			if (_aliases.TryGetValue(raw, out var aliased)) return aliased;
			throw new FormatException($"Invalid integer/alias value '{raw}'.");
		}

		public IniSection AddSection(string name)
		{
			if (_sections.TryGetValue(name, out var existing)) return existing;
			var section = new IniSection(name);
			_sections[name] = section;
			_order.Add(name);
			return section;
		}

		public IReadOnlyDictionary<string, int> Aliases => _aliases;

		public static IniDocument Load(string path)
		{
			var doc = new IniDocument();
			IniSection current = null;
			foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
			{
				var line = StripComment(rawLine).Trim();
				if (line.Length == 0) continue;
				if (line[0] == '[' && line[^1] == ']')
				{
					current = doc.AddSection(line[1..^1].Trim());
					continue;
				}
				var eq = line.IndexOf('=');
				if (eq <= 0 || current == null) continue;
				var key = line[..eq].Trim();
				var value = line[(eq + 1)..].Trim();
				if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
					value = value[1..^1];
				current.Set(key, value);
			}
			return doc;
		}

		public void Save(string path)
		{
			var sb = new StringBuilder();
			foreach (var name in _order)
			{
				var section = _sections[name];
				sb.Append('[').Append(section.Name).AppendLine("]");
				foreach (var key in section.GetKeys())
					sb.Append(key).Append(" = ").AppendLine(section.Get(key) ?? string.Empty);
				sb.AppendLine();
			}
			var dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
		}

		private static string StripComment(string line)
		{
			var inQuotes = false;
			for (var i = 0; i < line.Length; i++)
			{
				var ch = line[i];
				if (ch == '"') inQuotes = !inQuotes;
				else if (!inQuotes && (ch == ';' || ch == '#')) return line[..i];
			}
			return line;
		}
	}
}
