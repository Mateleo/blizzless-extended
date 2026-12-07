using DiIiS_NA.GameServer.ClientSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection
{
    [Message(new[] { Opcodes.LogoutContextMessage, Opcodes.LogoutCancel })]
    public class LogoutContextMessage : GameMessage, ISelfHandler
    {
        public bool Field0;

        public void Handle(GameClient client)
        {
            // Opcode 27 starts the leave-game countdown, opcode 30 (LogoutCancel) cancels it. This used
            // to toggle a single flag for both, so every second start request was read as a cancel and
            // went unanswered: the client's retried "Esc -> Leave Game" never got its countdown (#115).
            if (Id == (int)Opcodes.LogoutCancel)
            {
                client.IsLoggingOut = false;
                return;
            }

            client.IsLoggingOut = true;
            client.SendMessage(new LogoutTickTimeMessage()
            {
                Field0 = false, // true - logout with party?
                Ticks = 100, // delay 1, make this equal to 0 for instant logout
                Field2 = 0, // delay 2
            });
        }

        public override void Parse(GameBitBuffer buffer)
        {
            Field0 = buffer.ReadBool();
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteBool(Field0);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("LogoutContextMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("Field0: " + (Field0 ? "true" : "false"));
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
