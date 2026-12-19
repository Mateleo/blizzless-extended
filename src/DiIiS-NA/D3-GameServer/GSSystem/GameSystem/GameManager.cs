using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NHibernate.Util;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public static class GameManager
	{
		private static readonly Logger Logger = LogManager.CreateLogger();
		public static readonly ConcurrentDictionary<int, Game> Games = new();

		public static Game CreateGame(int gameId, int initialLevel)
		{
			if (Games.TryGetValue(gameId, out var createdGame))
				return createdGame;

			var game = new Game(gameId, initialLevel);
			Games.TryAdd(gameId, game);
			return game;
		}

		public static Game GetGameById(int gameId)
		{
			return !Games.TryGetValue(gameId, out var game) ? null : game;
		}

		public static int GetIdByGame(Game game)
		{
			foreach (var pair in Games)
				if (pair.Value == game)
					return pair.Key;
			return -1;
		}

		public static void RemovePlayerFromGame(GameClient gameClient)
		{
            try
            {
                if (gameClient == null)
                {
                    Logger.Error("RemovePlayerFromGame() gameClient is null!");
                    return;
                }

                // A connection can close before JoinBNetGameMessage (a port probe, a client that gave
                // up, or a join refused for an unknown game id); there is nothing to remove then.
                if (gameClient.Game == null || gameClient.Player == null)
                {
                    Logger.Trace("RemovePlayerFromGame() connection never joined a game; dropping it quietly.");
                    return;
                }

                var game = gameClient.Game;
                var playerIndex = gameClient.Player.PlayerIndex;
                gameClient.Player.Trade?.Cancel(gameClient.Player); // the partner's window closes too

                // The leaving client is waiting for this message to finish its own leave, so it goes
                // out even when the player was already removed from the game or the game session is
                // already gone: a retried logout must still be answered (#115).
                gameClient.SendMessage(new QuitGameMessage() { Reason = QuitGameMessage.LeftGame }); // a normal leave, not a removal (#118)

                // A leave runs twice (Leave Game, then the socket closing). Only the first one may tell the
                // others: a second PlayerLeaveGameMessage for a freed slot shows "[Unknown] has left the game".
                var stillInGame = Games.ContainsKey(game.GameId) && game.Players.ContainsKey(gameClient);
                if (stillInGame)
                {
                    game.Votes.PlayerLeft(gameClient.Player); // while the clients still know the name
                    game.SetDungeon.PlayerLeft(gameClient.Player);
                    game.Modes.PlayerLeft(gameClient.Player);
                }
                foreach (var player in stillInGame ? game.Players.Keys : Enumerable.Empty<GameClient>())
                {
                    if (player == gameClient) continue;
                    player.SendMessage(
                        new PlayerIndexMessage(Opcodes.PlayerLeaveGameMessage) //PlayerLeaveGameMessage
                        {
                            PlayerIndex = playerIndex,
                        });
                }

                if (game != null)
                {
                    var gameId = game.GameId;
                    lock (game.UpdateLock)
                    {
                        if (!Games.ContainsKey(gameId) || !game.Working)
                        {
                            Logger.Trace("RemovePlayerFromGame() game {0} is already closed; the logout was still answered.", gameId);
                            return;
                        }

                        if (!game.Players.ContainsKey(gameClient))
                        {
                            Logger.Trace("RemovePlayerFromGame() player ({0}) already left game {1}; the repeated logout was still answered.",
                                gameClient.Player.Toon.Name, gameId);
                            return;
                        }

                        Player p = null;
                        if (!game.Players.TryRemove(gameClient, out p))
                        {
                            Logger.Error("Can't remove player ({0}) from game with id: {1}", gameClient.Player.Toon.Name,
                                gameId);
                            return;
                        }

                        // Party members read this to tell whether they can rejoin the game (#123).
                        gameClient.BnetClient?.Account?.GameAccount?.LeaveGameSession((ulong)gameId);

                        if (p != null)
                        {

                            //TODO: Move this inside player OnLeave event
                            var toon = p.Toon;
                            toon.TimePlayed += (int)(DateTime.UtcNow.ToUnixTime() - toon.LoginTime);
                            toon.ExperienceNext = p.ExperienceNext;

                            ClientSystem.GameServer.GSBackend.PlayerLeft(gameId);

                            if (p.InGameClient != null)
                            {
                                var minions = p.Followers.Keys.ToList();
                                foreach (var minion in minions)
                                    p.DestroyFollowerById(minion);
                                p.World?.Leave(p);
                            }

                            if (gameClient.BnetClient != null)
                            {
                                gameClient.BnetClient.Account.GameAccount.ScreenStatus = D3.PartyMessage.ScreenStatus
                                    .CreateBuilder().SetScreen(1).SetStatus(0).Build();
                                gameClient.BnetClient.Account.GameAccount.NotifyUpdate();

                            }
                            else
                            {
                                try
                                {
                                    ClientSystem.GameServer.GSBackend.UpdateClient(toon.GameAccount.PersistentID,
                                        toon.Level, 1);
                                }
                                catch
                                {
                                    Logger.Warn("Exception on RemovePlayerFromGame()");
                                }
                            }
                        }

                        // The party shrank: monsters scale back down and keep their injuries.
                        game.UpdatePartyScaling();
                    }
                }
                else
                {
                    Logger.Error("RemovePlayerFromGame() gameClient.Game is null!");
                }
            }
            catch (Exception ex)
            {
                Logger.ErrorException(ex, nameof(RemovePlayerFromGame));
            }
		}
	}
}
