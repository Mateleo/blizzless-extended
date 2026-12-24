using System.Collections.Concurrent;
using DiIiS_NA.Core.Backend;

namespace HeadlessPlay;

public sealed class FakeBattleBackend : IBattleBackend
{
    public readonly ConcurrentQueue<string> Received = new();
    public volatile string GameServerIpPort;
    public IGameServerBackend GameServerBackend { get; set; }

    public void RegisterGameServer(string ip, int port)
    {
        var key = $"{ip}:{port}";
        GameServerIpPort = key;
        Received.Enqueue($"rngsr|{ip}/{port}");
    }

    public void RegisterPvPGameServer(string ip, int port) => Received.Enqueue($"rnpvpgsr|{ip}/{port}");
    public void GrantAchievement(ulong gameAccountId, ulong achievementId) => Received.Enqueue($"grachi|{gameAccountId}/{achievementId}");
    public void GrantAchievements(ulong gameAccountId, IReadOnlyCollection<ulong> achievementIds) => Received.Enqueue($"grachis|{gameAccountId}/{string.Join(",", achievementIds)}");
    public void GrantCriteria(ulong gameAccountId, ulong criteriaId) => Received.Enqueue($"gcrit|{gameAccountId}/{criteriaId}");
    public void UpdateQuantity(ulong gameAccountId, ulong achievementId, uint addCounter) => Received.Enqueue($"upequt|{gameAccountId}/{achievementId}/{addCounter}");
    public void UpdateAchievementCounter(ulong gameAccountId, int type, uint addCounter, int comparand, ulong achievement = 0) => Received.Enqueue($"uoacce|{gameAccountId}/{type}/{addCounter}/{comparand}/{achievement}");
    public void UpdateSingleAchievementCounter(ulong gameAccountId, ulong achId, uint addCounter) => Received.Enqueue($"upsnaccr|{gameAccountId}/{achId}/{addCounter}");
    public void CheckQuestCriteria(ulong gameAccountId, int questId, bool isCoop) => Received.Enqueue($"cqc|{gameAccountId}/{questId}/{(isCoop ? "True" : "False")}");
    public void CheckKillMonsterCriteria(ulong gameAccountId, int actorId, int type, bool isHardcore) => Received.Enqueue($"ckmc|{gameAccountId}/{actorId}/{type}/{(isHardcore ? "True" : "False")}");
    public void CheckLevelCap(ulong gameAccountId) => Received.Enqueue($"clc|{gameAccountId}");
    public void CheckSalvageItemCriteria(ulong gameAccountId, int itemId) => Received.Enqueue($"csic|{gameAccountId}/{itemId}");
    public void CheckLevelAreaCriteria(ulong gameAccountId, int laId) => Received.Enqueue($"clac|{gameAccountId}/{laId}");
    public void CheckConversationCriteria(ulong gameAccountId, int convId) => Received.Enqueue($"ccc|{gameAccountId}/{convId}");
    public void ParagonLevelUp(ulong gameAccountId) => Received.Enqueue($"plu|{gameAccountId}");
    public void UniqueItemIdentified(ulong gameAccountId, ulong itemId) => Received.Enqueue($"uii|{gameAccountId}/{itemId}");
    public void UpdateClient(ulong gameAccountId, int level, int screen) => Received.Enqueue($"uc|{gameAccountId}/{level}/{screen}");
    public void PlayerJoined(int gameId) => Received.Enqueue($"gpj|{gameId}");
    public void PlayerLeft(int gameId) => Received.Enqueue($"gpl|{gameId}");
    public void SetGamePublic(int gameId) => Received.Enqueue($"gsp|{gameId}");
    public void ToonStateChanged(ulong toonId) => Received.Enqueue($"tsc|{toonId}");
    public void PvPSaveProgress(ulong gameAccountId, int kills, int wins, int gold) => Received.Enqueue($"pvpsp|{gameAccountId}/{kills}/{wins}/{gold}");

    public void CreateGame(int gameId, int level, int act, int difficulty, int quest, int step, bool hardcore = false, int mode = 0)
    {
        if (GameServerBackend == null || GameServerIpPort == null)
            throw new InvalidOperationException("game server has not registered with the backend");
        GameServerBackend.CreateGame(gameId, level, act, difficulty, quest, step, hardcore, mode, false);
    }
}
