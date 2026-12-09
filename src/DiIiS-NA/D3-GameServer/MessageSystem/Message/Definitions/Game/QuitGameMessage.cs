using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game
{
    [Message(Opcodes.QuitGameMessage)]
    public class QuitGameMessage : GameMessage
    {
        /// <summary>
        /// The quit reason, sent as is: the 2.8 client logs it as "Quit game reason=N" (handler FUN_1404a0300).
        /// 0 left the game, 1 "You have been removed from the game", 2 "disconnected ... client-server version
        /// mismatches", 3 unable to join a public game. It is not a player index: sending one (value + 1) told
        /// player 1 its client version was wrong.
        /// </summary>
        public int Reason = LeftGame;

        public const int LeftGame = 0, RemovedFromGame = 1;

        public QuitGameMessage() : base(Opcodes.QuitGameMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            Reason = buffer.ReadInt(4);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(4, Reason);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("QuitGameMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("Reason: " + Reason);
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
