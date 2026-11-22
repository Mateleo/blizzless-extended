using System.Reflection;
using System.Collections.Concurrent;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using static EtchedSigilChecks;

static class MonsterHealthChecks
{
    public static void Run(Action<string, Action> check, string gameDataPath)
    {
        DiIiS_NA.Core.Storage.Config.Instance.GameDataPath = Path.GetFullPath(gameDataPath);
        if (!MPQStorage.Initialized || !GameDataFormat.IsInstalledGame)
            throw new InvalidOperationException("Run --monster-health from the published server with its installed CASC data.");
        ScriptedAttributeInitializer.ProcessAttributes(GameAttributes.Attributes.Values);

        check("Installed Normal difficulty gives ordinary monsters more than one HP", () =>
        {
            var (fixture, monster) = Create();
            fixture.Game.SetDifficulty(0);
            monster.UpdateStats();
            var normalHealth = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
            if (normalHealth <= 1f)
                throw new InvalidOperationException($"A level 2 monster spawned with {normalHealth} HP on Normal.");

            fixture.Game.SetDifficulty(1);
            monster.UpdateStats();
            var hardHealth = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
            if (fixture.Game.HpModifier <= 1f || hardHealth <= 1f)
                throw new InvalidOperationException($"Hard difficulty lost its health scaling: HP {hardHealth}.");
        });

        check("Party resizing preserves the monster's health percentage", () =>
        {
            var (fixture, monster) = Create();
            fixture.Game.SetDifficulty(0);
            monster.UpdateStats();
            var soloHp = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
            monster.Attributes[GameAttributes.Hitpoints_Cur] = soloHp / 2f;
            var resize = typeof(Monster).GetMethod("UpdatePartyScaling", BindingFlags.Instance | BindingFlags.NonPublic)!;
            resize.Invoke(monster, new object[] { 2 });

            var partyHp = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
            var partyCurrent = monster.Attributes[GameAttributes.Hitpoints_Cur];
            if (Math.Abs(partyHp - 1.75f * soloHp) > 0.001f || Math.Abs(partyCurrent - partyHp / 2f) > 0.001f)
                throw new InvalidOperationException($"Two players should scale an injured monster to {soloHp * 1.75f} max HP; got {partyCurrent}/{partyHp}.");

            resize.Invoke(monster, new object[] { 1 });
            if (Math.Abs(monster.Attributes[GameAttributes.Hitpoints_Max_Total] - soloHp) > 0.001f ||
                Math.Abs(monster.Attributes[GameAttributes.Hitpoints_Cur] - soloHp / 2f) > 0.001f)
                throw new InvalidOperationException("Returning to one player did not restore solo HP and retain the injury.");
        });

        check("Monster stats populate hitpoints through the scripted attribute", () =>
        {
            var (fixture, monster) = Create();
            fixture.Game.HpModifier = 1f;
            monster.UpdateStats();

            var illegalWrites = (HashSet<int>)typeof(GameAttributeMap)
                .GetField("ReportedIllegalAssignments", BindingFlags.Static | BindingFlags.NonPublic)!
                .GetValue(null)!;
            if (illegalWrites.Contains(GameAttributes.Hitpoints_Max_Total.Id))
                throw new InvalidOperationException("Monster wrote directly to the scripted Hitpoints_Max_Total attribute.");

            var maximum = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
            if (maximum <= 1f || monster.Attributes[GameAttributes.Hitpoints_Cur] != maximum)
                throw new InvalidOperationException($"Expected the monster to spawn at its computed full HP, got {maximum}.");
        });
    }

    private static (FixtureData Fixture, Monster Monster) Create()
    {
        var fixture = Fixture(0);
        Set(fixture.Game, "<InitialMonsterLevel>k__BackingField", 2);
        Set(fixture.Game, "<MonsterLevel>k__BackingField", 2);
        Set(fixture.Game, "<Players>k__BackingField", new ConcurrentDictionary<GameClient, Player>());
        Set(fixture.Game, "_worlds", new ConcurrentDictionary<WorldSno, World>());
        var monster = Empty<Monster>();
        monster.World = fixture.Player.World;
        Set(monster, "_adjustLock", new object());
        Set(monster, "_adjustedPlayers", 1);
        var asset = new SNOHandle(SNOGroup.Monster, -1);
        Set(asset, "_isInitialized", true);
        Set(monster, "<Monster>k__BackingField", asset);
        Set(monster, "<Attributes>k__BackingField", new GameAttributeMap(monster));
        return (fixture, monster);
    }
}
