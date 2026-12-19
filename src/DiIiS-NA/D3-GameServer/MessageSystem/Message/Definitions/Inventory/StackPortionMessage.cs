using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory
{
    // InventoryDropStackPortion (99) has the same layout in the 2.8.0 client: the item's ANN at +8, the amount (int64)
    // at +0x10 of a 24-byte message (send site 0x1404a632d).
    [Message(new[] { Opcodes.StackPortionMessage, Opcodes.InventoryDropStackPortion }, Consumers.Inventory)]
    public class StackPortionMessage : GameMessage
    {
        public uint ItemID; // Item's DynamicID
        public long Amount;

        public override void Parse(GameBitBuffer buffer)
        {
            ItemID = buffer.ReadUInt(32);
            Amount = buffer.ReadInt64(64);
        }

        public override void Encode(GameBitBuffer buffer)
        {
            buffer.WriteUInt(32, ItemID);
            buffer.WriteInt64(64, Amount);
        }

        public override void AsText(StringBuilder b, int pad)
        {
            b.Append(' ', pad);
            b.AppendLine("StackPortionMessage:");
            b.Append(' ', pad++);
            b.AppendLine("{");
            b.Append(' ', pad); b.AppendLine("ItemID: 0x" + ItemID.ToString("X8") + " (" + ItemID + ")");
            b.Append(' ', pad); b.AppendLine("Amount: 0x" + Amount.ToString("X16") + " (" + Amount + ")");
            b.Append(' ', --pad);
            b.AppendLine("}");
        }


    }
}
