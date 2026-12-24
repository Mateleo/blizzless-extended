using System.Collections.Generic;

namespace DiIiS_NA.Core.Backend
{
	public interface IBattleBackend
	{
		void RegisterGameServer(string ip, int port);
		void RegisterPvPGameServer(string ip, int port);
		void GrantAchievement(ulong gameAccountId, ulong achievementId);
		void GrantAchievements(ulong gameAccountId, IReadOnlyCollection<ulong> achievementIds);
		void GrantCriteria(ulong gameAccountId, ulong criteriaId);
		void UpdateQuantity(ulong gameAccountId, ulong achievementId, uint addCounter);
		void UpdateAchievementCounter(ulong gameAccountId, int type, uint addCounter, int comparand, ulong achievement = 0);
		void UpdateSingleAchievementCounter(ulong gameAccountId, ulong achId, uint addCounter);
		void CheckQuestCriteria(ulong gameAccountId, int questId, bool isCoop);
		void CheckKillMonsterCriteria(ulong gameAccountId, int actorId, int type, bool isHardcore);
		void CheckLevelCap(ulong gameAccountId);
		void CheckSalvageItemCriteria(ulong gameAccountId, int itemId);
		void CheckLevelAreaCriteria(ulong gameAccountId, int laId);
		void CheckConversationCriteria(ulong gameAccountId, int convId);
		void ParagonLevelUp(ulong gameAccountId);
		void UniqueItemIdentified(ulong gameAccountId, ulong itemId);
		void UpdateClient(ulong gameAccountId, int level, int screen);
		void PlayerJoined(int gameId);
		void PlayerLeft(int gameId);
		void SetGamePublic(int gameId);
		void ToonStateChanged(ulong toonId);
		void PvPSaveProgress(ulong gameAccountId, int kills, int wins, int gold);
	}

	public interface IGameServerBackend
	{
		void CreateGame(int gameId, int level, int act, int difficulty, int questId, int questStepId, bool isHardcore, int gameMode, bool isSeasoned, int perftestId = 0);
	}
}
