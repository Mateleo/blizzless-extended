using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

static class MovementChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("a walk step puts the monster where the client walks it, tick by tick", () =>
        {
            var (game, monster) = Fixture(new Vector3D(0, 0, 0), 0.65f);
            var step = new WalkStep(monster, new Vector3D(0, 19.5f, 0));
            SetTick(game, 15);
            step.Follow();
            Assert(Near(monster.Position, 0, 9.75f), $"Half way it was at {monster.Position.X}, {monster.Position.Y}");
            SetTick(game, 45);
            step.Follow();
            Assert(Near(monster.Position, 0, 19.5f), "It walked past the end of the step");
        });

        check("a get-hit pause during a step does not leave the monster at the step's start", () =>
        {
            var (game, monster) = Fixture(new Vector3D(395.2f, 2010.1f, 0), 0.65f);
            var step = new WalkStep(monster, new Vector3D(398.4f, 2028.8f, 0));
            monster.WalkSpeed = 0f;
            SetTick(game, 30);
            step.Finish();
            Assert(Near(monster.Position, 398.4f, 2028.8f), $"It stayed at {monster.Position.X}, {monster.Position.Y}");
        });

        check("a walk step gives way when something else moves the monster", () =>
        {
            var (game, monster) = Fixture(new Vector3D(0, 0, 0), 0.65f);
            var step = new WalkStep(monster, new Vector3D(0, 19.5f, 0));
            SetTick(game, 6);
            step.Follow();
            monster.Position = new Vector3D(-10, 0, 0);
            SetTick(game, 12);
            step.Follow();
            step.Finish();
            Assert(Near(monster.Position, -10, 0), "The walk pulled the monster out of its knockback");
        });

        check("a chasing monster steps beside the one already standing there", () =>
        {
            var goal = new Vector3D(20, 0, 0);
            var steps = new[] { new Vector3D(20, 6, 0), new Vector3D(20, 0, 0), new Vector3D(20, -12, 0) };
            var free = MoveToTargetWithPathfindAction.RankSteps(steps, new Vector3D(0, 0, 0), new Vector3D(25, 0, 0), goal, Array.Empty<(Vector3D, float)>());
            Assert(Near(free[0], 20, 0), "With nobody around it didn't take the straight step");
            var taken = MoveToTargetWithPathfindAction.RankSteps(steps, new Vector3D(0, 0, 0), new Vector3D(25, 0, 0), goal, new[] { (goal, 5f) });
            Assert(Near(taken[0], 20, 6), $"It stepped to {taken[0].X}, {taken[0].Y}");
        });

        check("in a crowd a chasing monster takes the step that overlaps least", () =>
        {
            var steps = new[] { new Vector3D(0, 0, 0), new Vector3D(0, 4, 0) };
            var ranked = MoveToTargetWithPathfindAction.RankSteps(steps, new Vector3D(-20, 0, 0), new Vector3D(5, 0, 0), new Vector3D(0, 0, 0), new[] { (new Vector3D(0, 0, 0), 6f) });
            Assert(ranked.Count == 2 && Near(ranked[0], 0, 4), "It chose the step inside the other monster");
        });

        check("a crowded monster doesn't step away from the hero", () =>
        {
            var steps = new[] { new Vector3D(6.8f, 1.8f, 0), new Vector3D(1.8f, 6.8f, 0) };
            var ranked = MoveToTargetWithPathfindAction.RankSteps(steps, new Vector3D(0, 0, 0), new Vector3D(10, 0, 0), new Vector3D(7, 0, 0), new[] { (steps[0], 4f) });
            Assert(ranked.Count == 2 && Near(ranked[0], 6.8f, 1.8f), "It walked away to avoid the crowd");
        });

        check("a ranged ally steps away from a monster that closes in, and no farther than its leash", () =>
        {
            var post = new Vector3D(0, 0, 0);
            var threat = new Vector3D(4, 0, 0);
            var spot = AggressiveNPCBrain.PickRetreat(post, post, new[] { threat }, 10f, _ => true);
            Assert(spot != null && PowerMath.Distance2D(spot, threat) >= 10f && PowerMath.Distance2D(spot, post) <= 20f,
                $"It went to {spot?.X}, {spot?.Y}");
            var far = new Vector3D(19, 0, 0);
            var back = AggressiveNPCBrain.PickRetreat(far, post, new[] { new Vector3D(17, 0, 0) }, 10f, _ => true);
            Assert(back == null || PowerMath.Distance2D(back, post) <= 20f, "It left its post behind");
        });

        check("a ranged ally holds its ground when nothing is near, or there is nowhere better", () =>
        {
            var post = new Vector3D(0, 0, 0);
            Assert(AggressiveNPCBrain.PickRetreat(post, post, new[] { new Vector3D(12, 0, 0) }, 10f, _ => true) == null,
                "It stepped away from a monster far enough off");
            Assert(AggressiveNPCBrain.PickRetreat(post, post, new[] { new Vector3D(3, 0, 0) }, 10f, _ => false) == null,
                "It walked through a wall");
        });
    }

    static (Game, Actor) Fixture(Vector3D position, float walkSpeed)
    {
        var game = Empty<Game>();
        var world = Empty<World>();
        SetField(world, "<Game>k__BackingField", game);
        var monster = Empty<EffectActor>();
        monster.World = world;
        monster.Position = position;
        monster.WalkSpeed = walkSpeed;
        return (game, monster);
    }

    static void SetTick(Game game, int tick) => SetField(game, "_tickCounter", tick);

    static bool Near(Vector3D v, float x, float y) => Math.Abs(v.X - x) < 0.01f && Math.Abs(v.Y - y) < 0.01f;

    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static T Empty<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    static void SetField(object target, string name, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) continue;
            field.SetValue(target, value);
            return;
        }
        throw new Exception("Missing fixture field " + name);
    }
}
