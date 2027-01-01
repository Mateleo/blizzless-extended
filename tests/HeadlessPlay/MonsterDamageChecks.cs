using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.LoginServer.Toons;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

// What monsters and their elite powers take from a hero is what the game data gives them, and so is the life they take it from.
internal static class MonsterDamageChecks
{
    private const int Level = 60, Hard = 1, Swing = 30592, Molten = 90314, Plagued = 231115, Illusionist = 264185;

    // The hits of each elite power, in the monster level's damage: from least to most.
    private static readonly Dictionary<int, (float Least, float Most)[]> Elite = new()
    {
        [Plagued] = new[] { (1.8f * 0.5f, 1.8f * 0.5f) },
        [231149] = new[] { (1.3f * 0.25f, 1.3f * 0.25f), (3.2f, 3.28f) },
        [120305] = new[] { (1.2f, 1.2f) },
        [156105] = new[] { (5.36f * 0.5f, 5.36f * 0.5f) },
        [222744] = new[] { (1f, 1f) },
        [81420] = new[] { (0.6f, 0.8f) },
        [285770] = new[] { (0.6f, 0.6f) },
        [Molten] = new[] { (12f, 12.8f) },
        [214791] = new[] { (2.16f, 2.16f) },
        [308318] = new[] { (1.6f, 2f) },
        [336179] = new[] { (0.9f, 1f) },
        [215757] = new[] { (4f, 4.4f) },
        [343527] = new[] { (0.896f * 0.5f, 0.896f * 0.5f) },
        [328053] = new[] { (0.5f, 0.5f) },
        [337107] = new[] { (1.2f, 1.8f) },
        [226497] = new[] { (4.8f * 0.2f, 4.8f * 0.2f) },
    };

    // Now and then these land as well, as the shells and the poison fly.
    private static readonly Dictionary<int, (float Least, float Most)> AlsoFair = new()
    {
        [Molten] = (2f * 0.5f, 2f * 0.5f),
        [308318] = (3f, 3f),
        [336179] = (0.4f, 0.55f),
        [215757] = (0.4f, 0.8f),
        [343527] = (0.896f, 0.976f),
    };

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var prefix = $"dmg{Guid.NewGuid():N}";
            // Wizards: no class of theirs lessens a blow, and no shield blocks it.
            var heroes = Enumerable.Range(0, 2).Select(i => HostSetup.EnsureToon(o, i, "Wizard", prefix)).ToList();
            return Monsters(o, heroes[0]) & LifeAndHeroes(o, heroes);
        }
        finally { PilotTrace.Enabled = was; }
    }

    private static GameBalance Table(int sno) => (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][sno].Data;

    private static float Mitigation(Player hero, int attackerLevel, DamageType type)
    {
        float armor = hero.Attributes[GameAttributes.Armor_Total], resistance = hero.Attributes[GameAttributes.Resistance_Total, (int)type.HitEffect];
        return (1f - armor / (50f * attackerLevel + armor)) * (1f - resistance / (5f * attackerLevel + resistance));
    }

    private static ILookup<int, (int Tick, float Damage)> HitsSince(long since, Player hero, string direction = "in") =>
        PilotTrace.Query(since, null, new HashSet<string> { "hit" }, null, 0, 100000).Events
            .Where(e => e.Hero == hero.Toon.Name && (string)e.Data["dir"] == direction && e.Data["outcome"] is "Hit")
            .ToLookup(e => (int)e.Data["power"], e => ((int)e.Tick, Convert.ToSingle(e.Data["dmg"])));

    private static long Mark(Player hero) => PilotTrace.Query(long.MaxValue, hero.Toon.Name, null, null, 0).Item2;

    private static void Endless(Actor actor)
    {
        actor.Attributes[GameAttributes.Hitpoints_Max] = 1e7f;
        actor.Attributes[GameAttributes.Hitpoints_Cur] = 1e7f;
    }

    static bool Monsters(Options o, Toon hero)
    {
        using var s = new Session(o, new List<Toon> { hero }, act: 0, quest: 87700, step: -1, level: Level, difficulty: Hard);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = player.World;
        var spot = new Vector3D(player.Position);
        var unit = Table(19760).MonsterLevel[Level].Dmg * Table(256027).HandicapLevelTables[Hard + 1].DmgMod;
        var ok = true;
        lock (s.Game.UpdateLock) s.Game.UpdateLevel(Level);

        T Place<T>(T monster, float x) where T : Monster
        {
            monster.EnterWorld(new Vector3D(spot.X + x, spot.Y, spot.Z));
            monster.Brain?.DeActivate();
            Endless(monster);
            return monster;
        }

        void Ready()
        {
            Endless(player);
            player.Attributes[GameAttributes.Cannot_Dodge] = true;
            if (MovementHelpers.GetDistance(player.Position, spot) > 1f) player.Teleport(spot);
        }

        // A plain zombie's blow, bare of any tenth.
        var since = Mark(player);
        Monster zombie;
        float mitigation;
        lock (s.Game.UpdateLock)
        {
            Ready();
            mitigation = Mitigation(player, Level, DamageType.Physical);
            zombie = Place(new Monster(world, ActorSno._zombie_a, new TagMap()), 4f);
            for (var i = 0; i < 40; i++)
                new PowerContext { World = world, User = zombie, PowerSNO = Swing }.WeaponDamage(player, 1f, DamageType.Physical);
        }
        var blows = HitsSince(since, player)[Swing].Select(h => h.Damage / (unit * 0.4f * mitigation)).ToList();
        ok &= Scenarios.Expect(blows.Count == 40 && blows.Min() > 0.999f && blows.Max() < 2.001f,
            $"40 blows of a zombie took {blows.DefaultIfEmpty().Min():0.000} to {blows.DefaultIfEmpty().Max():0.000} times its level's damage, after {mitigation:P0} got through armor and resistance (data: 1 to 2)");

        // What the data makes of each, next to the plain monster of the level: 1 is that monster itself (#512).
        foreach (var (sno, damage, life) in new[]
                 {
                     (ActorSno._zombie_a, 0.4f, 2f), (ActorSno._zombieskinny_a, 0.3f, 0.75f), (ActorSno._skeletonarcher_a, 0.35f, 0.6f),
                 })
        {
            var sample = new Monster(world, sno, new TagMap());
            ok &= Scenarios.Expect(Math.Abs(sample.DmgMultiplier - damage) < 0.001f && Math.Abs(sample.HpMultiplier - life) < 0.001f,
                $"{sno} hits for {sample.DmgMultiplier:0.00} of its level's damage and has {sample.HpMultiplier:0.00} of its life (data: {damage:0.00} and {life:0.00})");
        }

        // Common monsters' own powers: a share of the weapon, then level damage, least and spread.
        var plain = new Dictionary<int, (float Weapon, float Least, float Spread)>
        {
            [30504] = (1f, 0f, 0f), // the Skeleton King's cleave
            [73824] = (0.3f, 0f, 0f), // and his whirlwind
            [30334] = (1f, 0f, 0f),
            [30252] = (1f, 0f, 0f),
            [107729] = (0f, 0.3f, 0.1f),
            [130798] = (0.25f, 1f, 0.5f),
            [120874] = (0f, 1.7f, 0.4f),
            [30449] = (1f, 0f, 0f),
            [77342] = (0f, 1f, 1f),
            [99077] = (0f, 1.2f, 1.2f),
            [30499] = (0.25f, 0.5f, 0f),
            [30502] = (0f, 1.5f, 0.5f),
        };
        since = Mark(player);
        var inbox = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            Ready();
            foreach (var power in plain.Keys) world.PowerManager.RunPower(zombie, power, player.GlobalID);
        }
        for (var i = 0; i < 15; i++)
        {
            Thread.Sleep(100);
            lock (s.Game.UpdateLock) Ready();
        }
        bool Seen(ActorSno sno) => s.Bot0.Client.MessagesAfter(inbox).OfType<ACDEnterKnownMessage>().Any(m => m.ActorSNOId == (int)sno);
        ok &= Scenarios.Expect(Seen(ActorSno._goatwarrior_piece_spear) && !Seen(ActorSno._fallenshaman_fireball_projectile), "a goatman throws a spear, not a fallen shaman's fireball");
        var landed = HitsSince(since, player);
        foreach (var (power, (weapon, least, spread)) in plain)
        {
            var got = landed[power].Select(h => h.Damage / (unit * mitigation)).ToList();
            float from = weapon * zombie.DmgMultiplier + least, to = 2f * weapon * zombie.DmgMultiplier + least + spread;
            ok &= Scenarios.Expect((power == 73824 ? got.Count > 1 : got.Count == 1) && got.All(h => h > from * 0.998f && h < to * 1.002f),
                $"{PilotTrace.PowerName(power) ?? "?"} {power} lands {got.Count} time(s) for {string.Join(" ", got.Select(h => h.ToString("0.00")).Distinct().Take(6))} times the level's damage (data: {from:0.00} to {to:0.00})");
        }

        // Dexterity gives armor, and no dodge.
        lock (s.Game.UpdateLock)
        {
            var dexterity = player.Attributes[GameAttributes.Dexterity];
            player.Attributes[GameAttributes.Dexterity] = 9000;
            var dodge = player.DodgeChance;
            player.Attributes[GameAttributes.Dodge_Chance_Bonus] += 0.2f;
            var bonus = player.DodgeChance;
            player.Attributes[GameAttributes.Dodge_Chance_Bonus] -= 0.2f;
            player.Attributes[GameAttributes.Dexterity] = dexterity;
            ok &= Scenarios.Expect(dodge == 0f && Math.Abs(bonus - 0.2f) < 0.001f, $"9000 Dexterity dodges {dodge:P0} of blows, a 20% bonus {bonus:P0}");
        }

        // Every elite power that hurts, all around the hero. Two of them plague him.
        var casters = new Dictionary<int, Monster>();
        Monster second = null;
        since = Mark(player);
        lock (s.Game.UpdateLock)
        {
            zombie.Destroy();
            Ready();
            foreach (var power in Elite.Keys)
            {
                var caster = Place(new Rare(world, ActorSno._zombie_a, new TagMap()), 4f);
                caster.GroupId = 9000 + power;
                casters[power] = caster;
            }
            second = Place(new Rare(world, ActorSno._zombie_a, new TagMap()), -4f);
            second.GroupId = casters[226497].GroupId;
            world.PowerManager.RunPower(second, Plagued, player.GlobalID);
            foreach (var (power, caster) in casters) world.PowerManager.RunPower(caster, power, player.GlobalID);
            world.PowerManager.RunPower(casters[Plagued], Illusionist, player.GlobalID);
        }
        // The Arcane beam passes once in the ten seconds of its turn.
        for (var i = 0; i < 125; i++)
        {
            lock (s.Game.UpdateLock)
            {
                Ready();
                // The bolts fly at who strikes, and the shield strikes back.
                if (i % 10 == 5)
                    foreach (var power in new[] { 81420, 285770 })
                        new PowerContext { World = world, User = player, PowerSNO = Swing }.Damage(casters[power], 1f, 0f, DamageType.Physical);
                if (i == 20)
                {
                    var molten = casters[Molten];
                    new DeathPayload(new PowerContext { World = world, User = player }, DamageType.Physical, molten, false).Apply();
                    molten.Dead = true;
                }
            }
            Thread.Sleep(100);
        }
        var hits = HitsSince(since, player);
        // The hero's resistances are the same for every element.
        foreach (var (power, wanted) in Elite)
        {
            var got = hits[power].Select(h => h.Damage / (unit * mitigation)).ToList();
            bool Within(float hit, (float Least, float Most) range) => hit > range.Least * 0.998f && hit < range.Most * 1.002f;
            var strange = got.Where(h => !wanted.Any(w => Within(h, w)) && !(AlsoFair.TryGetValue(power, out var also) && Within(h, also))).ToList();
            ok &= Scenarios.Expect(strange.Count == 0 && wanted.All(w => got.Any(h => Within(h, w))),
                $"{PilotTrace.PowerName(power) ?? "?"} {power} hits for {string.Join(" ", got.Select(h => h.ToString("0.00")).Distinct().Take(8))} times the level's damage " +
                $"(data: {string.Join(" and ", wanted.Select(w => $"{w.Least:0.00} to {w.Most:0.00}"))})");
        }
        var pools = hits[Plagued].Select(h => h.Tick).Order().ToList();
        ok &= Scenarios.Expect(pools.Count > 5 && pools.Zip(pools.Skip(1), (a, b) => b - a).Min() >= 27, $"two plague pools on one spot hurt one at a time ({pools.Count} hits)");
        lock (s.Game.UpdateLock)
        {
            var copies = world.Actors.Values.OfType<Monster>().Where(m => m.IsIllusion).ToList();
            ok &= Scenarios.Expect(copies.Count == 2 && copies.All(c => c.Attributes[GameAttributes.Damage_Done_Reduction_Percent] == 0.75f),
                $"{copies.Count} illusions deal a quarter of the damage");
        }
        return ok;
    }

    static bool LifeAndHeroes(Options o, List<Toon> heroes)
    {
        // Game data, and the Vitality page of the Diablo wiki.
        var life = new Dictionary<int, float> { [1] = 10, [35] = 10, [36] = 11, [50] = 25, [60] = 35, [61] = 39, [65] = 55, [66] = 60, [70] = 100 };
        var ok = true;
        using (var s = new Session(o, heroes.Take(1).ToList(), act: 0, quest: 87700, step: -1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            foreach (var (level, want) in life)
            {
                EndgameChecks.LevelTo(player, level);
                ok &= Scenarios.Expect(player.Attributes[GameAttributes.Hitpoints_Factor_Vitality] == want, $"level {level}: {player.Attributes[GameAttributes.Hitpoints_Factor_Vitality]} life per vitality (data {want})");
            }
        }
        using (var s = new Session(o, heroes, act: 0, quest: 87700, step: -1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            Player player = s.Bot0.Player, rival = s.Bots[1].Player;
            ok &= Scenarios.Expect(player.Level == 70 && player.Attributes[GameAttributes.Hitpoints_Factor_Vitality] == 100f && rival.Attributes[GameAttributes.Hitpoints_Factor_Vitality] == 10f,
                $"back in a game: {player.Attributes[GameAttributes.Hitpoints_Factor_Vitality]} life per vitality at level {player.Level}, {rival.Attributes[GameAttributes.Hitpoints_Factor_Vitality]} at level {rival.Level}");

            // Between heroes a blow is still worth a tenth.
            var since = Mark(player);
            float mitigation;
            lock (s.Game.UpdateLock)
            {
                Endless(player);
                player.Attributes[GameAttributes.Cannot_Dodge] = true;
                mitigation = Mitigation(player, rival.Attributes[GameAttributes.Level], DamageType.Physical);
                new PowerContext { World = player.World, User = rival, PowerSNO = Swing }.Damage(player, 1e5f, 0f, DamageType.Physical);
            }
            var got = HitsSince(since, rival, "out")[Swing].Select(h => h.Damage / (1e5f * mitigation)).ToList();
            ok &= Scenarios.Expect(got.Count == 1 && got[0] is > 0.099f and < 0.16f, $"a hero's blow on a hero is worth {string.Join(" ", got)} of its damage");
        }
        return ok;
    }
}
