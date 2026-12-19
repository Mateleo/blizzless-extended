using System.Text;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc
{
    /// <summary>
    /// Altar of Rites (client "UIDarkAlchemy_PayCost_Click", opcode 556): pays for a seal or potion power. See
    /// <see cref="GSSystem.PlayerSystem.AltarOfRites"/>.
    /// </summary>
    [Message(Opcodes.ActivateNodeMessage, Consumers.Player)]
    public class ActivateNodeMessage : GameMessage
    {
        public int Node; // 0-25 a seal, 26-28 a potion power, 29 the last power
        public int ItemID; // the item to sacrifice (its dynamic id), -1 when the offering has none to pick

        public ActivateNodeMessage() : base(Opcodes.ActivateNodeMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            Node = buffer.ReadInt(32);
            ItemID = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, Node);
            buffer.WriteInt(32, ItemID);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("ActivateNodeMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("Node: " + Node);
            b.Append(' ', pad); b.AppendLine("ItemID: 0x" + ItemID.ToString("X8"));
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
