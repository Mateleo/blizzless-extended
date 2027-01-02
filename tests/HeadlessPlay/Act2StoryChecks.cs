using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using static HeadlessPlay.EscortStoryChecks;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The story beats of Act II that were missing: the Enchantress' ambush, Maghda's entrance, Kulle's company and betrayal,
// the evacuation and the siege of Caldeum (retail: Pbs-B7Jci9g).
internal static class Act2StoryChecks
{
    static readonly TimeSpan Moment = TimeSpan.FromSeconds(2), Soon = TimeSpan.FromSeconds(10), Late = TimeSpan.FromSeconds(60);
    const ActorSno Kulle = ActorSno._zoltunkullefollower;

    static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;
    static int Plays(Session s, int talk) => s.Bot0.Player.Conversations.Plays(talk);

    static bool Heard(Session s, int talk, string when) =>
        Expect(s.WaitUntil(() => Plays(s, talk) > 0, Soon) && Plays(s, talk) == 1, $"{when}: {talk} plays once ({Plays(s, talk)}, {Step(s)})");

    static void Skip(Session s, int talk)
    {
        lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.Stop(talk);
    }

    static void Kill(Session s, Actor monster)
    {
        lock (s.Game.UpdateLock)
        {
            monster.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = monster.World }, DamageType.Physical, monster).Apply();
        }
    }

    static Vector3D PlaceIn(World world, int scene, float x, float y, float z) =>
        world.Scenes.Values.First(sc => sc.SceneSNO.Id == scene).Position + new Vector3D(x, y, z);

    static int Count(World world, params ActorSno[] who) => world.GetActorsBySNO(who).Count(a => a is not Minion && Shown(a));

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[] { Ambush, EirenasStory, Maghda, KulleFollows, KulleReturns, Betrayal, Soulstone, Evacuation, EvacuationTimesOut, Siege, BelialsSoul })
            try { ok &= check(o); }
            catch (Exception e) { ok = Expect(false, $"{check.Method.Name}: {e.GetType().Name}: {e.Message}"); }
        return ok;
    }

    static bool Ambush(Options o)
    {
        using var s = Start(o, 100, 80322, 85);
        var world = s.Game.GetWorld(WorldSno.caout_town);
        Advance(s, 80322, 50);
        var enchantress = world.GetActorsBySNO(ActorSno._enchantressnpc).First(Shown);
        Go(s, world, enchantress.Position);
        Advance(s, 80322, 61);
        var ok = Expect(!s.WaitUntil(() => !At(s, 80322, 61), Moment), $"80322/61: walking beside the Enchantress does not end the step ({Step(s)})");
        ok &= Heard(s, 198467, "80322/61, on the way");
        ok &= Expect(Plays(s, 169360) == 0, "80322/61: nobody is near them yet");
        if (!ok) return false;
        var before = world.GetActorsBySNO(ActorSno._triunecultist_c).Select(a => a.GlobalID).ToHashSet();
        Go(s, world, PlaceIn(world, 31389, 190f, 162f, 189f));
        List<Actor> Ambushers() => world.GetActorsBySNO(ActorSno._triunecultist_c).Where(a => !a.Dead && !before.Contains(a.GlobalID)).ToList();
        ok &= Expect(s.WaitUntil(() => Ambushers().Count == 7, Soon), $"80322/61: the seven of the ambush spring it ({Ambushers().Count})");
        ok &= Heard(s, 169360, "80322/61, at the ambush") & Heard(s, 86460, "80322/61, at the ambush");
        var ambushers = Ambushers();
        foreach (var cultist in ambushers.Skip(1)) Kill(s, cultist);
        ok &= Expect(!s.WaitUntil(() => !At(s, 80322, 61), Moment), $"80322/61: one living cultist keeps the step open ({Step(s)})");
        Kill(s, ambushers[0]);
        ok &= Expect(s.WaitUntil(() => At(s, 80322, 52), Soon), $"80322/61: the last one's death ends it ({Step(s)})");

        // She talks at her camp as another actor than the one she set out as, and it is that one who joins.
        Vector3D camp = null;
        ok &= Expect(s.WaitUntil(() => (camp = world.GetActorsBySNO(ActorSno._enchantressnpc).FirstOrDefault(a => a is not Minion && Shown(a))?.Position) != null, Soon),
            "80322/52: the Enchantress stands at her camp");
        Advance(s, 80322, 102);
        ok &= Expect(s.WaitUntil(() => Escorts(s, ActorSno._enchantressnpc).Count == 1, Soon), "80322/102: she comes along");
        s.WaitUntil(() => false, Moment);
        var left = world.GetActorsBySNO(ActorSno._enchantressnpc).Where(a => a is not Minion && Shown(a)).ToList();
        return ok & Expect(left.Count == 0, $"80322/102: and nobody is left standing at the camp ({left.Count} at {camp})");
    }

    // Retail (3:31:20): at the bridge she "is no longer following you" and stands there to be clicked.
    static bool EirenasStory(Options o)
    {
        using var s = Start(o, 100, 80322, 106);
        var world = s.Game.GetWorld(WorldSno.caout_town);
        List<Actor> Eirenas() => world.GetActorsBySNO(ActorSno._enchantressnpc).Where(a => Shown(a) && a.IsRevealedToPlayer(s.Bot0.Player)).ToList();
        const ActorSno rope = ActorSno._caout_mine_rope_short;
        var bridge = world.GetActorBySNO(ActorSno._caoutstingingwinds_illusion_bridge).Position;
        Go(s, world, world.GetActorBySNO(ActorSno._caldeumguard_cleaver_a_jarulf).Position);
        // A resumed game has no escort: the step that adds her runs with the hero there.
        lock (s.Game.UpdateLock) s.Game.QuestProgress.AddUniqueFollower(world, ActorSno._enchantressnpc);
        s.WaitUntil(() => Eirenas().Count == 1, Soon);
        s.WaitUntil(() => false, Moment);
        var escort = Eirenas().FirstOrDefault();
        var ok = Expect(Eirenas().Count == 1 && ClientClick.Refusal(s.Bot0, escort) != null, $"80322/106: the client can't click her while she follows ({Eirenas().Count})");
        Advance(s, 80322, 58);
        lock (s.Game.UpdateLock) world.SpawnMonster(rope, s.Bot0.Player.Position);
        s.Bot0.MoveTo(s.Bot0.Player.Position);
        ok &= Expect(!s.WaitUntil(() => !At(s, 80322, 58), Moment), $"80322/58: the ropes of a ruined mine are not the bridge ({Step(s)})");
        Go(s, world, world.GetActorsBySNO(rope).MinBy(r => PowerMath.Distance2D(r.Position, bridge)).Position);
        ok &= Expect(s.WaitUntil(() => At(s, 80322, 117), Soon), $"80322/58: the bridge ends the step ({Step(s)})");
        ok &= Heard(s, 198579, "80322/117");
        var eirena = Eirenas().FirstOrDefault();
        var refusal = eirena == null ? "nobody is there" : ClientClick.Refusal(s.Bot0, eirena);
        ok &= Expect(Eirenas().Count == 1 && refusal == null, $"80322/117: the client lets the hero click her ({refusal ?? "it does"})");
        if (eirena == null) return false;
        var waits = new Vector3D(eirena.Position);
        ok &= Expect(PowerMath.Distance2D(waits, s.Bot0.Player.Position) < 15f, $"80322/117: she is beside the hero ({waits}, {s.Bot0.Player.Position})");
        s.WaitUntil(() => false, Moment);
        ok &= Expect(PowerMath.Distance2D(waits, eirena.Position) < 1f, $"80322/117: and waits there ({waits} -> {eirena.Position})");
        ok &= Expect(s.Bot0.Player.CountFollowers(ActorSno._enchantressnpc) == 0, "80322/117: she follows no longer");
        Go(s, world, eirena.Position);
        s.Bot0.Use(-1, eirena);
        ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(145343), Soon), "80322/117: a click starts her story (145343)");
        Skip(s, 145343);
        ok &= Expect(s.WaitUntil(() => !At(s, 80322, 117), Soon), $"80322/117: its end ends the step ({Step(s)})");
        return ok & Expect(s.WaitUntil(() => Eirenas().Count == 0, Soon), $"{Step(s)}: and she is gone from the bridge ({Eirenas().Count})");
    }

    static bool Maghda(Options o)
    {
        using var s = Start(o, 100, 74128, 54);
        Advance(s, 74128, 26);
        var arena = s.Game.GetWorld(WorldSno.caout_cellar_alcarnus_main);
        Go(s, WorldSno.caout_cellar_alcarnus_main);
        var maghda = arena.GetActorsBySNO(ActorSno._maghda).OfType<Monster>().FirstOrDefault(Shown);
        if (!Expect(maghda != null, "74128/26: Maghda is in her arena")) return false;
        bool Safe() => maghda.Attributes[GameAttributes.Invulnerable] && maghda.Disable;
        var ok = Heard(s, 201387, "74128/26, on entering");
        ok &= Expect(Safe(), "74128/26: she neither fights nor can be hurt while she speaks");
        Skip(s, 201387);
        ok &= Expect(s.WaitUntil(() => !Safe() && !maghda.Disable && !maghda.Attributes[GameAttributes.Invulnerable], Soon), "74128/26: then the fight begins");
        ok &= Expect(Plays(s, 81414) == 0 && At(s, 74128, 26), $"74128/26: it is not over ({Step(s)})");
        Kill(s, maghda);
        return ok & Expect(s.WaitUntil(() => At(s, 74128, 9), Soon), $"74128/26: her death ends the step ({Step(s)})") & Heard(s, 81414, "74128/9, over her body");
    }

    static bool KulleFollows(Options o)
    {
        using var s = Start(o, 100, 57335, -1);
        Advance(s, 57335, 34);
        s.WaitUntil(() => Escorts(s, Kulle).Count > 0, Soon);
        var ok = Following(s, Kulle, 1) & Heard(s, 204714, "57335/34");
        var town = s.Game.GetWorld(WorldSno.caout_town);
        ok &= Expect(Plays(s, 148643) == 0 && Plays(s, 155292) == 0, "57335/34: his lines wait for their places");
        Go(s, town, PlaceIn(town, 143181, 27f, 35f, 0f));
        ok &= Heard(s, 148643, "57335/34, at the Oasis waypoint") & Following(s, Kulle, 1);
        Go(s, town, PlaceIn(town, 57508, 140f, 95f, 8f));
        ok &= Heard(s, 155292, "57335/34, at the aqueduct gate");
        Go(s, WorldSno.a2dun_aqd_special_01);
        Advance(s, 57335, 52);
        ok &= Following(s, Kulle, 1);
        Go(s, WorldSno.a2dun_aqd_special_01);
        Advance(s, 57335, 54);
        ok &= Heard(s, 187263, "57335/54, past the waterfall");
        Advance(s, 57335, 24);
        ok &= Heard(s, 148714, "57335/24, in the Desolate Sands");
        Skip(s, 148714);
        ok &= Expect(s.WaitUntil(() => Plays(s, 187278) == 1, Late), "57335/24: 187278 follows a little later");
        Advance(s, 57337, 25);
        ok &= Heard(s, 147062, "57337/25") & Following(s, Kulle, 1);
        Go(s, WorldSno.a2dun_zolt_lobby);
        ok &= Expect(s.WaitUntil(() => Plays(s, 177683) == 1, Soon), "57337/39: he opens his archives (177683)");
        Advance(s, 57337, 35);
        Go(s, WorldSno.a2dun_zolt_level01);
        ok &= Heard(s, 148796, "57337/35, in the first archive");
        s.WaitUntil(() => false, Moment);
        foreach (var (level, line) in new[] { (WorldSno.a2dun_zolt_level01, 62519), (WorldSno.a2dun_zolt_level02, 149240) })
        {
            Go(s, level);
            var world = s.Game.GetWorld(level);
            var seal = world.GetActorsBySNO(ActorSno._a2dun_zolt_centerpiece_a).First(Shown);
            Go(s, world, seal.Position);
            s.Bot0.Use(-1, seal);
            ok &= Heard(s, line, $"57337/35, {level}'s Shadow Lock");
        }
        ok &= Expect(At(s, 57337, 41), $"57337/35: both locks end the step ({Step(s)})");
        var realm = s.Game.GetWorld(WorldSno.a2dun_zolt_shadowrealm_level01);
        Go(s, WorldSno.a2dun_zolt_shadowrealm_level01);
        if (!At(s, 57337, 0)) Advance(s, 57337, 0);
        ok &= Heard(s, 187549, "57337/0, in the Realm of Shadow");
        Go(s, realm, realm.GetActorsBySNO(ActorSno._a2dun_zolt_body_container).First().Position);
        return ok & Heard(s, 149178, "57337/0, by his body") & Following(s, Kulle, 1);
    }

    static bool KulleReturns(Options o)
    {
        using var s = Start(o, 100, 57337, 41);
        var lobby = s.Game.GetWorld(WorldSno.a2dun_zolt_lobby);
        Go(s, WorldSno.a2dun_zolt_lobby);
        // A resumed game has him again.
        s.WaitUntil(() => Escorts(s, Kulle).Count > 0, Soon);
        var ok = Following(s, Kulle, 1);
        Advance(s, 57337, 3);
        var leah = lobby.GetActorsBySNO(ActorSno._leah).OfType<InteractiveNPC>().First(Shown);
        Go(s, lobby, leah.Position);
        s.Bot0.Use(-1, leah);
        ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(62505), Soon), "57337/3: Leah's ritual (62505)");
        Skip(s, 62505);
        ok &= Heard(s, 62511, "57337/3, as he rises") & Expect(At(s, 57337, 3), $"57337/3: the step waits for him ({Step(s)})");
        ok &= Expect(Count(lobby, ActorSno._zoltunkulleimage) == 1, $"57337/3: he stands there in the flesh ({Count(lobby, ActorSno._zoltunkulleimage)})") & Expect(s.WaitUntil(() => Escorts(s, Kulle).Count == 0, Moment), "57337/3: and his spirit no longer follows");
        Skip(s, 62511);
        ok &= Expect(s.WaitUntil(() => At(s, 57337, 26), Soon), $"57337/3: then to his sanctum ({Step(s)})");
        return ok & Expect(s.WaitUntil(() => Count(lobby, ActorSno._zoltunkulleimage) == 0, Soon), "57337/26: he has gone ahead") & Following(s, Kulle, 0);
    }

    static bool Betrayal(Options o)
    {
        using var s = Start(o, 100, 57337, 26);
        var chamber = s.Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04);
        Go(s, WorldSno.a2dun_zolt_bossfight_level04);
        if (!At(s, 57337, 27)) Advance(s, 57337, 27);
        var kulle = chamber.GetActorsBySNO(ActorSno._zoltunkulle).OfType<Monster>().FirstOrDefault(Shown);
        if (!Expect(kulle != null, "57337/27: Kulle is in his sanctum")) return false;
        var ok = true;
        var lines = new[] { 179614, 201414, 202697 };
        for (var i = 0; i < lines.Length; i++)
        {
            ok &= Heard(s, lines[i], "57337/27") & Expect(At(s, 57337, 27) && lines.Skip(i + 1).All(l => Plays(s, l) == 0), $"57337/27: {lines[i]} in its turn ({Step(s)})");
            ok &= Expect(kulle.Attributes[GameAttributes.Invulnerable] && kulle.Disable, $"57337/27: no fight during {lines[i]}");
            if (!ok) return false;
            Skip(s, lines[i]);
        }
        return ok & Expect(s.WaitUntil(() => At(s, 57337, 4) && !kulle.Attributes[GameAttributes.Invulnerable] && !kulle.Disable, Soon), $"57337/4: then he fights ({Step(s)})");
    }

    static bool Soulstone(Options o)
    {
        using var s = Start(o, 100, 57337, 26);
        var chamber = s.Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04);
        var allies = new[] { ActorSno._adria, ActorSno._leahrefugeecamp, ActorSno._tyrael };
        Advance(s, 57337, 31);
        Go(s, WorldSno.a2dun_zolt_bossfight_level04);
        var stone = chamber.GetActorsBySNO(ActorSno._a2dun_zolt_black_soulstone).First(Shown);
        Go(s, chamber, stone.Position);
        var ok = Expect(Count(chamber, allies) == 0, $"57337/31: the hero is alone with the stone ({Count(chamber, allies)} allies)");
        s.Bot0.Use(-1, stone);
        ok &= Heard(s, 167635, "57337/31, with the stone in hand") & Expect(At(s, 57337, 31), $"57337/31: the step waits for the talk ({Step(s)})");
        ok &= Expect(s.WaitUntil(() => Count(chamber, allies) == 3, Soon), $"57337/31: Leah, Adria and Tyrael are there ({Count(chamber, allies)})");
        Skip(s, 167635);
        ok &= Expect(s.WaitUntil(() => At(s, 57337, 33), Soon), $"57337/31: its end ends the step ({Step(s)})");
        return ok & Expect(s.WaitUntil(() => Count(chamber, allies) == 0, Soon), $"57337/33: they have left for the camp ({Count(chamber, allies)} there)");
    }

    static readonly ActorSno[] Rescued = { ActorSno._caldeumpoor_male_a_evacuation1, ActorSno._caldeumpoor_male_a_evacuation2, ActorSno._caldeumpoor_male_a_evacuation3 };

    static Session AtTheEvacuation(Options o, out World town, out GameMessage mark)
    {
        var s = Start(o, 100, 121792, -1);
        town = s.Game.GetWorld(WorldSno.caout_town);
        var sewer = town.GetActorsBySNO(ActorSno._g_portal_circle_blue_evacuation).First();
        Go(s, town, sewer.Position);
        Advance(s, 121792, 23);
        mark = s.Bot0.Client.MarkInbox();
        Advance(s, 121792, 21);
        return s;
    }

    static bool Evacuation(Options o)
    {
        using var s = AtTheEvacuation(o, out var town, out var mark);
        var sewer = town.GetActorsBySNO(ActorSno._g_portal_circle_blue_evacuation).First();
        var snakes = town.GetActorsBySNO(ActorSno._snakeman_melee_b).Count(a => !a.Dead);
        var ok = Expect(snakes == 12, $"121792/21: the twelve spawners whose markers name one send Belial's guard ({snakes})") & Heard(s, 178852, "121792/21");
        Skip(s, 178852);
        ok &= Expect(!s.WaitUntil(() => !At(s, 121792, 21), Moment), $"121792/21: Asheara's order does not end the step ({Step(s)})");
        ok &= Expect(s.Bot0.Client.MessagesAfter(mark).OfType<TimedEventStartedMessage>().Any(m => m.Event.snoTimedEvent == 115494 &&
            m.Event.ExpirationTime - m.Event.StartTime == 180 * 60), "121792/21: the timed event 115494 gives three minutes");
        List<Actor> Carts() => town.GetActorsBySNO(ActorSno._evacuation_refugee_cart).Where(a => Shown(a) && !a.Attributes[GameAttributes.Gizmo_Has_Been_Operated]).ToList();
        ok &= Expect(Carts().Count == 9, $"121792/21: nine carts hide refugees ({Carts().Count})");
        ok &= Heard(s, 214226, "121792/21");
        if (!ok) return false;

        var bomb = town.GetActorsBySNO(ActorSno._belialfirebomb).Where(Shown).OrderBy(b => PowerMath.Distance2D(b.Position, sewer.Position)).First();
        Go(s, town, new Vector3D(bomb.Position.X + 10f, bomb.Position.Y, bomb.Position.Z));
        ok &= Expect(s.WaitUntil(() => town.GetActorsBySNO(ActorSno._belial_groundbomb_pending).Any(), TimeSpan.FromSeconds(20)), "121792/21: fire falls near the hero, who need not stand on its mark");

        int Saved() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>().Where(m => m.StepID == 21 && m.TaskIndex == 2).Select(m => m.Counter).DefaultIfEmpty(0).Max();
        List<Actor> Walking() => town.GetActorsBySNO(Rescued).Where(Shown).ToList();
        var first = Carts().OrderBy(c => PowerMath.Distance2D(c.Position, sewer.Position)).First();
        Go(s, town, first.Position);
        s.Bot0.Use(-1, first);
        ok &= Expect(s.WaitUntil(() => Walking().Count == 3, Soon) && Saved() == 0, $"121792/21: three come out of the cart and none is safe yet ({Walking().Count}, {Saved()} saved)");
        ok &= Expect(s.Bot0.Player.CountAllFollowers() == 0, $"121792/21: they take no place among the companions ({s.Bot0.Player.CountAllFollowers()})");
        Go(s, town, sewer.Position);
        ok &= Expect(s.WaitUntil(() => Saved() == 3 && Walking().Count == 0, Late), $"121792/21: at the sewer they are saved ({Saved()}, {Walking().Count} left)");
        while (ok && Carts().FirstOrDefault() is { } cart)
        {
            Go(s, town, cart.Position);
            s.Bot0.Use(-1, cart);
            ok &= Expect(s.WaitUntil(() => cart.Attributes[GameAttributes.Gizmo_Has_Been_Operated], Soon), $"121792/21: the cart at {cart.Position} opens");
        }
        ok &= Expect(!s.WaitUntil(() => Plays(s, 155908) > 0, Moment), "121792/21: refugees on the way keep the step open");
        town.SpawnMonster(ActorSno._snakeman_melee_b, new Vector3D(sewer.Position.X + 12f, sewer.Position.Y, sewer.Position.Z));
        Go(s, town, sewer.Position);
        ok &= Expect(s.WaitUntil(() => Saved() == 27, Late), $"121792/21: all 27 are saved, past a snakeman by the sewer ({Saved()}; left: " +
            $"{string.Join(", ", Walking().Select(r => $"{PowerMath.Distance2D(r.Position, sewer.Position):0}"))} units away)");
        ok &= Heard(s, 155908, "121792/21, with everyone safe");
        ok &= Expect(s.Bot0.Client.MessagesAfter(mark).OfType<SNODataMessage>()
            .Any(m => m.Id == (int)Opcodes.TimedEventFinishedMessage && m.Field0 == 115494), "121792/21: the timer is taken off the screen");
        Skip(s, 155908);
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == 57339, Soon), $"121792/21: then to the gates ({Step(s)})");
        s.WaitUntil(() => Escorts(s, ActorSno._leah).Count == 1, Soon);
        return ok & Following(s, ActorSno._leah, 1) & Following(s, ActorSno._adria, 1) & Expect(Count(town, ActorSno._adria_uprising, ActorSno._leah_in_caldeum_uprising) == 0, "57339/10: without a double by the sewer");
    }

    static bool EvacuationTimesOut(Options o)
    {
        using var s = AtTheEvacuation(o, out var town, out _);
        if (!Expect(!s.WaitUntil(() => !At(s, 121792, 21), Soon), $"121792/21: the step waits for the refugees ({Step(s)})")) return false;
        var cart = town.GetActorsBySNO(ActorSno._evacuation_refugee_cart).First(Shown);
        Go(s, town, cart.Position);
        s.Bot0.Use(-1, cart);
        s.WaitUntil(() => town.GetActorsBySNO(Rescued).Any(), Soon);
        var ok = Expect(s.WaitUntil(() => Plays(s, 155908) == 1, TimeSpan.FromSeconds(200)), "121792/21: three minutes end it with refugees still in the carts");
        Skip(s, 155908);
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == 57339, Soon), $"121792/21: and the story goes on ({Step(s)})");
        return ok & Expect(s.WaitUntil(() => !town.GetActorsBySNO(Rescued).Any(Shown), Soon), "57339/10: nobody keeps following");
    }

    static bool Siege(Options o)
    {
        using var s = Start(o, 100, 57339, -1);
        Advance(s, 57339, 10);
        // The courtyard behind the city gate; the first starting point of the world is Belial's exit, at the palace.
        var city = s.Game.GetWorld(WorldSno.a2dun_cald_uprising);
        Go(s, city, PlaceIn(city, 86583, 134f, 183f, 0f));
        Advance(s, 57339, 12);
        s.WaitUntil(() => false, Moment);
        var barrier = city.GetActorsBySNO(ActorSno._a2dun_cald_belial_magic_blocker).OfType<Door>().FirstOrDefault();
        var gate = city.GetActorsBySNO(ActorSno._a2dun_cald_gate_belial_destroyable).OfType<Door>().FirstOrDefault();
        var kamyr = city.GetActorsBySNO(ActorSno._kamyr).OfType<Monster>().FirstOrDefault(Shown);
        var ok = Expect(kamyr != null, "57339/12: Kamyr holds the way") & Expect(barrier is { isOpened: false }, "57339/12: his barrier is up") &
            Expect(gate is { isOpened: false }, "57339/12: the palace gate is shut") & Expect(Plays(s, 154322) == 0, "57339/12: he has not seen the hero");
        if (!ok) return false;
        Go(s, city, new Vector3D(kamyr.Position.X + 25f, kamyr.Position.Y, kamyr.Position.Z));
        ok &= Heard(s, 154322, "57339/12, before Kamyr");
        ok &= Expect(!barrier.isOpened, "57339/12: the barrier stands while he lives");
        Kill(s, kamyr);
        ok &= Expect(s.WaitUntil(() => barrier.isOpened, Soon), "57339/12: and falls with him") & Expect(!gate.isOpened && Plays(s, 141550) == 0, "57339/12: the gate does not");
        Go(s, city, PlaceIn(city, 86586, 47.31f, 75.47f, 0f));
        ok &= Heard(s, 141550, "57339/12, at the palace gate") & Expect(!gate.isOpened, "57339/12: Leah needs a moment for the gate");
        Skip(s, 141550);
        ok &= Expect(s.WaitUntil(() => gate.isOpened, Soon), "57339/12: it gives way") & Heard(s, 210605, "57339/12");
        int AtTheGate(ActorSno who) => city.GetActorsBySNO(who).Count(a => a is not Minion && Shown(a) && PowerMath.Distance2D(a.Position, gate.Position) < 80f);
        ok &= Following(s, ActorSno._leah, 0) & Following(s, ActorSno._adria, 0) & Expect(AtTheGate(ActorSno._leah) == 1 && AtTheGate(ActorSno._adria) == 1 && At(s, 57339, 12),
            $"57339/12: Adria stays there with Leah ({string.Join(", ", city.GetActorsBySNO(ActorSno._leah, ActorSno._adria).Where(Shown).Select(a => $"{a.SNO} {a.GetType().Name} at {a.Position}"))}, {Step(s)})");
        var portal = city.GetActorsBySNO(ActorSno._boss_portal_belial).FirstOrDefault(p => Shown(p) && PowerMath.Distance2D(p.Position, gate.Position) < 10f);
        return ok & Expect(s.WaitUntil(() => (portal ??= city.GetActorsBySNO(ActorSno._boss_portal_belial).FirstOrDefault(Shown)) != null && portal.IsRevealedToPlayer(s.Bot0.Player), Soon),
            "57339/12: the way to Belial is open behind it");
    }

    static bool BelialsSoul(Options o)
    {
        using var s = Start(o, 100, 57339, 12);
        var room = s.Game.GetWorld(WorldSno.a2_belial_room_01);
        Advance(s, 57339, 13);
        Go(s, WorldSno.a2_belial_room_01);
        var soul = room.GetActorsBySNO(ActorSno._belial_bss_soul).First(Shown);
        Go(s, room, soul.Position);
        var allies = new[] { ActorSno._adria_azmodan_bss, ActorSno._tyrael };
        s.Bot0.Use(-1, soul);
        var ok = Heard(s, 80312, "57339/13, with the soul taken") & Expect(At(s, 57339, 13), $"57339/13: the step waits for the talk ({Step(s)})");
        ok &= Expect(s.WaitUntil(() => Count(room, allies) == 2, Soon), $"57339/13: Adria and Tyrael are there ({Count(room, allies)})");
        Skip(s, 80312);
        return ok & Expect(s.WaitUntil(() => At(s, 57339, 27) && Count(room, allies) == 0, Soon), $"57339/27: then they are off to the camp ({Step(s)}, {Count(room, allies)})");
    }
}
