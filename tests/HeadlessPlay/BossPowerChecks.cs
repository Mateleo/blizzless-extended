using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Siegebreaker, Cydaea, Azmodan, Urzael, Adria and Malthael fight with their own powers, in the campaign and in Adventure Mode.
internal static class BossPowerChecks
{
    const int Melee = 30592, WebPatch = 136722, SpiderWebSpit = 151218, Spiders = 136958, SpiderBlast = 137143, BurningDebris = 347842;

    static readonly ActorSno[] Bosses =
    {
        ActorSno._spiderqueen, ActorSno._siegebreakerdemon, ActorSno._mistressofpain, ActorSno._azmodan, ActorSno._x1_urzael_boss, ActorSno._x1_adria_boss,
        ActorSno._x1_malthael_boss, ActorSno._x1_lr_boss_mistressofpain,
    };

    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur, HpMax = GameAttributes.Hitpoints_Max,
        HpMaxTotal = GameAttributes.Hitpoints_Max_Total;

    static int[] Signature(Monster boss) => ((MonsterBrain)boss.Brain).PresetPowers.Keys
        .Where(p => p != Melee && PowerLoader.HasImplementationForPowerSNO(p)).ToArray();

    static void SetHealth(Monster boss, float part) => boss.Attributes[HpCur] = boss.Attributes[HpMaxTotal] * part;

    // Projectiles, pools and summons a boss has out.
    static List<Actor> Leftovers(World world, Monster boss) => world.Actors.Values.Where(a =>
        a is Projectile p && p.Context.User == boss || a is EffectActor e && e.Context.User == boss ||
        a.SNO is ActorSno._mistressofpain_spiderling or ActorSno._spiderling_a or ActorSno._spider_a_spiderqueen_minion && !a.Dead).ToList();

    public static bool Run(Options o)
    {
        // PowerManager drops a power that throws without a word, so listen for the exception itself.
        var thrown = new ConcurrentQueue<string>();
        void Listen(object _, FirstChanceExceptionEventArgs e)
        {
            var at = new StackTrace(1).ToString();
            if (at.Contains("PowerSystem.Implementations") || at.Contains("PowerSystem.PowerManager._UpdateExecutingScripts"))
                thrown.Enqueue($"{e.Exception.GetType().Name}: {e.Exception.Message} {string.Join(" < ", at.Split('\n').Take(4).Select(l => l.Trim()))}");
        }
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        AppDomain.CurrentDomain.FirstChanceException += Listen;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"boss{Guid.NewGuid():N}"), act: 3000, level: 70, mode: Game.Mode.Bounties);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var ok = AdventurePresets(s);
            var arena = Enter(s);
            ok &= NaturalFights(s, arena);
            ok &= BurningBeams(s, arena);
            ok &= EveryPower(s, arena);
            return ok & Scenarios.Expect(thrown.IsEmpty, $"no power threw ({string.Join(" | ", thrown.Distinct().Take(5))})");
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Listen;
            PilotTrace.Enabled = traced;
        }
    }

    static bool AdventurePresets(Session s)
    {
        var ok = true;
        foreach (var (where, sno) in new[] { (WorldSno.a1dun_spidercave_02, ActorSno._spiderqueen), (WorldSno.a3_battlefields_03, ActorSno._siegebreakerdemon), (WorldSno.a3dun_azmodan_arena, ActorSno._azmodan) })
        {
            var world = s.Game.GetWorld(where);
            if (sno == ActorSno._spiderqueen)
            {
                // The cave holds placed Queens until a hero's arrival replaces them with the one to fight.
                GoTo(s, world, world.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f));
                var one = s.WaitUntil(() => world.GetActorsBySNO(sno).Count == 1, TimeSpan.FromSeconds(10));
                ok &= Scenarios.Expect(one, $"Adventure Mode has one Queen Araneae once a hero is there ({world.GetActorsBySNO(sno).Count})");
            }
            var bosses = world.GetActorsBySNO(sno).OfType<Boss>().ToArray();
            ok &= Scenarios.Expect(bosses.Length > 0 && bosses.All(b => Signature(b).Length >= 2), $"Adventure Mode's {sno} has its own powers ({string.Join(", ", bosses.SelectMany(Signature).Distinct())})");
        }
        return ok;
    }

    // Azmodan's arena, without Azmodan: flat, open and big enough for every boss.
    static (World World, Vector3D At) Enter(Session s)
    {
        var world = s.Game.GetWorld(WorldSno.a3dun_azmodan_arena);
        Vector3D at;
        lock (s.Game.UpdateLock)
        {
            at = Open(world, world.GetActorsBySNO(ActorSno._azmodan).First().Position);
            foreach (var m in world.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
        }
        GoTo(s, world, at);
        return (world, at);
    }

    static void GoTo(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, at);
        s.Bot0.CompleteLoad();
        if (!s.WaitUntil(() => s.Bot0.InWorld && player.World == world, TimeSpan.FromSeconds(20))) throw new TimeoutException($"the hero never entered {world.SNO}");
        Heal(s);
        s.Bot0.MoveTo(new Vector3D(at.X + 0.5f, at.Y, at.Z));
    }

    // The spot nearest to a point with floor for 25 units around.
    static Vector3D Open(World world, Vector3D near) => Enumerable.Range(0, 2000)
        .Select(i => new Vector3D(near.X + MathF.Sqrt(i) * 2f * MathF.Cos(i * 2.4f), near.Y + MathF.Sqrt(i) * 2f * MathF.Sin(i * 2.4f), near.Z))
        .First(at => EliteAffixChecks.OpenAround(world, at, 25f));

    static void Heal(Session s)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[HpMax] = 1e12f;
            player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
        }
    }

    static Monster Spawn(Session s, (World World, Vector3D At) arena, ActorSno sno, float angle)
    {
        lock (s.Game.UpdateLock)
            return (Monster)arena.World.SpawnMonster(sno, new Vector3D(arena.At.X + 18f * MathF.Cos(angle), arena.At.Y + 18f * MathF.Sin(angle), arena.At.Z));
    }

    static HashSet<int> PowersThatHit(Session s, long since) => PilotTrace.Query(since, s.Bot0.Player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 100000)
        .Events.Where(e => (string)e.Data["dir"] == "in").Select(e => (int)e.Data["power"]).ToHashSet();

    static bool Kill(Session s, World world, Monster boss)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            var attack = new AttackPayload(new PowerContext { World = world, User = player, PowerSNO = Melee }) { Targets = new TargetList { Actors = { boss } } };
            attack.AddDamage(1e15f, 0f, DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.Physical);
            new HitPayload(attack, false, boss).Apply();
        }
        return s.WaitUntil(() => boss.Dead, TimeSpan.FromSeconds(3));
    }

    static bool GoneAfterDeath(Session s, World world, Monster boss)
    {
        var died = Kill(s, world, boss);
        var clean = s.WaitUntil(() => Leftovers(world, boss).Count == 0, TimeSpan.FromSeconds(7));
        return Scenarios.Expect(died && clean, $"{boss.SNO} dies and leaves nothing behind ({(died ? "dead" : "alive")}, left {string.Join(", ", Leftovers(world, boss).Select(a => a.SNO))})");
    }

    static bool Webbed(World world, Actor hero, Monster boss, int power) => hero.Attributes[GameAttributes.Slow] &&
        world.GetActorsBySNO(power == SpiderWebSpit ? ActorSno._spider_web : ActorSno._mistressofpain_webpatch)
            .Any(web => web is EffectActor e && e.Context.User == boss && PowerMath.Distance2D(web.Position, hero.Position) <= (power == SpiderWebSpit ? 6f : 4f) + hero.HitRadius);

    // The boss's own brain picks: it must use a signature power on the hero, and keep fighting after it.
    static bool NaturalFights(Session s, (World World, Vector3D At) arena)
    {
        var ok = true;
        foreach (var sno in Bosses)
        {
            var warnings = BotLogTarget.WarningCount;
            Heal(s);
            var boss = Spawn(s, arena, sno, 0f);
            var powers = Signature(boss);
            var unhandled = BotLogTarget.WarningsSince(warnings).Where(w => w.Contains("Unhandled boss type")).ToArray();
            ok &= Scenarios.Expect(unhandled.Length == 0 && powers.Length >= 2, $"{sno} has its own powers ({string.Join(", ", powers)}{string.Concat(unhandled)})");
            var brain = (MonsterBrain)boss.Brain;
            var used = new HashSet<int>();
            void Watch() => used.UnionWith(brain.PresetPowers.Where(p => p.Key != Melee && p.Value.CooldownTimer != null).Select(p => p.Key));
            s.WaitUntil(() => { Watch(); return used.Count >= 2 || powers.Length == 0; }, TimeSpan.FromSeconds(25));
            ok &= Scenarios.Expect(used.Count >= 2 && used.All(powers.Contains), $"{sno} goes from one of its powers to the next on a hero ({string.Join(", ", used)})");
            ok &= GoneAfterDeath(s, arena.World, boss);
        }
        return ok;
    }

    // Urzael's burning beams are narrow: each cast must send its first one onto a hero who stands still.
    // On its own, because the blows of the other bosses would throw the hero off the spot.
    static bool BurningBeams(Session s, (World World, Vector3D At) arena)
    {
        const int casts = 24;
        const float halfWidth = 3f, halfLength = 13.1f;
        var player = s.Bot0.Player;
        Heal(s);
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var bosses = Enumerable.Range(0, casts).Select(i => Spawn(s, arena, ActorSno._x1_urzael_boss, i * MathF.Tau / casts)).ToList();
        var beams = new Dictionary<Actor, float>();
        lock (s.Game.UpdateLock)
            foreach (var boss in bosses)
            {
                boss.Brain.DeActivate();
                arena.World.PowerManager.RunPower(boss, PowerLoader.CreateImplementationForPowerSNO(BurningDebris), player, player.Position);
            }
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                foreach (var beam in arena.World.GetActorsBySNO(ActorSno._x1_urzael_ceilingdebris_beam_telegraph_shadow).OfType<EffectActor>().OrderBy(b => b.GlobalID))
                {
                    if (beams.ContainsKey(beam.Context.User)) continue;
                    var along = new Vector3D(MathF.Cos(beam.FacingAngle) * halfLength, MathF.Sin(beam.FacingAngle) * halfLength, 0f);
                    beams[beam.Context.User] = MonsterAffixHelpers.DistanceToSegment2D(player.Position, beam.Position - along, beam.Position + along);
                }
            return beams.Count == casts;
        }, TimeSpan.FromSeconds(5));
        var isHit = s.WaitUntil(() => PowersThatHit(s, since).Contains(BurningDebris), TimeSpan.FromSeconds(5));
        lock (s.Game.UpdateLock)
            foreach (var boss in bosses) boss.Destroy();
        s.WaitUntil(() => bosses.All(boss => Leftovers(arena.World, boss).Count == 0), TimeSpan.FromSeconds(5));
        var wide = beams.Values.Where(d => d > halfWidth + 0.01f).ToList();
        return Scenarios.Expect(isHit && beams.Count == casts && wide.Count == 0,
            $"{BurningDebris}: the first burning beam falls on the hero in {beams.Count - wide.Count} of {casts} casts and {(isHit ? "hurts" : "does not hurt")} them (missed by: {string.Join(", ", wide.Select(d => $"{d - halfWidth:0.0}"))})");
    }

    // Every other power of every boss reaches the hero, with all bosses casting at once.
    static bool EveryPower(Session s, (World World, Vector3D At) arena)
    {
        var player = s.Bot0.Player;
        Heal(s);
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var errors = BotLogTarget.ErrorCount;
        var casters = Bosses.Select((sno, i) => (Boss: Spawn(s, arena, sno, i * MathF.Tau / Bosses.Length), Left: new Queue<int>())).ToList();
        foreach (var (boss, left) in casters)
        {
            boss.Brain.DeActivate();
            foreach (var power in Signature(boss).Where(p => p != BurningDebris)) left.Enqueue(power);
        }
        var running = new Dictionary<Monster, (int Power, long Since)>();
        var reached = new HashSet<(ActorSno, int)>();
        var missed = new List<string>();
        var clock = Stopwatch.StartNew();
        s.WaitUntil(() =>
        {
            var hits = PowersThatHit(s, since);
            foreach (var (boss, left) in casters)
            {
                if (running.TryGetValue(boss, out var now))
                {
                    var done = now.Power is WebPatch or SpiderWebSpit ? Webbed(arena.World, player, boss, now.Power) : hits.Contains(now.Power == Spiders ? SpiderBlast : now.Power);
                    if (!done && clock.ElapsedMilliseconds - now.Since < 14000) continue;
                    if (done) reached.Add((boss.SNO, now.Power)); else missed.Add($"{boss.SNO} {now.Power} from {PowerMath.Distance2D(boss.Position, player.Position):0} away");
                    running.Remove(boss);
                }
                if (!left.TryDequeue(out var next)) continue;
                lock (s.Game.UpdateLock)
                {
                    SetHealth(boss, 1f);
                    var angle = MathF.Tau * Array.IndexOf(Bosses, boss.SNO) / Bosses.Length;
                    // Plagued may center on the caster or the hero. Stand within the pool radius of both.
                    var reach = next == 231115 ? 5f : boss.HitRadius + player.HitRadius + 3f;
                    boss.Snap(new Vector3D(player.Position.X + reach * MathF.Cos(angle), player.Position.Y + reach * MathF.Sin(angle), player.Position.Z));
                    boss.World.PowerManager.RunPower(boss, PowerLoader.CreateImplementationForPowerSNO(next), player, player.Position);
                }
                running[boss] = (next, clock.ElapsedMilliseconds);
            }
            return running.Count == 0;
        }, TimeSpan.FromSeconds(80));
        var ok = Scenarios.Expect(missed.Count == 0 && reached.Count >= 2 * Bosses.Length, $"{reached.Count} powers reach the hero (missed: {string.Join(", ", missed)}; {clock.ElapsedMilliseconds / 1000} s)");
        Heal(s);
        foreach (var (boss, _) in casters) ok &= Scenarios.Expect(Kill(s, arena.World, boss), $"{boss.SNO} can be killed while it casts");
        var clean = s.WaitUntil(() => casters.All(c => Leftovers(arena.World, c.Boss).Count == 0), TimeSpan.FromSeconds(7));
        ok &= Scenarios.Expect(clean, $"no projectile, pool or spiderling outlives its boss ({string.Join(", ", casters.SelectMany(c => Leftovers(arena.World, c.Boss)).Select(a => a.SNO))})");
        var logged = BotLogTarget.ErrorsSince(errors).Where(e => !(e.StartsWith("Game: took [", StringComparison.Ordinal) && e.Contains("ms] more than Game.UpdateFrequency ["))).ToArray();
        return ok & Scenarios.Expect(logged.Length == 0, $"no server error ({string.Join(" | ", logged.Take(3))})");
    }
}
