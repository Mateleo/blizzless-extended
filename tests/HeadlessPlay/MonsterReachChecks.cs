using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// What a common monster can reach (#512): its blow only who stands at its side, its arrow only who it can see and touch.
internal static class MonsterReachChecks
{
    private const int Swing = 30592, Arrow = 30334;
    private const float BlowReach = 3f; // power 30592's attack radius in the game data

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"rch{Guid.NewGuid():N}"[..20]), act: 0, quest: 87700, step: -1, level: 10);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var world = s.Game.GetWorld(WorldSno.trout_town);
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                foreach (var m in world.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
            }

            // Away from the guards, who would fight along.
            var ground = world.Scenes.Values.SelectMany(scene => Enumerable.Range(0, 24 * 24)
                    .Select(i => new Vector3D(scene.Position.X + 5f + i % 24 * 10f, scene.Position.Y + 5f + i / 24 * 10f, scene.Position.Z)))
                .Where(p => world.CheckLocationForFlag(p, Scene.NavCellFlags.AllowWalk) && PowerMath.Distance2D(p, player.Position) > 200f)
                .Select(p => MovementHelpers.OnGround(world, p)).ToList();
            return Blows(s, world, player, ground) & Shots(s, world, player, ground);
        }
        finally { PilotTrace.Enabled = was; }
    }

    private static long Mark(Player hero) => PilotTrace.Query(long.MaxValue, hero.Toon.Name, null, null, 0).Item2;

    private static int Hits(long since, Player hero, int power, Actor by = null) =>
        PilotTrace.Query(since, hero.Toon.Name, new HashSet<string> { "hit" }, null, 0, 10000).Events
            .Count(e => (string)e.Data["dir"] == "in" && (int)e.Data["power"] == power && (by == null || (uint)e.Data["attacker"] == by.GlobalID));

    private static void Go(Session s, Player player, Vector3D to)
    {
        lock (s.Game.UpdateLock) player.Teleport(new Vector3D(to));
        s.WaitUntil(() => PowerMath.Distance2D(player.Position, to) < 1f, TimeSpan.FromSeconds(5));
    }

    static bool Blows(Session s, World world, Player player, List<Vector3D> ground)
    {
        var spot = ground.FirstOrDefault(p => EliteAffixChecks.OpenAround(world, p, 24f));
        if (!Scenarios.Expect(spot != null, "there is open ground")) return false;
        Go(s, player, spot);

        bool Lands(float gap)
        {
            long since;
            Monster zombie;
            lock (s.Game.UpdateLock)
            {
                zombie = (Monster)world.SpawnMonster(ActorSno._zombie_a, new Vector3D(spot));
                zombie.Brain.DeActivate();
                zombie.Teleport(new Vector3D(spot.X + zombie.ActorData.Cylinder.Ax2 + player.HitRadius + gap, spot.Y, spot.Z));
                since = Mark(player);
                world.PowerManager.RunPower(zombie, Swing, player.GlobalID);
            }
            // Only this zombie's blow: a Risen wandering in from the town must not count for it.
            var hit = s.WaitUntil(() => Hits(since, player, Swing, zombie) > 0, TimeSpan.FromSeconds(2));
            lock (s.Game.UpdateLock) zombie.Destroy();
            return hit;
        }
        var ok = true;
        foreach (var (gap, lands) in new[] { (BlowReach - 1f, true), (BlowReach + 2f, false), (9f, false) })
        {
            var hit = Lands(gap);
            ok &= Scenarios.Expect(hit == lands, $"a zombie's blow {gap:0} units from the hero's side {(hit ? "lands" : "misses")} (its reach is {BlowReach:0})");
        }

        // Left to themselves, six walk up to that reach, and every one of them finds room to strike.
        var pack = new List<Monster>();
        lock (s.Game.UpdateLock)
            for (var i = 0; i < 6; i++)
                pack.Add((Monster)world.SpawnMonster(ActorSno._zombie_a, new Vector3D(spot.X + 18f * MathF.Cos(i * 1.05f), spot.Y + 18f * MathF.Sin(i * 1.05f), spot.Z)));
        var farthest = 0f;
        var struck = new HashSet<Monster>();
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                foreach (var zombie in pack.Where(z => z.Brain?.CurrentAction is DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction))
                {
                    struck.Add(zombie);
                    farthest = MathF.Max(farthest, PowerMath.Distance2D(zombie.Position, player.Position) - zombie.ActorData.Cylinder.Ax2 - player.ActorData.Cylinder.Ax2);
                }
            return struck.Count == pack.Count;
        }, TimeSpan.FromSeconds(20));
        ok &= Scenarios.Expect(struck.Count == pack.Count && farthest < BlowReach + 1f,
            $"{struck.Count} of {pack.Count} zombies strike, from {farthest:0.0} units at most");
        lock (s.Game.UpdateLock) foreach (var zombie in pack) zombie.Destroy();

        // #269: four that come from the same place don't strike from inside each other.
        pack.Clear();
        struck.Clear();
        lock (s.Game.UpdateLock)
            for (var i = 0; i < 4; i++) pack.Add((Monster)world.SpawnMonster(ActorSno._zombieskinny_b, new Vector3D(spot.X + 22f, spot.Y, spot.Z)));
        var nearest = 0f;
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
            {
                foreach (var risen in pack.Where(z => z.Brain?.CurrentAction is DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction)) struck.Add(risen);
                nearest = pack.SelectMany((a, i) => pack.Skip(i + 1).Select(b => PowerMath.Distance2D(a.Position, b.Position))).Min();
            }
            return struck.Count == pack.Count;
        }, TimeSpan.FromSeconds(25));
        ok &= Scenarios.Expect(struck.Count == pack.Count && nearest > 2f,
            $"{struck.Count} of {pack.Count} Risen from one place strike, the closest two {nearest:0.0} units apart, each {pack[0].ActorData.Cylinder.Ax2:0.0} wide, {string.Join(" ", pack.Select(z => $"{PowerMath.Distance2D(z.Position, player.Position):0.0}"))} from the hero");
        lock (s.Game.UpdateLock) foreach (var risen in pack) risen.Destroy();

        // #522: a big beast strikes from its own side too. It used to walk into the hero, whose model then looked mounted.
        Monster beast;
        lock (s.Game.UpdateLock) beast = (Monster)world.SpawnMonster(ActorSno._beast_a, new Vector3D(spot.X + 11f, spot.Y, spot.Z));
        var gaps = new List<float>();
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                gaps.Add(PowerMath.Distance2D(beast.Position, player.Position) - beast.ActorData.Cylinder.Ax2 - player.ActorData.Cylinder.Ax2);
            return beast.Brain?.CurrentAction is DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction;
        }, TimeSpan.FromSeconds(15));
        Thread.Sleep(3000);
        lock (s.Game.UpdateLock) gaps.Add(PowerMath.Distance2D(beast.Position, player.Position) - beast.ActorData.Cylinder.Ax2 - player.ActorData.Cylinder.Ax2);
        ok &= Scenarios.Expect(gaps.Count > 0 && gaps.Min() > -0.5f && gaps[^1] < BlowReach + 1f,
            $"a Savage Beast strikes from {gaps.LastOrDefault():0.0} units off the hero's side and never stands in him (closest {gaps.DefaultIfEmpty().Min():0.0})");
        lock (s.Game.UpdateLock) beast.Destroy();
        return ok;
    }

    static bool Shots(Session s, World world, Player player, List<Vector3D> ground)
    {
        bool Walkable(Vector3D a, Vector3D b)
        {
            var steps = (int)(PowerMath.Distance2D(a, b) / 2f) + 1;
            return Enumerable.Range(0, steps + 1).All(i => world.CheckLocationForFlag(new Vector3D(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps, a.Z), Scene.NavCellFlags.AllowWalk)) && world.HasClearShot(a, b);
        }
        // A wall between two places, and a way around it over a third.
        var wall = (from a in ground
                    from b in ground
                    let d = PowerMath.Distance2D(a, b)
                    where d is > 20f and < 30f && MathF.Abs(a.Z - b.Z) < 3f && !world.HasClearShot(a, b) && !world.HasClearShot(b, a)
                    from c in ground
                    where PowerMath.Distance2D(a, c) < 30f && PowerMath.Distance2D(b, c) < 30f && Walkable(a, c) && Walkable(c, b)
                    select (From: a, To: b)).DistinctBy(w => w.From).Take(3).ToList();
        if (!Scenarios.Expect(wall.Count > 0, "there is a wall to stand behind")) return false;
        var ok = true;
        foreach (var (from, to) in wall)
        {
            Go(s, player, to);
            Monster archer;
            var since = Mark(player);
            lock (s.Game.UpdateLock) archer = (Monster)world.SpawnMonster(ActorSno._skeletonarcher_a, new Vector3D(from));
            int blind = 0, shots = 0;
            var seen = new HashSet<uint>();
            var hit = s.WaitUntil(() =>
            {
                lock (s.Game.UpdateLock)
                    foreach (var arrow in world.Actors.Values.OfType<Projectile>().Where(p => p.Context.User == archer && seen.Add(p.GlobalID)))
                    {
                        shots++;
                        if (!world.HasClearShot(archer.Position, player.Position)) blind++;
                    }
                return Hits(since, player, Arrow) > 0;
            }, TimeSpan.FromSeconds(15));
            ok &= Scenarios.Expect(hit && blind == 0,
                $"an archer behind a wall at {from} comes round it to shoot the hero at {to} ({shots} arrows, {blind} into the wall, hit {hit}, now {PowerMath.Distance2D(archer.Position, player.Position):0.0} units away)");
            lock (s.Game.UpdateLock) archer.Destroy();
        }

        // An arrow that flies by: the hero stepped aside, and it passes 3 units from him.
        var open = ground.First(p => EliteAffixChecks.OpenAround(world, p, 24f));
        Go(s, player, open);
        foreach (var (aside, hits) in new[] { (0f, true), (3f, false) })
        {
            var since = Mark(player);
            Monster archer;
            lock (s.Game.UpdateLock)
            {
                archer = (Monster)world.SpawnMonster(ActorSno._skeletonarcher_a, new Vector3D(open.X + 20f, open.Y, open.Z));
                archer.Brain.DeActivate();
                var context = new PowerContext { World = world, User = archer, PowerSNO = Arrow };
                var arrow = new Projectile(context, ActorSno._d3arrow, archer.Position);
                arrow.OnCollision = hit => context.WeaponDamage(hit, 1f, DamageType.Physical);
                var y = open.Y + (aside == 0f ? 0f : aside + player.HitRadius + arrow.ActorData.Cylinder.Ax2);
                arrow.Position.Y = y;
                arrow.Launch(new Vector3D(open.X - 20f, y, open.Z + 5f), 1f);
            }
            var got = s.WaitUntil(() => Hits(since, player, Arrow) > 0, TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(got == hits, $"an arrow {(hits ? "at the hero" : $"{aside:0} units past his side")} {(got ? "hits" : "misses")}");
            lock (s.Game.UpdateLock) archer.Destroy();
        }
        return ok;
    }
}
