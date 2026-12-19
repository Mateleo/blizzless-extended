using System.Text;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc
{
    /// <summary>Opens the window of a gizmo the player clicked, which they must stay close to: the Altar of Rites (558).</summary>
    [Message(Opcodes.GizmoInteractMessage)]
    public class GizmoInteractMessage : GameMessage
    {
        public uint GizmoID; // its dynamic id
        public int Field1; // the PC client never reads it

        public GizmoInteractMessage() : base(Opcodes.GizmoInteractMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            GizmoID = buffer.ReadUInt(32);
            Field1 = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteUInt(32, GizmoID);
            buffer.WriteInt(32, Field1);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("GizmoInteractMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("GizmoID: 0x" + GizmoID.ToString("X8"));
            b.Append(' ', pad); b.AppendLine("Field1: " + Field1);
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
