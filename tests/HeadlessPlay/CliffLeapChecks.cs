using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// #515: Lacuni Huntresses wait on the cliffs of the Sundered Canyon and on the ledges of Act III's ice caves. They stay
// there until the hero walks into a trigger below, then leap down beside the hero and fight.
internal static class CliffLeapChecks
{
    // What the markers' scripts are in the data: the canyon's pair, and the ice caves' trigger, whose monsters have none.
    const int WaitScript = 34207, CanyonTrigger = 34175, CaveTrigger = 206651;
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Canyon(Options o) => Check(o, "canyon", 100, 80322, 91, WorldSno.caout_town, CanyonTrigger, 20);

    public static bool IceCaves(Options o) => Check(o, "ice caves", 200, 93595, -1, WorldSno.a3dun_icecaves_random_01, CaveTrigger, 35);

    static bool Scripted(Actor actor, int script) => actor.Tags != null &&
        new[] { MarkerKeys.OnActorSpawnedScript, MarkerKeys.QuestRange2 }.Any(key => actor.Tags.ContainsKey(key) && actor.Tags[key].Id == script);

    static float Reach(Actor trigger) => trigger.Tags.ContainsKey(MarkerKeys.TriggerDistance) ? trigger.Tags[MarkerKeys.TriggerDistance] : 10f;

    static float Distance(Vector3D a, Vector3D b) => PowerMath.Distance2D(a, b);

    static bool Check(Options o, string place, int act, int quest, int step, WorldSno sno, int script, int level)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"lea{Guid.NewGuid():N}"[..20]), act: act, quest: quest, step: step, level: level);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = s.Game.GetWorld(sno);
        List<Actor> triggers;
        List<Monster> waiting;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            triggers = world.Actors.Values.Where(a => Scripted(a, script)).ToList();
            waiting = world.Actors.Values.OfType<Monster>().Where(m => m.SNO is ActorSno._lacunifemale_a_cliffleap or
                ActorSno._lacunifemale_c_cliffleap || Scripted(m, WaitScript)).ToList();
            foreach (var other in world.Actors.Values.OfType<Monster>().Except(waiting).ToList()) other.Destroy();
        }
        var ok = Expect(triggers.Count > 0 && waiting.Count > 0, $"{place}: {waiting.Count} wait above {triggers.Count} triggers");
        var posts = waiting.ToDictionary(m => m, m => new Vector3D(m.Position));
        int leapt = 0, waited = 0;
        var problems = new List<string>();

        foreach (var group in waiting.GroupBy(m => triggers.MinBy(t => Distance(t.Position, m.Position))).Where(g => g.Key != null))
        {
            var trigger = group.Key;
            // A trigger also calls those within 50 units that have a nearer one.
            var above = waiting.Where(m => m is { World: not null, Dead: false } && Distance(m.Position, posts[m]) < 0.1f &&
                (group.Contains(m) || Distance(m.Position, trigger.Position) < 50f)).ToList();
            if (above.Count == 0) continue;
            Vector3D outside, below;
            lock (s.Game.UpdateLock)
            {
                outside = Spot(world, trigger.Position, 45f, 90f, p => triggers.All(t => Distance(t.Position, p) > Reach(t) + 22f));
                below = Spot(world, trigger.Position, 0f, 6f, _ => true);
            }
            if (below == null) { problems.Add($"no floor in the trigger at {trigger.Position}"); continue; }
            if (outside != null)
            {
                Put(s, world, outside);
                Ticks(s, 150, () => false);
                foreach (var m in above.Where(m => Distance(m.Position, posts[m]) > 0.1f || m.Walking))
                    problems.Add($"{m.SNO} at {posts[m]} left its post with nobody below");
                waited += above.Count;
            }

            var mark = BotClient.Now;
            Put(s, world, below);
            Ticks(s, 180, () => above.All(m => m.Dead || Distance(m.Position, posts[m]) > 1f && MovementHelpers.IsWalkable(world, m.Position)));
            foreach (var m in above)
            {
                if (!m.TryGetDynamicID(player, out var id)) { problems.Add($"{m.SNO} at {posts[m]} is not shown"); continue; }
                var arc = s.Bot0.Client.Since(mark).Select(e => e.Message).OfType<ACDTranslateArcMessage>().FirstOrDefault(a => (uint)a.ActorId == id);
                if (arc == null) { problems.Add($"{m.SNO} at {posts[m]} does not leap to the hero at {below}, trigger at {trigger.Position}"); continue; }
                var end = MovementAudit.Land(arc, out var ticks);
                var fromHero = Distance(end, below);
                if (!MovementHelpers.IsWalkable(world, end)) problems.Add($"{m.SNO} at {posts[m]} lands off the floor, at {end}");
                else if (MathF.Abs(end.Z - MovementHelpers.OnGround(world, end).Z) > 2f) problems.Add($"{m.SNO} at {posts[m]} lands at height {end.Z:0.0}, the floor is at {MovementHelpers.OnGround(world, end).Z:0.0}");
                else if (fromHero < 4f) problems.Add($"{m.SNO} at {posts[m]} lands on the hero ({fromHero:0.0})");
                else if (fromHero > 22f) problems.Add($"{m.SNO} at {posts[m]} lands {fromHero:0.0} units from the hero");
                else if (ticks < 18f || ticks > (Distance(posts[m], end) < 50f ? 28f : 45f)) problems.Add($"{m.SNO} at {posts[m]} is {ticks:0} ticks in the air, retail's is 22 to 24");
                else if (!Ticks(s, 600, () => m.Brain.CurrentAction is PowerAction)) problems.Add($"{m.SNO} at {posts[m]} leaps but does not fight");
                else leapt++;
            }
            lock (s.Game.UpdateLock) foreach (var m in above.Where(m => m.World != null)) m.Destroy();
        }
        foreach (var problem in problems) Console.WriteLine($"    {place}: {problem}");
        ok &= Expect(waited > 0, $"{place}: {waited} were watched with the hero outside the triggers");
        return ok & Expect(problems.Count == 0 && leapt > 0, $"{place}: {leapt} of {waiting.Count} leap down beside the hero and fight, {problems.Count} problems");
    }

    // Game time, so that a busy machine does not cut a wait short.
    static bool Ticks(Session s, int ticks, Func<bool> done)
    {
        var until = s.Game.TickCounter + ticks;
        s.WaitUntil(() => done() || s.Game.TickCounter >= until, TimeSpan.FromSeconds(60));
        return done();
    }

    static void Put(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            if (player.World != world) player.ChangeWorld(world, at);
            else player.Teleport(new Vector3D(at));
        }
        s.WaitUntil(() => player.World == world && !player.BetweenWorlds && Distance(player.Position, at) < 2f, Soon);
        if (player.Attributes[GameAttributes.Loading]) s.Bot0.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], Soon);
        s.Bot0.MoveTo(MovementHelpers.OnGround(world, new Vector3D(at.X + 0.3f, at.Y, at.Z)));
    }

    static Vector3D Spot(World world, Vector3D around, float from, float to, Func<Vector3D, bool> wanted)
    {
        for (var r = from; r <= to; r += 3f)
            for (var a = 0; a < 24; a++)
            {
                var p = new Vector3D(around.X + MathF.Cos(a * MathF.Tau / 24) * r, around.Y + MathF.Sin(a * MathF.Tau / 24) * r, around.Z);
                if (!MovementHelpers.IsWalkable(world, p) || world.Nav.Clearance(p) < 2f || !wanted(p)) continue;
                p = MovementHelpers.OnGround(world, p);
                if (MathF.Abs(p.Z - around.Z) < 12f) return p;
            }
        return null;
    }
}
