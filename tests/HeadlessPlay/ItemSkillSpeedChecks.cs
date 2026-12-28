using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class ItemSkillSpeedChecks
{
    const int YangsRecurve = 478485, HuntersWrath = 440743, AltarPower = 488011;

    public static bool Run(Options o)
    {
        using var s = new Session(o, [HostSetup.EnsureToon(o, 0, nameof(ToonClass.DemonHunter))]);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            var bow = Equip(player, "Unique_Bow_001_x1", EquipmentSlotId.Main_Hand);
            player.Attributes[GameAttributes.Item_Power_Passive, AltarPower] = 1;
            player.RefreshAttributes();
            var plain = Multishot(player);
            bow.Attributes[GameAttributes.Item_Power_Passive, YangsRecurve] = 1.91f;
            player.RefreshAttributes();
            var equipped = Multishot(player);
            bow.Attributes[GameAttributes.Item_Power_Passive, YangsRecurve] = 0f;
            player.RefreshAttributes();
            var removed = Multishot(player);
            player.CubedPowerValues[YangsRecurve] = 2f;
            player.RefreshAttributes();
            var cubed = Multishot(player);
            player.CubedPowerValues.Remove(YangsRecurve);
            player.RefreshAttributes();
            var interval = new EvasiveFire().GetCastIntervalTicks(player);
            bow.Attributes[GameAttributes.Item_Power_Passive, HuntersWrath] = 1.8f;
            player.RefreshAttributes();
            var faster = new EvasiveFire().GetCastIntervalTicks(player);
            var client = 60.0 / Speed(new EvasiveFire(), player, Skills.DemonHunter.HatredGenerators.EvasiveFire);
            return Scenarios.Expect(Math.Abs(equipped / plain - 1.5f) < 1e-3f, $"an equipped Yang's Recurve speeds Multishot up by half ({plain:0.###} to {equipped:0.###})")
                 & Scenarios.Expect(Math.Abs(removed - plain) < 1e-3f, $"the speed leaves with the item ({removed:0.###})")
                 & Scenarios.Expect(Math.Abs(cubed / plain - 1.5f) < 1e-3f, $"a cubed one does the same ({cubed:0.###})")
                 & Scenarios.Expect(faster < interval - 1 && Math.Abs(faster - client) < 0.01,
                     $"Hunter's Wrath lets Evasive Fire through at its new speed ({interval:0.#} to {faster:0.#} ticks, the skill's own {client:0.#})")
                 & Scenarios.Expect(player.Attributes[GameAttributes.Item_Power_Passive, AltarPower] == 1, "powers from elsewhere stay");
        }
    }

    static float Multishot(Player player) => Speed(new Multishot(), player, Skills.DemonHunter.HatredSpenders.Multishot);

    static float Speed(DiIiS_NA.GameServer.GSSystem.PowerSystem.Skill skill, Player player, int power)
    {
        skill.User = player;
        skill.World = player.World;
        skill.PowerSNO = power;
        return skill.GetActionSpeed();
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
