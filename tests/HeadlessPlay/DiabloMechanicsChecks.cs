using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The Shadow of Diablo's clones of the heroes (136281), and Diablo's bone prisons (136226).
internal static class DiabloMechanicsChecks
{
    const int ShadowClones = 136281, HellSpikes = 136226, RingOfFire = 136223, Melee = 30592;
    const float TrapRadius = 5f;

    static readonly ActorSno[] AllClones = Enum.GetValues<ActorSno>()
        .Where(sno => sno.ToString().StartsWith("_diablo_shadowclone_", StringComparison.Ordinal)).ToArray();

    static ActorSno CloneOf(ToonClass toonClass, bool female) =>
        Enum.Parse<ActorSno>($"_diablo_shadowclone_{toonClass.ToString().ToLowerInvariant()}_{(female ? "female" : "male")}");

    public static bool Run(Options o)
    {
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try { return Check(o); }
        finally { PilotTrace.Enabled = traced; }
    }

    static bool Check(Options o)
    {
        var ok = Clones(o);
        using (var campaign = Heroes(o, 300, Game.Mode.Campaign))
        {
            ok &= Prisons(campaign, WorldSno.a4dun_diablo_arena, 6, wait: true);
            ok &= Prisons(campaign, WorldSno.a4dun_diablo_arena_phase3, 7);
        }
        using var adventure = Heroes(o, 3000, Game.Mode.Bounties);
        return ok & Prisons(adventure, WorldSno.a4dun_diablo_arena, 6);
    }

    static Session Heroes(Options o, int act, Game.Mode mode)
    {
        var account = $"diab{Guid.NewGuid():N}";
        var toons = new List<Toon>
        {
            HostSetup.EnsureToon(o, 0, "Necromancer", account, female: true),
            HostSetup.EnsureToon(o, 1, "Barbarian", account),
        };
        var s = act == 3000 ? new Session(o, toons, act: act, mode: mode) : new Session(o, toons, act: act, quest: 112498, step: 15, level: 45);
        s.JoinAll(TimeSpan.FromSeconds(90));
        lock (s.Game.UpdateLock)
            foreach (var bot in s.Bots) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    // A hero can be aimed at only once the client says its loading screen is done.
    static void Send(Session s, World world, Vector3D at, params Bot[] bots)
    {
        lock (s.Game.UpdateLock)
            foreach (var bot in bots.Where(b => b.Player.World != world)) bot.Player.ChangeWorld(world, at);
        foreach (var bot in bots) bot.CompleteLoad();
        if (!s.WaitUntil(() => bots.All(b => b.InWorld && b.Player.World == world && !b.Player.Attributes[GameAttributes.Loading] && !b.Player.Attributes[GameAttributes.Untargetable]), TimeSpan.FromSeconds(10)))
            throw new TimeoutException($"a hero never got ready in {world.SNO}");
    }

    static List<Monster> Living(World world) => world.GetActorsBySNO(AllClones).OfType<Monster>().Where(m => !m.Dead).ToList();

    static void Hit(Actor from, Actor target, float damage)
    {
        var attack = new AttackPayload(new PowerContext { World = target.World, User = from, PowerSNO = Melee })
            { Targets = new TargetList { Actors = { target } } };
        attack.AddDamage(damage, 0f, DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.Physical);
        new HitPayload(attack, false, target).Apply();
    }

    static bool Cast(Monster boss, int power, Player target)
    {
        if (!PowerLoader.HasImplementationForPowerSNO(power)) return false;
        return boss.World.PowerManager.RunPower(boss, PowerLoader.CreateImplementationForPowerSNO(power), target, target.Position);
    }

    static bool Clones(Options o)
    {
        var ok = true;
        var table = typeof(PowerLoader).Assembly.GetType("DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations.Diablo_ShadowClones")?.GetMethod("CloneOf");
        var wrong = Enum.GetValues<ToonClass>().Where(c => c != ToonClass.Unknown).SelectMany(c => new[] { (c, false), (c, true) })
            .Where(x => table == null || (ActorSno)table.Invoke(null, new object[] { x.c, x.Item2 }) != CloneOf(x.c, x.Item2)).ToArray();
        ok &= Scenarios.Expect(AllClones.Length == 14 && wrong.Length == 0, $"every class and gender has its own clone (wrong: {string.Join(", ", wrong)})");

        using var s = Heroes(o, 300, Game.Mode.Campaign);
        var game = s.Game;
        var errors = BotLogTarget.ErrorCount;
        var players = s.Bots.Select(b => b.Player).ToArray();
        var expected = new[] { ActorSno._diablo_shadowclone_necromancer_female, ActorSno._diablo_shadowclone_barbarian_male };
        World realm, elsewhere;
        Vector3D away;
        Monster boss;
        lock (game.UpdateLock)
        {
            elsewhere = players[0].World;
            away = new Vector3D(players[0].Position);
            game.QuestManager.AdvanceTo(114901, 6);
            realm = game.GetWorld(WorldSno.a4dun_diablo_shadowrealm_01);
            boss = (Monster)realm.GetActorBySNO(ActorSno._terrordiablo);
        }
        Send(s, realm, boss.Position, s.Bots.ToArray());
        var powers = ((DiIiS_NA.GameServer.GSSystem.AISystem.Brains.MonsterBrain)boss.Brain).PresetPowers.Keys.ToArray();
        ok &= Scenarios.Expect(new[] { ShadowClones, HellSpikes, RingOfFire }.All(powers.Contains), $"the Shadow has its phase two powers ({string.Join(", ", powers)})");
        ok &= Scenarios.Expect(s.WaitUntil(() => expected.All(sno => Living(realm).Any(m => m.SNO == sno)), TimeSpan.FromSeconds(30)) && Living(realm).Count == 2,
            $"its own brain summons one clone per hero, of the hero's class ({string.Join(", ", Living(realm).Select(m => m.SNO))})");
        if (Living(realm).Count != 2) return false;
        boss.Brain.DeActivate();
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1.5));

        var clones = Living(realm);
        lock (game.UpdateLock)
        {
            ok &= Scenarios.Expect(clones.All(c => c.Visible && players.All(c.IsRevealedToPlayer)), "both heroes see both clones");
            ok &= Scenarios.Expect(clones.All(c => c.Brain is DiIiS_NA.GameServer.GSSystem.AISystem.Brains.MonsterBrain &&
                new PowerContext { World = realm, User = players[0], PowerSNO = Melee }.GetEnemiesInRadius(c.Position, 1f).Actors.Contains(c)), "the clones are enemies");
            var hurt = clones.All(c =>
            {
                var before = c.Attributes[GameAttributes.Hitpoints_Cur];
                Hit(players[0], c, 1f);
                return c.Attributes[GameAttributes.Hitpoints_Cur] < before && !c.Dead;
            });
            ok &= Scenarios.Expect(hurt, "the clones can be hurt");
            foreach (var p in players)
            {
                p.Attributes[GameAttributes.Invulnerable] = false;
                p.Attributes[GameAttributes.Hitpoints_Max] = 1e9f;
                p.Attributes[GameAttributes.Hitpoints_Cur] = 5e8f;
            }
            foreach (var c in clones) c.Teleport(players[0].Position);
        }
        var (_, since, _) = PilotTrace.Query(long.MaxValue, null, null, null, 0);
        var strikes = s.WaitUntil(() => PilotTrace.Query(since, null, new HashSet<string> { "hit" }, null, 0, 1000).Events.Any(e => (string)e.Data["dir"] == "in" && (int)e.Data["power"] == Melee), TimeSpan.FromSeconds(12));
        ok &= Scenarios.Expect(strikes, "the clones attack the heroes");

        lock (game.UpdateLock)
        {
            foreach (var p in players) p.Attributes[GameAttributes.Invulnerable] = true;
            Hit(players[0], clones[0], 1e15f);
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => clones[0].Dead, TimeSpan.FromSeconds(3)) && !s.WaitUntil(() => game.CurrentStep != 6 || boss.Dead, TimeSpan.FromSeconds(2)) &&
            players.All(p => p.World == realm), "killing a clone leaves the phase running");

        lock (game.UpdateLock)
        {
            ok &= Scenarios.Expect(Cast(boss, ShadowClones, players[0]), "the Shadow casts again");
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => Living(realm).Count == 2, TimeSpan.FromSeconds(4)), "only the missing clone comes back");
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1.5));

        Send(s, elsewhere, away, s.Bots[1]);
        ok &= Scenarios.Expect(s.WaitUntil(() => Living(realm).Count == 1 && Living(realm)[0].SNO == expected[0], TimeSpan.FromSeconds(3)), "a hero who leaves the realm takes their clone along");
        Send(s, elsewhere, away, s.Bots[0]);
        ok &= Scenarios.Expect(s.WaitUntil(() => Living(realm).Count == 0, TimeSpan.FromSeconds(3)), "no clone waits in an empty realm");

        bool Summon()
        {
            Send(s, realm, boss.Position, s.Bots.ToArray());
            lock (game.UpdateLock) Cast(boss, ShadowClones, players[0]);
            var both = s.WaitUntil(() => Living(realm).Count == 2, TimeSpan.FromSeconds(5));
            s.WaitUntil(() => false, TimeSpan.FromSeconds(1.5));
            return both;
        }
        ok &= Scenarios.Expect(Summon(), "both clones are back with the heroes");
        lock (game.UpdateLock)
        {
            foreach (var p in players) p.Attributes[GameAttributes.Invulnerable] = false;
            Hit(boss, players[0], 1e15f);
        }
        var one = s.WaitUntil(() => players[0].Dead, TimeSpan.FromSeconds(3)) && !s.WaitUntil(() => Living(realm).Count != 2, TimeSpan.FromSeconds(1));
        ok &= Scenarios.Expect(one, "the clones fight on while a hero lives");
        lock (game.UpdateLock) Hit(boss, players[1], 1e15f);
        ok &= Scenarios.Expect(s.WaitUntil(() => players.All(p => p.Dead) && Living(realm).Count == 0, TimeSpan.FromSeconds(5)) && game.CurrentStep == 6, "a wipe clears the clones and keeps the step");

        lock (game.UpdateLock)
            foreach (var p in players)
            {
                p.Revive(boss.Position);
                p.Attributes[GameAttributes.Invulnerable] = true;
            }
        ok &= Scenarios.Expect(Summon(), "clones for the next try");
        lock (game.UpdateLock) Hit(players[0], boss, 1e15f);
        ok &= Scenarios.Expect(s.WaitUntil(() => game.CurrentStep == 12 && players.All(p => p.World.SNO == WorldSno.a4dun_diablo_arena_phase3), TimeSpan.FromSeconds(10)), "only the Shadow's death ends phase two");
        ok &= Scenarios.Expect(s.WaitUntil(() => Living(realm).Count == 0, TimeSpan.FromSeconds(3)), "no clone outlives the Shadow");
        return ok & NoErrors(errors);
    }

    static bool NoErrors(int since)
    {
        var logged = BotLogTarget.ErrorsSince(since).Where(e => !e.Contains("ms] more than Game.UpdateFrequency [")).ToArray();
        return Scenarios.Expect(logged.Length == 0, $"no server error ({string.Join(" | ", logged.Take(3))})");
    }

    static List<Actor> Cages(World world) => world.GetActorsBySNO(ActorSno._a4dun_diablo_bone_prison_untargetable);
    static bool Rooted(Actor actor) => actor.Attributes[GameAttributes.IsRooted];

    static bool Prisons(Session s, WorldSno where, int fewest, bool wait = false)
    {
        var game = s.Game;
        var errors = BotLogTarget.ErrorCount;
        var still = s.Bots[0].Player;
        var runner = s.Bots[1].Player;
        var world = game.GetWorld(where);
        Monster boss;
        Vector3D home;
        lock (game.UpdateLock)
        {
            boss = (Monster)world.GetActorBySNO(ActorSno._diablo);
            boss.Brain.DeActivate();
            home = new Vector3D(boss.Position);
        }
        Send(s, world, home, s.Bots[1]);
        var name = $"{where} (act {game.CurrentAct})";
        var ok = true;
        long first = 0, firstRoot = 0;

        // The rest of the last cast, so that the next one starts clean.
        void Raze()
        {
            s.WaitUntil(() => game.TickCounter - first > 420, TimeSpan.FromSeconds(8));
            lock (game.UpdateLock)
                foreach (var cage in Cages(world)) cage.Destroy();
        }

        // The hero who runs: out of reach of every prison as soon as it shows.
        var seen = new Dictionary<uint, Vector3D>();
        var caught = false;
        bool Watch(bool run)
        {
            lock (game.UpdateLock)
            {
                foreach (var cage in Cages(world).Where(c => seen.TryAdd(c.GlobalID, new Vector3D(c.Position))))
                    if (first == 0) first = game.TickCounter;
                if (firstRoot == 0 && Rooted(run ? runner : still)) firstRoot = game.TickCounter;
                if (!run) return Rooted(still);
                caught |= Rooted(runner);
                if (Cages(world).Any(c => PowerMath.Distance2D(c.Position, runner.Position) < TrapRadius + runner.HitRadius + 3f)) runner.Snap(Clear(world, home, runner));
            }
            return false;
        }
        lock (game.UpdateLock) Cast(boss, HellSpikes, runner);
        s.WaitUntil(() => Watch(true), TimeSpan.FromSeconds(8));
        var spots = seen.Values.ToArray();
        var spread = spots.SelectMany((a, i) => spots.Skip(i + 1).Select(b => PowerMath.Distance2D(a, b))).DefaultIfEmpty(0f).Min();
        ok &= Scenarios.Expect(spots.Length >= fewest && spots.Length <= fewest + 1 && spread >= TrapRadius, $"{name}: one cast raises {spots.Length} prisons, {spread:0.0} apart at least");
        ok &= Scenarios.Expect(!caught, $"{name}: a hero who moves clear is never rooted");
        if (wait) ok &= Scenarios.Expect(s.WaitUntil(() => Cages(world).Count == 0, TimeSpan.FromSeconds(14)), $"{name}: the prisons break up");
        else Raze();

        // The hero who stands still.
        seen.Clear();
        first = firstRoot = 0;
        Send(s, world, home, s.Bots[0]);
        Send(s, game.StartingWorld, game.StartPosition, s.Bots[1]);
        lock (game.UpdateLock) Cast(boss, HellSpikes, still);
        var held = s.WaitUntil(() => Watch(false), TimeSpan.FromSeconds(8));
        ok &= Scenarios.Expect(held, $"{name}: a hero inside a prison is rooted");
        ok &= Scenarios.Expect(firstRoot - first is >= 50 and <= 90, $"{name}: the prison warns before it closes ({firstRoot - first} ticks)");
        lock (game.UpdateLock)
        {
            var jailer = new MonsterAffixJailer.RootDebuff();
            world.BuffManager.AddBuff(still, still, jailer);
            world.BuffManager.RemoveBuff(still, jailer);
            ok &= Scenarios.Expect(Rooted(still), $"{name}: losing a Jailer's root keeps the prison's");
            var other = new DebuffRooted(new SecondsTickTimer(game, 60f));
            var both = world.BuffManager.AddBuff(still, still, other) && Rooted(still);
            world.BuffManager.RemoveBuffs(still, HellSpikes);
            var kept = Rooted(still);
            world.BuffManager.RemoveBuff(still, other);
            ok &= Scenarios.Expect(both && kept && !Rooted(still), $"{name}: losing the prison's root keeps another root, and losing that frees the hero");
        }
        if (wait) ok &= Scenarios.Expect(s.WaitUntil(() => Cages(world).Count == 0 && !Rooted(still), TimeSpan.FromSeconds(25)), $"{name}: the hero goes free and the prisons break up");
        else Raze();

        // Whoever is caught when Diablo dies or the party is taken away is let go.
        lock (game.UpdateLock) Cast(boss, HellSpikes, still);
        s.WaitUntil(() => { lock (game.UpdateLock) return Rooted(still); }, TimeSpan.FromSeconds(8));
        lock (game.UpdateLock)
        {
            var was = Rooted(still);
            still.ChangeWorld(s.Game.StartingWorld, s.Game.StartPosition);
            ok &= Scenarios.Expect(was && !Rooted(still), $"{name}: the root stays behind when the hero is taken out of the arena");
        }
        return ok & NoErrors(errors);
    }

    // The nearest floor to where the hero fights that no standing prison reaches.
    static Vector3D Clear(World world, Vector3D home, Player hero) => Enumerable.Range(0, 2000)
        .Select(i => new Vector3D(home.X + MathF.Sqrt(i) * 1.5f * MathF.Cos(i * 2.4f), home.Y + MathF.Sqrt(i) * 1.5f * MathF.Sin(i * 2.4f), home.Z))
        .First(at => world.CheckLocationForFlag(at, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) &&
            Cages(world).All(c => PowerMath.Distance2D(c.Position, at) >= TrapRadius + hero.HitRadius + 3f));
}
