using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem
{
	public class Affix
	{
		public static readonly Logger Logger = LogManager.CreateLogger();
		public int AffixGbid { get; set; }

		public AffixTable Definition
		{
			get
			{
				foreach (var asset in MPQStorage.Data.Assets[SNOGroup.GameBalance].Values)
				{
					GameBalance data = asset.Data as GameBalance;
					if (data is not { Type: BalanceType.AffixList }) continue;
					foreach (AffixTable affixDefinition in data.Affixes.Where(affixDefinition => affixDefinition.Hash == AffixGbid))
					{
						return affixDefinition;
					}
				}
				return null;
			}
		}

		public int Price => (Definition == null ? 0 : Definition.Cost);

		public int ItemLevel => (Definition == null ? 0 : Definition.AffixLevel);

		public float Score = 0f;

		public int Rating
		{
			get => (int)(Price * (1 + Score));
			set { }
		}

		public Affix(int gbid)
		{
			AffixGbid = gbid;
		}

		/// <summary>
		/// What this affix added to each attribute of its item (attribute ID and parameter), so the Mystic can take
		/// exactly that off again; rolling the formulas a second time gives other values. Null for an item saved
		/// before the values were kept.
		/// </summary>
		public Dictionary<(int Id, int Param), float> Values;

		static IEnumerable<(int Id, int Param)> Keys(AffixTable definition) => definition.AttributeSpecifier
			.Where(e => e.AttributeId > 0 && e.AttributeId != 369 // Durability_Max
				&& GameAttributes.Attributes[e.AttributeId] is GameAttributeF or GameAttributeI)
			.Select(e => (e.AttributeId, e.SNOParam)).Distinct();

		static float Get(Item item, (int Id, int Param) key) => GameAttributes.Attributes[key.Id] switch
		{
			GameAttributeF f => key.Param != -1 ? item.Attributes[f, key.Param] : item.Attributes[f],
			GameAttributeI i => key.Param != -1 ? item.Attributes[i, key.Param] : item.Attributes[i],
			_ => 0f,
		};

		static void Set(Item item, (int Id, int Param) key, float value)
		{
			switch (GameAttributes.Attributes[key.Id])
			{
				case GameAttributeF f:
					if (key.Param != -1) item.Attributes[f, key.Param] = value; else item.Attributes[f] = value;
					break;
				case GameAttributeI i:
					if (key.Param != -1) item.Attributes[i, key.Param] = (int)Math.Round(value); else item.Attributes[i] = (int)Math.Round(value);
					break;
			}
		}

		/// <summary>The item's values of the attributes <paramref name="definition"/> adds to, before it is applied.</summary>
		public static Dictionary<(int Id, int Param), float> Snapshot(Item item, AffixTable definition) =>
			definition == null ? null : Keys(definition).ToDictionary(k => k, k => Get(item, k));

		/// <summary>Records what the affix added since <paramref name="before"/> (see <see cref="Snapshot"/>).</summary>
		public void Record(Item item, Dictionary<(int Id, int Param), float> before)
		{
			if (before == null) return;
			Values = before.ToDictionary(kv => kv.Key, kv => Get(item, kv.Key) - kv.Value);
		}

		/// <summary>Takes what the affix added off the item. False when the values aren't known.</summary>
		public bool RemoveFrom(Item item)
		{
			if (Values == null) return false;
			foreach (var (key, value) in Values)
				Set(item, key, Get(item, key) - value);
			return true;
		}

		/// <summary>"id.param=value;..." per affix, '|' between affixes, in the order of the list; empty for unknown.</summary>
		public static string SerializeValues(IReadOnlyList<Affix> affixes) => affixes.All(a => a.Values == null) ? null :
			string.Join("|", affixes.Select(a => a.Values == null ? "" : string.Join(";",
				a.Values.Select(kv => $"{kv.Key.Id}.{kv.Key.Param}={kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}"))));

		public static void DeserializeValues(IReadOnlyList<Affix> affixes, string serialized)
		{
			if (string.IsNullOrEmpty(serialized)) return;
			var parts = serialized.Split('|');
			if (parts.Length != affixes.Count) return; // not the list they were saved with
			for (int n = 0; n < parts.Length; n++)
			{
				if (parts[n].Length == 0) continue;
				var values = new Dictionary<(int Id, int Param), float>();
				foreach (var entry in parts[n].Split(';'))
				{
					var eq = entry.IndexOf('=');
					var dot = entry.IndexOf('.');
					if (eq < 0 || dot < 0 || dot > eq) return;
					values[(int.Parse(entry[..dot]), int.Parse(entry[(dot + 1)..eq]))] =
						float.Parse(entry[(eq + 1)..], System.Globalization.CultureInfo.InvariantCulture);
				}
				affixes[n].Values = values;
			}
		}

		public override String ToString()
		{
			return AffixGbid.ToString();
		}

		public static Affix Parse(String affixString)
		{
			try
			{
				int gbid = int.Parse(affixString);
				var affix = new Affix(gbid);
				return affix;
			}
			catch (Exception e)
			{
				throw new Exception(String.Format("Affix can not be parsed: {0}", affixString), e);
			}
		}

	}
}
