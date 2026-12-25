using System.Runtime.CompilerServices;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

static class PrimordialAshesChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("Legendary salvage yields 1 soul (normal), 3 (ancient), 15 souls + 55 ashes (primal)", () =>
        {
            if (Inventory.LegendarySalvageYields(0) != (1, 0))
                throw new Exception($"Normal salvage mismatch: {Inventory.LegendarySalvageYields(0)}");
            if (Inventory.LegendarySalvageYields(1) != (3, 0))
                throw new Exception($"Ancient salvage mismatch: {Inventory.LegendarySalvageYields(1)}");
            if (Inventory.LegendarySalvageYields(2) != (15, 55))
                throw new Exception($"Primal salvage mismatch: {Inventory.LegendarySalvageYields(2)}");
        });

        check("The Altar of Rites clears only plain props from its spot", () =>
        {
            static Actor Empty(Type type) => (Actor)RuntimeHelpers.GetUninitializedObject(type);
            if (!AltarOfRites.IsClearableProp(Empty(typeof(ServerProp)))) throw new Exception("A plain prop stayed in the way");
            foreach (var type in new[] { typeof(Waypoint), typeof(Stash), typeof(Portal), typeof(Vendor), typeof(ArtisanWorkshop), typeof(Player), typeof(Gizmo) })
                if (AltarOfRites.IsClearableProp(Empty(type))) throw new Exception($"{type.Name} would be hidden");
        });

        check("DBGameAccount exposes softcore and hardcore PrimordialAshes columns", () =>
        {
            var account = new DBGameAccount { PrimordialAshes = 110, HardPrimordialAshes = 55 };
            if (account.PrimordialAshes != 110 || account.HardPrimordialAshes != 55)
                throw new Exception("PrimordialAshes properties did not round-trip");
        });
    }
}
