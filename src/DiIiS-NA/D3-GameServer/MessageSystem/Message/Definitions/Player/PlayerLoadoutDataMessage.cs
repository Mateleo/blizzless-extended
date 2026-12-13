using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player
{
    [Message(new[] { Opcodes.PlayerLoadoutDataMessage, Opcodes.PlayerLoadoutDataMessage1 })]
    public class PlayerLoadoutDataMessage : GameMessage
    {
        public int LoadoutIndex;
        public LoadoutItemData[] Equipment = new LoadoutItemData[13];
        public LoadoutPotionData EqippedPotion;
        public LoadoutSkillData[] ActiveSkills = new LoadoutSkillData[6];
        public int[] /* sno */ SnoTraits = new int[4];
        public int[] /* gbid */ GbidLegendaryPowers = new int[4]; // 2.8.0 has 4 (808-byte message)
        public string Name;
        public int TabIcon;

        public PlayerLoadoutDataMessage(Opcodes id) : base(id) { }

        public override void Parse(GameBitBuffer buffer)
        {
            LoadoutIndex = buffer.ReadInt(32);
            for (int i = 0; i < Equipment.Length; i++)
                (Equipment[i] = new LoadoutItemData()).Parse(buffer);
            (EqippedPotion = new LoadoutPotionData()).Parse(buffer);
            for (int i = 0; i < ActiveSkills.Length; i++)
                (ActiveSkills[i] = new LoadoutSkillData()).Parse(buffer);
            for (int i = 0; i < SnoTraits.Length; i++)
                SnoTraits[i] = buffer.ReadInt(32);
            for (int i = 0; i < GbidLegendaryPowers.Length; i++)
                GbidLegendaryPowers[i] = buffer.ReadInt(32);
            Name = buffer.ReadCharArray(53);
            TabIcon = buffer.ReadInt(32);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteInt(32, LoadoutIndex);
            for (int i = 0; i < Equipment.Length; i++)
                Equipment[i].Encode(buffer);
            EqippedPotion.Encode(buffer);
            for (int i = 0; i < ActiveSkills.Length; i++)
                ActiveSkills[i].Encode(buffer);
            for (int i = 0; i < SnoTraits.Length; i++)
                buffer.WriteInt(32, SnoTraits[i]);
            for (int i = 0; i < GbidLegendaryPowers.Length; i++)
                buffer.WriteInt(32, GbidLegendaryPowers[i]);
            buffer.WriteCharArray(53, Name);
            buffer.WriteInt(32, TabIcon);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("PlayerLoadoutDataMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("LoadoutIndex: " + LoadoutIndex + ", Name: \"" + Name + "\", TabIcon: " + TabIcon);
            b.Append(' ', pad); b.AppendLine("Equipment: " + string.Join(", ", Equipment.Select(e => e == null ? "null"
                : "0x" + e.annItem.ToString("X8") + (e.Field1?.Length > 0 ? "[" + string.Join(" ", e.Field1) + "]" : ""))));
            b.Append(' ', pad); b.AppendLine("Potion: " + (EqippedPotion == null ? "null" : "0x" + EqippedPotion.Field0.ToString("X8") + " gbid " + EqippedPotion.Field1));
            b.Append(' ', pad); b.AppendLine("ActiveSkills: " + string.Join(", ", ActiveSkills.Select(s => s == null ? "null" : s.Field0 + "/" + s.Field1)));
            b.Append(' ', pad); b.AppendLine("SnoTraits: " + string.Join(", ", SnoTraits) + ", GbidLegendaryPowers: " + string.Join(", ", GbidLegendaryPowers));
            b.Append(' ', --pad);
            b.AppendLine("}");
        }
    }
}
