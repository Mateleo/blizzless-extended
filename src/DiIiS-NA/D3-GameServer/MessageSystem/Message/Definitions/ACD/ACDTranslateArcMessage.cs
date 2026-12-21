using DiIiS_NA.GameServer.Core.Types.Math;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD
{
    [Message(Opcodes.ACDTranslateArcMessage)]
    public class ACDTranslateArcMessage : GameMessage
    {
        public int ActorId;
        public Vector3D Start;
        public Vector3D Velocity;
        public int Field3;
        public int FlyingAnimationTagID;
        public int LandingAnimationTagID;
        public float Gravity;
        public int  PowerSNO;
        public float Bounce;
        public float DestinationZ;

        public ACDTranslateArcMessage() : base(Opcodes.ACDTranslateArcMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            ActorId = buffer.ReadInt(32);
            Start = new Vector3D();
            Start.Parse(buffer);
            Velocity = new Vector3D();
            Velocity.Parse(buffer);
            Field3 = buffer.ReadInt(26);
            FlyingAnimationTagID = buffer.ReadInt(21) + (-1);
            LandingAnimationTagID = buffer.ReadInt(21) + (-1);
            Gravity = buffer.ReadFloat32();
            PowerSNO = buffer.ReadInt(32);
            Bounce = buffer.ReadFloat32();
            DestinationZ = buffer.ReadFloat32();
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, ActorId);
            Start.Encode(buffer);
            Velocity.Encode(buffer);
            buffer.WriteInt(26, Field3);
            buffer.WriteInt(21, FlyingAnimationTagID - (-1));
            buffer.WriteInt(21, LandingAnimationTagID - (-1));
            buffer.WriteFloat32(Gravity);
            buffer.WriteInt(32, PowerSNO);
            buffer.WriteFloat32(Bounce);
            buffer.WriteFloat32(DestinationZ);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("ACDTranslateArcMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("ActorId: 0x" + ActorId.ToString("X8"));
            Start.AsText(b, pad);
            Velocity.AsText(b, pad);
            b.Append(' ', pad); b.AppendLine("Field3: 0x" + Field3.ToString("X8") + " (" + Field3 + ")");
            b.Append(' ', pad); b.AppendLine("FlyingAnimationTagID: 0x" + FlyingAnimationTagID.ToString("X8") + " (" + FlyingAnimationTagID + ")");
            b.Append(' ', pad); b.AppendLine("LandingAnimationTagID: 0x" + LandingAnimationTagID.ToString("X8") + " (" + LandingAnimationTagID + ")");
            b.Append(' ', pad); b.AppendLine("Gravity: " + Gravity.ToString("G"));
            b.Append(' ', pad); b.AppendLine("PowerSNO: 0x" + PowerSNO.ToString("X8"));
            b.Append(' ', pad); b.AppendLine("Bounce: " + Bounce.ToString("G"));
            b.Append(' ', pad); b.AppendLine("DestinationZ: " + DestinationZ.ToString("G"));
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
