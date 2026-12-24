using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect
{
    [Message(Opcodes.PlayEffectMessage)]
    public class PlayEffectMessage : GameMessage
    {
        public uint ActorId;
        public Effect Effect;
        public int? OptionalParameter;
        public int? PlayerId;

        public PlayEffectMessage() : base(Opcodes.PlayEffectMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            ActorId = buffer.ReadUInt(32);
            Effect = (Effect)buffer.ReadInt(7) + (-1);
            if (buffer.ReadBool())
            {
                OptionalParameter = buffer.ReadInt(32);
            }
            if (buffer.ReadBool())
            {
                PlayerId = buffer.ReadInt(32);
            }
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteUInt(32, ActorId);
            buffer.WriteInt(7, (int)Effect - (-1));
            buffer.WriteBool(OptionalParameter.HasValue);
            if (OptionalParameter.HasValue)
            {
                buffer.WriteInt(32, OptionalParameter.Value);
            }
            buffer.WriteBool(PlayerId.HasValue);
            if (PlayerId.HasValue)
            {
                buffer.WriteInt(32, PlayerId.Value);
            }
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("PlayEffectMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("ActorID: 0x" + ActorId.ToString("X8") + " (" + ActorId + ")");
            b.Append(' ', pad); b.AppendLine("Effect: 0x" + ((int)Effect).ToString("X8") + " (" + Effect + ")");
            if (OptionalParameter.HasValue)
            {
                b.Append(' ', pad); b.AppendLine("OptionalParameter.Value: 0x" + OptionalParameter.Value.ToString("X8") + " (" + OptionalParameter.Value + ")");
            }
            if (PlayerId.HasValue)
            {
                b.Append(' ', pad); b.AppendLine("PlayerId.Value: 0x" + PlayerId.Value.ToString("X8") + " (" + PlayerId.Value + ")");
            }
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }

    public enum Effect
    {
		Hit = 0,
		Unknown1 = 1,
		Unknown2 = 2,
		Unknown3 = 3,
		UnknownSound = 4,

		GoldPickup = 5,

		LevelUp = 6,

		HealthOrbPickup = 7,

		ArcanePowerGain = 8,

		Holy1 = 9,

		Holy2 = 10,

		Unknown11 = 11,
		Unknown12 = 12,

		Breathing1 = 13,

		Sound = 14,

		Unknown15 = 15,

		Breathing2 = 16,

		PickupFailOverburden1 = 17,

		PickupFailOverburden2 = 18,
		PickupFailOverburden3 = 19,

		PickupFailNotAllowedMore = 20,

		PickupFailIsNotYours = 21,

		Unknown21 = 22,
		Unknown22 = 23,
		StopEliteLook = 24,

		BloodSplash = 25,

		Unknown25 = 26,
		Unknown26 = 27,
		IcyEffect = 28,
		IcyEffect2 = 29,
		IcyEffect3 = 30,
		Unknown30 = 31,
		Unknown31 = 32,

		PlayEffectGroup = 33,

		Unknown33 = 34,
		LoudNoise = 35,
		LoudNoise2 = 36,
		Unknown36 = 37,

		SecondaryRessourceEffect = 38,

		Unknown38 = 39,
		Unknown39 = 40,

		Gore = 41,

		GoreFire = 42,

		GorePoison = 43,

		GoreArcane = 44,

		GoreHoly = 45,

		GoreElectro = 46,

		IceBreak = 47,
		Inferno = 48,
		Darker = 49,
		Red = 50,
		Lila1 = 51,
		Lila2 = 52,
		Burned1 = 53,
		Blue1 = 54,
		Blue2 = 55,
		Burned2 = 56,
		Green = 57,
		Unknown57 = 58,
		Unknown58 = 59,
		Unknown59 = 60,
		Unknown60 = 61,
		Unknown61 = 62,

		ManaPickup = 63,

		Unknown63 = 64,
		Unknown64 = 65,
		Unknown65 = 66,
		Unknown66 = 67,
		Unknown67 = 68,
		Unknown69 = 70,

		Checkpoint = 71,

		ParagonLevelUp = 72,

		Unknown73 = 73,
		Unknown74 = 74
	}
}
