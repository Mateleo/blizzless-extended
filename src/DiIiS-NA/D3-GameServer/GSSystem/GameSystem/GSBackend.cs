
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DiIiS_NA.Core.Backend;
using DiIiS_NA.Core.Logging;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public class GsBackend : IGameServerBackend
	{
		private static readonly Logger Logger = LogManager.CreateLogger("GSBackend");
		private readonly IBattleBackend _battleBackend;

		public GsBackend(IBattleBackend battleBackend)
		{
			_battleBackend = battleBackend ?? throw new ArgumentNullException(nameof(battleBackend));
			RegisterGameServer(GameServerConfig.Instance.BindIP, GameServerConfig.Instance.Port);
		}

		public void CreateGame(int gameId, int level, int act, int difficulty, int questId, int questStepId, bool isHardcore, int gameMode, bool isSeasoned, int perftestId = 0)
		{
			_ = Task.Run(() =>
			{
				try
				{
					var game = GameManager.CreateGame(gameId, level);
					lock (game.Players)
					{
						game.SetAct(act);
						game.SetGameMode((Game.Mode)gameMode);
						game.IsHardcore = isHardcore;
						game.IsSeasoned = isSeasoned;
						game.SetDifficulty(difficulty);
						if (game.GameMode != Game.Mode.ChallengeRift)
							game.SetQuestProgress(questId, questStepId);
						if (perftestId > 0)
							game.EnablePerfTest(perftestId);
					}
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "Error creating game: ");
				}
			});
		}

		public void RegisterGameServer(string ip, int port) => _battleBackend.RegisterGameServer(ip, port);
		public void RegisterPvPGameServer(string ip, int port) => _battleBackend.RegisterPvPGameServer(ip, port);
		public void GrantAchievements(ulong gameAccountId, IReadOnlyCollection<ulong> achievementIds) =>
			_battleBackend.GrantAchievements(gameAccountId, achievementIds);

		public void GrantAchievement(ulong gameAccountId, ulong achievementId) => _battleBackend.GrantAchievement(gameAccountId, achievementId);
		public void GrantCriteria(ulong gameAccountId, ulong criteriaId) => _battleBackend.GrantCriteria(gameAccountId, criteriaId);
		public void UpdateAchievementCounter(ulong gameAccountId, int type, uint addCounter, int comparand, ulong achievement = 0) => _battleBackend.UpdateAchievementCounter(gameAccountId, type, addCounter, comparand, achievement);
		public void UpdateSingleAchievementCounter(ulong gameAccountId, ulong achId, uint addCounter) => _battleBackend.UpdateSingleAchievementCounter(gameAccountId, achId, addCounter);
		public void UpdateQuantity(ulong gameAccountId, ulong achievementId, uint addCounter) => _battleBackend.UpdateQuantity(gameAccountId, achievementId, addCounter);
		public void CheckQuestCriteria(ulong gameAccountId, int questId, bool isCoop) => _battleBackend.CheckQuestCriteria(gameAccountId, questId, isCoop);
		public void CheckKillMonsterCriteria(ulong gameAccountId, int actorId, int type, bool isHardcore) => _battleBackend.CheckKillMonsterCriteria(gameAccountId, actorId, type, isHardcore);
		public void CheckSalvageItemCriteria(ulong gameAccountId, int itemId) => _battleBackend.CheckSalvageItemCriteria(gameAccountId, itemId);
		public void CheckLevelCap(ulong gameAccountId) => _battleBackend.CheckLevelCap(gameAccountId);
		public void CheckConversationCriteria(ulong gameAccountId, int convId) => _battleBackend.CheckConversationCriteria(gameAccountId, convId);
		public void CheckLevelAreaCriteria(ulong gameAccountId, int laId) => _battleBackend.CheckLevelAreaCriteria(gameAccountId, laId);
		public void UpdateClient(ulong gameAccountId, int level, int screen) => _battleBackend.UpdateClient(gameAccountId, level, screen);
		public void PlayerJoined(int gameId) => _battleBackend.PlayerJoined(gameId);
		public void PlayerLeft(int gameId) => _battleBackend.PlayerLeft(gameId);
		public void SetGamePublic(int gameId) => _battleBackend.SetGamePublic(gameId);
		public void PvPSaveProgress(ulong gameAccountId, int kills, int wins, int gold) => _battleBackend.PvPSaveProgress(gameAccountId, kills, wins, gold);
		public void ParagonLevelUp(ulong gameAccountId) => _battleBackend.ParagonLevelUp(gameAccountId);
		public void ToonStateChanged(ulong toonId) => _battleBackend.ToonStateChanged(toonId);
		public void UniqueItemIdentified(ulong gameAccountId, ulong itemId) => _battleBackend.UniqueItemIdentified(gameAccountId, itemId);
	}
}
