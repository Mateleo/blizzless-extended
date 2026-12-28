using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;

static class QuiverAndResourceChecks
{
    static T Empty<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    static void Set(object target, string field, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var f = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f != null) { f.SetValue(target, value); return; }
        }
        throw new MissingFieldException(target.GetType().FullName, field);
    }

    public static void Run(Action<string, Action> check)
    {
        check("Item.IsHandXbow recognizes RepeatingCrossbow (Ethereal Doomslinger)", () =>
        {
            static ItemTypeTable MakeType(string name)
            {
                var t = new ItemTypeTable();
                Set(t, "<Name>k__BackingField", name);
                return t;
            }
            var rep = MakeType("RepeatingCrossbow");
            var hand = MakeType("HandXbow");
            var sword = MakeType("Sword");
            if (!Item.IsHandXbow(rep)) throw new Exception("RepeatingCrossbow must be recognized as HandXbow");
            if (!Item.IsHandXbow(hand)) throw new Exception("HandXbow must be recognized as HandXbow");
            if (Item.IsHandXbow(sword)) throw new Exception("Sword must not be recognized as HandXbow");
        });

        check("Player saves and restores PrimaryResourceID and SecondaryResourceID across world changes", () =>
        {
            var player = Empty<Player>();
            Set(player, "<Attributes>k__BackingField", new GameAttributeMap(player));
            var toon = Empty<Toon>();
            Set(toon, "_toonClass", ToonClass.DemonHunter);
            var hero = new HeroTable();
            Set(hero, "<PrimaryResource>k__BackingField", HeroTable.Resource.Hatred);
            Set(hero, "<SecondaryResource>k__BackingField", HeroTable.Resource.Discipline);
            Set(toon, "HeroTable", hero);
            Set(player, "<Toon>k__BackingField", toon);

            player.Attributes[GameAttributes.Hitpoints_Max] = 1000f;
            player.Attributes[GameAttributes.Hitpoints_Cur] = 500f;
            player.Attributes[GameAttributes.Resource_Cur, player.PrimaryResourceID] = 85f;
            player.Attributes[GameAttributes.Resource_Cur, player.SecondaryResourceID] = 24f;

            player.SnapshotResourcesForWorldChange();

            // Simulate destination world resetting pools to zero.
            player.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            player.Attributes[GameAttributes.Resource_Cur, player.PrimaryResourceID] = 0f;
            player.Attributes[GameAttributes.Resource_Cur, player.SecondaryResourceID] = 0f;

            player.RestoreResourcesAfterWorldChange();

            if (player.Attributes[GameAttributes.Hitpoints_Cur] != 500f ||
                player.Attributes[GameAttributes.Resource_Cur, player.PrimaryResourceID] != 85f ||
                player.Attributes[GameAttributes.Resource_Cur, player.SecondaryResourceID] != 24f)
                throw new Exception($"Mismatch: hp={player.Attributes[GameAttributes.Hitpoints_Cur]}, pri({player.PrimaryResourceID})={player.Attributes[GameAttributes.Resource_Cur, player.PrimaryResourceID]}, sec({player.SecondaryResourceID})={player.Attributes[GameAttributes.Resource_Cur, player.SecondaryResourceID]}");

            // Also confirm single-resource hero (Arcanum = 1) snapshots PrimaryResourceID (1), not PrimaryResourceID + 1.
            var wiz = Empty<Player>();
            Set(wiz, "<Attributes>k__BackingField", new GameAttributeMap(wiz));
            var wizToon = Empty<Toon>();
            Set(wizToon, "_toonClass", ToonClass.Wizard);
            var wizHero = new HeroTable();
            Set(wizHero, "<PrimaryResource>k__BackingField", HeroTable.Resource.Arcanum);
            Set(wizHero, "<SecondaryResource>k__BackingField", HeroTable.Resource.None);
            Set(wizToon, "HeroTable", wizHero);
            Set(wiz, "<Toon>k__BackingField", wizToon);
            wiz.Attributes[GameAttributes.Hitpoints_Max] = 1000f;
            wiz.Attributes[GameAttributes.Hitpoints_Cur] = 400f;
            wiz.Attributes[GameAttributes.Resource_Cur, wiz.PrimaryResourceID] = 63f;
            wiz.Attributes[GameAttributes.Resource_Cur, wiz.PrimaryResourceID + 1] = 0f;
            wiz.SnapshotResourcesForWorldChange();
            wiz.Attributes[GameAttributes.Resource_Cur, wiz.PrimaryResourceID] = 0f;
            wiz.RestoreResourcesAfterWorldChange();
            if (wiz.Attributes[GameAttributes.Resource_Cur, wiz.PrimaryResourceID] != 63f)
                throw new Exception($"Single-resource hero lost primary pool: got {wiz.Attributes[GameAttributes.Resource_Cur, wiz.PrimaryResourceID]}");
        });
    }
}
