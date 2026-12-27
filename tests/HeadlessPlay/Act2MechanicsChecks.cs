using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Act II steps that ended too early, too late or on the wrong thing (retail: Pbs-B7Jci9g).
internal static class Act2MechanicsChecks
{
    static readonly TagKeyInt StartsHidden = new(526337);
    static readonly TimeSpan Moment = TimeSpan.FromSeconds(2), Soon = TimeSpan.FromSeconds(8);

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;
    static string Step(Session s) => $"{s.Game.CurrentQuest}/{s.Game.CurrentStep}";
    static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;

    static Session Start(Options o, int quest, int step, int heroes = 1)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, heroes, $"am{Guid.NewGuid():N}"), act: 100, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        foreach (var bot in s.Bots) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    static void Go(Session s, Bot bot, World world, Vector3D at)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock)
        {
            if (player.World == world) player.Teleport(at);
            else player.ChangeWorld(world, at);
        }
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld && player.World == world && !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(20));
        bot.MoveTo(player.Position);
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(500));
    }

    static void Go(Session s, World world, Vector3D at) => Go(s, s.Bot0, world, at);
    static World Enter(Session s, WorldSno sno)
    {
        var world = s.Game.GetWorld(sno);
        Go(s, world, world.StartingPoints.First().Position);
        return world;
    }

    static void Kill(Session s, Actor monster)
    {
        lock (s.Game.UpdateLock)
        {
            // As a hit that kills does (HitPayload).
            monster.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = monster.World }, DamageType.Physical, monster).Apply();
        }
    }

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[] { Levers, Rituals, Footprints, Hakan, Gavin, GavinDiedEarly, AdriasPortal, Lobby, BelialParty })
            try { ok &= check(o); }
            catch (Exception e) { ok = Expect(false, $"{check.Method.Name}: {e.GetType().Name}: {e.Message}"); }
        return ok;
    }

    static bool Levers(Options o)
    {
        const ActorSno west = ActorSno._a2dun_aqd_act_waterwheel_lever_a_01, east = ActorSno._a2dun_aqd_act_waterwheel_lever_b_01;
        var ok = true;
        foreach (var (first, second) in new[] { (east, west), (west, east) })
        {
            using var s = Start(o, 57335, 40);
            var world = Enter(s, WorldSno.a2dun_aqd_special_01);
            void Pull(ActorSno sno)
            {
                var lever = world.GetActorBySNO(sno);
                Go(s, world, lever.Position);
                s.Bot0.Use(-1, lever);
            }
            Pull(first);
            ok &= Expect(!s.WaitUntil(() => !At(s, 57335, 40), Moment), $"57335/40: {first} alone does not end the step ({Step(s)})");
            Pull(second);
            ok &= Expect(s.WaitUntil(() => At(s, 57335, 52), Soon), $"57335/40: {second} as well does ({Step(s)})");
        }
        return ok;
    }

    static List<Monster> Cultists(World lair, int group) => lair.GetActorsInGroup(group).OfType<Monster>().Where(m => !m.Dead).ToList();

    static bool Rituals(Options o)
    {
        using var s = Start(o, 80322, 102);
        Advance(s, 80322, 91);
        var objectives = s.Game.QuestManager.Quests[80322].Steps[91].Objectives;
        var ok = true;
        foreach (var (sno, victimSno, group, objective, next) in new[]
                 {
                     (WorldSno.caout_interior_d, ActorSno._caldeumtortured_poor_male_a_ritualvictim, 464983918, 0, 91),
                     (WorldSno.caout_interior_f, ActorSno._caldeumtortured_poor_male_a, -1039654281, 1, 58),
                 })
        {
            var lair = s.Game.GetWorld(sno);
            var victim = lair.GetActorBySNO(victimSno);
            var cultists = Cultists(lair, group);
            if (!Expect(victim != null && cultists.Count > 1, $"80322/91 {sno}: a victim among {cultists.Count} cultists")) return false;
            Go(s, lair, victim.Position);
            ok &= Expect(!s.WaitUntil(() => objectives[objective].Counter > 0, Moment), $"80322/91 {sno}: standing by the victim among them ends nothing");
            var heard = s.Bot0.Player.Conversations.Plays(155765);
            foreach (var cultist in cultists.Skip(1)) Kill(s, cultist);
            ok &= Expect(!s.WaitUntil(() => objectives[objective].Counter > 0, Moment), $"80322/91 {sno}: nor does killing all but one");
            Kill(s, cultists[0]);
            ok &= Expect(s.WaitUntil(() => objectives[objective].Counter == 1 && At(s, 80322, next), Soon),
                $"80322/91 {sno}: the last one's death ends objective {objective} ({Step(s)})");
            ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(155765) == heard + 1, Moment), $"80322/91 {sno}: \"The ritual is disrupted!\" plays once");
        }
        return ok;
    }

    static bool Footprints(Options o)
    {
        using var s = Start(o, 80322, 102);
        var world = s.Game.GetWorld(WorldSno.caout_town);
        var prints = world.GetActorsBySNO(ActorSno._scryingarrow_a, ActorSno._scryingarrow_b, ActorSno._scryingarrow_c, ActorSno._scryingarrow_d)
            .Where(a => a.Tags != null && a.Tags.ContainsKey(StartsHidden) && a.Tags[StartsHidden] == 1).ToList();
        if (!Expect(prints.Count > 0, $"80322: {prints.Count} tagged footprints in {world.SNO}")) return false;
        Go(s, world, prints[0].Position);
        var ok = Expect(prints.All(a => !Shown(a)) && s.Bot0.Player.Conversations.Plays(169938) == 0,
            $"80322/102: no footprint before the Enchantress looks for them ({prints.Count(Shown)} of {prints.Count} shown)");
        Advance(s, 80322, 91);
        ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(169938) == 1, Soon), "80322/91: the Enchantress speaks of them (169938)");
        ok &= Expect(prints.All(Shown), $"80322/91: and they appear ({prints.Count(Shown)} of {prints.Count} shown)");
        return ok & Expect(s.WaitUntil(() => prints[0].IsRevealedToPlayer(s.Bot0.Player), Soon), "80322/91: the hero beside one sees it");
    }

    static bool Hakan(Options o)
    {
        using var s = Start(o, 78266, 34);
        var world = s.Game.GetWorld(WorldSno.a2_swr_fcauseway_01);
        var hakan = world.GetActorsBySNO(ActorSno._hakan).OfType<InteractiveNPC>().FirstOrDefault(Shown);
        if (!Expect(hakan != null, "78266/34: Hakan waits in the sewers")) return false;
        var talks = s.Bot0.Player.Conversations;
        Go(s, world, hakan.Position);
        var ok = Expect(s.WaitUntil(() => talks.IsOpen(180063), Soon) && At(s, 78266, 34), $"78266/34: he speaks as the hero comes near ({Step(s)})");
        ok &= Expect(!s.WaitUntil(() => !At(s, 78266, 34), Moment), $"78266/34: the step waits for him ({Step(s)})");
        lock (s.Game.UpdateLock) talks.Stop(180063);
        ok &= Expect(s.WaitUntil(() => At(s, 78266, 31), Soon), $"78266/34: the end of his talk ends it ({Step(s)})");
        ok &= Expect(!s.WaitUntil(() => talks.Plays(180063) > 1 || talks.Plays(187093) > 0, Moment), "78266/31: nothing else starts by itself");
        return ok & Expect(hakan.OffersConversation(187093), "78266/31: he offers Belial's Plan (187093)");
    }

    static Monster GavinIn(World world) => world.GetActorsBySNO(ActorSno._zombie_unique_jewelerquest).OfType<Monster>().FirstOrDefault();

    static bool Gavin(Options o)
    {
        using var s = Start(o, 57335, 60);
        Enter(s, WorldSno.a2dun_aqd_oasis_level00);
        var world = Enter(s, WorldSno.a2dun_aqd_oasis_level01);
        var gavin = GavinIn(world);
        if (!Expect(gavin is { Dead: false }, "57335/60: Gavin is in a2dun_aqd_oasis_level01")) return false;
        Go(s, world, gavin.Position);
        var ok = Expect(s.WaitUntil(() => At(s, 57335, 62), Soon) && !s.WaitUntil(() => !At(s, 57335, 62), Moment),
            $"57335/62: the step stays open while Gavin lives ({Step(s)})");
        Kill(s, gavin);
        ok &= Expect(s.WaitUntil(() => At(s, 57335, 64), Soon), $"57335/62: his death ends it ({Step(s)})");
        var altar = world.GetActorBySNO(ActorSno._a2dun_aqd_jeweler_altar);
        Go(s, world, altar.Position);
        s.Bot0.Use(-1, altar);
        ok &= Expect(s.WaitUntil(() => At(s, 57335, 44), Soon), $"57335/64: the altar ends the step ({Step(s)})");
        return ok & Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(93546) == 1, Soon), "57335/44: Shen speaks of his craft (93546)");
    }

    static bool GavinDiedEarly(Options o)
    {
        using var s = Start(o, 57335, 60);
        var world = Enter(s, WorldSno.a2dun_aqd_oasis_level01);
        var gavin = GavinIn(world);
        if (!Expect(gavin is { Dead: false } && At(s, 57335, 60), $"57335/60: Gavin lives and is not met yet ({Step(s)})")) return false;
        Kill(s, gavin);
        return Expect(s.WaitUntil(() => At(s, 57335, 64), Soon), $"57335/60: Gavin shot from afar leaves no step without an end ({Step(s)})");
    }

    static bool AdriasPortal(Options o)
    {
        using var s = Start(o, 78264, -1);
        var world = s.Game.GetWorld(WorldSno.a2dun_swr_adria_level01);
        Advance(s, 78264, 15);
        var adria = world.GetActorsBySNO(ActorSno._adria).OfType<InteractiveNPC>().First();
        Go(s, world, adria.Position);
        Advance(s, 78264, 21);
        List<Actor> Portals() => world.GetActorsBySNO(ActorSno._adria_town_portal).Where(Shown).ToList();
        var ok = Expect(Portals().Count == 1, $"78264/21: Adria opens one portal ({Portals().Count})");
        s.WaitUntil(() => false, TimeSpan.FromSeconds(10));
        ok &= Expect(world.GetActorsBySNO(ActorSno._adria).All(a => !Shown(a)), "78264/21: she has left through it");
        ok &= Expect(Portals().Count == 1, $"78264/21: it is still open after 10 s ({Portals().Count})");
        if (Portals().FirstOrDefault() is not { } portal) return false;
        Go(s, world, portal.Position);
        ok &= Expect(s.WaitUntil(() => portal.IsRevealedToPlayer(s.Bot0.Player), Soon), "78264/21: the hero sees it");
        s.Bot0.Use(-1, portal);
        return ok & Expect(s.WaitUntil(() => s.Bot0.Player.World?.SNO == WorldSno.caout_refugeecamp, Soon), $"78264/21: it leads to the Hidden Camp ({s.Bot0.Player.World?.SNO})");
    }

    static bool Lobby(Options o)
    {
        using var s = Start(o, 57337, 39);
        var world = s.Game.GetWorld(WorldSno.a2dun_zolt_lobby);
        var hakan = world.GetActorBySNO(ActorSno._hakanprojection, true);
        if (!Expect(hakan != null, "57337/39: Hakan's projection is in the lobby")) return false;
        var talks = s.Bot0.Player.Conversations;
        Go(s, world, hakan.Position);
        var ok = Expect(s.WaitUntil(() => At(s, 57337, 35) && talks.Plays(61866) == 1, Soon), $"57337/35: the lobby scene plays on arrival (61866: {talks.Plays(61866)}, {Step(s)})");
        ok &= Expect(!s.WaitUntil(() => talks.Plays(187015) > 0, Moment) && talks.Plays(61866) == 1, "57337/35: with nothing over it (187015)");
        return ok & Expect((hakan as InteractiveNPC)?.OffersConversation(187015) == true, $"57337/35: Hakan offers Belial's Identity (187015) as a topic ({hakan.GetType().Name})");
    }

    static bool BelialParty(Options o)
    {
        using var s = Start(o, 57339, 12, heroes: 2);
        Advance(s, 57339, 29);
        var room = s.Game.GetWorld(WorldSno.a2_belial_room_01);
        foreach (var bot in s.Bots) Go(s, bot, room, room.StartingPoints.First().Position);
        // Only the last scene is under test.
        lock (s.Game.UpdateLock)
            foreach (var bot in s.Bots) bot.Player.Conversations.Stop(61130);
        s.WaitUntil(() => false, Moment);
        var marks = s.Bots.Select(b => b.Client.MarkInbox()).ToList();
        lock (s.Game.UpdateLock)
        {
            foreach (var bot in s.Bots) bot.Player.Conversations.StartConversation(62229);
            foreach (var bot in s.Bots) bot.Player.Conversations.Stop(62229);
        }
        var ok = true;
        for (var i = 0; i < s.Bots.Count; i++)
        {
            var bot = s.Bots[i];
            var mark = marks[i];
            bool Got(Opcodes opcode) => bot.Client.MessagesAfter(mark).Any(m => m.Id == (int)opcode);
            ok &= Expect(s.WaitUntil(() => Got(Opcodes.CameraSriptedSequenceStopMessage) && Got(Opcodes.CameraTriggerFadeToBlackMessage), Soon),
                $"57339/29: hero {i + 1} of 2 gets the camera back after Belial's last scene");
        }
        var belials = room.GetActorsBySNO(ActorSno._belial).Count(Shown);
        return ok & Expect(belials == 1, $"57339/29: one Belial rises for the party ({belials})");
    }
}
