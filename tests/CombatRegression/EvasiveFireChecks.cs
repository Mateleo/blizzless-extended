using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

static class EvasiveFireChecks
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

    static Player MakeDemonHunter(Game game, World world, uint globalId, float aps, float discipline)
    {
        var player = Empty<Player>();
        Set(player, "_globalID", globalId);
        player.World = world;
        Set(player, "<Attributes>k__BackingField", new GameAttributeMap(player));
        var toon = Empty<Toon>();
        Set(toon, "_toonClass", ToonClass.DemonHunter);
        var hero = new GameBalance.HeroTable();
        Set(hero, "<PrimaryResource>k__BackingField", GameBalance.HeroTable.Resource.Hatred);
        Set(hero, "<SecondaryResource>k__BackingField", GameBalance.HeroTable.Resource.Discipline);
        Set(toon, "HeroTable", hero);
        Set(player, "<Toon>k__BackingField", toon);
        var skills = Empty<SkillSet>();
        Set(skills, "<PassiveSkills>k__BackingField", new[] { -1, -1, -1, -1 });
        Set(player, "<SkillSet>k__BackingField", skills);
        player.Attributes[GameAttributes.Attacks_Per_Second] = aps;
        player.Attributes[GameAttributes.Resource_Cur, player.SecondaryResourceID] = discipline;
        return player;
    }

    static void Tick(Game game, int tick) => Set(game, "_tickCounter", tick);

    static (Game Game, World World) MakeWorld(int tick)
    {
        var game = Empty<Game>();
        Tick(game, tick);
        Set(game, "TickRate", 3);
        var world = Empty<World>();
        Set(world, "<Game>k__BackingField", game);
        Set(world, "<WorldSNO>k__BackingField", new DiIiS_NA.GameServer.Core.Types.SNO.SNOHandle(DiIiS_NA.GameServer.Core.Types.SNO.SNOGroup.Worlds, 71150));
        Set(world, "_powerManager", new PowerManager());
        return (game, world);
    }

    public static void Run(Action<string, Action> check)
    {
        check("Evasive Fire gates casts per actor and per game using Attacks_Per_Second_Total", () =>
        {
            const int powerSno = Skills.DemonHunter.HatredGenerators.EvasiveFire;
            var (gameA, worldA) = MakeWorld(100);
            var (gameB, worldB) = MakeWorld(100);

            var dhA = MakeDemonHunter(gameA, worldA, 1, aps: 2.0f, discipline: 30f);
            var dhB = MakeDemonHunter(gameB, worldB, 1, aps: 2.0f, discipline: 30f);

            double interval = EvasiveFire.MinCastIntervalTicks(dhA);
            if (interval != 30)
                throw new Exception($"Expected 30 ticks at 2.0 APS, got {interval}");

            if (!worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno, interval))
                throw new Exception("First cast in game A was blocked");
            if (worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno, interval))
                throw new Exception("Repeated cast inside attack-speed interval was allowed");

            // Same GlobalID and TickCounter in a separate game must not share cooldown state.
            if (!worldB.PowerManager.TryAcquireCastWindow(dhB, powerSno, interval))
                throw new Exception("Cast state leaked across games");

            Tick(gameA, 123);
            if (worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno, interval))
                throw new Exception("Cast allowed well before the interval elapsed");

            Tick(gameA, 130);
            if (!worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno, interval))
                throw new Exception("Cast blocked once interval elapsed");

            foreach (var aps in new[] { 1.0f, 1.2f, 1.4f, 1.5f, 1.6f, 2.0f, 2.3f, 3.0f })
            {
                var (game, world) = MakeWorld(0);
                var dh = MakeDemonHunter(game, world, 1, aps, discipline: 30f);
                double need = EvasiveFire.MinCastIntervalTicks(dh);
                int accepted = 0, spam = 0;
                for (int i = 0; i < 300; i++)
                {
                    Tick(game, (int)(1.7 + i * 60.0 / aps) / 3 * 3);
                    if (world.PowerManager.TryAcquireCastWindow(dh, powerSno, need)) accepted++;
                }
                if (accepted < 294)
                    throw new Exception($"{aps} APS: {300 - accepted} of 300 on-time casts were dropped");

                Tick(game, 1_000_000);
                for (int t = 0; t < 6000; t += 3)
                {
                    Tick(game, 1_000_000 + t);
                    if (world.PowerManager.TryAcquireCastWindow(dh, powerSno, need)) spam++;
                }
                if (spam > 6000 / need + 2)
                    throw new Exception($"{aps} APS: spamming got {spam} casts in 6000 ticks at {need} ticks each");
            }

            // Distinct power on the same actor is unaffected.
            if (!worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno + 1, interval))
                throw new Exception("Unrelated power was blocked by Evasive Fire window");
        });

        check("Evasive Fire checks Discipline with secondary resource cost reductions", () =>
        {
            const int powerSno = Skills.DemonHunter.HatredGenerators.EvasiveFire;
            var (game, world) = MakeWorld(0);
            var dh = MakeDemonHunter(game, world, 1, aps: 1.5f, discipline: 3f);

            if (dh.SecondaryResourceID != (int)GameBalance.HeroTable.Resource.Discipline)
                throw new Exception($"Unexpected DH secondary resource id: {dh.SecondaryResourceID}");
            if (EvasiveFire.CanAffordBackflip(dh, powerSno, 4f))
                throw new Exception("Backflip allowed with 3 Discipline for cost 4");

            // Arcane Power (1) must not be mistaken for Discipline.
            dh.Attributes[GameAttributes.Resource_Cur, (int)GameBalance.HeroTable.Resource.Arcanum] = 100f;
            if (EvasiveFire.CanAffordBackflip(dh, powerSno, 4f))
                throw new Exception("Backflip read Arcane Power instead of Discipline");

            // Perfectionist (10% reduction): 4 * 0.9 = 3.6 > 3.0 still denied, 3.6 allowed.
            dh.SkillSet.PassiveSkills[0] = 155722;
            if (EvasiveFire.CanAffordBackflip(dh, powerSno, 4f))
                throw new Exception("Backflip allowed with 3.0 Discipline and Perfectionist (needs 3.6)");

            dh.Attributes[GameAttributes.Resource_Cur, dh.SecondaryResourceID] = 3.6f;
            if (!EvasiveFire.CanAffordBackflip(dh, powerSno, 4f))
                throw new Exception("Backflip denied with exact Perfectionist-reduced Discipline cost");

            // Power_Resource_Reduction reduces the cost further.
            dh.Attributes[GameAttributes.Resource_Cur, dh.SecondaryResourceID] = 2f;
            dh.Attributes[GameAttributes.Power_Resource_Reduction, powerSno] = 2f;
            if (!EvasiveFire.CanAffordBackflip(dh, powerSno, 4f))
                throw new Exception("Backflip ignored Power_Resource_Reduction");
        });
    }
}
