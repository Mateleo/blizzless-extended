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

        check("a big monster with a short blow stops at the hero's side, not inside him (#522)", () =>
        {
            // A Savage Beast (radius 5, blow 3) after a Wizard (radius 1.8).
            var stop = MoveToTargetWithPathfindAction.StopDistance(5f + 1.8f, 5f + 3f + 1.8f);
            Assert(stop >= 6.8f - 0.01f && stop < 9.8f, $"It stopped {stop} units from the hero's middle");
            var zombie = MoveToTargetWithPathfindAction.StopDistance(1.3f + 1.8f, 1.3f + 3f + 1.8f);
            Assert(Math.Abs(zombie - 3.1f) < 0.01f, $"A zombie stopped {zombie} units from the hero's middle");
        });

        check("a crowded monster doesn't step away from the hero", () =>
        {
            var steps = new[] { new Vector3D(6.8f, 1.8f, 0), new Vector3D(1.8f, 6.8f, 0) };
            var ranked = MoveToTargetWithPathfindAction.RankSteps(steps, new Vector3D(0, 0, 0), new Vector3D(10, 0, 0), new Vector3D(7, 0, 0), new[] { (steps[0], 4f) });
            Assert(ranked.Count == 2 && Near(ranked[0], 6.8f, 1.8f), "It walked away to avoid the crowd");
        });

        check("a ranged ally runs off from a monster that closes in, well out of its reach", () =>
        {
            var here = new Vector3D(0, 0, 0);
            var threat = new Vector3D(4, 0, 0);
            var path = AggressiveNPCBrain.PickRetreat(here, new[] { threat }, 10f, to => new[] { to });
            Assert(path != null && PowerMath.Distance2D(path[^1], threat) >= 18f, $"It went to {path?[^1].X}, {path?[^1].Y}");
        });

        check("a cornered ranged ally breaks out past the monsters (#437)", () =>
        {
            // A wall along x = -3 behind it, three monsters in front, the open room beyond them.
            var here = new Vector3D(0, 0, 0);
            var threats = new[] { new Vector3D(4, 4, 0), new Vector3D(5, 0, 0), new Vector3D(4, -5, 0) };
            var path = AggressiveNPCBrain.PickRetreat(here, threats, 10f,
                to => to.X > -3f && to.X < 40f && MathF.Abs(to.Y) < 12f ? new[] { to } : null);
            Assert(path != null && threats.All(t => PowerMath.Distance2D(path[^1], t) >= 10f), $"It stayed put or went to {path?[^1].X}, {path?[^1].Y}");
        });

        check("a ranged ally holds its ground when nothing is near, or there is nowhere better", () =>
        {
            var here = new Vector3D(0, 0, 0);
            Assert(AggressiveNPCBrain.PickRetreat(here, new[] { new Vector3D(12, 0, 0) }, 10f, to => new[] { to }) == null,
                "It ran from a monster far enough off");
            Assert(AggressiveNPCBrain.PickRetreat(here, new[] { new Vector3D(3, 0, 0) }, 10f, _ => null) == null,
                "It ran through a wall");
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
