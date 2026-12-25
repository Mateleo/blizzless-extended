using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

static class EtherealAndSeasonChecks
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
        check("Item name hashes do not depend on the server's language", () =>
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
                var hash = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("P74_Consumable_Sanctify_Legendary_Item");
                if (hash != -1884571029) throw new Exception($"Expected -1884571029, got {hash}");
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        });

        check("EtherealPassiveWrappers maps all 130 unique class passive wrapper SNOs", () =>
        {
            if (EtherealPassiveWrappers.Map.Count != 130)
                throw new Exception($"Expected 130 wrappers, got {EtherealPassiveWrappers.Map.Count}");
            if (EtherealPassiveWrappers.Map.Values.Distinct().Count() != 130)
                throw new Exception("Duplicate target passive SNO detected in EtherealPassiveWrappers");
            if (EtherealPassiveWrappers.Map.Values.Any(v => v <= 0))
                throw new Exception("Non-positive target passive SNO detected in EtherealPassiveWrappers");
            if (EtherealPassiveWrappers.Map[401425] != 404168 || EtherealPassiveWrappers.Map[401422] != 404245)
                throw new Exception("Harmony and Relentless Assault must use the 2.8.0 passives");
            if (!EtherealPassiveWrappers.TryResolve(401378, out var thrill) || thrill != 211225)
                throw new Exception($"Expected Thrill of the Hunt wrapper 401378 -> 211225, got {thrill}");
        });

        check("Harmony shares 40% of each single resistance with every element", () =>
        {
            var got = Player.HarmonyResistances(new[] { 100f, 50f, 0f });
            if (Math.Abs(got[0] - 120f) > 0.01f || Math.Abs(got[1] - 90f) > 0.01f || Math.Abs(got[2] - 60f) > 0.01f)
                throw new Exception($"Expected 120/90/60, got {string.Join("/", got)}");
        });

        check("Season themes map to the rules the server has", () =>
        {
            if (!SeasonThemes.TryBuildSeasonEventMap(24, out var ethereals) || !ethereals.EtherealItems)
                throw new Exception("Season 24 lost its Ethereals");
            if (!SeasonThemes.TryBuildSeasonEventMap(22, out var cube) || !cube.FourthKanaisCubeSlot)
                throw new Exception("Season 22 lost its fourth Cube slot");
            if (!SeasonThemes.TryBuildSeasonEventMap(14, out var none) || none.AnyActive)
                throw new Exception("Season 14 should be known and change nothing");
            if (SeasonThemes.TryBuildSeasonEventMap(23, out _)) throw new Exception("Season 23 has no mapping");
        });

        check("Damage_Weapon_Percent_All scales both physical and elemental weapon totals", () =>
        {
            var map = new GameAttributeMap(null);
            map[GameAttributes.Damage_Weapon_Min, 0] = 100f;
            map[GameAttributes.Damage_Weapon_Delta, 0] = 50f;
            map[GameAttributes.Damage_Weapon_Bonus_Min_X1, 0] = 300f;
            map[GameAttributes.Damage_Weapon_Min, 3] = 200f;
            map[GameAttributes.Damage_Weapon_Delta, 3] = 100f;
            map[GameAttributes.Damage_Weapon_Percent_All] = 1.0f;

            if (Math.Abs(map[GameAttributes.Damage_Weapon_Min_Total, 0] - 800f) > 0.01f)
                throw new Exception($"Phys MinTotal expected 800, got {map[GameAttributes.Damage_Weapon_Min_Total, 0]}");
            if (Math.Abs(map[GameAttributes.Damage_Weapon_Delta_Total, 0] - 100f) > 0.01f)
                throw new Exception($"Phys DeltaTotal expected 100, got {map[GameAttributes.Damage_Weapon_Delta_Total, 0]}");
            if (Math.Abs(map[GameAttributes.Damage_Weapon_Min_Total, 3] - 400f) > 0.01f)
                throw new Exception($"Lightning MinTotal expected 400, got {map[GameAttributes.Damage_Weapon_Min_Total, 3]}");
            if (Math.Abs(map[GameAttributes.Damage_Weapon_Delta_Total, 3] - 200f) > 0.01f)
                throw new Exception($"Lightning DeltaTotal expected 200, got {map[GameAttributes.Damage_Weapon_Delta_Total, 3]}");
        });

        check("SkillSet.HasPassive recognizes ItemPassiveSkills granted by Ethereals and Hellfire Amulets", () =>
        {
            var skills = Empty<SkillSet>();
            Set(skills, "<PassiveSkills>k__BackingField", new[] { -1, -1, -1, -1 });
            if (skills.HasPassive(211225))
                throw new Exception("Unset passive reported active");
            skills.ItemPassiveSkills.Add(211225);
            if (!skills.HasPassive(211225))
                throw new Exception("ItemPassiveSkills entry was not recognized by HasPassive");
            skills.ItemPassiveSkills.Clear();
            if (skills.HasPassive(211225))
                throw new Exception("Cleared ItemPassiveSkills entry remained active");
        });

        check("HitPayload applies Damage_Percent_Bonus_<Class> as an independent multiplier", () =>
        {
            var f = EtchedSigilChecks.Fixture(0);
            var toon = Empty<Toon>();
            Set(toon, "_toonClass", ToonClass.DemonHunter);
            f.Player.Attributes[GameAttributes.Level] = 70;
            f.Player.Attributes[GameAttributes.Damage_Percent_Bonus_Demonhunter] = 1.0f;
            Set(f.Player, "<Toon>k__BackingField", toon);
            Set(f.Player, "<LegacyOfDreamsDamage>k__BackingField", 1f);

            var target = Empty<EffectActor>();
            target.World = f.Player.World;
            target.Position = new Vector3D(10, 0, 0);
            Set(target, "<Visible>k__BackingField", true);
            Set(target, "<Attributes>k__BackingField", new GameAttributeMap(target));

            var context = new PowerContext { User = f.Player, World = target.World, PowerSNO = Skills.DemonHunter.HatredGenerators.HungeringArrow };
            var attack = new AttackPayload(context);
            attack.AddDamage(100f, 0f, DamageType.Physical);
            var hit = new HitPayload(attack, false, target);
            if (Math.Abs(hit.TotalDamage - 200f) > 0.01f)
                throw new Exception($"Expected +100% class bonus to deal 200 damage, got {hit.TotalDamage}");
        });
    }
}
