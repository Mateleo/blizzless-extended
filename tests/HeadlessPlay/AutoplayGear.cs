using System.Reflection;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

internal static class AutoplayGear
{
    static readonly EquipmentSlotId[] Slots =
    {
        EquipmentSlotId.Main_Hand, EquipmentSlotId.Helm, EquipmentSlotId.Chest, EquipmentSlotId.Hands, EquipmentSlotId.Belt,
        EquipmentSlotId.Feet, EquipmentSlotId.Shoulders, EquipmentSlotId.Legs, EquipmentSlotId.Bracers,
        EquipmentSlotId.Ring_right, EquipmentSlotId.Ring_left, EquipmentSlotId.Neck,
    };

    static readonly MethodInfo ValidRequest = typeof(Inventory).GetMethod("IsValidEquipmentRequest", BindingFlags.NonPublic | BindingFlags.Instance)!;

    public static void Equip(Session s, Bot bot, int level)
    {
        var player = bot.Player;
        for (var n = 0; n < 100 && player.Level < level; n++)
            player.UpdateExp(Math.Max(1, (int)player.Attributes[GameAttributes.Experience_Next_Lo]));
        var inventory = player.Inventory;
        var equipped = new List<string>();
        foreach (var slot in Slots)
        {
            Item item = null;
            for (var n = 0; n < 500 && item == null; n++)
            {
                var candidate = ItemGenerator.GenerateRandomEquip(player, player.Level, 4, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
                if (candidate == null || candidate.Attributes[GameAttributes.Requirement, 67] > player.Level) continue;
                if (slot == EquipmentSlotId.Main_Hand && (!Item.IsWeapon(candidate.ItemType) || Item.Is2H(candidate.ItemType))) continue;
                if (inventory.CheckItemSlots(candidate, (int)slot) && (bool)ValidRequest.Invoke(inventory, new object[] { candidate, (int)slot })!)
                    item = candidate;
            }
            if (item == null) { Log.Info($"   {bot.Name}: no item found for {slot}"); continue; }
            inventory.PickUp(item);
            if (!s.WaitUntil(() => item.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5))) continue;
            item.TryGetDynamicID(player, out var id);
            bot.Client.Send(new InventoryRequestMoveMessage
            {
                Id = (int)Opcodes.InventoryRequestMoveMessage,
                ItemID = id,
                Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 },
            });
            if (s.WaitUntil(() => inventory.GetEquippedItems().Contains(item), TimeSpan.FromSeconds(5)))
                equipped.Add($"{slot}={item.ItemDefinition.Name}");
            else
                Log.Info($"   {bot.Name}: {item.ItemDefinition.Name} did not go on {slot}");
        }
        Log.Info($"{bot.Name} geared at level {player.Level}: {string.Join(", ", equipped)}");
    }
}
