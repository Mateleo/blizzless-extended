using System.Reflection;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class EndgameChecks
{
    internal static void LevelTo(Player p, int level)
    {
        while (p.Level < level)
        {
            var before = p.Level;
            p.UpdateExp((int)p.ExperienceNext);
            if (p.Level <= before) throw new InvalidOperationException($"level stuck at {before}");
        }
    }

    public static bool Paragon(Options o)
    {
        var prefix = $"para{Guid.NewGuid():N}";
        var heroes = HostSetup.EnsureToons(o, 1, prefix);
        // Another hero on the same account: Paragon is account wide, and its cached level went stale (profile and
        // hero list showed the old Paragon until a restart).
        var sibling = HostSetup.EnsureToon(o, 0, heroes[0].Class == ToonClass.Monk ? "Wizard" : "Monk", prefix);
        var siblingBefore = sibling.ParagonLevel;
        bool ok;
        var expected = Player.ParagonLevelBorders[2] - 123;
        using (var s = new Session(o, heroes, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var p = s.Bot0.Player;
            var client = s.Bot0.Bnet;
            client.Account.DBAccount.UserLevel = Account.UserLevels.User;
            CommandManager.TryParse("!powerful", client);
            ok = Scenarios.Expect(!p.Attributes.FixedMap.Contains(FixedAttribute.Powerful), "User cannot invoke !powerful");
            client.Account.DBAccount.UserLevel = Account.UserLevels.Tester;
            CommandManager.TryParse("!powerful", client);
            CommandManager.TryParse("!levelup 1", client);
            ok &= Scenarios.Expect(p.Attributes.FixedMap.Contains(FixedAttribute.Powerful) && p.Level == 1, "Tester can invoke !powerful but not !levelup");
            var hit = p.Attributes[GameAttributes.Damage_Weapon_Average_Total, 0];
            var dps = p.Attributes[GameAttributes.Damage_Weapon_Max_Total, 0] - p.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0];
            ok &= Scenarios.Expect(float.IsFinite(hit) && hit > 1e9f && float.IsFinite(dps),
                $"!powerful gives a huge finite weapon damage, not NaN (average {hit}, spread {dps})");
            CommandManager.TryParse("!powerful", client);
            client.Account.DBAccount.UserLevel = Account.UserLevels.GM;
            CommandManager.TryParse("!levelup 68", client);
            if (!Scenarios.Expect(p.Level == 69, "GM !levelup 68 takes a new hero to 69")) return false;
            p.UpdateExp((int)p.ExperienceNext + 123);
            ok &= Scenarios.Expect(p.Level == 70 && p.ExperienceNext == Player.ParagonLevelBorders[0] - 123,
                $"XP crossing level 70 carries to Paragon ({p.ExperienceNext} remaining)");
            p.UpdateExp((int)(Player.ParagonLevelBorders[0] + Player.ParagonLevelBorders[1]));
            ok &= Scenarios.Expect(s.WaitUntil(() => s.Bot0.Client.Inbox.OfType<ParagonLevel>().Any(m => m.Level == 2), TimeSpan.FromSeconds(3))
                && p.Attributes[GameAttributes.Paragon_Bonus_Points_Available, 0] == 1
                && p.Attributes[GameAttributes.Paragon_Bonus_Points_Available, 1] == 1
                && p.ParagonLevel == 2 && p.Level == 70 && p.ExperienceNext == expected,
                $"two Paragon levels in one award ({p.ParagonLevel}, {p.ExperienceNext} remaining)");
            var ga = p.Toon.GameAccount;
            var queried = ga.QueryField(bgs.protocol.presence.v1.FieldKey.CreateBuilder()
                .SetProgram((uint)DiIiS_NA.LoginServer.Helpers.FieldKeyHelper.Program.D3).SetGroup(3).SetField(8).Build()).Value.IntValue;
            ok &= Scenarios.Expect(siblingBefore == 0 && sibling.ParagonLevel == 2 && queried == 2,
                $"the account's other hero sees Paragon {sibling.ParagonLevel} and presence group 3 field 8 answers {queried}");
        }
        using var rejoin = new Session(o, heroes, act: 3000);
        rejoin.JoinAll(TimeSpan.FromSeconds(90));
        var hero = rejoin.Bot0.Player;
        ok &= Scenarios.Expect(hero.ParagonLevel == 2 && hero.ExperienceNext == expected,
            $"Paragon after rejoin ({hero.ParagonLevel}, {hero.ExperienceNext} remaining)");
        hero.UpdateExp(3_000_000_000L);
        var gained = expected + Player.ParagonLevelBorders.Skip(3).Take(hero.ParagonLevel - 2).Sum() - hero.ExperienceNext;
        return ok & Scenarios.Expect(gained == 3_000_000_000L && hero.ExperienceNext > 0, $"large XP award {gained} at Paragon {hero.ParagonLevel}");
    }

    public static bool Kadala70(Options o)
    {
        using var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, "Necromancer", $"kad{Guid.NewGuid():N}") }, act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var p = bot.Player;
        AutoplayGear.Equip(s, bot, 70);
        var inv = p.Inventory;
        var ok = Scenarios.Expect(p.Level == 70 && inv.GetEquippedItems().Count() >= 10, "level 70 Necromancer geared");
        var vendor = p.World.Actors.Values.OfType<Kadala>().Single();
        p.SelectedNPC = vendor;
        var grid = (DiIiS_NA.GameServer.Core.InventoryGrid)typeof(Vendor).GetField("_vendorGrid", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vendor)!;
        var stock = grid.Items.Values.Where(i => i.ItemDefinition.Name.StartsWith("PH_")).ToArray();
        ok &= Scenarios.Expect(stock.Length == 17 && stock.Any(i => i.ItemDefinition.Name == "PH_Phylactery"), "17 slots including the phylactery");
        foreach (var ph in stock)
        {
            var cost = ph.ItemDefinition.CostAlt;
            p.Toon.GameAccount.BloodShards = cost;
            var before = inv.GetBackPackItems().ToHashSet();
            bot.Client.Send(new GBIDDataMessage { Id = (int)Opcodes.GambleMessage, Field0 = ph.GBHandle.GBID });
            s.WaitUntil(() => inv.GetBloodShardsAmount() == 0 && inv.GetBackPackItems().Any(i => !before.Contains(i)), TimeSpan.FromSeconds(3));
            var won = inv.GetBackPackItems().SingleOrDefault(i => !before.Contains(i));
            ok &= Scenarios.Expect(cost > 0 && inv.GetBloodShardsAmount() == 0 && won?.DBInventory != null &&
                won.ItemDefinition.ItemLevel == 70 && Inventory.GambleTypes(ph.ItemDefinition.Name).Any(t => ItemGroup.HierarchyToHashList(won.ItemType).Contains(t.Hash)),
                $"{ph.ItemDefinition.Name} for {cost} shards gave {won?.ItemDefinition.Name} level {won?.ItemDefinition.ItemLevel}");
        }

        var eligible = ItemGenerator.LegendaryPool(70, null, ToonClass.Necromancer).Select(d => d.Hash).ToHashSet();
        var drops = Enumerable.Range(0, 100).Select(_ => p.World.SpawnRandomEquip(p, p, 9)).ToList();
        var smart = drops.Count(i => i != null && eligible.Contains(i.ItemDefinition.Hash));
        return ok & Scenarios.Expect(smart >= 70 && drops.All(i => i?.ItemDefinition.ItemLevel == 70 && i.Attributes[GameAttributes.Item_Quality_Level] >= 9),
            $"100 level 70 legendary drops, {smart} in the Necromancer pool");
    }
}
