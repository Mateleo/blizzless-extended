using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.LoginServer.Toons;
using System;
using System.Linq;

namespace DiIiS_NA.GameServer.ClientSystem
{
    public class ClientManager : IMessageConsumer
    {
        protected static readonly Logger Logger = LogManager.CreateLogger("C");
        private static readonly ClientManager _instance = new ClientManager();
        public static ClientManager Instance { get { return _instance; } }
        public static int falsecounter = 0;

        public void OnConnect(object sender, Base.ConnectionEventArgs e)
        {
            var gameClient = new GameClient(e.Connection);
            e.Connection.Client = gameClient;
        }

        public void OnDisconnect(object sender, Base.ConnectionEventArgs e)
        {
            GameManager.RemovePlayerFromGame((GameClient)e.Connection.Client);
		}

        public void Consume(GameClient client, GameMessage message)
        {
            if (message is JoinBNetGameMessage gameMessage) OnJoinGame(client, gameMessage);
            else Logger.Warn("ClientManager: no handler for {0} (opcode {1}).", message.GetType().Name, message.Id);
        }

		public void OnJoinGame(GameClient client, JoinBNetGameMessage message)
		{
			var game = GameManager.GetGameById(message.SGameId);
			Toon toon = null;
			if (game != null)
				toon = ToonManager.GetToonByLowId((ulong)message.HeroID, game.GameDbSession);
			bool PVP = false;
			if (PVP)
				toon = new Toon(ToonManager.CreateFakeDBToon(toon.GameAccount.Owner.BattleTag, toon.GameAccount.DBGameAccount), game.GameDbSession);

			if (game == null)
			{
				if (PVP)
				{
					game = GameManager.CreateGame(message.SGameId, 1);
					toon = ToonManager.GetToonByLowId((ulong)message.HeroID, game.GameDbSession);
					game.SetAct(0);
				}
				else
				{
					Logger.Warn("Client provided message.GameId doesnt exists, dropping client...");
					client.Connection.Disconnect();
					return;
				}
			}

			if (!game.BeginJoin())
			{
				Logger.Warn("Game {0} is closing, dropping client...", game.GameId);
				client.Connection.Disconnect();
				return;
			}
			try
			{
				GameManager.DropOtherConnections(toon, client);
				JoinGame(client, message, game, toon);
			}
			finally
			{
				game.EndJoin();
			}
		}

		private static void JoinGame(GameClient client, JoinBNetGameMessage message, Game game, Toon toon)
		{
			lock (game)
			{

				client.Game = game;

				if (
					toon.GameAccount.LoggedInClient != null)
				{
					client.BnetClient = toon.GameAccount.LoggedInClient;
					client.BnetClient.InGameClient = client;
				}

				if (!game.HasFreePlayerSlot())
				{
					Logger.Warn("Game {0} already has {1} players, dropping client...", game.GameId, Game.PlayerSlots);
					var told = client.BnetClient != null;
					if (told)
						LoginServer.GamesSystem.GameFactoryManager.SendGameFull(client.BnetClient, 0);
					// Disconnect() only flags the connection; close the socket so the client is really dropped.
					// Give the "game full" result a head start: if the socket drops first, the client shows a bare
					// "Network Disconnect" dialog before the 31003 message (#6).
					void Drop()
					{
						if (client.Connection is Base.Connection connection) connection.Close();
						else client.Connection.Disconnect();
					}
					if (told) System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(1)).ContinueWith(_ => Drop());
					else Drop();
					return;
				}

				toon.GameAccount.HoldRow(client);
				var enteredAs = toon;
				try
				{
					if (game.IsChallengeRift)
						toon = GSSystem.GameSystem.ChallengeRifts.PrepareHero(toon, game.Challenge);
					lock (game.StartingWorld)
						client.Player = new Player(game.StartingWorld, client, toon);
				}
				catch
				{
					enteredAs.GameAccount.ReleaseRow(client);
					throw;
				}

				if (game.IsChallengeRift)
				{
					client.Player.ChallengeEnteredAs = enteredAs.PersistentID;
					GSSystem.GameSystem.ChallengeRifts.Outfit(client.Player, game.Challenge);
				}

				Logger.Debug("Player {0}[PlayerIndex: {1}, PlayerGroupIndex: {2}] connected.", client.Player.Toon.Name, client.Player.PlayerIndex, client.Player.PlayerGroupIndex);

				client.SendMessage(new VersionsMessage((uint)message.SNOPackHash, (uint)message.ProtocolHash));
				client.SendMessage(new ConnectionEstablishedMessage
				{
					PlayerIndex = client.Player.PlayerIndex,
					AnimSyncedSeed = 0x4BB91A16,
					SNOPackHash = message.SNOPackHash,
				});
				client.SendMessage(new GameSetupMessage
				{
					FirstHeartBeat = game.TickCounter,
				});
				client.SendMessage(new HearthPortalInfoMessage
				{
					snoLevelArea = -1,
					snoUnknown = -1,
					Field1 = -1,
				});
				client.SendMessage(new SavePointInfoMessage
				{
					snoLevelArea = -1,
				});

				client.SendMessage(new ActTransitionMessage
				{
					Act = game.CurrentAct,
					OnJoin = true,
				});

                if (client.Player.PlayerIndex > 0)
                {
                    toon.CurrentDifficulty = game.Difficulty;
                    client.SendMessage(new HandicapMessage(Opcodes.HandicapMessage)
                    {
                        Difficulty = (uint)game.Difficulty
                    });
                }

                toon.LoginTime = DateTimeExtensions.ToUnixTime(DateTime.UtcNow);
				Logger.Debug("Log in time:" + toon.LoginTime.ToString());

				game.Enter(client.Player);

			}
		}

		public static byte[] StringToByteArray(string hex)
        {
            return Enumerable.Range(0, hex.Length)
                             .Where(x => x % 2 == 0)
                             .Select(x => Convert.ToByte(hex.Substring(x, 2), 16))
                             .ToArray();
        }

    }
}
