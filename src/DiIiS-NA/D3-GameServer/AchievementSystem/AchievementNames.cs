using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DiIiS_NA.Core.MPQ;
using D3.AchievementsStaticData;

namespace DiIiS_NA.GameServer.AchievementSystem
{
	public sealed record NamedAchievement(StaticAchievementDefinition Definition, string Name, string Category)
	{
		public bool EarnedInSeason(int season) =>
			Definition.AttributesList.Any(a => a.Key == "Partition" && a.Value == season.ToString(CultureInfo.InvariantCulture));
	}

	// The achievements file only holds labels into the client's "Achievements" string list, which has a text per language.
	public static class AchievementNames
	{
		private const string TitleKey = ":title:";
		private const CompareOptions Loosely = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreSymbols;

		private static readonly Lazy<List<List<NamedAchievement>>> ByLanguage = new(() =>
			StringLists.Installed("Achievements").Select(Name).ToList());

		public static NamedAchievement Find(ulong id) =>
			AchievementManager.GetAchievementById(id) is not { } definition ? null
				: ByLanguage.Value.Select(names => names.FirstOrDefault(a => a.Definition.Id == id)).FirstOrDefault(a => a != null)
				  ?? new NamedAchievement(definition, id.ToString(CultureInfo.InvariantCulture), "Hidden");

		public static List<NamedAchievement> Named(string name) =>
			InFirstLanguage(a => CultureInfo.InvariantCulture.CompareInfo.Compare(a.Name, name, Loosely) == 0);

		public static List<NamedAchievement> Containing(string text) =>
			InFirstLanguage(a => CultureInfo.InvariantCulture.CompareInfo.IndexOf(a.Name, text, Loosely) >= 0);

		private static List<NamedAchievement> InFirstLanguage(Func<NamedAchievement, bool> matches) =>
			ByLanguage.Value.Select(names => names.Where(matches).ToList()).FirstOrDefault(found => found.Count > 0) ?? new();

		private static List<NamedAchievement> Name(IReadOnlyDictionary<string, string> texts)
		{
			var categories = AchievementManager.GetAllCategories.ToDictionary(c => c.Id);
			return AchievementManager.GetAllAchievements
				.Select(a => new NamedAchievement(a, Title(a.AttributesList), CategoryPath(a.CategoryId)))
				.Where(a => a.Name != "").ToList();

			string Title(IEnumerable<D3.AchievementsStaticData.Attribute> attributes)
			{
				var label = attributes.FirstOrDefault(a => a.Key == TitleKey)?.Value ?? "";
				return texts.GetValueOrDefault(label[(label.IndexOf(':') + 1)..], "").Trim();
			}

			string CategoryPath(ulong id)
			{
				var path = new List<string>();
				while (categories.TryGetValue((uint)id, out var category))
				{
					path.Insert(0, Title(category.AttributesList));
					id = category.ParentId;
				}
				return string.Join(" > ", path.Where(title => title != ""));
			}
		}
	}
}
