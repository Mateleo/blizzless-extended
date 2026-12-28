using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using static HeadlessPlay.ActThreeMechanicsChecks;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The scenes and events of Act III's story, against the retail playthrough.
internal static class ActThreeStoryChecks
{
    const ActorSno Haile = ActorSno._a3_rampart_guard_captain, Burroughs = ActorSno._bastionskeepguard_melee_a_02_event_injured_catapult_follower,
        Lavail = ActorSno._a3_rampart_guard_captain_alt, Clyfton = ActorSno._act3_melee_soldier_manual_captain,
        Barricade = ActorSno._barricade_breakable_snow_a, Winch = ActorSno._a3dun_rmpt_ropeswitch_a_multiuse,
        Tyrael = ActorSno._tyrael_act3, Siegebreaker = ActorSno._siegebreakerdemon, Cydaea = ActorSno._mistressofpain,
        Daughter = ActorSno._succubus_daughterofpain, Heart = ActorSno._a3dun_crater_st_giantdemonheart_mob,
        Dome = ActorSno._a3dun_crater_st_giantdemonheart_shield, Azmodan = ActorSno._azmodan, Remnants = ActorSno._azmodan_bss_soulremnants;

    static readonly Vector3D CydaeasLair = new(348.79f, 495.65f, -50f), BeforeAzmodan = new(495.9f, 493.6f, 2.8f);

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[]
            { LiftAmbush, Catapults, LeavingAnEvent, TyraelAndTheGate, FirstCydaeaFight, SecondCydaeaFight, AzmodanFallsAndIsBound, AzmodanInAdventureMode })
        {
            Console.WriteLine($"-- {check.Method.Name}");
            ok &= check(o);
        }
        return ok;
    }

    static bool Hears(Session s, int line, int seconds) => s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(line) > 0, TimeSpan.FromSeconds(seconds));
    static bool Heard(Session s, int line) => s.Bot0.Player.Conversations.Plays(line) > 0;
    static bool Held(Actor a) => a.Attributes[GameAttributes.Untargetable];
    static bool Eventually(Session s, Func<bool> what, int seconds) => s.WaitUntil(what, TimeSpan.FromSeconds(seconds));
    static int Raised(Session s) => s.Game.QuestManager.Quests[93684].Steps[18].Objectives[0].Counter;

    static void Strike(Session s, Actor target)
    {
        lock (s.Game.UpdateLock)
            new HitPayload(new AttackPayload(new PowerContext { User = s.Bot0.Player, World = target.World }), false, target) { TotalDamage = 1e12f }.Apply();
    }

    static void SetHealth(Session s, Actor actor, float share)
    {
        lock (s.Game.UpdateLock) actor.Attributes[GameAttributes.Hitpoints_Cur] = actor.Attributes[GameAttributes.Hitpoints_Max_Total] * share;
    }

    static bool Letterboxed(Session s, GameMessage mark) => s.Bot0.Client.MessagesAfter(mark).OfType<CameraCriptedSequenceStartMessage>().Any();
    static bool LetterboxOver(Session s, GameMessage mark) => s.Bot0.Client.MessagesAfter(mark).Any(m => m.Id == (int)Opcodes.CameraSriptedSequenceStopMessage);

    #region Stonefort

    static World Stonefort(Session s) => s.Game.GetWorld(WorldSno.a3dun_rmpt_level02);

    static bool StartEvent(Session s, ActorSno who, int talk, int ev)
    {
        var host = Stonefort(s).GetActorBySNO(who) as InteractiveNPC;
        if (!Expect(host != null && Shown(host), $"event {ev}: {who} is in Stonefort")) return false;
        Go(s, Stonefort(s), host.Position);
        s.WaitUntil(() => host.IsRevealedToPlayer(s.Bot0.Player) && host.OffersConversation(talk), Soon);
        var raised = Raised(s);
        s.Bot0.Use(-1, host);
        var ok = Expect(Hears(s, talk, 5), $"event {ev}: a click on {who} starts his talk {talk}");
        End(s, talk);
        return ok & Expect(Eventually(s, () => s.Game.CurrentSideQuest == ev, 5) && Raised(s) == raised,
            $"event {ev}: which starts the event and raises nothing yet (side quest {s.Game.CurrentSideQuest}, {Raised(s)} raised)");
    }

    // Kills what the event sends until it is over.
    static bool Fight(Session s, int ev, int seconds, Action meanwhile = null)
    {
        var fought = 0;
        var over = Eventually(s, () =>
        {
            if (s.Game.CurrentSideQuest != ev) return true;
            foreach (var demon in Stonefort(s).Actors.Values.Where(a => a is Monster && Shown(a) && a.Attributes[GameAttributes.Quest_Monster]).ToList())
            {
                Kill(s, demon);
                fought++;
            }
            meanwhile?.Invoke();
            return false;
        }, seconds);
        return Expect(over && s.Game.QuestManager.SideQuests[ev].Completed && fought > 0, $"event {ev}: ends once its {fought} demons are dead");
    }

    static bool IsRaised(Session s, ActorSno catapult)
    {
        var arms = Stonefort(s).GetActorsBySNO(catapult).OfType<ActIIICatapult>().ToList();
        return arms.Count > 0 && arms.All(a => a.activated);
    }

    static bool LiftAmbush(Options o)
    {
        using var s = Start(o, 93684, 18);
        var fort = Stonefort(s);
        Go(s, fort, fort.StartingPoints.First().Position);
        var host = fort.GetActorBySNO(Haile);
        if (!Expect(host != null, "Stonefort: Captain Haile's lift is on the way to the catapults")) return false;
        var escort = fort.GetActorsBySNO(ActorSno._demontrooper_a).Where(a => a.CurrentScene == host.CurrentScene && !a.Dead).ToList();
        var ok = Expect(escort.Count == 4 && !escort.Any(Shown), $"the lift's demons are out of sight before it comes up ({escort.Count(Shown)}/{escort.Count})");
        if (!StartEvent(s, Haile, 106161, 106221)) return false;
        var dragus = false;
        ok &= Fight(s, 106221, 60, () => dragus |= Heard(s, 106195) && fort.GetActorsBySNO(ActorSno._a3_ramp_ambush_boss).Any());
        dragus |= fort.GetActorsBySNO(ActorSno._a3_ramp_ambush_boss).Any();
        ok &= Expect(dragus && escort.All(a => a.Dead || a.World == null), "Dragus and his escort come with the lift");
        foreach (var line in new[] { 106180, 106184, 106186, 106193, 106195, 106238 }) ok &= Expect(Hears(s, line, 3), $"event 106221: {line} is said");
        return ok & Expect(Raised(s) == 0 && At(s, 93684, 18), $"the ambush raises no catapult ({Now(s)})");
    }

    static bool Catapults(Options o)
    {
        using var s = Start(o, 93684, 18);
        var fort = Stonefort(s);
        Go(s, fort, fort.StartingPoints.First().Position);

        if (!StartEvent(s, Lavail, 108631, 154436)) return false;
        var ok = Expect(!((InteractiveNPC)fort.GetActorBySNO(Burroughs)).OffersConversation(154150), "one event at a time: Burroughs waits for Lavail's to end");
        var climbed = 0;
        ok &= Fight(s, 154436, 60, () => climbed = Math.Max(climbed, fort.GetActorsBySNO(ActorSno._siege_wallmonster_catapult).Count));
        ok &= Expect(climbed > 0 && Heard(s, 196396) && Hears(s, 191890, 3), "event 154436: siege beasts climb the wall, and its lines are said");
        ok &= Expect(Eventually(s, () => Raised(s) == 1, 3) && IsRaised(s, ActorSno._a3dun_wall_lift_gategizmorightface), $"one catapult is up ({Raised(s)})");

        if (!StartEvent(s, Burroughs, 154150, 154195)) return false;
        var barricade = fort.GetActorBySNO(Barricade);
        ok &= Expect(!Eventually(s, () => s.Game.CurrentSideStep != 6, 2), "event 154195: waits for the barricade");
        Go(s, fort, barricade.Position);
        s.WaitUntil(() => barricade.IsRevealedToPlayer(s.Bot0.Player), Soon);
        s.Bot0.Use(-1, barricade);
        ok &= Expect(Eventually(s, () => s.Game.CurrentSideStep == 4, 5), "event 154195: which breaks and lets the recruits out");
        var recruits = 0;
        ok &= Fight(s, 154195, 60, () => recruits = Math.Max(recruits, fort.GetActorsBySNO(ActorSno._bastionskeepguard_melee_a_01_event_catapult_follower).Count));
        ok &= Expect(recruits >= 3 && Heard(s, 174234) && Hears(s, 191877, 3), $"event 154195: recruits man the ropes ({recruits}), and its lines are said");
        ok &= Expect(Eventually(s, () => Raised(s) == 2, 3) && IsRaised(s, ActorSno._a3dun_wall_lift_gategizmolong), $"two catapults are up ({Raised(s)})");

        if (!StartEvent(s, Clyfton, 149812, 168859)) return false;
        var winch = fort.GetActorBySNO(Winch);
        Go(s, fort, winch.Position);
        s.WaitUntil(() => winch.IsRevealedToPlayer(s.Bot0.Player), Soon);
        s.Bot0.Use(-1, winch);
        ok &= Expect(!Eventually(s, () => s.Game.CurrentSideQuest != 168859, 2) && Raised(s) == 2, "event 168859: one turn of the winch is not enough");
        ok &= Fight(s, 168859, 60, () => s.Bot0.Use(-1, winch));
        ok &= Expect(Heard(s, 150608) && Heard(s, 150606) && Hears(s, 150850, 3) && Heard(s, 191896), "event 168859: its lines are said");
        ok &= Expect(IsRaised(s, ActorSno._a3dun_wall_lift_gategizmo), "the third catapult is up");
        ok &= Expect(Eventually(s, () => !fort.Actors.Values.Any(a => a is Monster && Shown(a) && a.Attributes[GameAttributes.Quest_Monster]), 3), "no quest monster is left behind");
        return ok & Expect(Eventually(s, () => At(s, 93684, 20), 5), $"93684/18: and three end the step ({Now(s)})");
    }

    static bool LeavingAnEvent(Options o)
    {
        using var s = Start(o, 93684, 18);
        var fort = Stonefort(s);
        Go(s, fort, fort.StartingPoints.First().Position);
        if (!StartEvent(s, Lavail, 108631, 154436)) return false;
        var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
        Go(s, hub, hub.StartingPoints.First().Position);
        var ok = Expect(Eventually(s, () => s.Game.CurrentSideQuest == -1, 45) && Raised(s) == 0, $"leaving Stonefort ends the event without a catapult ({Raised(s)})");
        s.Bot0.Player.Conversations.Stop(108631);
        return ok & StartEvent(s, Lavail, 108631, 154436);
    }

    #endregion

    static bool TyraelAndTheGate(Options o)
    {
        using var s = Start(o, 101750, -1);
        var bridge = s.Game.GetWorld(WorldSno.a3_battlefields_02);
        var arena = s.Game.GetWorld(WorldSno.a3_battlefields_03);
        var player = s.Bot0.Player;
        var waiting = bridge.GetActorsBySNO(Tyrael).First(a => a is not Minion);
        Go(s, bridge, waiting.Position);
        Advance(s, 101750, 1);
        Minion Companion() => player.World.GetActorsBySNO(Tyrael).OfType<Minion>().FirstOrDefault();
        var ok = Expect(Eventually(s, () => Companion() != null && !Shown(waiting), 5) && player.CountFollowers(Tyrael) == 1,
            $"101750/1: Tyrael goes with the hero, and none stays at Rakkis Crossing ({player.CountFollowers(Tyrael)})");
        Advance(s, 101750, 10);
        List<Actor> Beasts() => arena.GetActorsBySNO(Siegebreaker).Where(Shown).ToList();
        Go(s, arena, arena.GetStartingPointById(172).Position);
        ok &= Expect(Eventually(s, () => Companion() != null, 5) && player.CountFollowers(Tyrael) == 1, "101750/10: he comes along to the gate");
        var gate = arena.GetAllDoors(ActorSno._a3_battlefield_siegebreakergate_a).First(Shown);
        ok &= Expect(!gate.isOpened && Eventually(s, () => Beasts().Count == 0, 2), $"101750/10: which is shut, with no Siegebreaker about ({Beasts().Count})");
        var mark = s.Bot0.Client.MarkInbox();
        s.Bot0.MoveTo(new Vector3D(gate.Position.X + 70f, gate.Position.Y, gate.Position.Z));
        ok &= Expect(Hears(s, 157904, 15) && !gate.isOpened && Eventually(s, () => Letterboxed(s, mark), 1), "101750/10: Tyrael speaks 157904 before it");
        ok &= Expect(Eventually(s, () => gate.isOpened, 10), "101750/10: his blow brings it down");
        ok &= Expect(Eventually(s, () => Beasts() is [var b] && b.Position.X > gate.Position.X + 25f && !Held(b) && LetterboxOver(s, mark), 30),
            $"101750/10: one Siegebreaker breaks through and the fight begins ({string.Join(", ", Beasts().Select(b => b.Position))})");
        if (Beasts().Count == 0) return false;
        ok &= Expect(Companion() != null, "101750/10: Tyrael still follows");
        foreach (var beast in Beasts()) Kill(s, beast);
        ok &= Expect(Eventually(s, () => At(s, 101750, 17), 5) && Companion() == null && !player.HaveFollower(Tyrael), $"101750/17: Tyrael leaves when it is dead ({Now(s)})");
        return ok & Expect(bridge.GetActorsBySNO(Tyrael).Count(Shown) == 1, "101750/17: one Tyrael stands at Rakkis Crossing again");
    }

    static bool FirstCydaeaFight(Options o)
    {
        using var s = Start(o, 101758, 41);
        var tower = s.Game.GetWorld(WorldSno.a3dun_crater_st_level04);
        List<Actor> Daughters() => tower.GetActorsBySNO(Daughter).Where(Shown).ToList();
        Actor Her() => tower.GetActorsBySNO(Cydaea).FirstOrDefault(Shown);
        Go(s, tower, tower.StartingPoints.First().Position);
        var ok = Expect(!Eventually(s, () => !At(s, 101758, 41), 2) && Daughters().Count == 0,
            $"101758/41: entering the tower does not end the step, and the Daughters are not there yet ({Daughters().Count}, {Now(s)})");
        if (!At(s, 101758, 41)) return false;
        bool Marked() => s.Game.QuestProgress.ArrowSpots.Any(x => x.World == tower);
        ok &= Expect(Marked(), "101758/41: the map marks her lair");
        Go(s, tower, CydaeasLair);
        ok &= Expect(Hears(s, 195471, 8) && Her() is { } herself && Held(herself), "101758/41: Cydaea introduces herself (195471) and cannot be attacked yet");
        if (Her() is not { } cydaea) return false;
        ok &= Expect(!Marked(), "101758/41: until she is met");
        End(s, 195471);
        ok &= Expect(Eventually(s, () => !Held(cydaea), 5) && At(s, 101758, 41), "101758/41: then she fights");
        SetHealth(s, cydaea, 0.8f);
        ok &= Expect(!Eventually(s, () => Heard(s, 204172), 1), "101758/41: she stays while above half health");
        Strike(s, cydaea);
        ok &= Expect(!cydaea.Dead && Hears(s, 204172, 5) && At(s, 101758, 41), $"101758/41: no blow kills her; she breaks off with 204172 ({Now(s)})");
        End(s, 204172);
        ok &= Expect(Eventually(s, () => At(s, 101758, 25), 8) && Her() == null && Daughters().Count == 3, $"101758/25: she leaves her three Daughters ({Daughters().Count}, {Now(s)})");
        return ok & Expect(Hears(s, 152541, 3), "101758/25: who greet the hero (152541)");
    }

    static bool SecondCydaeaFight(Options o)
    {
        using var s = Start(o, 101758, 29);
        var tower = s.Game.GetWorld(WorldSno.a3dun_crater_st_level04b);
        Advance(s, 101758, 23);
        Go(s, tower, tower.StartingPoints.First().Position);
        var cydaea = tower.GetActorBySNO(Cydaea, true);
        Go(s, tower, cydaea.Position);
        var heart = tower.GetActorBySNO(Heart);
        var dome = tower.GetActorBySNO(Dome);
        var ok = Expect(Hears(s, 195505, 5), "101758/23: Cydaea says 195505");
        ok &= Expect(Eventually(s, () => Shown(dome) && Held(heart), 3), "101758/23: the dome covers the second Sin Heart");
        ok &= Expect(tower.GetAllDoors(ActorSno._a3dun_crater_st_demon_chainpylon_fire_mistressofpain).Where(Shown).All(d => d.isOpened), "101758/23: the way to her is open");
        SetHealth(s, cydaea, 0.6f);
        ok &= Expect(Hears(s, 203282, 5), "101758/23: 203282 as her health falls");
        SetHealth(s, cydaea, 0.3f);
        ok &= Expect(Hears(s, 203287, 5), "101758/23: 203287 when it is low");
        Kill(s, cydaea);
        ok &= Expect(Eventually(s, () => At(s, 101758, 27) && !Shown(dome) && !dome.IsRevealedToPlayer(s.Bot0.Player) && !Held(heart), 5),
            $"101758/27: her death takes the dome away and frees the heart ({Now(s)})");
        Kill(s, heart);
        return ok & Expect(Eventually(s, () => At(s, 101758, 1), 5), $"101758/27: whose death ends the step ({Now(s)})");
    }

    static bool AzmodanFallsAndIsBound(Options o)
    {
        using var s = Start(o, 101758, 27);
        var arena = s.Game.GetWorld(WorldSno.a3dun_azmodan_arena);
        Advance(s, 101758, 1);
        var mark = s.Bot0.Client.MarkInbox();
        Go(s, arena, BeforeAzmodan);
        Actor Him() => arena.GetActorsBySNO(Azmodan).FirstOrDefault(Shown);
        var ok = Expect(Hears(s, 123833, 8) && Him() is { } lord && Held(lord) && Eventually(s, () => Letterboxed(s, mark), 1), "101758/1: Azmodan speaks 123833 before he can be attacked");
        if (Him() is not { } azmodan) return false;
        End(s, 123833);
        ok &= Expect(Eventually(s, () => !Held(azmodan) && LetterboxOver(s, mark), 5), "101758/1: then the fight begins");
        ok &= Expect(Hears(s, 123931, 5), "101758/1: with 123931");
        Kill(s, azmodan);
        ok &= Expect(Eventually(s, () => At(s, 101758, 32), 5), $"101758/1: his death ends the step ({Now(s)})");
        s.WaitUntil(() => arena.GetActorBySNO(Remnants) != null, Soon);
        var soul = arena.GetActorBySNO(Remnants);
        if (!Expect(soul != null, "101758/32: his soul remains")) return false;
        Go(s, arena, soul.Position);
        ok &= Expect(!Eventually(s, () => !At(s, 101758, 32), 3), $"101758/32: standing by it does not end the step ({Now(s)})");
        if (!At(s, 101758, 32)) return false;
        mark = s.Bot0.Client.MarkInbox();
        s.Bot0.Use(-1, soul);
        ok &= Expect(Hears(s, 193537, 5) && Eventually(s, () => Letterboxed(s, mark), 1), "101758/32: using it brings Adria, who speaks 193537");
        ok &= Expect(Hears(s, 193542, 25), "101758/32: and Leah binds it (193542)");
        ok &= Expect(new[] { ActorSno._adria_azmodan_bss, ActorSno._leah, Tyrael, ActorSno._azmodan_bss_black_soulstone }.All(a => arena.GetActorsBySNO(a).Any(Shown)) &&
            At(s, 101758, 32), $"101758/32: before Tyrael, Adria and the Black Soulstone ({Now(s)})");
        End(s, 193542);
        ok &= Expect(Eventually(s, () => At(s, 101758, 5) && LetterboxOver(s, mark), 5), $"101758/32: the end of her line ends the step ({Now(s)})");
        return ok & Expect(Eventually(s, () => !arena.GetActorsBySNO(ActorSno._azmodan_bss_black_soulstone, ActorSno._azmodan_bss_soul, Remnants, Tyrael).Any(Shown), 5), "101758/5: and the scene is cleared");
    }

    static bool AzmodanInAdventureMode(Options o)
    {
        using var s = Start(o, 0, 0, act: 3000);
        var arena = s.Game.GetWorld(WorldSno.a3dun_azmodan_arena);
        Go(s, arena, BeforeAzmodan);
        return Expect(Eventually(s, () => arena.GetActorsBySNO(Azmodan).Any(a => Shown(a) && !Held(a)), 5) && !Hears(s, 123833, 2), "Adventure Mode: Azmodan fights at once, without the scene");
    }
}
