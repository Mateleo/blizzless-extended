using System.Text;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc
{
    [Message(Opcodes.ActivateNodeMessage, Consumers.Player)]
    public class ActivateNodeMessage : GameMessage
    {
        public int Node;
        public int ItemID;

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
