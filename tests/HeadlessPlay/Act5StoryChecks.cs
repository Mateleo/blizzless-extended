using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Act V's guarded siege runes, the Battering Ram, and the scenes of its story and bosses (retail: Pbs-B7Jci9g).
internal static class Act5StoryChecks
{
    const int Fall = 251355, Souls = 284683, Harbinger = 285098, Witch = 257120, Gate = 263851, Battlefields = 273790, Breach = 269552, AngelOfDeath = 273408;
    const ActorSno Rune = ActorSno._x1_pandext_siegerune, Hook = ActorSno._x1_pand_batteringram_hook_b;
    static readonly TimeSpan Moment = TimeSpan.FromSeconds(2), Soon = TimeSpan.FromSeconds(10), Scene = TimeSpan.FromSeconds(75);

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;
    static string Step(Session s) => $"{s.Game.CurrentQuest}/{s.Game.CurrentStep}";
    static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;
    static int Heard(Session s, int conversation) => s.Bot0.Player.Conversations.Plays(conversation);
    static List<Actor> Standing(World world, ActorSno sno) => world.GetActorsBySNO(sno).Where(Shown).ToList();
    static float Health(Actor a) => a.Attributes[GameAttributes.Hitpoints_Cur] / a.Attributes[GameAttributes.Hitpoints_Max_Total];

    static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"st5{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Protect();
        return s;
    }

    static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    static World Go(Session s, World world, Vector3D at)
    {
        var bot = s.Bot0;
        lock (s.Game.UpdateLock)
        {
            if (bot.Player.World == world) bot.Player.Teleport(at);
            else bot.Player.ChangeWorld(world, at);
        }
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld && bot.Player.World == world && !bot.Player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(20));
        bot.MoveTo(bot.Player.Position);
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(500));
        return world;
    }

    static World Enter(Session s, WorldSno sno) => Go(s, s.Game.GetWorld(sno), s.Game.GetWorld(sno).StartingPoints.First().Position);

    // As a hit that kills does (HitPayload).
    static void Kill(Session s, Actor monster)
    {
        lock (s.Game.UpdateLock)
        {
            monster.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = monster.World }, DamageType.Physical, monster).Apply();
        }
    }

    static void Hit(Session s, Actor target, float damage)
    {
        lock (s.Game.UpdateLock)
        {
            var attack = new AttackPayload(new PowerContext { World = target.World, User = s.Bot0.Player, PowerSNO = 30592 }) { Targets = new TargetList { Actors = { target } } };
            attack.AddDamage(damage, 0f, DamageType.Physical);
            new HitPayload(attack, false, target).Apply();
        }
    }

    // Each line once, one after the other.
    static bool Hears(Session s, string beat, TimeSpan time, params int[] lines)
    {
        var order = new List<int>();
        s.WaitUntil(() =>
        {
            foreach (var line in lines) if (Heard(s, line) > 0 && !order.Contains(line)) order.Add(line);
            return order.Count == lines.Length;
        }, time);
        return Expect(order.SequenceEqual(lines) && lines.All(line => Heard(s, line) == 1), $"{beat} ({string.Join(", ", lines)}; heard {string.Join(", ", order)})");
    }

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[] { RuneLayouts, FirstRune, GuardedRunes, Ram, Kasadya, Church, Drygha, Urzael, Adria, Heaven, Malthael, AdventureMalthael })
            try { ok &= check(o); }
            catch (Exception e) { ok = Expect(false, $"{check.Method.Name}: {e.GetType().Name}: {e.Message}"); }
        return ok;
    }

    static bool RuneLayouts(Options o)
    {
        var layouts = DRLGTemplate.Templates[WorldSno.x1_pand_ext_2_battlefields].Select(l => l.map.SelectMany(row => row).ToList()).ToList();
        return Expect(layouts.Count == 4 && layouts.All(l => l.Contains(346282) && l.Contains(300692)),
            $"273790/43: every map of the Battlefields has Korchoroth's scene and Volux's ({string.Join(", ", layouts.Select(l => $"{l.Contains(346282)}/{l.Contains(300692)}"))})");
    }

    static bool FirstRune(Options o)
    {
        using var s = Start(o, 400, Battlefields, 41);
        var path = s.Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook);
        var rune = path.GetActorBySNO(Rune);
        var ok = Expect(!Shown(rune), "273790/41: no siege rune lies on the Path of War yet");
        Go(s, path, path.GetActorsBySNO(ActorSno._x1_imperius).First(Shown).Position);
        Advance(s, Battlefields, 1);
        ok &= Hears(s, "273790/1: Imperius taunts the hero before he charges", Soon, 361265);
        Advance(s, Battlefields, 51);
        Go(s, path, rune.Position);
        ok &= Expect(s.WaitUntil(() => Shown(rune) && rune.IsRevealedToPlayer(s.Bot0.Player), Soon), "273790/51: the first rune appears");
        ok &= Hears(s, "273790/51: Imperius lands and speaks of it", Soon, 361280);
        ok &= Expect(Standing(path, ActorSno._x1_imperius).OfType<Living>().Any(i => i.Brain?.State == BrainState.Off),
            "273790/51: Imperius holds his position instead of chasing enemies");
        ok &= Expect(Standing(path, ActorSno._x1_imperius).Any(i => PowerMath.Distance2D(i.Position, rune.Position) < 20f), "273790/51: beside it");
        s.Bot0.Use(-1, rune);
        ok &= Expect(s.WaitUntil(() => At(s, Battlefields, 11), Soon), $"273790/11: the hero takes it ({Step(s)})");
        ok &= Expect(s.WaitUntil(() => Standing(path, ActorSno._x1_imperius).Count == 1, Soon), "273790/11: one Imperius waits at the overlook");
        return ok;
    }

    static bool GuardedRunes(Options o)
    {
        using var s = Start(o, 400, Battlefields, 43);
        var field = s.Game.GetWorld(WorldSno.x1_pand_ext_2_battlefields);
        List<Actor> Runes() => field.GetActorsBySNO(Rune);
        var ok = Expect(Runes().Count >= 2 && Runes().All(r => !Shown(r)), $"273790/43: no rune shows while the guardians live ({Runes().Count(Shown)} of {Runes().Count})");
        var guardians = new[] { ActorSno._x1_bigred_chronodemon_timetrapped_a, ActorSno._x1_bigred_chronodemon_event_forgottenwar }
            .Select(sno => field.GetActorsBySNO(sno).FirstOrDefault()).ToList();
        if (!Expect(guardians.All(g => g != null), $"273790/43: Korchoroth and Volux are there ({string.Join(", ", guardians.Select(g => g?.SNO))})")) return false;
        for (var i = 0; i < 2; i++)
        {
            var guardian = guardians[i];
            var rune = Runes().MinBy(r => PowerMath.Distance2D(r.Position, guardian.Position));
            Go(s, field, rune.Position);
            ok &= Expect(s.Game.QuestManager.QuestMarkerTargets(field).Contains(guardian), $"273790/43: the marker leads to {guardian.SNO}");
            ok &= Expect(!Shown(rune) && !rune.IsRevealedToPlayer(s.Bot0.Player), $"273790/43: his rune is out of reach");
            Kill(s, guardian);
            ok &= Expect(s.WaitUntil(() => Shown(rune) && rune.IsRevealedToPlayer(s.Bot0.Player), Soon), $"273790/43: {guardian.SNO}'s death reveals it");
            ok &= Expect(s.Game.QuestManager.QuestMarkerTargets(field).Contains(rune) && !s.Game.QuestManager.QuestMarkerTargets(field).Contains(guardian), "273790/43: and the marker moves to it");
            s.Bot0.Use(-1, rune);
            if (i == 1) return ok & Expect(s.WaitUntil(() => At(s, Battlefields, 45), Soon), $"273790/45: two runes end the step ({Step(s)})");
            s.WaitUntil(() => false, Moment);
            s.Bot0.Use(-1, rune);
            s.WaitUntil(() => !At(s, Battlefields, 43), Moment);
            if (!Expect(At(s, Battlefields, 43), $"273790/43: one rune taken twice does not ({Step(s)})")) return false;
        }
        return ok;
    }

    static bool Ram(Options o)
    {
        using var s = Start(o, 400, Breach, 32);
        var ram = Enter(s, WorldSno.x1_pand_batteringram);
        if (At(s, Breach, 32)) Advance(s, Breach, 25);
        List<Actor> Tyraels() => Standing(ram, ActorSno._x1_tyrael_pandext).Concat(Standing(ram, ActorSno._x1_tyrael_ram)).ToList();
        var ok = Expect(s.WaitUntil(() => Tyraels() is [Minion { QuestFollower: true }], Soon), $"269552/25: one Tyrael, who follows the hero ({string.Join(", ", Tyraels().Select(t => t.GetType().Name))})");
        Advance(s, Breach, 27);
        ok &= Expect(s.WaitUntil(() => Standing(ram, Hook).Count == 4, Soon), $"269552/27: four Siege Hooks hold the ram ({Standing(ram, Hook).Count})");
        ok &= Hears(s, "269552/27: Tyrael calls for the hooks", Soon, 312669);
        var mark = s.Bot0.Client.MarkInbox();
        bool Checked(int task) => s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>().Any(m => m.snoQuest == Breach && m.StepID == 27 && m.TaskIndex == task && m.Checked == 1);
        Kill(s, Standing(ram, ActorSno._x1_westmarchbrute_batteringramboss).Single());
        s.WaitUntil(() => !At(s, Breach, 27), Moment);
        ok &= Expect(At(s, Breach, 27) && Checked(1) && !Checked(0), $"269552/27: Mordrath's death is not enough ({Step(s)})");
        for (var left = Standing(ram, Hook).Count; left > 0; left--)
        {
            ok &= Expect(At(s, Breach, 27), $"269552/27: {left} hooks left ({Step(s)})");
            Kill(s, Standing(ram, Hook).First());
        }
        ok &= Expect(s.WaitUntil(() => At(s, Breach, 29), Soon) && Checked(2) && Checked(0), $"269552/29: the last hook frees the ram ({Step(s)})");
        ok &= Expect(Tyraels() is [Minion], $"269552/29: Tyrael still follows ({Tyraels().Count})");
        foreach (var leader in new[] { ActorSno._x1_leaperangel_a_fortressunique, ActorSno._x1_sniperangel_a_fortressunique })
        {
            if (!Expect(s.WaitUntil(() => Standing(ram, leader).Count > 0, Soon), $"269552/29: {leader} comes")) return false;
            Kill(s, Standing(ram, leader).First());
        }
        ok &= Hears(s, "269552/29: Tyrael, before the last blow", Soon, 292240);
        Advance(s, Breach, 22);
        ok &= Hears(s, "269552/22: the hero, once the gate is broken", Soon, 292310);
        return ok & Expect(s.WaitUntil(() => Tyraels().Count == 0, Soon), $"269552/22: Tyrael leaves ({Tyraels().Count})");
    }

    static bool Kasadya(Options o)
    {
        using var s = Start(o, 400, Fall, 2);
        var streets = s.Game.GetWorld(WorldSno.x1_westm_intro);
        var ophelia = streets.GetActorBySNO(ActorSno._x1_westmarchfemale_deathmaidenkill);
        if (!Expect(ophelia != null, "251355: Ophelia is in the alley")) return false;
        List<Actor> Maidens() => Standing(streets, ActorSno._x1_westm_intro_deathangel);
        Enter(s, WorldSno.x1_westm_intro);
        if (!At(s, Fall, 59)) Advance(s, Fall, 59);
        var ok = Expect(Maidens().Count == 0, $"251355/59: no death maiden stands in the streets ({Maidens().Count})");
        Go(s, streets, new Vector3D(ophelia.Position.X + 18f, ophelia.Position.Y - 7f, ophelia.Position.Z));
        ok &= Expect(s.WaitUntil(() => Maidens().Count == 1, Soon), "251355/59: Kasadya falls on the townsfolk");
        ok &= Hears(s, "251355/59: Ophelia, Kasadya and the hero", Scene, 308768, 308772, 323834);
        return ok & Expect(s.WaitUntil(() => Maidens().Count == 0, Soon), "251355/59: Kasadya leaves");
    }

    static bool Church(Options o)
    {
        using var s = Start(o, 400, Fall, 59);
        var streets = s.Game.GetWorld(WorldSno.x1_westm_intro);
        List<Actor> Generals() => Standing(streets, ActorSno._x1_westmhub_general);
        Advance(s, Fall, 14);
        var ok = Expect(Generals().Count == 1, $"251355/14: one general fights before the Cathedral ({Generals().Count})");
        if (Generals().Count == 0) return false;
        Go(s, streets, Generals()[0].Position);
        ok &= Hears(s, "251355/14: he calls to defend the church", Soon, 308834);
        Advance(s, Fall, 57);
        ok &= Hears(s, "251355/57: he leads the way", Soon, 308964);
        ok &= Expect(s.WaitUntil(() => Generals().Count == 0, Soon), "251355/57: and goes in");
        Advance(s, Fall, 18);
        Enter(s, WorldSno.x1_westmarch_cath_int);
        return ok & Hears(s, "251355/18: the general, Tyrael and Kasadya", Scene, 309278, 275873, 309300);
    }

    static bool Drygha(Options o)
    {
        using var s = Start(o, 400, Souls, 57);
        var court = s.Game.GetWorld(WorldSno.x1_westm_deathorb_gideonscourt);
        Go(s, court, court.GetActorBySNO(ActorSno._x1_deathmaiden_unique_deathorb_b).Position);
        s.WaitUntil(() => Heard(s, 313333) == 1, Soon);
        Advance(s, Souls, 60);
        return Hears(s, "284683/60: Drygha wakes", Soon, 321891);
    }

    // Held until the scene has ended: no hit lands before the last line.
    static bool Unhurt(Session s, Actor boss, string beat, params int[] lines)
    {
        Hit(s, boss, 1e15f);
        var ok = Expect(!boss.Dead && Health(boss) == 1f, $"{beat}: cannot be hurt before the first word ({Health(boss):P0})");
        ok &= !boss.Dead && Hears(s, beat, Scene, lines);
        if (boss.Dead) return false;
        return ok & Expect(s.WaitUntil(() => { Hit(s, boss, boss.Attributes[GameAttributes.Hitpoints_Max_Total] * 0.05f); return Health(boss) < 1f; }, TimeSpan.FromSeconds(30)),
            $"{beat}: the fight begins after it ({Health(boss):P0})");
    }

    static Actor BossIn(World arena, ActorSno sno) => arena.GetActorBySNO(sno, true) ?? arena.GetActorsBySNO(sno).First();

    static bool Urzael(Options o)
    {
        using var s = Start(o, 400, Harbinger, 6);
        var arena = Enter(s, WorldSno.x1_urzael_arena);
        var urzael = BossIn(arena, ActorSno._x1_urzael_boss);
        if (!At(s, Harbinger, 12)) Advance(s, Harbinger, 12);
        Go(s, arena, arena.GetStartingPointById(171).Position);
        var ok = Unhurt(s, urzael, "285098/12: Urzael's entrance", 274357, 364382, 287468);
        if (urzael.Dead) return false;
        ok &= Expect(Heard(s, 345773) == 0, "285098/12: he does not burn yet");
        Hit(s, urzael, urzael.Attributes[GameAttributes.Hitpoints_Max_Total] * 0.6f);
        ok &= Hears(s, "285098/12: at half health the demonspawn shall burn", Soon, 345773);
        Hit(s, urzael, 1e15f);
        return ok & Expect(s.WaitUntil(() => At(s, Harbinger, 14), Soon), $"285098/14: his death ends the step ({Step(s)})");
    }

    static bool Adria(Options o)
    {
        using var s = Start(o, 400, Witch, 110);
        var arena = Enter(s, WorldSno.x1_adria_boss_arena_02);
        var demon = BossIn(arena, ActorSno._x1_adria_boss);
        if (!At(s, Witch, 14)) Advance(s, Witch, 14);
        (int, int, int) Cast() => (Standing(arena, ActorSno._x1_catacombs_adria).Count, Standing(arena, ActorSno._x1_adria_boss_scriptedsequenceonly).Count, Standing(arena, ActorSno._x1_adria_boss).Count);
        var ok = Expect(s.WaitUntil(() => Cast() == (1, 0, 0), Soon), $"257120/14: Adria the witch, alone, begins the ritual {Cast()}");
        ok &= Unhurt(s, demon, "257120/14: the ritual", 351142, 377054, 260103, 353175);
        if (demon.Dead) return false;
        ok &= Expect(Cast() == (0, 0, 1), $"257120/14: only the demon fights {Cast()}");
        ok &= Hears(s, "257120/14: she tells of Diablo's vision", TimeSpan.FromSeconds(20), 326076);
        Hit(s, demon, 1e15f);
        return ok & Expect(s.WaitUntil(() => At(s, Witch, 78), Soon), $"257120/78: her death ends the step ({Step(s)})");
    }

    static bool Heaven(Options o)
    {
        using var s = Start(o, 400, Gate, 15);
        var heaven = s.Game.GetWorld(WorldSno.x1_heaven_pandemonium_portal);
        Enter(s, WorldSno.x1_heaven_pandemonium_portal);
        if (!At(s, Gate, 17)) Advance(s, Gate, 17);
        Go(s, heaven, heaven.GetActorBySNO(ActorSno._x1_deathmaiden_unique_heaven_vo).Position);
        var ok = Hears(s, "263851/17: Lamiel orders the gate destroyed, then sees the hero", Scene, 361123, 361166);
        Advance(s, Gate, 19);
        Go(s, heaven, heaven.GetActorBySNO(ActorSno._x1_imperius_heaventopandgate).Position);
        return ok & Hears(s, "263851/19: Imperius at the gate", Soon, 361184);
    }

    static bool Malthael(Options o)
    {
        using var s = Start(o, 400, AngelOfDeath, 3);
        var arena = s.Game.GetWorld(WorldSno.x1_malthael_boss_arena);
        var props = new[] { ActorSno._event_blacksoulstone, ActorSno._x1_death_orb_little_event_worldstone, ActorSno._x1_malthael_boss_bg_stage_2 };
        var ok = Expect(props.All(p => Standing(arena, p).Count == 0), "273408/8: the soulstone waits for its scene");
        Enter(s, WorldSno.x1_malthael_boss_arena);
        if (!At(s, AngelOfDeath, 8)) Advance(s, AngelOfDeath, 8);
        var malthael = BossIn(arena, ActorSno._x1_malthael_boss);
        ok &= Unhurt(s, malthael, "273408/8: Malthael's entrance", 328785, 364144, 364146);
        if (malthael.Dead) return false;
        ok &= Hears(s, "273408/8: he taunts the hero in the fight", TimeSpan.FromSeconds(30), 351537);
        Hit(s, malthael, malthael.Attributes[GameAttributes.Hitpoints_Max_Total] * 0.45f);
        ok &= Hears(s, "273408/8: his second form", Soon, 328787);
        Hit(s, malthael, 1e15f);
        ok &= Expect(!malthael.Dead && Math.Abs(Health(malthael) - 1f / 3f) < 0.01f, $"273408/8: no hit skips the last phase ({Health(malthael):P0})");
        if (malthael.Dead) return false;
        ok &= Expect(s.WaitUntil(() => Standing(arena, ActorSno._event_blacksoulstone).Count == 1, Soon), "273408/8: the Black Soulstone appears");
        Hit(s, malthael, 1e15f);
        ok &= Expect(!malthael.Dead, "273408/8: nor can he be killed while he takes its power");
        ok &= Hears(s, "273408/8: the soulstone's power", Scene, 328791, 364682);
        ok &= Expect(s.WaitUntil(() => { Hit(s, malthael, 1e15f); return malthael.Dead; }, TimeSpan.FromSeconds(30)), "273408/8: then he can die");
        ok &= Expect(Heard(s, 358159) == 1, $"273408/8: with his last words (358159: {Heard(s, 358159)})");
        ok &= Expect(Standing(arena, ActorSno._event_blacksoulstone).Count == 0, "273408/21: the soulstone is gone");
        return ok & Expect(s.WaitUntil(() => At(s, AngelOfDeath, 21), Soon), $"273408/21: his death ends the step ({Step(s)})");
    }

    static bool AdventureMalthael(Options o)
    {
        using var s = Start(o, 3000, 312429, -1);
        var ok = true;
        foreach (var (place, sno) in new[] { (WorldSno.x1_urzael_arena, ActorSno._x1_urzael_boss), (WorldSno.x1_adria_boss_arena_02, ActorSno._x1_adria_boss), (WorldSno.x1_malthael_boss_arena, ActorSno._x1_malthael_boss) })
        {
            var arena = Enter(s, place);
            var boss = BossIn(arena, sno);
            ok &= Expect(s.WaitUntil(() => Shown(boss), Soon) && !boss.Disable && !s.Game.HasActiveScene(arena), $"Adventure Mode: {sno} has no scene to play");
            Hit(s, boss, 1e15f);
            ok &= Expect(boss.Dead, $"Adventure Mode: and one hit can kill ({Health(boss):P0})");
        }
        return ok;
    }
}
