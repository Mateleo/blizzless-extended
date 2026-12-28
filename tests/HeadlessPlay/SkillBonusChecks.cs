using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class SkillBonusChecks
{
    static readonly GameAttributeF[] Bonuses =
    [
        GameAttributes.Power_Damage_Percent_Bonus, GameAttributes.Power_Crit_Percent_Bonus,
        GameAttributes.Power_Resource_Reduction, GameAttributes.Power_Cooldown_Reduction, GameAttributes.Power_Duration_Increase
    ];

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var cls in new[] { ToonClass.Barbarian, ToonClass.Crusader, ToonClass.DemonHunter, ToonClass.Monk, ToonClass.Necromancer, ToonClass.WitchDoctor, ToonClass.Wizard })
        {
            using var s = new Session(o, [HostSetup.EnsureToon(o, 0, cls.ToString())]);
            s.JoinAll(TimeSpan.FromSeconds(90));
            lock (s.Game.UpdateLock) ok &= Check(s.Bot0.Player, cls);
        }
        return ok;
    }

    static bool Check(Player player, ToonClass cls)
    {
        var kit = (SkillKit)MPQStorage.Data.Assets[SNOGroup.SkillKit][player.Attributes[GameAttributes.SkillKit]].Data;
        var skills = kit.ActiveSkillEntries.Select(e => e.SNOPower).ToList();
        var ring = Equip(player, "Unique_Ring_001_x1", EquipmentSlotId.Ring_left);
        player.RefreshAttributes();
        var before = Read(player, skills);
        Add(ring, skills, 0.12f);
        player.RefreshAttributes();
        player.RefreshAttributes(); // a bonus must not pile up
        var missing = Off(Read(player, skills), before, skills, 0.12f);
        Add(ring, skills, -0.12f);
        player.RefreshAttributes();
        var stuck = Off(Read(player, skills), before, skills, 0f);
        return Scenarios.Expect(missing == "", $"{cls}: item bonuses reach all {skills.Count} skills (missing: {missing})")
             & Scenarios.Expect(stuck == "", $"{cls}: they leave with the item (stuck: {stuck})");
    }

    static void Add(Item item, List<int> skills, float value)
    {
        foreach (var skill in skills)
            foreach (var bonus in Bonuses) item.Attributes[bonus, skill] += value;
    }

    static float[][] Read(Player player, List<int> skills) =>
        skills.Select(skill => Bonuses.Select(bonus => player.Attributes[bonus, skill]).ToArray()).ToArray();

    static string Off(float[][] now, float[][] before, List<int> skills, float change) => string.Join(", ", skills
        .Where((_, i) => now[i].Where((value, b) => Math.Abs(value - before[i][b] - change) > 1e-4f).Any())
        .Select(skill => MPQStorage.Data.Assets[SNOGroup.Power][skill].Name));

    static Item Equip(Player player, string name, EquipmentSlotId slot)
    {
        var worn = player.Inventory.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == (int)slot);
        if (worn != null) player.Inventory.DestroyInventoryItem(worn);
        var item = ItemGenerator.Cook(player, name, 1);
        player.Inventory.EquipItem(item, (int)slot, false);
        return item;
    }
}
