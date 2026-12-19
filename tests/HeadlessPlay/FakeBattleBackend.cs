using System.Collections.Concurrent;
using System.Text;
using WatsonTcp;

namespace HeadlessPlay;

/// <summary>
/// Stands in for BattleBackend (the battle server's side of the game-server link) on a private port.
/// The game server registers with it, and games are created by sending the same "diiiscg" message the
/// battle server sends after matchmaking. Everything the game server reports back is recorded.
/// </summary>
public sealed class FakeBattleBackend
{
    readonly WatsonTcpServer _server;
    public readonly ConcurrentQueue<string> Received = new();
    public volatile string GameServerIpPort;

    public FakeBattleBackend(int port)
    {
        _server = new WatsonTcpServer("127.0.0.1", port, Connected, Disconnected, MessageReceived, false);
    }

    bool Connected(string ipPort) { return true; }
    bool Disconnected(string ipPort) { if (GameServerIpPort == ipPort) GameServerIpPort = null; return true; }

    bool MessageReceived(string ipPort, byte[] data)
    {
        var msg = data is { Length: > 0 } ? Encoding.UTF8.GetString(data) : "";
        Received.Enqueue(msg);
        if (msg.StartsWith("rngsr|")) GameServerIpPort = ipPort;
        return true;
    }

    public void CreateGame(int gameId, int level, int act, int difficulty, int quest, int step, bool hardcore = false, int mode = 0)
    {
        if (GameServerIpPort == null) throw new InvalidOperationException("game server has not registered with the backend");
        _server.Send(GameServerIpPort, Encoding.UTF8.GetBytes($"diiiscg|{gameId}/{level}/{act}/{difficulty}/{quest}/{step}/{(hardcore ? "True" : "False")}/{mode}/False"));
    }
}
