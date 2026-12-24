using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Objects;
using DiIiS_NA.LoginServer.Toons;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.AchievementSystem
{
	public class AchievementManager : RPCObject
	{
		public static AchievementManager Instance = new();
		public const string AchievementFileHash = "20375546335da13e31554a104fe036b5bcc878d715108f1fceb50ab85bd87478";
		private const string AchievementFileName = AchievementFileHash + ".achu";

		private static D3.AchievementsStaticData.AchievementFile _achievements = D3.AchievementsStaticData.AchievementFile.DefaultInstance;

		public static D3.OnlineService.ContentHandle ContentHandle() =>
			D3.OnlineService.ContentHandle.CreateBuilder()
				.SetHash(AchievementFileHash.ToUpperInvariant())
				.SetRegion("EU")
				.SetUsage(".achu")
				.SetProtoUrl(REST.Depot.ProtoUrl)
				.Build();

		public static void Initialize()
		{
			var path = Path.Combine(REST.Depot.Folder, AchievementFileName);
			if (!File.Exists(path))
			{
				Logger.Error($"Achievements file {path} is missing: no achievement can be granted and the client's Achievements panel stays empty.");
				return;
			}
			try
			{
				_achievements = D3.AchievementsStaticData.AchievementFile.ParseFrom(File.ReadAllBytes(path));
				Logger.Info($"$[underline white]${_achievements.AchievementCount} achievements$[/]$ loaded from file.");
			}
			catch (Google.ProtocolBuffers.InvalidProtocolBufferException)
			{
				Logger.Error($"Achievements file {path} could not be read.");
			}
		}

		public static int TotalAchievements
		{
			get { return _achievements.AchievementCount; }
		}
		public static int TotalCategories
		{
			get { return _achievements.CategoryCount; }
		}
		public static int TotalCriteria
		{
			get { return _achievements.CriteriaCount; }
		}
		public static IList<D3.AchievementsStaticData.StaticAchievementDefinition> GetAllAchievements
		{
			get { return _achievements.AchievementList; }
		}
		public static IList<D3.AchievementsStaticData.StaticCategoryDefinition> GetAllCategories => _achievements.CategoryList;

		public static bool IsHardcore(ulong achId)
		{
			ulong category_id = _achievements.AchievementList.Single(a => a.Id == achId).CategoryId;
			while (category_id != 0)
			{
				if (category_id == 5505028)
					return true;
				var category_data = _achievements.CategoryList.Single(a => a.Id == category_id);
				if (!category_data.HasParentId)
					break;

				category_id = category_data.ParentId;
			}
			return false;
		}
		public static List<uint> UnserializeBytes(byte[] data)
		{
			return Enumerable.Range(0, data.Length / 4).Select(i => BitConverter.ToUInt32(data, i * 4)).ToList();
		}
		public static byte[] SerializeBytes(List<uint> data)
		{
			return data.SelectMany(BitConverter.GetBytes).ToArray();
		}

		public static D3.AchievementsStaticData.StaticAchievementDefinition GetAchievementById(ulong id)
		{
			D3.AchievementsStaticData.StaticAchievementDefinition Achi = _achievements.AchievementList.Where(ach => ach.Id == id).FirstOrDefault();
			if (Achi != null)
				return Achi;
			else
				return null;
		}

		// Season 0 is regular play. A few retired seasonal achievements belong to no season at all.
		public static bool EarnedInSeason(D3.AchievementsStaticData.StaticAchievementDefinition achievement, int season) =>
			achievement.AttributesList.Any(a => a.Key == "Partition" && a.Value == season.ToString(System.Globalization.CultureInfo.InvariantCulture));

		// "Superseding" points at the tier before this one: Deep Pockets names Moneybags.
		public static List<ulong> WithEarlierTiers(ulong id)
		{
			var tiers = new List<ulong>();
			for (var tier = GetAchievementById(id); tier != null; tier = tier.HasSupersedingAchievementId ? GetAchievementById(tier.SupersedingAchievementId) : null)
				tiers.Insert(0, tier.Id);
			return tiers;
		}

		public static void UpdateSnapshot(BattleClient client, ulong achievementId = 0, ulong criteriaId = 0, uint quantity = 1)
		{
			var snapshot = D3.Achievements.Snapshot.CreateBuilder();

			if (achievementId != 0)
				snapshot.AddAchievementSnapshot(D3.Achievements.AchievementUpdateRecord.CreateBuilder()
					.SetAchievementId(achievementId)
					.SetCompletion((int)DateTime.Now.ToUnixTime())
					.Build()
				);

			if (criteriaId != 0)
				snapshot.AddCriteriaSnapshot(D3.Achievements.CriteriaUpdateRecord.CreateBuilder()
					.SetCriteriaId32AndFlags8((uint)criteriaId)
					.SetQuantity32(quantity)
					.Build()
				);
		}

		public static ulong GetMainCriteria(ulong achievementId)
		{
			return _achievements.CriteriaList.Where(c =>
				c.ParentAchievementId == achievementId
			).OrderByDescending(c => c.NecessaryQuantity).Select(c => c.CriteriaId).FirstOrDefault();
		}

		public static List<D3.AchievementsStaticData.StaticCriteriaDefinition> GetCriterias(ulong achievementId)
		{
			var a = _achievements.CriteriaList.Where(c =>
				c.ParentAchievementId == achievementId
			).Select(c => c).ToList();
			return a;
		}

		public static List<ulong> SameDeedCriteria(ulong achievementId, params ulong[] parents)
		{
			if (GetCriterias(achievementId).FirstOrDefault() is not { } own) return new List<ulong>();
			return _achievements.CriteriaList.Where(c => parents.Contains(c.ParentAchievementId) &&
				c.AdvanceEvent.Id == own.AdvanceEvent.Id && c.AdvanceEvent.Comparand == own.AdvanceEvent.Comparand).Select(c => c.CriteriaId).ToList();
		}

		public static void GrantAchievement(BattleClient client, ulong achievementId)
		{
			Task.Run(() =>
			{
				lock (client.ServiceLock)
				{
					Logger.MethodTrace($"id {achievementId}");
					if (client.Account.GameAccount.Achievements.Any(a => a.AchievementId == achievementId && a.Completion != -1)) return;
					DBAchievements achievement = null;
					var achs = DBSessions.SessionQueryWhere<DBAchievements>(dbi =>
							dbi.DBGameAccount.Id == client.Account.GameAccount.PersistentID);
					foreach (var ach in achs)
						if (ach.AchievementId == achievementId)
							if (ach.CompleteTime != -1)
								return;
							else
								achievement = ach;

					if (achievement == null)
					{
						achievement = new DBAchievements()
						{
							DBGameAccount = client.Account.GameAccount.DBGameAccount,
							AchievementId = achievementId,
							Criteria = Array.Empty<byte>(),
							IsHardcore = IsHardcore(achievementId),
							CompleteTime = (int)DateTime.Now.ToUnixTime()
						};
						DBSessions.SessionSave(achievement);
					}
					else
					{
						achievement.CompleteTime = (int)DateTime.Now.ToUnixTime();
						DBSessions.SessionUpdate(achievement);
					}

					var record = D3.Achievements.AchievementUpdateRecord.CreateBuilder()
							.SetAchievementId(achievementId)
							.SetCompletion((int)DateTime.Now.ToUnixTime())
							.Build();

					client.Account.GameAccount.Record(record);

					UpdateSnapshot(client, achievementId);

					TellAwarded(client, achievementId);

					if (IsHardcore(achievementId))
					{
						if (achs.Count(a => a.CompleteTime != -1 && a.IsHardcore) >= 30)
						{
							var toons = DBSessions.SessionQueryWhere<DBToon>(dbt => dbt.DBGameAccount.Id == client.Account.GameAccount.PersistentID && dbt.isHardcore == true && dbt.Archieved == false);
						}
					}

					if (client.Account.GameAccount.Clan != null)
						client.Account.GameAccount.Clan.AddNews(client.Account.GameAccount, 1, D3.Guild.AchievementNews.CreateBuilder().SetAchievementId(achievementId).Build().ToByteArray());

					var criterias = _achievements.CriteriaList.Where(c =>
						(c.AdvanceEvent.Id == 200 && c.AdvanceEvent.Comparand == achievementId)
					).ToList();
					foreach (var criteria in criterias)
						GrantCriteria(client, criteria.CriteriaId);
				}
			});
		}

		// Many at once: one transaction and one message, and no clan news for each.
		public static void GrantAchievements(BattleClient client, IReadOnlyCollection<ulong> achievementIds)
		{
			Task.Run(() =>
			{
				lock (client.ServiceLock)
				{
					var account = client.Account.GameAccount;
					var saved = DBSessions.SessionQueryWhere<DBAchievements>(dbi => dbi.DBGameAccount.Id == account.PersistentID)
						.ToLookup(a => a.AchievementId);
					var missing = achievementIds.Where(id => saved[id].All(a => a.CompleteTime == -1)).ToArray();
					if (missing.Length == 0) return;

					var now = (int)DateTime.Now.ToUnixTime();
					var dbGameAccount = account.DBGameAccount;
					DBSessions.InTransaction(session =>
					{
						foreach (var id in missing)
							if (saved[id].FirstOrDefault() is { } started)
							{
								started.CompleteTime = now;
								session.Update(started);
							}
							else
								session.Insert(new DBAchievements
								{
									DBGameAccount = dbGameAccount,
									AchievementId = id,
									Criteria = Array.Empty<byte>(),
									IsHardcore = IsHardcore(id),
									CompleteTime = now
								});
					});
					account.Record(missing.Select(id => D3.Achievements.AchievementUpdateRecord.CreateBuilder()
						.SetAchievementId(id).SetCompletion(now).Build()).ToArray());
					TellAwarded(client, missing);
				}
			});
		}

		// The client keeps the Achievements panel it loaded at login until it is told of a new one.
		private static void TellAwarded(BattleClient client, params ulong[] achievementIds)
		{
			if (client.InGameClient is not { Player: not null } inGame) return;
			inGame.SendMessage(new GenericBlobMessage(Opcodes.AchievementAwarded)
			{
				Data = D3.Achievements.AchievementAwardedNotification.CreateBuilder()
					.SetGameAccountId(D3.OnlineService.GameAccountHandle.CreateBuilder()
						.SetId((uint)client.Account.GameAccount.BnetEntityId.Low).SetProgram(17459).SetRegion(1))
					.AddRangeAchievementIds(achievementIds)
					.Build().ToByteArray()
			});
		}

		public static void GrantCriteria(BattleClient client, ulong criteriaId)
		{
			Task.Run(() =>
			{
				lock (client.ServiceLock)
				{
					Logger.MethodTrace($"id {criteriaId}");
					D3.AchievementsStaticData.StaticCriteriaDefinition definition = null;

					uint UCriteriaId = (uint)criteriaId;

					var criteria_datas = _achievements.CriteriaList.Where(c => c.CriteriaId == criteriaId).ToList();
					if (criteriaId != 3367569)
					{
						if (criteria_datas.Count == 0)
							return;
						else
							definition = criteria_datas.First();

						var achs = DBSessions.SessionQueryWhere<DBAchievements>(dbi =>
							dbi.DBGameAccount.Id == client.Account.GameAccount.PersistentID &&
							dbi.AchievementId == definition.ParentAchievementId);

						var achievement = new DBAchievements();
						if (achs.Count == 0)
						{
							Logger.MethodTrace("creating new ach data");
							achievement.DBGameAccount = client.Account.GameAccount.DBGameAccount;
							achievement.AchievementId = definition.ParentAchievementId;
							achievement.IsHardcore = IsHardcore(definition.ParentAchievementId);
							achievement.CompleteTime = -1;
							achievement.Quantity = 0;
							List<uint> crits = new List<uint>();
							crits.Add(UCriteriaId);
							achievement.Criteria = SerializeBytes(crits);
							Logger.MethodTrace(
								$"{client.Account.GameAccount.PersistentID} - {definition.ParentAchievementId} - {achievement.CompleteTime} - {UCriteriaId}");
							DBSessions.SessionSave(achievement);
						}
						else
						{
							achievement = achs.First();
							if (!UnserializeBytes(achievement.Criteria).Contains(UCriteriaId))
							{
								Logger.MethodTrace($"editing ach data, id: {achievement.Id}");
								List<uint> crits = UnserializeBytes(achievement.Criteria);
								crits.Add(UCriteriaId);
								achievement.Criteria = SerializeBytes(crits);
								DBSessions.SessionUpdate(achievement);
							}
							else return;
						}

						Logger.MethodTrace("achievement data updated");

						var record = D3.Achievements.CriteriaUpdateRecord.CreateBuilder()
								.SetCriteriaId32AndFlags8(UCriteriaId)
								.SetQuantity32(1)
								.Build();

						client.Account.GameAccount.Record(record);

						int critCount = UnserializeBytes(achievement.Criteria).Count;
						int neededCritCount = _achievements.CriteriaList.Where(c => c.ParentAchievementId == definition.ParentAchievementId).ToList().Count;
						if (GetAchievementById(definition.ParentAchievementId) is { MinimumCriteria: > 0 } parent)
							neededCritCount = Math.Min(neededCritCount, (int)parent.MinimumCriteria);

						if (critCount >= neededCritCount)
						{
							GrantAchievement(client, definition.ParentAchievementId);
							return;
						}

						var ach_data = _achievements.AchievementList.Single(a => a.Id == definition.ParentAchievementId);
						if (!ach_data.HasSupersedingAchievementId || client.Account.GameAccount.Achievements.Any(a => a.AchievementId == ach_data.SupersedingAchievementId && a.Completion > 0))
							UpdateSnapshot(client, 0, criteriaId);
					}
					else
					{
						var achs = DBSessions.SessionQueryWhere<DBAchievements>(dbi =>
							dbi.DBGameAccount.Id == client.Account.GameAccount.PersistentID &&
							dbi.AchievementId == 1);

						var achievement = new DBAchievements();

						if (achs.Count == 0)
						{
							achievement.DBGameAccount = client.Account.GameAccount.DBGameAccount;
							achievement.AchievementId = 1;
							achievement.IsHardcore = false;
							achievement.CompleteTime = -1;
							achievement.Quantity = 0;
							List<uint> crits = new List<uint>();
							crits.Add(UCriteriaId);
							achievement.Criteria = SerializeBytes(crits);

							var record = D3.Achievements.CriteriaUpdateRecord.CreateBuilder()
								.SetCriteriaId32AndFlags8(UCriteriaId)
								.SetQuantity32(1)
								.Build();

							client.Account.GameAccount.Record(record);
							DBSessions.SessionSave(achievement);
						}
						else
						{
							achievement = achs.OrderByDescending(a => UnserializeBytes(a.Criteria).Count).First();

							Logger.MethodTrace($"editing ach data, id: {achievement.Id}");
							List<uint> crits = UnserializeBytes(achievement.Criteria);
							crits.Add(UCriteriaId);
							achievement.Criteria = SerializeBytes(crits);
							DBSessions.SessionUpdate(achievement);

							var alreadycrits = client.Account.GameAccount.AchievementCriteria.FirstOrDefault(c => c.CriteriaId32AndFlags8 == 3367569);
							var newrecord = D3.Achievements.CriteriaUpdateRecord.CreateBuilder()
								.SetCriteriaId32AndFlags8(UCriteriaId)
								.SetQuantity32((alreadycrits?.Quantity32 ?? 0) + 1)
								.Build();
							int critCount = UnserializeBytes(achievement.Criteria).Count;

							if (critCount >= 5)
							{
								GrantCriteria(client, 74987246353740);
							}
							client.Account.GameAccount.Record(newrecord);
						}
					}
				}
			});
		}

		public static void UpdateQuantity(BattleClient client, ulong achievementId, uint additionalQuantity, ulong criteriaId = 0)
		{
			Task.Run(() =>
			{
				lock (client.ServiceLock)
				{
					if (additionalQuantity == 0) return;
					Logger.MethodTrace($"id {achievementId}");
					if (client.Account.GameAccount.Achievements.Any(a => a.AchievementId == achievementId && a.Completion != -1)) return;

					ulong mainCriteriaId = criteriaId != 0 ? criteriaId : GetMainCriteria(achievementId);
					var mainCriteria = client.Account.GameAccount.AchievementCriteria.FirstOrDefault(c => c.CriteriaId32AndFlags8 == (uint)mainCriteriaId);
					if (mainCriteria == null)
						mainCriteria = D3.Achievements.CriteriaUpdateRecord.CreateBuilder()
								.SetCriteriaId32AndFlags8((uint)mainCriteriaId)
								.SetQuantity32(0)
								.Build();

					var criteria_data = _achievements.CriteriaList.Single(c => c.CriteriaId == mainCriteriaId);

					uint newQuantity = Math.Min(mainCriteria.Quantity32 + additionalQuantity, (uint)criteria_data.NecessaryQuantity);

					if (newQuantity >= (uint)criteria_data.NecessaryQuantity)
					{
						GrantAchievement(client, achievementId);
						return;
					}

					var achs = DBSessions.SessionQueryWhere<DBAchievements>(dbi =>
							dbi.DBGameAccount.Id == client.Account.GameAccount.PersistentID &&
							dbi.AchievementId == achievementId);

					var achievement = new DBAchievements();
					if (achs.Count == 0)
					{
						Logger.MethodTrace("creating new ach data");
						achievement.DBGameAccount = client.Account.GameAccount.DBGameAccount;
						achievement.AchievementId = achievementId;
						achievement.IsHardcore = IsHardcore(achievementId);
						achievement.CompleteTime = -1;
						List<uint> crits = new List<uint>();
						achievement.Criteria = SerializeBytes(crits);
						achievement.Quantity = (int)newQuantity;
						DBSessions.SessionSave(achievement);
					}
					else
					{
						achievement = achs.First();
						Logger.MethodTrace($"editing ach data, id: {achievement.Id}");
						achievement.Quantity = (int)newQuantity;
						DBSessions.SessionUpdate(achievement);
					}

					client.Account.GameAccount.Record(mainCriteria.ToBuilder().SetQuantity32(newQuantity).Build());
					var ach_data = _achievements.AchievementList.Single(a => a.Id == achievementId);
					if (!ach_data.HasSupersedingAchievementId)
						UpdateSnapshot(client, 0, (ulong)mainCriteria.CriteriaId32AndFlags8, newQuantity);
				}
			});
		}

		public static void UpdateAllCounters(BattleClient client, int type, uint addCounter, int comparand)
		{
			var criterias = _achievements.CriteriaList.Where(c => c.AdvanceEvent.Id == (ulong)type);
			if (comparand != -1)
				criterias = criterias.Where(c => c.AdvanceEvent.ModifierList.First().Comparand == (ulong)comparand);
			foreach (var criteria in criterias)
			{
				UpdateQuantity(client, criteria.ParentAchievementId, addCounter, criteria.CriteriaId);
			}
		}

		public static void CheckQuestCriteria(BattleClient client, int questId, bool isCoop)
		{
			var criterias = _achievements.CriteriaList.Where(c =>
				(c.AdvanceEvent.Id == 406 && c.AdvanceEvent.Comparand == Convert.ToUInt64(questId))
				&&
				(isCoop ? true : (c.AdvanceEvent.ModifierCount == 0))

			).ToList();
			foreach (var criteria in criterias)
				GrantCriteria(client, criteria.CriteriaId);
		}

		public static void CheckLevelCap(BattleClient client)
		{
			var cappedToons = DBSessions.SessionQueryWhere<DBToon>(dbt =>
						dbt.DBGameAccount.Id == client.Account.GameAccount.PersistentID &&
						dbt.Level == 60);
			if (cappedToons.Count >= 2)
				GrantAchievement(client, 74987243307116);
			if (cappedToons.Count >= 5)
				GrantAchievement(client, 74987243307118);
			if (cappedToons.Count >= 10)
				GrantAchievement(client, 74987243307120);

			int differentClasses = 0;

			foreach (ToonClass toonClass in Enum.GetValues<ToonClass>())
			{
				var toons = cappedToons.Where(t => t.Class == toonClass).ToArray();
				if (toons.Length > 0) differentClasses++;
				if (toons.Length >= 2)
				{
					switch (toonClass)
					{
						case ToonClass.Barbarian:
							GrantAchievement(client, 74987243307044);
							break;
						case ToonClass.Monk:
							GrantAchievement(client, 74987243307542);
							break;
						case ToonClass.DemonHunter:
							GrantAchievement(client, 74987243307057);
							break;
						case ToonClass.WitchDoctor:
							GrantAchievement(client, 74987243307562);
							break;
						case ToonClass.Wizard:
							GrantAchievement(client, 74987243307581);
							break;
					}
				}
			}

			if (differentClasses >= 2)
				GrantAchievement(client, 74987243307121);

			if (differentClasses >= 5)
				GrantAchievement(client, 74987243307362);
		}

		public static void CheckSalvageItemCriteria(BattleClient client, int itemGbId)
		{
			var criterias = _achievements.CriteriaList.Where(c =>
				(c.AdvanceEvent.Id == 9 && c.AdvanceEvent.Comparand == Convert.ToUInt64(unchecked((ulong)itemGbId)))).ToList();
			foreach (var criteria in criterias)
				GrantCriteria(client, criteria.CriteriaId);
		}

		public static void CheckKillMonsterCriteria(BattleClient client, int actorId, int type, bool isHardcore)
		{
			var actorId64 = Convert.ToUInt64(actorId);
			var type64 = Convert.ToUInt64(type);
			var criterias = _achievements.CriteriaList.Where(c =>
				(c.AdvanceEvent.Id == 105 && c.AdvanceEvent.Comparand == actorId64)).ToList();

			if (!isHardcore)
				criterias = criterias.Where(c => c.AdvanceEvent.ModifierList.All(m => m.NecessaryCondition != 306)).ToList();

			criterias = criterias.Where(c => c.AdvanceEvent.ModifierList.Single(m => m.NecessaryCondition == 103).Comparand == type64).ToList();

			foreach (var criteria in criterias)
				GrantCriteria(client, criteria.CriteriaId);
		}

		public static void CheckConversationCriteria(BattleClient client, int convId)
		{
			var criterias = _achievements.CriteriaList.Where(c =>
				(c.AdvanceEvent.Id == 604 && c.AdvanceEvent.Comparand == Convert.ToUInt64(convId))
				||
				(c.AdvanceEvent.Id == 601 && c.AdvanceEvent.Comparand == Convert.ToUInt64(convId))
			).ToList();
			foreach (var criteria in criterias)
				GrantCriteria(client, criteria.CriteriaId);
		}

		public static void CheckLevelAreaCriteria(BattleClient client, int laId)
		{
			if (laId != -1)
			{
				var criterias = _achievements.CriteriaList.Where(c =>
					(c.AdvanceEvent.Id == 407 && c.AdvanceEvent.Comparand == Convert.ToUInt64(laId))
				).ToList();
				foreach (var criteria in criterias)
					if (criteria.CriteriaId != 74987243308157)
						GrantCriteria(client, criteria.CriteriaId);
			}
		}
	}
}
