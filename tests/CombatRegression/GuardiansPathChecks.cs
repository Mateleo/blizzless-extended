using System.Reflection;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;
using static EtchedSigilChecks;

static class GuardiansPathChecks
{
    public static void Run(Action<string, Action> check, string gameDataPath)
    {
        DiIiS_NA.Core.Storage.Config.Instance.GameDataPath = Path.GetFullPath(gameDataPath);
        if (!MPQStorage.Initialized || !GameDataFormat.IsInstalledGame)
            throw new InvalidOperationException("This test requires the installed CASC game data.");
        ScriptedAttributeInitializer.ProcessAttributes(GameAttributes.Attributes.Values);

        check("The Guardian's Path distinguishes unarmed, dual weapons, shields and two-handed weapons", () =>
        {
            const int passive = 209812;
            const int spirit = (int)GameBalance.HeroTable.Resource.Spirit;
            var fixture = Fixture(0);
            var player = fixture.Player;
            var toon = Empty<Toon>();
            Set(toon, "_toonClass", ToonClass.Monk);
            var hero = new GameBalance.HeroTable();
            Set(hero, "<PrimaryResource>k__BackingField", GameBalance.HeroTable.Resource.Spirit);
            Set(toon, "HeroTable", hero);
            Set(player, "<Toon>k__BackingField", toon);
            var skills = Empty<SkillSet>();
            Set(skills, "<PassiveSkills>k__BackingField", new[] { passive });
            Set(skills, "<ActiveSkills>k__BackingField", Array.Empty<ActiveSkillSavedData>());
            Set(player, "<SkillSet>k__BackingField", skills);
            player.Attributes[GameAttributes.Level] = 24;
            player.Attributes[GameAttributes.Resource_Max, spirit] = 100f;

            var equipment = typeof(Inventory).GetField("_equipment", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(player.Inventory)!;
            var slots = (uint[])equipment.GetType().GetField("_equipment", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(equipment)!;
            uint AddItem(string typeName, uint id)
            {
                var type = ItemGroup.FromString(typeName)
                    ?? throw new InvalidOperationException($"Missing item type {typeName} in the installed game.");
                var definition = ItemGenerator.Items.Values.First(item => item.ItemTypesGBID == type.Hash);
                var item = Empty<Item>();
                Set(item, "<GBHandle>k__BackingField", new GBHandle { GBID = definition.Hash });
                fixture.Items[id] = item;
                return id;
            }

            var sword = AddItem("Sword", 2);
            var offhandSword = AddItem("Sword", 3);
            var shield = AddItem("Shield", 4);
            var twoHander = AddItem("CombatStaff", 5);

            void Expect(string loadout, uint mainHand, uint offHand, float dodge, float generatedSpirit)
            {
                slots[4] = mainHand;
                slots[3] = offHand;
                player.Attributes[GameAttributes.Dodge_Chance_Bonus] = 0f;
                player.Attributes[GameAttributes.Resource_Cur, spirit] = 0f;
                player.SetAttributesByPassives();
                player.GeneratePrimaryResource(20f);
                var actualDodge = player.Attributes[GameAttributes.Dodge_Chance_Bonus];
                var actualSpirit = player.Attributes[GameAttributes.Resource_Cur, spirit];
                if (Math.Abs(actualDodge - dodge) > 0.001f || Math.Abs(actualSpirit - generatedSpirit) > 0.001f)
                    throw new InvalidOperationException($"{loadout}: got {actualDodge:P} dodge and {actualSpirit} Spirit; expected {dodge:P} and {generatedSpirit}.");
            }

            Expect("unarmed", 0, 0, 0f, 20f);
            Expect("two-handed weapon", twoHander, 0, 0f, 23f);
            Expect("one-handed weapon and shield", sword, shield, 0f, 20f);
            Expect("dual weapons", sword, offhandSword, 0.35f, 20f);
            Expect("single weapon", sword, 0, 0f, 20f);
            skills.PassiveSkills[0] = -1;
            Expect("two-handed weapon with passive removed", twoHander, 0, 0f, 20f);
        });
    }
}
