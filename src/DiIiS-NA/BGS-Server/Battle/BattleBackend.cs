using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.Core.Backend;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.GamesSystem;
using DiIiS_NA.LoginServer.Toons;

namespace DiIiS_NA.LoginServer.Battle
{
	public class BattleBackend : IBattleBackend
	{
		private static readonly Logger Logger = LogManager.CreateLogger("BattleBackend");

		public struct ServerDescriptor
		{
			public string GameIp;
			public int GamePort;
		}

		public readonly ConcurrentDictionary<string, ServerDescriptor> GameServers = new();
		private readonly ConcurrentDictionary<string, ServerDescriptor> _pvPGameServers = new();

		public IGameServerBackend GameServerBackend { get; set; }

		public void CreateGame(string ipPort, int gameId, int level, int act, int difficulty, int questId, int questStepId, bool isHardcore, int gameMode, bool isSeasoned, int perftestId = 0)
		{
			if (GameServerBackend == null)
			{
				Logger.Warn("Cannot create game {0}: no GameServerBackend attached.", gameId);
				return;
			}
			GameServerBackend.CreateGame(gameId, level, act, difficulty, questId, questStepId, isHardcore, gameMode, isSeasoned, perftestId);
		}

		public void RegisterGameServer(string ip, int port)
		{
			var key = $"{ip}:{port}";
			GameServers[key] = new ServerDescriptor { GameIp = ip, GamePort = port };
			Logger.Info("Game server registered for Blizzless {0}:{1}.", ip, port);
		}

		public void RegisterPvPGameServer(string ip, int port)
		{
			var key = $"{ip}:{port}";
			_pvPGameServers[key] = new ServerDescriptor { GameIp = ip, GamePort = port };
			Logger.Info("PvP GameServer registered at {0}:{1}.", ip, port);
		}

		public void GrantAchievement(ulong gameAccountId, ulong achievementId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.GrantAchievement(client, achievementId);
			});

		public void GrantAchievements(ulong gameAccountId, IReadOnlyCollection<ulong> achievementIds) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.GrantAchievements(client, achievementIds);
			});

		public void GrantCriteria(ulong gameAccountId, ulong criteriaId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.GrantCriteria(client, criteriaId);
			});

		public void UpdateQuantity(ulong gameAccountId, ulong achievementId, uint addCounter) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.UpdateQuantity(client, achievementId, addCounter);
			});

		public void UpdateAchievementCounter(ulong gameAccountId, int type, uint addCounter, int comparand, ulong achievement = 0) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.UpdateAllCounters(client, type, addCounter, comparand);
			});

		public void UpdateSingleAchievementCounter(ulong gameAccountId, ulong achId, uint addCounter) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.UpdateQuantity(client, achId, addCounter);
			});

		public void CheckQuestCriteria(ulong gameAccountId, int questId, bool isCoop) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckQuestCriteria(client, questId, isCoop);
			});

		public void CheckKillMonsterCriteria(ulong gameAccountId, int actorId, int type, bool isHardcore) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckKillMonsterCriteria(client, actorId, type, isHardcore);
			});

		public void CheckLevelCap(ulong gameAccountId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckLevelCap(client);
			});

		public void CheckSalvageItemCriteria(ulong gameAccountId, int itemId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckSalvageItemCriteria(client, itemId);
			});

		public void CheckLevelAreaCriteria(ulong gameAccountId, int laId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckLevelAreaCriteria(client, laId);
			});

		public void CheckConversationCriteria(ulong gameAccountId, int convId) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
					AchievementManager.CheckConversationCriteria(client, convId);
			});

		public void ParagonLevelUp(ulong gameAccountId) =>
			Dispatch(() =>
			{
				var plrClient = OnlineMatching(gameAccountId).FirstOrDefault();
				if (plrClient?.Account.GameAccount.Clan != null)
					plrClient.Account.GameAccount.Clan.ParagonRatings[plrClient.Account.GameAccount] = plrClient.Account.GameAccount.DBGameAccount.ParagonLevel;
			});

		public void UniqueItemIdentified(ulong gameAccountId, ulong itemId) =>
			Dispatch(() =>
			{
				var plrClient = OnlineMatching(gameAccountId).FirstOrDefault();
				if (plrClient?.Account.GameAccount.Clan == null) return;
				var dbItem = DBSessions.SessionGet<DBInventory>(itemId);
				if (dbItem == null) return;

				var generator = D3.Items.Generator.CreateBuilder()
					.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(dbItem.GbId).SetGameBalanceType(2))
					.SetStackSize(1)
					.SetDyeType((uint)dbItem.DyeType)
					.SetItemQualityLevel(dbItem.Quality)
					.SetFlags((uint)((dbItem.Binding > 0) ? 0 : ((dbItem.Version == 1) ? 2147483647 : 10633)))
					.SetSeed((uint)ItemGenerator.GetSeed(dbItem.Attributes))
					.SetDurability(509);

				foreach (var affix in dbItem.Affixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
				{
					int.TryParse(affix, out var result);
					generator.AddBaseAffixes(result);
				}

				plrClient.Account.GameAccount.Clan.AddNews(plrClient.Account.GameAccount, 0, generator.Build().ToByteArray());
			});

		public void UpdateClient(ulong gameAccountId, int level, int screen) =>
			Dispatch(() =>
			{
				foreach (var client in OnlineMatching(gameAccountId))
				{
					if (!client.Account.IsOnline) continue;
					client.Account.GameAccount.ChangedFields.SetPresenceFieldValue(client.Account.GameAccount.CurrentToon.HeroLevelField);
					client.Account.GameAccount.ChangedFields.SetPresenceFieldValue(client.Account.GameAccount.CurrentToon.HeroParagonLevelField);
					if (screen != -1)
						client.Account.GameAccount.ScreenStatus = D3.PartyMessage.ScreenStatus.CreateBuilder().SetScreen(screen).SetStatus(0).Build();
					client.Account.GameAccount.NotifyUpdate();
				}
			});

		public void PlayerJoined(int gameId) =>
			Dispatch(() =>
			{
				if (GameFactoryManager.FindGameByDynamicId((ulong)gameId) is { } game)
					game.PlayersCount++;
			});

		public void PlayerLeft(int gameId) =>
			Dispatch(() =>
			{
				if (GameFactoryManager.FindGameByDynamicId((ulong)gameId) is { } game)
					game.PlayersCount--;
			});

		public void SetGamePublic(int gameId) =>
			Dispatch(() =>
			{
				if (GameFactoryManager.FindGameByDynamicId((ulong)gameId) is { } game)
					game.Public = true;
			});

		public void ToonStateChanged(ulong toonId) =>
			Dispatch(() => ToonManager.GetToonByLowId(toonId)?.StateChanged());

		public void PvPSaveProgress(ulong gameAccountId, int kills, int wins, int gold) =>
			Dispatch(() =>
			{
				var gAcc = GameAccountManager.GetAccountByPersistentID(gameAccountId);
				if (gAcc == null) return;
				lock (gAcc.DbLock)
				{
					var dbGAcc = gAcc.DBGameAccount;
					dbGAcc.PvPTotalKilled += (ulong)kills;
					dbGAcc.PvPTotalWins += (ulong)wins;
					dbGAcc.PvPTotalGold += (ulong)gold;
					DBSessions.SessionUpdate(dbGAcc);
				}
			});

		private static IEnumerable<BattleClient> OnlineMatching(ulong gameAccountId) =>
			PlayerManager.OnlinePlayers.Where(c => c.Account.GameAccount.PersistentID == gameAccountId);

		private static void Dispatch(Action action) =>
			_ = Task.Run(() =>
			{
				try { action(); }
				catch (Exception e) { Logger.WarnException(e, "Backend dispatch error:"); }
			});
	}
}
