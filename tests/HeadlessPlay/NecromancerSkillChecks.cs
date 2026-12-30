using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

// Every Necromancer skill hurts for what the client's tooltip says, with each rune, and costs what it says.
internal static class NecromancerSkillChecks
{
    private const int Swing = 30592, BoneSpikes = 462147, GrimScythe = 462198, BoneSpear = 451490, SkeletalMage = 462089, DeathNova = 462243,
        CorpseExplosion = 454174, CorpseLance = 461650, CommandSkeletons = 453801, CommandGolem = 451537, Army = 460358, BoneArmor = 466857,
        BoneSpirit = 464896, BloodRush = 454090, Frailty = 460870, MageBolt = 466879, ArcherBolt = 30499, LevelUpBlast = 85954;
    private static readonly int[] Swung = { BoneSpikes, GrimScythe, BoneSpear, SkeletalMage, DeathNova, CorpseExplosion, CorpseLance,
        CommandSkeletons, CommandGolem, Army, BoneArmor, BoneSpirit, BloodRush, Frailty };
    private static readonly GameAttributeI[] Runes =
        { GameAttributes.Rune_A, GameAttributes.Rune_B, GameAttributes.Rune_C, GameAttributes.Rune_D, GameAttributes.Rune_E };
    private const float Near = 5f, Far = 60f;
    private static readonly ActorSno[] Golems = { ActorSno._p6_necro_revive_golem, ActorSno._p6_bonegolem, ActorSno._p6_bloodgolem,
        ActorSno._p6_consumefleshgolem, ActorSno._p6_decaygolem, ActorSno._p6_icegolem };
    private const string Letters = "-ABCDE";

    // What each cast does to the near enemy and to the far one, in the hero's weapon damage, by rune: none, then A to E.
    // Exactly these blows, in any order.
    private static readonly Dictionary<int, (float[] Near, float[] Far)[]> Exact = new()
    {
        [GrimScythe] = Each(On(1.5f), On(1.5f), On(1.5f), On(1.5f), On(1.5f, 1.5f), On(1.5f)),
        // Blighted Marrow gains 15% by each enemy it went through; Shatter stops at the first.
        [BoneSpear] = Each(Both(5f, 5f), Both(5f, 5f), On(5f), Both(5f, 5.75f), Both(6.5f, 6.5f), Both(3f, 3f)),
        [DeathNova] = Each(On(3.5f), On(2.25f), On(4.75f), On(4.5f), On(3.5f), On(3.5f)),
        // Close Quarters takes the corpse beside the hero, the others the one beside the far enemy.
        [CorpseExplosion] = Each(At(10.5f), At(10.5f), At(10.5f), On(15.75f), At(10.5f), At(10.5f)),
        [BoneArmor] = Each(On(1.25f), On(1.45f), On(1.25f), On(1.25f), On(1.25f), On(1.25f)),
        [Army] = Each(At(Times(3, 40f)), At(Times(10, 14f)), At(Times(5, 24f)), Elsewhere, At(Times(3, 40f)), On(Times(10, 15.5f))),
        [CommandGolem] = Each(On(), At(20f), At(1.5f, 3f), On(), On(), On()),
    };

    // Any number of blows, each one of these.
    private static readonly Dictionary<int, float[][]> OneOf = new()
    {
        [BoneSpikes] = new[] { new[] { 1.2f }, new[] { 1.2f }, new[] { 2f, 1f + Near / Far }, new[] { 1.8f }, new[] { 1.2f }, new[] { 1.2f, 0.25f } },
        // Blood Lance adds one of the hero's own.
        [CorpseLance] = new[] { new[] { 17.5f }, new[] { 17.5f }, new[] { 17.5f }, new[] { 17.5f, 5.25f }, new[] { 17.5f }, new[] { 17.5f } },
        // Possession only charms; Panic Attack and the rest hurt; Astral Projection gains 15% by each enemy it flew through.
        [BoneSpirit] = new[] { new[] { 40f }, Array.Empty<float>(), new[] { 40f }, new[] { 40f }, new[] { 40f, 12.5f }, new[] { 40f, 46f } },
        [SkeletalMage] = new[] { Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), Array.Empty<float>(), new[] { 1f }, Array.Empty<float>() },
        // Unconventional Warfare: 40 blows among all.
        [Army] = new[] { null, null, null, new[] { 12.5f }, null, null },
    };

    private static (float[], float[])[] Each(params (float[], float[])[] runes) => runes;
    private static (float[], float[]) Elsewhere => (null, null);
    private static (float[], float[]) On(params float[] near) => (near, Array.Empty<float>());
    private static (float[], float[]) At(params float[] far) => (Array.Empty<float>(), far);
    private static (float[], float[]) Both(float near, float far) => (new[] { near }, new[] { far });
    private static float[] Times(int count, float blow) => Enumerable.Repeat(blow, count).ToArray();

    // Health in shares of the hero's whole, Essence, cooldown in seconds.
    private static readonly (int Power, string Runes, float Health, float Essence, float Cooldown)[] Costs =
    {
        (BoneSpear, "-ABCE", 0f, 20f, 0f), (BoneSpear, "D", 0.1f, 20f, 0f),
        (DeathNova, "-BDE", 0f, 20f, 0f), (DeathNova, "C", 0.1f, 20f, 0f),
        (SkeletalMage, "-ADE", 0f, 40f, 0f), (SkeletalMage, "C", 0.1f, 40f, 0f),
        (CorpseExplosion, "-ACDE", 0f, 0f, 0f), (CorpseExplosion, "B", 0.02f, 0f, 0f),
        (CommandSkeletons, "-BCDE", 0f, 50f, 0f), (CommandSkeletons, "A", 0f, 25f, 0f),
        (Army, "-ABCD", 0f, 0f, 120f), (Army, "E", 0.2f, 0f, 120f),
        (BoneArmor, "-ACE", 0f, 0f, 10f), (BoneArmor, "D", 0.2f, 0f, 10f), (BoneArmor, "B", 0f, 0f, 45f),
        (BloodRush, "-DE", 0.05f, 0f, 5f), (BloodRush, "B", 0f, 0f, 5f), (BloodRush, "C", 0.1f, 0f, 0f),
    };

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var toon = HostSetup.EnsureToon(o, 0, "Necromancer", $"nsk{Guid.NewGuid():N}");
            using var s = new Session(o, new List<Toon> { toon }, act: 0, quest: 87700, step: -1);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var ok = Essence(s, player);
            EndgameChecks.LevelTo(player, 70);
            var bench = new Bench(s, player);
            for (var rune = 0; rune < Letters.Length; rune++) ok &= bench.Damage(rune);
            return ok & bench.Prices();
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool Essence(Session s, Player player)
    {
        var essence = player.PrimaryResourceID;
        float Now() => player.Attributes[GameAttributes.Resource_Cur, essence];
        var most = player.Attributes[GameAttributes.Resource_Max_Total, essence];
        var ok = Scenarios.Expect(most > 0 && Now() == most, $"the hero starts with {Now()} of {most} Essence");
        var home = player.World;
        var spot = new Vector3D(player.Position);
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Resource_Cur, essence] = most * 0.6f;
            var world = s.Game.GetWorld(WorldSno.trdun_cain_intro);
            player.ChangeWorld(world, world.GetStartingPointById(172)?.Position ?? world.StartingPoints[0].Position);
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Bot0.InWorld && player.World != home, TimeSpan.FromSeconds(30)), "the hero goes to another world");
        Thread.Sleep(500);
        ok &= Scenarios.Expect(Math.Abs(Now() - most * 0.6f) < most * 0.05f, $"and brings {Now()} of the {most * 0.6f} Essence along");
        lock (s.Game.UpdateLock) player.ChangeWorld(home, spot);
        s.WaitUntil(() => s.Bot0.InWorld && player.World == home, TimeSpan.FromSeconds(30));
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Disabled], TimeSpan.FromSeconds(10));
        return ok;
    }

    sealed class Bench
    {
        private readonly Session _s;
        private readonly Player _hero;
        private readonly Vector3D _spot;
        private readonly Monster _near, _far;
        private readonly double _angle;

        public Bench(Session s, Player hero)
        {
            (_s, _hero, _spot) = (s, hero, new Vector3D(hero.Position));
            lock (s.Game.UpdateLock)
            {
                foreach (var other in hero.World.Actors.Values.OfType<Monster>().Where(m => PowerMath.Distance2D(m.Position, _spot) < 90f).ToList()) other.Destroy();
                // Open ground all the way.
                _angle = Enumerable.Range(0, 72).Select(i => i * Math.PI / 36).OrderByDescending(angle => Enumerable.Range(-2, 36).Count(step =>
                    hero.World.CheckLocationForFlag(Along(angle, step * 2f), DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))).First();
                _near = Dummy(Near);
                _far = Dummy(Far);
            }
        }

        private Vector3D Along(double angle, float x) => new(_spot.X + x * (float)Math.Cos(angle), _spot.Y + x * (float)Math.Sin(angle), _spot.Z);
        private Vector3D Ahead(float x) => Along(_angle, x);

        private Monster Dummy(float x)
        {
            var dummy = new Monster(_hero.World, ActorSno._zombie_a, new TagMap());
            dummy.EnterWorld(Ahead(x));
            dummy.Brain?.DeActivate();
            dummy.Attributes[GameAttributes.Ignores_Critical_Hits] = true;
            return dummy;
        }

        private void Corpse(float x)
        {
            var corpse = _hero.World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, Ahead(x));
            corpse.Attributes[GameAttributes.Necromancer_Corpse_Source_Monster_SNO] = (int)ActorSno._zombie_a;
        }

        private void Sweep()
        {
            foreach (var corpse in _hero.World.GetActorsBySNO(ActorSno._p6_necro_corpse_flesh).ToList()) corpse.Destroy();
        }

        private void Ready(int rune)
        {
            foreach (var actor in new Actor[] { _hero, _near, _far })
            {
                actor.Attributes[GameAttributes.Hitpoints_Max] = 1e8f;
                actor.Attributes[GameAttributes.Hitpoints_Cur] = actor.Attributes[GameAttributes.Hitpoints_Max_Total];
            }
            // Some skills push them about.
            if (PowerMath.Distance2D(_near.Position, Ahead(Near)) > 0.5f) _near.Teleport(Ahead(Near));
            if (PowerMath.Distance2D(_far.Position, Ahead(Far)) > 0.5f) _far.Teleport(Ahead(Far));
            if (PowerMath.Distance2D(_hero.Position, _spot) > 0.5f) _hero.Teleport(_spot);
            _hero.Attributes[GameAttributes.Resource_Cur, _hero.PrimaryResourceID] = _hero.Attributes[GameAttributes.Resource_Max_Total, _hero.PrimaryResourceID];
            foreach (var type in new[] { DamageType.Physical, DamageType.Cold, DamageType.Poison })
            {
                _hero.Attributes[GameAttributes.Damage_Weapon_Min, (int)type.HitEffect] = type == DamageType.Physical ? 1000f : 0f;
                _hero.Attributes[GameAttributes.Damage_Weapon_Delta, (int)type.HitEffect] = 0f;
            }
            foreach (var power in Swung)
            {
                _hero.Attributes[GameAttributes.Power_Cooldown, power] = 0;
                for (var i = 0; i < Runes.Length; i++) _hero.Attributes[Runes[i], power] = rune == i + 1 ? 1 : 0;
            }
            _hero.Attributes[GameAttributes.Skill_Charges, BoneSpirit] = 3;
            _hero.Attributes[GameAttributes.Skill_Charges, BloodRush] = 2;
        }

        private void Cast(int power, float x) => _hero.World.PowerManager.RunPower(_hero, power, uint.MaxValue, Ahead(x));
        private void CastAt(int power, Actor target) => _hero.World.PowerManager.RunPower(_hero, power, target.GlobalID);

        private void Assign(int power, int rune, int button) =>
            _hero.Consume(_hero.InGameClient, new AssignSkillMessage { SNOSkill = power, RuneIndex = rune - 1, SkillIndex = button });

        private static long Mark() => PilotTrace.Query(long.MaxValue, null, null, null, 0).Item2;

        private List<(int Power, uint Target, float Damage)> HitsSince(long since) =>
            PilotTrace.Query(since, null, new HashSet<string> { "hit" }, null, 0, 100000).Events
                .Where(e => (string)e.Data["dir"] == "out" && e.Data["outcome"] is "Hit")
                .Select(e => ((int)e.Data["power"], (uint)e.Data["target"], Convert.ToSingle(e.Data["dmg"]))).ToList();

        public bool Damage(int rune)
        {
            lock (_s.Game.UpdateLock)
            {
                // A golem that fell rises when its skill is ready again.
                _hero.Attributes[GameAttributes.Power_Cooldown, CommandGolem] = 0;
                foreach (var mage in _hero.World.Actors.Values.OfType<Minion>().Where(m => m.Attributes[GameAttributes.Summoned_By_SNO] == SkeletalMage).ToList()) mage.Destroy();
                Assign(CommandGolem, rune, 2);
                Assign(CommandSkeletons, rune, 3);
            }
            var ok = Scenarios.Expect(_s.WaitUntil(() => _hero.ActiveGolem?.SNO == Golems[rune] && _hero.ActiveGolem.World == _hero.World && _hero.NecromancerSkeletons.Count == 7, TimeSpan.FromSeconds(20)),
                $"rune {Letters[rune]}: a golem and {_hero.NecromancerSkeletons.Count} skeletons stand by the hero");
            float unit, minion, bolts;
            long since;
            lock (_s.Game.UpdateLock)
            {
                Ready(rune);
                Sweep();
                since = Mark();
                new PowerContext { World = _hero.World, User = _hero, PowerSNO = Swing }.WeaponDamage(_near, 1f, DamageType.Physical);
                unit = HitsSince(since).Last(h => h.Power == Swing && h.Target == _near.GlobalID).Damage;
                minion = unit * _hero.Attributes[GameAttributes.Attacks_Per_Second_Total];
                bolts = rune == 2 ? 2f * (1f + 0.03f * _hero.Attributes[GameAttributes.Resource_Cur, _hero.PrimaryResourceID]) : rune == 5 ? 4f : 2f;

                since = Mark();
                Cast(SkeletalMage, 20f);
                Corpse(Far - 3f);
                Cast(CommandGolem, Far);
                CastAt(CommandSkeletons, _near);
                Sweep();
                Corpse(rune == 3 ? 3f : Far - 3f);
                Cast(CorpseExplosion, Far);
                Cast(GrimScythe, Near);
                Cast(BoneSpear, Far);
                Cast(DeathNova, Near);
                Cast(BoneArmor, Near);
                Cast(BoneSpirit, Far);
                Cast(Army, Far);
                if (rune == 2)
                {
                    var life = _hero.Attributes[GameAttributes.Hitpoints_Cur];
                    new PowerContext { World = _hero.World, User = _near, PowerSNO = Swing }.WeaponDamage(_hero, 1000f, DamageType.Physical);
                    ok &= Scenarios.Expect(_hero.Attributes[GameAttributes.Hitpoints_Cur] == life && _hero.Attributes[GameAttributes.Stun_Immune],
                        "rune B Limited Immunity: a blow takes nothing from the hero, and no stun would");
                }
            }
            // The two channels, one after the other.
            for (var i = 0; i < 68; i++)
            {
                lock (_s.Game.UpdateLock)
                {
                    if (i < 25) Cast(BoneSpikes, Far);
                    else if (i < 45)
                    {
                        if (i % 5 == 0) Corpse(-4f);
                        CastAt(CorpseLance, _near);
                    }
                    else if (i == 45) _hero.World.PowerManager.CancelChanneledSkill(_hero, CorpseLance);
                }
                Thread.Sleep(100);
            }
            var hits = HitsSince(since);
            List<float> Got(int power, float by, params Monster[] on) =>
                hits.Where(h => h.Power == power && on.Any(m => m.GlobalID == h.Target)).Select(h => h.Damage / by).ToList();
            bool Same(float a, float b) => Math.Abs(a - b) < 0.004f * b;
            string Say(IEnumerable<float> blows) => blows.Any() ? string.Join(" ", blows.GroupBy(b => b.ToString("0.##")).Select(g => g.Count() > 1 ? $"{g.Count()}×{g.Key}" : g.Key)) : "nothing";

            foreach (var (power, runes) in Exact)
            {
                var (near, far) = runes[rune];
                if (near == null) continue;
                var (onNear, onFar) = (Got(power, unit, _near), Got(power, unit, _far));
                bool Match(List<float> got, float[] want) => got.Count == want.Length && got.Order().Zip(want.Order()).All(p => Same(p.First, p.Second));
                ok &= Scenarios.Expect(Match(onNear, near) && Match(onFar, far),
                    $"rune {Letters[rune]} {PilotTrace.PowerName(power)}: {Say(onNear)} on the near enemy, {Say(onFar)} on the far one (data: {Say(near)}, {Say(far)})");
            }
            foreach (var (power, runes) in OneOf)
            {
                if (runes[rune] is not { } fair) continue;
                var got = Got(power, unit, _near, _far);
                var share = fair.Length == 0 ? got.Count == 0 : got.Count > 0 && got.All(h => fair.Any(f => Same(h, f)));
                ok &= Scenarios.Expect(share && (power != Army || got.Count == 40), $"rune {Letters[rune]} {PilotTrace.PowerName(power)}: {Say(got)} (data: {Say(fair)})");
            }
            // The servants' blows count with the hero's attack speed, which some of the skills above raise.
            bool Hits(float blow, float want) => blow > want * 0.996f && blow < want * 1.2f;
            var shots = Got(rune == 5 ? ArcherBolt : MageBolt, minion, _near, _far);
            ok &= Scenarios.Expect(rune == 4 ? shots.Count == 0 : shots.Count > 1 && shots.All(b => Hits(b, bolts)),
                $"rune {Letters[rune]} the mage's bolts: {Say(shots)} (data: {Say(rune == 4 ? Array.Empty<float>() : new[] { bolts })})");
            var servants = hits.Where(h => !Swung.Contains(h.Power) && h.Power is not (MageBolt or ArcherBolt or LevelUpBlast)).Select(h => h.Damage / minion).ToList();
            // The plain and the Flesh Golem fall where they are sent, and the Bone Golem whirls for most of the time.
            var bites = new[] { 0.5f, 0.75f, 4.5f, 5.85f };
            ok &= Scenarios.Expect(servants.All(b => bites.Any(w => Hits(b, w))) && (rune is 0 or 1 or 4 || servants.Any(b => b >= 4.4f)) && servants.Any(b => rune == 4 || Hits(b, 0.75f)),
                $"rune {Letters[rune]} golem and skeletons: {Say(servants)} (data: a skeleton 0.5, 0.75 commanded, a golem 4.5{(rune == 3 ? ", 5.85 with a corpse eaten" : "")})");
            if (rune == 3) ok &= Scenarios.Expect(servants.Any(b => b > 5.8f), "the Decay Golem hits harder for the corpse it ate");
            if (rune == 4)
            {
                var blasts = Got(CommandSkeletons, unit, _near);
                ok &= Scenarios.Expect(blasts.Count == 7 && blasts.All(b => Same(b, 2.15f)), $"rune D Kill Command: {Say(blasts)} (data: 7×2.15)");
            }
            return ok;
        }

        public bool Prices()
        {
            var ok = true;
            Thread.Sleep(1000);
            foreach (var (power, runes, health, essence, cooldown) in Costs)
                foreach (var rune in runes)
                {
                    float life, spent, left;
                    lock (_s.Game.UpdateLock)
                    {
                        Ready(Letters.IndexOf(rune));
                        Sweep();
                        Corpse(3f);
                        var full = _hero.Attributes[GameAttributes.Hitpoints_Cur];
                        var had = _hero.Attributes[GameAttributes.Resource_Cur, _hero.PrimaryResourceID];
                        if (power == CommandSkeletons) CastAt(power, _near);
                        else Cast(power, Near);
                        life = 1f - _hero.Attributes[GameAttributes.Hitpoints_Cur] / full;
                        spent = had - _hero.Attributes[GameAttributes.Resource_Cur, _hero.PrimaryResourceID];
                        left = Math.Max(0, _hero.Attributes[GameAttributes.Power_Cooldown, power] - _s.Game.TickCounter) / 60f;
                    }
                    ok &= Scenarios.Expect(Math.Abs(life - health) < 0.002f && Math.Abs(spent - essence) < 0.01f && Math.Abs(left - cooldown) < 0.1f,
                        $"rune {rune} {PilotTrace.PowerName(power)} costs {life:P0} life and {spent:0.#} Essence, ready in {left:0.#} s (data: {health:P0}, {essence}, {cooldown} s)");
                }
            return ok;
        }
    }
}
