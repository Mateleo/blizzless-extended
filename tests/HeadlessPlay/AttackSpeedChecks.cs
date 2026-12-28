using System.Reflection;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class AttackSpeedChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, [HostSetup.EnsureToon(o, 0, nameof(ToonClass.DemonHunter))]);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock) return Gear(player) & Paragon(player);
    }

    static float Speed(Player player)
    {
        player.RefreshAttributes();
        return player.Attributes[GameAttributes.Attacks_Per_Second_Total];
    }

    static bool Gear(Player player)
    {
        var bow = Equip(player, "Unique_Bow_001_x1", EquipmentSlotId.Main_Hand);
        var ring = Equip(player, "Unique_Ring_001_x1", EquipmentSlotId.Ring_left);
        foreach (var item in new[] { bow, ring })
            item.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = item.Attributes[GameAttributes.Attacks_Per_Second_Percent] = 0f;
        var plain = Speed(player);
        bow.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = 0.1f;
        var weapon = Speed(player);
        ring.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = 0.1f;
        var both = Speed(player);
        bow.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = ring.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] = 0f;
        var after = Speed(player);
        player.Inventory.DestroyInventoryItem(bow); // not in the database, so they cannot wear down in the next check
        player.Inventory.DestroyInventoryItem(ring);
        return Scenarios.Expect(Math.Abs(weapon / plain - 1.1f) < 1e-3f, $"10% attack speed on the bow is 10% faster ({plain:0.###} to {weapon:0.###})")
             & Scenarios.Expect(Math.Abs(both / plain - 1.21f) < 1e-3f, $"10% more on a ring multiplies with it ({both / plain:0.###}, expected 1.21)")
             & Scenarios.Expect(Math.Abs(after - plain) < 1e-3f, "the speed leaves with the bonuses");
    }

    static bool Paragon(Player player)
    {
        var points = (ushort[])typeof(Player).GetField("ParagonBonuses", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(player)!;
        int Slot(GameAttributeF attribute) => ItemGenerator.GetParagonBonusTable(ToonClass.DemonHunter)
            .Where(b => b.AttributeSpecifiers[0].AttributeId == attribute.Id).Select(b => b.Category * 4 + b.Index - 1).First();
        var slot = Slot(GameAttributes.Attacks_Per_Second_Percent);
        var critSlot = Slot(GameAttributes.Crit_Damage_Percent);
        var (saved, savedCrit) = (points[slot], points[critSlot]);
        points[slot] = 0;
        var plain = Speed(player);
        points[slot] = 50;
        var once = Speed(player);
        for (var i = 0; i < 5; i++) Speed(player);
        var again = Speed(player);
        points[critSlot] = 50;
        player.Inventory.DecreaseDurability(1f);
        var broken = player.Attributes[GameAttributes.Crit_Damage_Percent];
        player.RefreshAttributes();
        var refreshed = player.Attributes[GameAttributes.Crit_Damage_Percent];
        (points[slot], points[critSlot]) = (saved, savedCrit);
        return Scenarios.Expect(once > plain * 1.01f, $"50 Paragon points in attack speed make the hero faster ({plain:0.###} to {once:0.###})")
             & Scenarios.Expect(Math.Abs(again - once) < 1e-3f, $"and do not pile up when gear changes ({again:0.###})")
             & Scenarios.Expect(refreshed > 0f && Math.Abs(broken - refreshed) < 1e-3f, $"Paragon crit damage stays when an item breaks ({broken:0.###}, expected {refreshed:0.###})");
    }

    static Item Equip(Player player, string name, EquipmentSlotId slot)
    {
        var worn = player.Inventory.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == (int)slot);
        if (worn != null) player.Inventory.DestroyInventoryItem(worn);
        var item = ItemGenerator.Cook(player, name, 1);
        player.Inventory.EquipItem(item, (int)slot, false);
        return item;
    }
}
