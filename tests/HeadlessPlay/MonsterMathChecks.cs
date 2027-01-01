using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Damage worked out by hand, against the life a hero really loses (#512). The figures are written out from the 2.8.0 tables
// (19760 monster levels, 256027 difficulties, AttributeModifiers 55 and 4) so that a mistake in reading them can't hide here.
internal static class MonsterMathChecks
{
    private const int Swing = 30592, Blows = 300;
    private static readonly Dictionary<int, (float Damage, float Life)> Level = new()
    {
        [1] = (3.8427799f, 4.7756624f), [10] = (23.603148f, 73.64065f), [26] = (228.02061f, 1110.2577f),
        [35] = (467.8433f, 3629.1953f), [60] = (7925.3203f, 123865.12f), [70] = (63632.484f, 785159.25f),
    };
    private static readonly (float Damage, float Life)[] Difficulty = { (1f, 1f), (1.3f, 2f), (1.885f, 3.2f), (2.73325f, 5.12f), (3.9632125f, 8.192f) };

    private static Monster Plain(World world, ActorSno sno) => new(world, sno, new TagMap());

    // A monster, its share of the level's damage and of the life, and what we make of its rank.
    private static readonly (string Name, Func<World, Monster> Make, float Damage, float Life)[] Cases =
    {
        ("Risen", w => Plain(w, ActorSno._zombieskinny_a), 0.3f, 0.75f),
        ("walking corpse", w => Plain(w, ActorSno._zombie_a), 0.4f, 2f),
        ("crawling torso", w => Plain(w, ActorSno._zombiecrawler_a), 0.25f, 0.25f),
        ("skeleton", w => Plain(w, ActorSno._skeleton_a), 0.5f, 0.7f),
        ("skeletal archer", w => Plain(w, ActorSno._skeletonarcher_a), 0.35f, 0.6f),
        ("unburied", w => Plain(w, ActorSno._unburied_a), 0.45f, 3.8f),
        ("fallen", w => Plain(w, ActorSno._fallengrunt_a), 1f, 0.35f),
        ("fallen hound", w => Plain(w, ActorSno._fallenhound_a), 1.2f, 2f),
        ("dark cultist", w => Plain(w, ActorSno._triunecultist_a), 1.25f, 0.5f),
        ("savage beast", w => Plain(w, ActorSno._beast_a), 0.7f, 4.5f),
        ("dune thresher", w => Plain(w, ActorSno._sandmonster_a), 0.6f, 3f),
        ("demon trooper", w => Plain(w, ActorSno._demontrooper_a), 0.6f, 0.75f),
        ("Westmarch skeleton", w => Plain(w, ActorSno._x1_skeleton_westmarch_a), 0.85f, 0.85f),
        ("champion Risen", w => new Champion(w, ActorSno._zombieskinny_a, new TagMap()), 0.3f * 2.5f, 0.75f * 4f),
        ("rare Risen", w => new Rare(w, ActorSno._zombieskinny_a, new TagMap()), 0.3f * 3.5f, 0.75f * 5f),
        ("rare Risen's minion", w => new RareMinion(w, ActorSno._zombieskinny_a, new TagMap()), 0.3f * 1.5f, 0.75f * 3f),
        ("Butcher", w => new Boss(w, ActorSno._butcher, new TagMap()), 2f, 70f),
    };

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try { return Table(o) & Party(o) & Fight(o); }
        finally { PilotTrace.Enabled = was; }
    }

    private static Session Start(Options o, int level, int difficulty)
    {
        var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, "Wizard", $"mth{Guid.NewGuid():N}"[..20]) }, act: 0, quest: 87700, step: -1, level: level, difficulty: difficulty);
        s.JoinAll(TimeSpan.FromSeconds(90));
        lock (s.Game.UpdateLock)
        {
            s.Game.InitialMonsterLevel = level;
            s.Game.UpdateLevel(level);
            Endure(s.Bot0.Player);
        }
        return s;
    }

    private static void Endure(Player hero)
    {
        hero.Attributes[GameAttributes.Cannot_Dodge] = true;
        hero.Attributes[GameAttributes.Hitpoints_Max] = 1e7f;
        hero.Attributes[GameAttributes.Hitpoints_Cur] = 1e7f;
    }

    // Armor of 50 a monster level halves a blow, and so does resistance of 5 a level.
    private static float Passes(Player hero, int level) =>
        50f * level / (50f * level + hero.Attributes[GameAttributes.Armor_Total]) *
        (5f * level / (5f * level + hero.Attributes[GameAttributes.Resistance_Total, (int)DamageType.Physical.HitEffect]));

    // The life each blow of this monster takes.
    private static List<double> Lost(World world, Monster monster, Player hero, int blows)
    {
        var lost = new List<double>(blows);
        for (var i = 0; i < blows; i++)
        {
            hero.Attributes[GameAttributes.Hitpoints_Cur] = 1e6f;
            new PowerContext { World = world, User = monster, PowerSNO = Swing }.WeaponDamage(hero, 1f, DamageType.Physical);
            lost.Add(1e6 - hero.Attributes[GameAttributes.Hitpoints_Cur]);
        }
        return lost;
    }

    static bool Table(Options o)
    {
        var ok = true;
        foreach (var (level, difficulty) in new[] { (1, 0), (1, 1), (10, 0), (10, 1), (26, 1), (35, 2), (60, 3), (70, 4) })
        {
            using var s = Start(o, level, difficulty);
            var hero = s.Bot0.Player;
            var world = hero.World;
            var wrong = new List<string>();
            lock (s.Game.UpdateLock)
            {
                foreach (var (name, make, damage, life) in Cases)
                {
                    var monster = make(world);
                    monster.EnterWorld(new Vector3D(hero.Position.X + 3f, hero.Position.Y, hero.Position.Z));
                    monster.Brain?.DeActivate();

                    // Twice: what a level-up or another hero joining works out again must be the same.
                    foreach (var when in new[] { "new", "worked out again" })
                    {
                        if (when != "new" && monster is Champion or Rare or RareMinion) continue;
                        if (when != "new") monster.UpdateStats();
                        var full = monster.Attributes[GameAttributes.Hitpoints_Max_Total];
                        var one = Level[level].Life * Difficulty[difficulty].Life * life;
                        if (full < one * 0.999f || full > 2f * one * 1.001f)
                            wrong.Add($"{name} ({when}) has {full:0.0} life, by hand {one:0.0} to {2 * one:0.0}");
                    }

                    var blow = Level[level].Damage * Difficulty[difficulty].Damage * damage * Passes(hero, level);
                    var lost = Lost(world, monster, hero, Blows);
                    // The attribute holds a million with a grain of a sixteenth.
                    if (lost.Min() < blow * 0.999 - 0.07 || lost.Max() > 2 * blow * 1.001 + 0.07 || Math.Abs(lost.Average() / (1.5 * blow) - 1) > 0.05)
                        wrong.Add($"{name} takes {lost.Min():0.00} to {lost.Max():0.00}, {lost.Average():0.00} on average, by hand {blow:0.00} to {2 * blow:0.00}, {1.5 * blow:0.00}");
                    monster.Destroy();
                }
            }
            ok &= Scenarios.Expect(wrong.Count == 0, $"level {level}, difficulty {difficulty}: {Cases.Length} monsters, {Blows} blows each, take what the data says by hand" +
                (wrong.Count == 0 ? "" : $": {string.Join("; ", wrong)}"));

            if (level != 60) continue;
            lock (s.Game.UpdateLock)
            {
                var risen = Plain(world, ActorSno._zombieskinny_a);
                risen.EnterWorld(new Vector3D(hero.Position.X + 3f, hero.Position.Y, hero.Position.Z));
                risen.Brain?.DeActivate();
                var physical = (int)DamageType.Physical.HitEffect;
                foreach (var (armor, resistance, share) in new[] { (0f, 0f, 1f), (3000f, 0f, 0.5f), (0f, 300f, 0.5f), (3000f, 300f, 0.25f), (9000f, 900f, 0.0625f) })
                {
                    hero.Attributes[GameAttributes.Armor_Bonus_Item] += armor - hero.Attributes[GameAttributes.Armor_Total];
                    hero.Attributes[GameAttributes.Resistance, physical] += resistance - hero.Attributes[GameAttributes.Resistance_Total, physical];
                    var full = Level[60].Damage * Difficulty[3].Damage * 0.3f * 1.5f;
                    var mean = Lost(world, risen, hero, Blows).Average() / full;
                    ok &= Scenarios.Expect(Math.Abs(mean / share - 1) < 0.05,
                        $"level 60: with {hero.Attributes[GameAttributes.Armor_Total]:0} armor and {hero.Attributes[GameAttributes.Resistance_Total, physical]:0} resistance {mean:P1} of a blow gets through (by hand {share:P1})");
                }
                risen.Destroy();
            }
        }
        return ok;
    }

    static bool Party(Options o)
    {
        using var s = Start(o, 10, 2);
        var world = s.Bot0.Player.World;
        var ok = true;
        lock (s.Game.UpdateLock)
        {
            var risen = Plain(world, ActorSno._zombieskinny_a);
            var life = risen.Attributes[GameAttributes.Hitpoints_Max_Total];
            foreach (var (heroes, damage, health) in new[] { (2, 1.1f, 1.95f), (4, 1.3f, 3.85f), (3, 1.2f, 2.9f), (1, 1f, 1f) })
            {
                risen.UpdatePartyScaling(heroes);
                var gotDamage = risen.Attributes[GameAttributes.Damage_Weapon_Min, 0] / (23.603148f * 1.885f * 0.3f);
                var gotLife = risen.Attributes[GameAttributes.Hitpoints_Max_Total] / life;
                ok &= Scenarios.Expect(MathF.Abs(gotDamage / damage - 1f) < 0.001f && MathF.Abs(gotLife / health - 1f) < 0.001f,
                    $"Expert, {heroes} heroes: a Risen has x{gotDamage:0.00} damage and x{gotLife:0.00} life (by hand x{damage:0.00} and x{health:0.00})");
            }
        }
        return ok;
    }

    // Left to fight: each blow of three Risen on a hero who just stands there, on Normal and on Hard.
    static bool Fight(Options o)
    {
        var ok = true;
        foreach (var difficulty in new[] { 0, 1 })
        {
            using var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, "Wizard", $"mth{Guid.NewGuid():N}"[..20]) }, act: 0, quest: 87700, step: -1, level: 1, difficulty: difficulty);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var hero = s.Bot0.Player;
            var life = hero.Attributes[GameAttributes.Hitpoints_Max_Total];
            var blow = Level[1].Damage * Difficulty[difficulty].Damage * 0.3f * Passes(hero, 1);
            long since;
            lock (s.Game.UpdateLock)
            {
                foreach (var m in hero.World.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
                Endure(hero);
                since = PilotTrace.Query(long.MaxValue, hero.Toon.Name, null, null, 0).Item2;
                for (var i = 0; i < 3; i++)
                    hero.World.SpawnMonster(ActorSno._zombieskinny_a, new Vector3D(hero.Position.X + 8f * MathF.Cos(i * 2.1f), hero.Position.Y + 8f * MathF.Sin(i * 2.1f), hero.Position.Z));
            }
            List<float> Hits() => PilotTrace.Query(since, hero.Toon.Name, new HashSet<string> { "hit" }, null, 0, 10000).Events
                .Where(e => (string)e.Data["dir"] == "in" && (int)e.Data["power"] == Swing && (string)e.Data["outcome"] == "Hit")
                .Select(e => Convert.ToSingle(e.Data["dmg"])).ToList();
            s.WaitUntil(() => Hits().Count >= 30, TimeSpan.FromSeconds(40));
            var hits = Hits();
            ok &= Scenarios.Expect(hits.Count >= 30 && hits.Min() > blow - 0.06f && hits.Max() < 2f * blow + 0.06f,
                $"difficulty {difficulty}: {hits.Count} blows in a fight with three Risen take {hits.DefaultIfEmpty().Min():0.0} to {hits.DefaultIfEmpty().Max():0.0} (by hand {blow:0.00} to {2 * blow:0.00}): " +
                $"a new level 1 hero with {life:0} life falls after about {life / (1.5f * blow):0}");
        }
        return ok;
    }
}
