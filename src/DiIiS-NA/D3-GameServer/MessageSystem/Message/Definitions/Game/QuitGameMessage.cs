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
        /// Encoded like PlayerIndexMessage (value + 1). The 2.8 client reads -1 as "you
        /// left" (D3Debug "Quit game reason=0") and a player's index as "removed from the game" (reason=1),
        /// which is why only player 0, sent as a raw 0, ever left cleanly (#118).
        /// </summary>
        public int PlayerIndex = -1;

        public QuitGameMessage() : base(Opcodes.QuitGameMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            PlayerIndex = buffer.ReadInt(4) - 1;
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(4, PlayerIndex + 1);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("QuitGameMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("PlayerIndex: 0x" + PlayerIndex.ToString("X8") + " (" + PlayerIndex + ")");
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
