using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

static class EvasiveFireChecks
{
    sealed class GatedTestPower : PowerScript
    {
        public int Runs;

        public GatedTestPower(int powerSno)
        {
            PowerSNO = powerSno;
        }

        public override double GetCastIntervalTicks(Actor user) => EvasiveFire.MinCastIntervalTicks(user);

        public override IEnumerable<TickTimer> Run()
        {
            Runs++;
            yield break;
        }
    }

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

    static Player MakeActor(World world, uint globalId, float aps)
    {
        var player = Empty<Player>();
        Set(player, "_globalID", globalId);
        player.World = world;
        Set(player, "<Attributes>k__BackingField", new GameAttributeMap(player));
        player.Attributes[GameAttributes.Attacks_Per_Second] = aps;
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
        Set(world, "_buffManager", new BuffManager());
        return (game, world);
    }

    public static void Run(Action<string, Action> check)
    {
        check("Evasive Fire gates casts per actor and per game using attack speed", () =>
        {
            const int powerSno = Skills.DemonHunter.HatredGenerators.EvasiveFire;
            var (gameA, worldA) = MakeWorld(100);
            var (gameB, worldB) = MakeWorld(100);

            var dhA = MakeActor(worldA, 1, aps: 2.0f);
            var dhB = MakeActor(worldB, 1, aps: 2.0f);

            double interval = EvasiveFire.MinCastIntervalTicks(dhA);
            if (interval != 30)
                throw new Exception($"Expected 30 ticks at 2.0 APS, got {interval}");
            if (new EvasiveFire().GetCastIntervalTicks(dhA) != interval)
                throw new Exception("EvasiveFire.GetCastIntervalTicks did not match MinCastIntervalTicks");

            var slowed = MakeActor(worldA, 2, aps: 0.75f);
            if (EvasiveFire.MinCastIntervalTicks(slowed) != 80)
                throw new Exception($"Expected 80 ticks at 0.75 APS, got {EvasiveFire.MinCastIntervalTicks(slowed)}");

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

            worldA.PowerManager.CancelAllPowers(dhA);
            if (!worldA.PowerManager.TryAcquireCastWindow(dhA, powerSno, interval))
                throw new Exception("Cast blocked immediately after CancelAllPowers");

            foreach (var aps in new[] { 0.75f, 1.0f, 1.2f, 1.4f, 1.5f, 1.6f, 2.0f, 2.3f, 3.0f })
            {
                var (game, world) = MakeWorld(0);
                var dh = MakeActor(world, 1, aps);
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

        check("PowerManager.RunPower skips side effects and script start when cast window rejects", () =>
        {
            var (game, world) = MakeWorld(100);
            var dh = MakeActor(world, 1, aps: 2.0f);

            // PowerSNO <= 0 skips MPQ tag lookups in offline tests while exercising the RunPower gate.
            var first = new GatedTestPower(-1);
            if (!world.PowerManager.RunPower(dh, first))
                throw new Exception("First gated cast was not handled");
            if (first.Runs != 1 || dh.LastSecondCasts != 1)
                throw new Exception($"Expected first cast to run once (runs={first.Runs}, casts={dh.LastSecondCasts})");

            Tick(game, 103);
            var spam = new GatedTestPower(-1);
            if (!world.PowerManager.RunPower(dh, spam))
                throw new Exception("Rejected spam cast returned false and would fall through to interact");
            if (spam.Runs != 0 || dh.LastSecondCasts != 1)
                throw new Exception($"Rejected spam cast ran side effects (runs={spam.Runs}, casts={dh.LastSecondCasts})");

            Tick(game, 130);
            var next = new GatedTestPower(-1);
            if (!world.PowerManager.RunPower(dh, next))
                throw new Exception("Cast after interval was not handled");
            if (next.Runs != 1 || dh.LastSecondCasts != 2)
                throw new Exception($"Expected cast after interval to run (runs={next.Runs}, casts={dh.LastSecondCasts})");
        });
    }
}
