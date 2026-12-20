using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

/// <summary>
/// Elites carry Electrified, Molten and Missile Dampening for as long as they live, all over the map, but effects and
/// projectiles were only updated (and so only timed out) near a hero: in trout_town they piled up by the thousand and
/// game updates took seconds (#204). Elites far from the hero must leave nothing behind, effects the hero walks away
/// from must still end, and a pack's effects stay few, cheap and end with the pack.
/// </summary>
internal static class AffixLoadChecks
{
    const int FarElites = 60, PackElites = 12;

    /// <summary>The longest-lived effect of these affixes (a Molten trail) lasts 3.5 s.</summary>
    static readonly TimeSpan Expiry = TimeSpan.FromSeconds(7);

    static readonly string[] Affixes = { "Electrified", "Molten", "Missile Dampening" };

    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur, HpMax = GameAttributes.Hitpoints_Max,
        HpMaxTotal = GameAttributes.Hitpoints_Max_Total;

    public static bool Run(Options o)
    {
        var errorsBefore = BotLogTarget.ErrorCount;
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = player.World;
        if (!Scenarios.Expect(world.SNO == WorldSno.trout_town, $"the hero starts in trout_town (got {world.SNO})")) return false;

        // Where monsters roam, so elites stand in the open. The hero's own spot and the one it leaves for are far apart.
        var spots = world.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[GameAttributes.TeamID] is 9 or 10 && !m.Attributes[GameAttributes.Untargetable])
            .Select(m => new Vector3D(m.Position)).ToList();
        var arena = spots.FirstOrDefault(p => EliteAffixChecks.OpenAround(world, p, 16f));
        var away = arena == null ? null : spots.Where(p => Dist(p, arena) > 350f).OrderBy(p => Dist(p, arena)).FirstOrDefault();
        var far = arena == null || away == null ? new() : spots.Where(p => Dist(p, arena) > 200f && Dist(p, away) > 200f).ToList();
        if (!Scenarios.Expect(far.Count > 0, $"found an arena, a spot away from it and {far.Count} spots far from both")) return false;

        lock (s.Game.UpdateLock)
        {
            // The map's own monsters would fight the hero and run their own affixes: leave only the elites under test.
            foreach (var m in world.Actors.Values.OfType<Monster>().Where(m => m.Attributes[GameAttributes.TeamID] is 9 or 10).ToList()) m.Destroy();
            player.Attributes[HpMax] = 5000000f;
            player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
            player.Attributes.BroadcastChangedIfRevealed();
            player.Teleport(arena);
        }
        s.WaitUntil(() => Dist(player.Position, arena) < 10f && Effects(world).Count == 0, Expiry);

        var ok = FarFromHeroes(s, world, far);
        ok &= EffectEndsFarFromHeroes(s, player, world, far[0]);
        ok &= WalkAway(s, player, world, arena!, away!);
        ok &= PackDies(s, player, world, arena!);

        var errors = BotLogTarget.ErrorsSince(errorsBefore)
            .Where(e => !(e.StartsWith("Game: took [", StringComparison.Ordinal) && e.Contains("ms] more than Game.UpdateFrequency ["))).ToArray();
        ok &= Scenarios.Expect(errors.Length == 0, $"affixload: zero non-timing server errors ({string.Join(" | ", errors)})");
        return ok;
    }

    /// <summary>Elites no hero is near: nobody sees their bolts, trails and bubbles, so they make none.</summary>
    static bool FarFromHeroes(Session s, World world, List<Vector3D> far)
    {
        var before = world.Actors.Count;
        var elites = Spawn(s, world, Enumerable.Range(0, FarElites).Select(i => far[i * far.Count / FarElites]));
        s.Game.WorstUpdateWorkMs = -1;
        Thread.Sleep(TimeSpan.FromSeconds(15));
        var worst = s.Game.WorstUpdateWorkMs;
        var effects = Effects(world);
        var ok = Scenarios.Expect(effects.Count == 0,
            $"{FarElites} elites far from the hero leave no effects after 15 s (got {Describe(effects)}; world actors {before} -> {world.Actors.Count}, worst update {worst} ms)");
        lock (s.Game.UpdateLock) elites.ForEach(m => m.Destroy());
        return ok;
    }

    /// <summary>Any power's effect or projectile ends on time, with its OnTimeout, wherever the heroes are.</summary>
    static bool EffectEndsFarFromHeroes(Session s, Actor hero, World world, Vector3D pos)
    {
        int timeouts = 0;
        EffectActor effect;
        Projectile bolt;
        lock (s.Game.UpdateLock)
        {
            var ctx = new PowerContext { World = world, User = hero, PowerSNO = 81420 };
            effect = ctx.SpawnEffect(ActorSno._monsteraffix_molten_trail, new Vector3D(pos), 0, ctx.WaitSeconds(1f));
            effect.OnTimeout = () => Interlocked.Increment(ref timeouts);
            bolt = new Projectile(ctx, ActorSno._wizard_chargedbolt_projectile, pos);
            bolt.OnTimeout = () => Interlocked.Increment(ref timeouts);
            bolt.Launch(new Vector3D(pos.X + 20f, pos.Y, pos.Z), 0.35f);
        }
        var gone = s.WaitUntil(() => effect.World == null && bolt.World == null, Expiry);
        Thread.Sleep(300);
        return Scenarios.Expect(gone && timeouts == 2 && Effects(world).Count == 0,
            $"an effect and a projectile far from the hero time out once each (gone={gone}, timeouts={timeouts}, left {Describe(Effects(world))})");
    }

    /// <summary>A pack next to the hero uses its affixes; once the hero is gone, so are they.</summary>
    static bool WalkAway(Session s, Actor hero, World world, Vector3D arena, Vector3D away)
    {
        var pack = Spawn(s, world, Around(arena));
        var seen = new HashSet<ActorSno>();
        s.WaitUntil(() =>
        {
            seen.UnionWith(Effects(world).Select(a => a.SNO));
            return seen.Contains(ActorSno._wizard_chargedbolt_projectile) && seen.Contains(ActorSno._monsteraffix_molten_trail) &&
                   seen.Contains(ActorSno._monsteraffix_missiledampening_dist);
        }, TimeSpan.FromSeconds(10));
        var ok = Scenarios.Expect(seen.Contains(ActorSno._wizard_chargedbolt_projectile) && seen.Contains(ActorSno._monsteraffix_molten_trail) &&
                                  seen.Contains(ActorSno._monsteraffix_missiledampening_dist),
            $"a pack next to the hero fires bolts, leaves molten trails and raises bubbles (saw {string.Join(", ", seen)})");
        lock (s.Game.UpdateLock) ((DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player)hero).Teleport(away);
        ok &= Scenarios.Expect(s.WaitUntil(() => Dist(hero.Position, away) < 10f && Effects(world).Count == 0, Expiry),
            $"the pack's effects end after the hero leaves (left {Describe(Effects(world))})");
        Thread.Sleep(3000);
        ok &= Scenarios.Expect(Effects(world).Count == 0, $"the pack makes no new ones while no hero is near (got {Describe(Effects(world))})");
        lock (s.Game.UpdateLock)
        {
            ((DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player)hero).Teleport(arena);
            foreach (var m in pack.Where(m => m.World != null)) m.Destroy();
        }
        s.WaitUntil(() => Dist(hero.Position, arena) < 10f, Expiry);
        return ok;
    }

    /// <summary>A pack fighting the hero: effects stay few, updates stay cheap, and all of it ends with the pack.</summary>
    static bool PackDies(Session s, Actor hero, World world, Vector3D arena)
    {
        var pack = Spawn(s, world, Around(arena));
        Thread.Sleep(4000); // every effect's lifetime: from here on as many end as start
        long budgetMs = 2 * s.Game.UpdateFrequency, worstMs = 0;
        int early = 0, late = 0;
        for (var attempt = 0; attempt < 2; attempt++) // a busy host can deschedule one update: measure once more
        {
            s.Game.WorstUpdateWorkMs = -1;
            early = Peak(world, TimeSpan.FromSeconds(4));
            late = Peak(world, TimeSpan.FromSeconds(8));
            worstMs = s.Game.WorstUpdateWorkMs;
            if (worstMs < budgetMs) break;
        }
        var ok = Scenarios.Expect(worstMs >= 0 && worstMs < budgetMs, $"updates with {PackElites} affixed elites fighting the hero stay below {budgetMs} ms (worst {worstMs} ms)");
        // At most 8 bolts in the air with their impacts, 5 trails and 2 bubbles per elite.
        ok &= Scenarios.Expect(late is > 0 and <= PackElites * 15 && late <= early * 2, $"the pack's effects stop growing (at most {early}, then {late})");

        lock (s.Game.UpdateLock)
            foreach (var m in pack.Where(m => m.World != null && !m.Dead))
            {
                var death = new DeathPayload(new PowerContext { World = world, User = hero }, DamageType.Physical, m, false);
                if (death.Successful) m.Dead = true;
                death.Apply();
            }
        ok &= Scenarios.Expect(Effects(world).Any(a => a.SNO == ActorSno._monsteraffix_molten_deathstart_proxy), "the dead Molten elites leave their bomb");
        ok &= Scenarios.Expect(s.WaitUntil(() => Effects(world).Count == 0, Expiry), $"nothing is left of the pack's effects after it died (left {Describe(Effects(world))})");
        bool Buffed(Actor m) => world.BuffManager.HasBuff<MonsterAffixElectrified.LightningsBuff>(m) || world.BuffManager.HasBuff<MonsterAffixMolten.MoltenBuff>(m);
        ok &= Scenarios.Expect(s.WaitUntil(() => pack.All(m => m.World == null && !Buffed(m)), TimeSpan.FromSeconds(15)), "the dead elites and their affix buffs are gone");
        return ok;
    }

    static List<Monster> Spawn(Session s, World world, IEnumerable<Vector3D> positions)
    {
        var elites = new List<Monster>();
        lock (s.Game.UpdateLock)
            foreach (var pos in positions)
            {
                var m = new Champion(world, ActorSno._zombie_a, new TagMap());
                m.GroupId = 204000;
                m.EnterWorld(pos);
                MonsterAffixGenerator.Generate(m, 1, Affixes[elites.Count % Affixes.Length]);
                elites.Add(m);
            }
        return elites;
    }

    static IEnumerable<Vector3D> Around(Vector3D center) => Enumerable.Range(0, PackElites).Select(i =>
        new Vector3D(center.X + 10f * MathF.Cos(i * MathF.Tau / PackElites), center.Y + 10f * MathF.Sin(i * MathF.Tau / PackElites), center.Z));

    static int Peak(World world, TimeSpan time)
    {
        var until = DateTime.UtcNow + time;
        var peak = 0;
        while (DateTime.UtcNow < until)
        {
            peak = Math.Max(peak, Effects(world).Count);
            Thread.Sleep(100);
        }
        return peak;
    }

    /// <summary>The world's effects that are meant to end (a few permanent ones are scenery).</summary>
    static List<Actor> Effects(World world) =>
        world.Actors.Values.Where(a => a is EffectActor { Timeout: not null } or Projectile).ToList();

    static string Describe(List<Actor> effects) => effects.Count == 0 ? "none" :
        $"{effects.Count}: " + string.Join(", ", effects.GroupBy(a => a.SNO).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Count()} {g.Key}"));

    static float Dist(Vector3D a, Vector3D b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
