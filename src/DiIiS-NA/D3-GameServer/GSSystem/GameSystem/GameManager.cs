using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.LoginServer.Toons;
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

		// A lost connection can stay open for minutes. The hero leaves it before joining again, so
		// what it earned there is saved first and nothing of it is written over the new game later.
		// The socket goes first: a send to a dead link blocks for seconds.
		public static void DropOtherConnections(Toon toon, GameClient joining)
		{
			foreach (var game in Games.Values)
			foreach (var (client, player) in game.Players)
			{
				if (client == joining || (player.Toon.PersistentID != toon.PersistentID && player.ChallengeEnteredAs != toon.PersistentID)) continue;
				Logger.Info("{0} joins again; closing the earlier connection to game {1}.", toon.Name, game.GameId);
				client.Replaced = true;
				if (client.Connection is ClientSystem.Base.Connection connection) connection.Abort();
				else client.Connection.Disconnect();
				RemovePlayerFromGame(client);
				game.ResumeIfDeserted();
			}
		}

		public static int GetIdByGame(Game game)
		{
			foreach (var pair in Games)
				if (pair.Value == game)
					return pair.Key;
			return -1;
		}

		// The process is ending: every game stops where it is, so nothing is earned after the last save.
		public static void StopForGood()
		{
			foreach (var game in Games.Values)
			{
				if (!System.Threading.Monitor.TryEnter(game.UpdateLock, TimeSpan.FromSeconds(1))) continue;
				foreach (var player in game.Players.Values)
					try { player.SaveCollectedCurrencies(); }
					catch (Exception e) { Logger.WarnException(e, "Last save of a player:"); }
			}
		}

		public static void RemovePlayerFromGame(GameClient gameClient)
		{
			if (gameClient == null)
			{
				Logger.Error("RemovePlayerFromGame() gameClient is null!");
				return;
			}

			if (gameClient.Game == null || gameClient.Player == null)
			{
				Logger.Trace("RemovePlayerFromGame() connection never joined a game; dropping it quietly.");
				return;
			}

			// A join holds this lock until its hero is in the world. Removed halfway, the hero would still be put there.
			// Taken before UpdateLock, as in Enter: never call this while holding UpdateLock.
			lock (gameClient.Game.Players) RemovePlayer(gameClient);
		}

		private static void RemovePlayer(GameClient gameClient)
		{
            try
            {
                var game = gameClient.Game;
                var playerIndex = gameClient.Player.PlayerIndex;
                gameClient.Player.Trade?.Cancel(gameClient.Player);

                // The leaving client is waiting for this message to finish its own leave, so it goes
                // out even when the player was already removed from the game or the game session is
                // already gone: a retried logout must still be answered (#115).
                gameClient.SendMessage(new QuitGameMessage() { Reason = QuitGameMessage.LeftGame });

                var stillInGame = Games.ContainsKey(game.GameId) && game.Players.ContainsKey(gameClient);
                if (stillInGame)
                {
                    game.Votes.PlayerLeft(gameClient.Player);
                    game.SetDungeon.PlayerLeft(gameClient.Player);
                    game.Modes.PlayerLeft(gameClient.Player);
                }
                foreach (var player in stillInGame ? game.Players.Keys : Enumerable.Empty<GameClient>())
                {
                    if (player == gameClient) continue;
                    player.SendMessage(
                        new PlayerIndexMessage(Opcodes.PlayerLeaveGameMessage)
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
                        if (p != null)
                            game.ReleaseActivePlayerIndex(p.PlayerIndex);

                        if (!gameClient.Replaced) gameClient.BnetClient?.Account?.GameAccount?.LeaveGameSession((ulong)gameId);

                        if (p != null)
                        {

                            var toon = p.Toon;
                            p.SaveCollectedCurrencies();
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

                            if (gameClient.Replaced)
                                Logger.Trace("{0} stays in a game for battle.net.", toon.Name);
                            else if (gameClient.BnetClient != null)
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
            finally
            {
                gameClient?.Player?.Toon?.GameAccount?.ReleaseRow(gameClient);
            }
		}
	}
}
