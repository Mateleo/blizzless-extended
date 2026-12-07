using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using System.Text;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection
{
    [Message(Opcodes.LogoutComplete)]
    public class LogoutComplete : GameMessage, ISelfHandler
    {
        public void Handle(GameClient client)
        {
            // The client only finishes Leave Game after the QuitGameMessage that RemovePlayerFromGame
            // sends, so answer every LogoutComplete, not just the first one. A retried leave arrives
            // after the player, and usually the whole game session, is already gone; it used to be
            // dropped here and by the removal itself, leaving the client to wait until its own
            // "Timeout_LeaveGame force leaving now." (#115).
            client.IsLoggingOut = false;
            GameManager.RemovePlayerFromGame(client);
        }

        public override void Parse(GameBitBuffer buffer)
        {

        }

        public override void Encode(GameBitBuffer buffer)
        {

        }

        public override void AsText(StringBuilder b, int pad)
        {

        }
    }
}
