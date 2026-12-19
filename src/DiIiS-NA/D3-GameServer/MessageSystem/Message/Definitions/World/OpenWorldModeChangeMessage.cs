using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World
{
    /// <summary>
    /// An Adventure Mode change (bounties, Nephalem Rift, game reset): offered to a player by the server (488), and sent
    /// back unchanged when they accept it (489). See <see cref="GSSystem.GameSystem.OpenWorldModes"/>.
    /// </summary>
    [Message(new[] { Opcodes.OpenWorldModeChangeMessagePromt, Opcodes.OpenWorldModeChangeMessageRequest }, Consumers.Player)]
    public class OpenWorldModeChangeMessage : GameMessage
    {
        public int Mode;
        public int Act;
        public int Param;

        public OpenWorldModeChangeMessage(Opcodes id) : base(id) { }

        public override void Parse(GameBitBuffer buffer)
        {
            Mode = buffer.ReadInt(32);
            Act = buffer.ReadInt(32);
            Param = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, Mode);
            buffer.WriteInt(32, Act);
            buffer.WriteInt(32, Param);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("OpenWorldModeChangeMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("Mode: 0x" + Mode.ToString("X8") + " (" + Mode + ")");
            b.Append(' ', pad); b.AppendLine("Act: 0x" + Act.ToString("X8") + " (" + Act + ")");
            b.Append(' ', pad); b.AppendLine("Param: 0x" + Param.ToString("X8") + " (" + Param + ")");
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}