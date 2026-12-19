using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Dungeon
{
    /// <summary>A Set Dungeon's window: the totem's own (468) or the invitation to the rest of the party (310).</summary>
    [Message(new[] { Opcodes.SetDungeonJoinMessage, Opcodes.SetDungeonStartMessage })]
    public class SetDungeonJoinMessage : GameMessage
    {
        public int PlayerIndex;
        public int LabelDescription;
        public int LabelTitle;

        public SetDungeonJoinMessage(Opcodes opcode = Opcodes.SetDungeonJoinMessage) : base(opcode) { }

        public override void Parse(GameBitBuffer buffer)
        {
            PlayerIndex = buffer.ReadInt(32);
            LabelDescription = buffer.ReadInt(32);
            LabelTitle = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, PlayerIndex);
            buffer.WriteInt(32, LabelDescription);
            buffer.WriteInt(32, LabelTitle);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("SetDungeonJoinMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("PlayerIndex: 0x" + PlayerIndex.ToString("X8"));
            b.Append(' ', pad); b.AppendLine("LabelDescription: 0x" + LabelDescription.ToString("X8"));
            b.Append(' ', pad); b.AppendLine("LabelTitle: 0x" + LabelTitle.ToString("X8"));
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
