using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

// Every trap of the game data goes off on the hero who walks up to it, and does what its power's formulas say (#388).
internal static class TrapChecks
{
    private const int PowerTag = 66176;
    private const int Level = 60;

    // Strike: seconds from the hero's step to the blow. Radius: yards. Hits: how often one trap hurts who stays in it.
    private sealed record Expected(float Strike, float Radius, int Hits = 1, bool Half = false, bool Stuns = false, float Later = 0f);

    private static readonly Dictionary<int, Expected> Damaging = new()
    {
        [102874] = new(1.9f, 15f),
        [91261] = new(124 / 60f, 10f, Half: true),
        [95387] = new(130 / 60f, 10f, Half: true),
        [175069] = new(40 / 60f, 25f),
        [122327] = new(5f, 9f),
        [189864] = new(0f, 7f, Hits: 4),
        [234539] = new(0.8f, 15f),
        [321168] = new(0.5f + 2 / 60f, 8f),
        [330593] = new(1f, 5f),
        [442208] = new(1f, 4f),
        [330129] = new(1f, 5f, Hits: 21, Later: 17f),
        [292865] = new(1f, 5f),
    };

    // The cathedral's own: a hero breaks them, and monsters alone are hurt.
    private static readonly Dictionary<int, Expected> OnMonsters = new()
    {
        [30209] = new(1.2f, 12f, Stuns: true),
        [186216] = new(1.4f, 18f, Stuns: true),
    };

    private static readonly Dictionary<int, (ActorSno[] Kinds, int Min, int Max)> Spawning = new()
    {
        [292865] = (new[] { ActorSno._x1_portalguardianminion_melee_a, ActorSno._x1_portalguardianminion_ranged_a }, 3, 8),
        [433150] = (new[] { ActorSno._p4_forest_zombie_male_skeleton_a }, 10, 12),
        [435467] = (new[] { ActorSno._scavenger_a }, 10, 12),
    };

    // No damage in its formulas, and no level holds it.
    private const int CatacombRunes = 267289;

    private static List<(ActorSno Sno, int Power)> Traps() => MPQStorage.Data.Assets[SNOGroup.Actor].Values
        .Where(a => a.Data is ActorData d && d.Type is ActorType.Gizmo or ActorType.Monster && d.TagMap != null && d.TagMap.ContainsKey(ActorKeys.GizmoGroup) &&
                    d.TagMap[ActorKeys.GizmoGroup] == GizmoGroup.ProximityTriggered)
        .Select(a => ((ActorSno)a.SNOId, ((ActorData)a.Data).TagMap.TagMapEntries.FirstOrDefault(t => t.TagID == PowerTag)?.Int ?? -1))
        .Where(t => t.Item2 > 0 && t.Item2 != CatacombRunes).OrderBy(t => t.Item1).ToList();

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            // A wizard has no shield to block with.
            var heroes = new[] { "trp", "trm" }.Select((name, i) => HostSetup.EnsureToon(o, i, "Wizard", $"{name}{Guid.NewGuid():N}")).ToList();
            var results = Task.WhenAll(Task.Run(() => OnTheHero(o, heroes[0])), Task.Run(() => OnMonstersAround(o, heroes[1]))).Result;
            return results.All(r => r);
        }
        finally { PilotTrace.Enabled = was; }
    }

    private static Session Start(Options o, Toon hero)
    {
        var s = new Session(o, new List<Toon> { hero }, act: 0, quest: 87700, step: -1, level: Level);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return s;
    }

    private static Actor Place(Session s, ActorSno sno, Vector3D at, float angle = 0f)
    {
        var actor = ActorFactory.Create(s.Bot0.Player.World, sno, new TagMap());
        actor.AdjustPosition = false;
        actor.SetFacingRotation(angle);
        actor.EnterWorld(at);
        return actor;
    }

    private static void Endless(Actor actor)
    {
        actor.Attributes[GameAttributes.Hitpoints_Max] = 1e7f;
        actor.Attributes[GameAttributes.Hitpoints_Cur] = 1e7f;
    }

    static bool OnTheHero(Options o, Toon hero)
    {
        using var s = Start(o, hero);
        var bot = s.Bot0;
        var player = bot.Player;
        var spot = new Vector3D(player.Position.X, player.Position.Y, player.Position.Z);
        var traps = Traps();
        var known = Damaging.Keys.Union(Spawning.Keys).ToHashSet();
        var ok = Scenarios.Expect(traps.Count == 20 && traps.All(t => known.Contains(t.Power)) && known.All(p => traps.Any(t => t.Power == p)),
            $"the data holds {traps.Count} traps with {traps.Select(t => t.Power).Distinct().Count()} powers, all of them known here");

        // All on one spot, with the hero's feet on the punji's side: each hit names its power.
        var stands = new List<Actor>();
        lock (s.Game.UpdateLock)
        {
            Endless(player);
            player.Teleport(new Vector3D(spot.X + 600f, spot.Y, spot.Z));
            foreach (var trap in traps) stands.Add(Place(s, trap.Sno, spot, 1f));
            player.Teleport(new Vector3D(spot.X + 0.5f, spot.Y, spot.Z));
        }
        s.WaitUntil(() => stands.All(a => a.TryGetDynamicID(player, out _)), TimeSpan.FromSeconds(5));
        var turned = stands.ToDictionary(a => a, a => a.RotationW);
        var world = player.World;
        var before = world.Actors.Values.OfType<Monster>().Select(m => m.GlobalID).ToHashSet();
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var stepped = s.Game.TickCounter;
        var spawned = new Dictionary<uint, ActorSno>();
        for (var i = 0; i < 125; i++)
        {
            // Stay put, whatever the mines throw.
            lock (s.Game.UpdateLock)
            {
                Endless(player);
                // Taking the skills in turns it back on.
                player.Attributes[GameAttributes.Cannot_Dodge] = true;
                if (DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement.MovementHelpers.GetDistance(player.Position, spot) > 2f) player.Teleport(spot);
                foreach (var monster in world.Actors.Values.OfType<Monster>().Where(m => !before.Contains(m.GlobalID) && PowerMath.Distance2D(m.Position, spot) < 30f && spawned.TryAdd(m.GlobalID, m.SNO)))
                    monster.Brain?.DeActivate();
            }
            bot.MoveTo(new Vector3D(spot.X + i % 2, spot.Y, spot.Z));
            Thread.Sleep(100);
        }

        var hits = PilotTrace.Query(since, null, new HashSet<string> { "hit" }, null, 0, 100000).Events
            .Where(e => e.Hero == player.Toon.Name && (string)e.Data["dir"] == "in" && e.Data["outcome"] is "Hit")
            .ToLookup(e => (int)e.Data["power"]);
        foreach (var (power, want) in Damaging)
        {
            var count = traps.Count(t => t.Power == power);
            var got = hits[power].OrderBy(e => e.Tick).ToList();
            var first = got.Count == 0 ? -1f : (got[0].Tick - stepped) / 60f;
            ok &= Scenarios.Expect(got.Count == count * want.Hits && got.All(e => Convert.ToSingle(e.Data["dmg"]) > 0f),
                $"{PilotTrace.PowerName(power) ?? "?"} {power}: {count} trap(s) hurt the hero {got.Count} times of {count * want.Hits} ({string.Join(" ", got.Take(4).Select(e => e.Data["dmg"]))})");
            ok &= Scenarios.Expect(first >= want.Strike - 0.05f && first <= want.Strike + 0.6f, $"{power} strikes {first:0.00} s after the step (animation or formula: {want.Strike:0.00} s)");
        }
        foreach (var (power, (kinds, min, max)) in Spawning)
        {
            var count = traps.Count(t => t.Power == power);
            var out_ = spawned.Values.Count(kinds.Contains);
            ok &= Scenarios.Expect(out_ >= min * count && out_ <= max * count, $"{power}: {count} trap(s) bring out {out_} monsters ({min} to {max} each)");
        }
        ok &= Scenarios.Expect(stands.All(a => a.RotationW == turned[a]), "the traps stay turned the way they were built");
        return ok;
    }

    static bool OnMonstersAround(Options o, Toon hero)
    {
        using var s = Start(o, hero);
        var player = s.Bot0.Player;
        var world = player.World;
        var spot = player.Position;
        var kinds = Traps().Where(t => Damaging.ContainsKey(t.Power)).DistinctBy(t => t.Power).Select(t => (t.Sno, t.Power, Want: Damaging[t.Power]))
            .Append((ActorSno._trdun_cath_chandelier_trap, 30209, OnMonsters[30209]))
            .Append((ActorSno._trdun_cath_wallcollapse_01, 186216, OnMonsters[186216])).ToList();
        var scenes = new List<(int Power, Expected Want, Actor Trap, Monster Right, Monster Left, Monster Beyond)>();
        var stunned = new HashSet<Monster>();
        var ok = true;
        lock (s.Game.UpdateLock)
        {
            foreach (var (sno, power, want) in kinds)
            {
                // Out of each other's reach, and of the hero's.
                var at = new Vector3D(spot.X + 300f + scenes.Count % 4 * 90f, spot.Y + scenes.Count / 4 * 90f, spot.Z);
                var angle = scenes.Count * 0.7f;
                var trap = Place(s, sno, at, angle);
                var reach = MathF.Max(want.Radius, want.Later);
                Monster Stand(float distance, float side)
                {
                    var probe = (Monster)Place(s, ActorSno._zombie_a, at);
                    probe.Brain?.DeActivate();
                    Endless(probe);
                    var turn = angle + side * MathF.PI / 2f;
                    probe.Position = new Vector3D(at.X + (distance + probe.HitRadius) * MathF.Cos(turn), at.Y + (distance + probe.HitRadius) * MathF.Sin(turn), at.Z);
                    return probe;
                }
                // The punji's gate swings on the right of its facing.
                scenes.Add((power, want, trap, Stand(want.Radius - 1f, -1f), Stand(want.Radius - 1f, 1f), Stand(reach + 1f, -1f)));
            }
            foreach (var (power, _, trap, _, _, _) in scenes) world.PowerManager.RunPower(trap, power);
        }
        for (var i = 0; i < 125; i++)
        {
            lock (s.Game.UpdateLock)
                foreach (var scene in scenes)
                    foreach (var probe in new[] { scene.Right, scene.Left }.Where(p => p.Attributes[GameAttributes.Stunned])) stunned.Add(probe);
            Thread.Sleep(100);
        }
        float Lost(Monster m) => 1e7f - m.Attributes[GameAttributes.Hitpoints_Cur];
        foreach (var (power, want, _, right, left, beyond) in scenes)
        {
            ok &= Scenarios.Expect(Lost(right) > 0f && (want.Half ? Lost(left) == 0f : Lost(left) > 0f) && Lost(beyond) == 0f,
                $"{power} hurts monsters within {want.Radius} yards{(want.Half ? " on the side its gate swings" : "")} (right {Lost(right):0}, left {Lost(left):0}, beyond {Lost(beyond):0})");
            if (want.Stuns) ok &= Scenarios.Expect(stunned.Contains(right) && stunned.Contains(left), $"{power} stuns them");
        }

        // A pack lured under a log is worth what it is worth to a sword.
        var pack = new List<Monster>();
        var was = (player.Level, player.ExperienceNext);
        lock (s.Game.UpdateLock)
        {
            var at = new Vector3D(spot.X, spot.Y + 40f, spot.Z);
            for (var i = 0; i < 16; i++)
            {
                var zombie = (Monster)Place(s, ActorSno._zombie_a, at);
                zombie.Brain?.DeActivate();
                zombie.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
                pack.Add(zombie);
            }
            world.PowerManager.RunPower(Place(s, ActorSno._a2dun_cave_goatmen_dropping_log_trap, at), 175069);
        }
        s.WaitUntil(() => pack.All(z => z.Dead), TimeSpan.FromSeconds(3));
        Thread.Sleep(300);
        var drops = world.Actors.Values.OfType<Item>().Count(i => pack.Any(z => PowerMath.Distance2D(i.Position, z.Position) < 20f));
        ok &= Scenarios.Expect(pack.All(z => z.Dead) && (player.Level > was.Level || player.ExperienceNext < was.ExperienceNext) && drops > 0,
            $"a log kills {pack.Count(z => z.Dead)} of {pack.Count} weak zombies, with experience (level {was.Level} to {player.Level}, {was.ExperienceNext} to {player.ExperienceNext} left) and {drops} drops");
        return ok;
    }
}
