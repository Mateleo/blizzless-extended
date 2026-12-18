using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan
{
    [Message(Opcodes.EnchantAffixChooseMessage)]
    public class EnchantAffixChooseMessage : GameMessage
    {
        public int Field0;
        public EnchantAffixChoice[] EnchantAffixChoices;
        public int EnchantAffixChoicesCount;

        public EnchantAffixChooseMessage() : base(Opcodes.EnchantAffixChooseMessage) { }

        public override void Parse(GameBitBuffer buffer)
        {
            Field0 = buffer.ReadInt(32);
            EnchantAffixChoices = new EnchantAffixChoice[6];
            for (int i = 0; i < EnchantAffixChoices.Length; i++)
            {
                EnchantAffixChoices[i] = new EnchantAffixChoice();
                EnchantAffixChoices[i].Parse(buffer);
            }
            EnchantAffixChoicesCount = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, Field0);
            for (int i = 0; i < EnchantAffixChoices.Length; i++)
                EnchantAffixChoices[i].Encode(buffer);
            buffer.WriteInt(32, EnchantAffixChoicesCount);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("EnchantAffixChooseMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("Field0: 0x" + Field0.ToString("X8"));
            if (EnchantAffixChoices != null)
                foreach (var choice in EnchantAffixChoices.Take(Math.Max(0, Math.Min(EnchantAffixChoicesCount, EnchantAffixChoices.Length))))
                    choice?.AsText(b, pad);
            b.Append(' ', pad); b.AppendLine("EnchantAffixChoicesCount: " + EnchantAffixChoicesCount);
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
