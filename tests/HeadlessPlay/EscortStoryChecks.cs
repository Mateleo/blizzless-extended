using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Pet;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Who follows the hero at which step (retail: Pbs-B7Jci9g), and what the first step of an act offers after the act before it.
internal static class EscortStoryChecks
{
    internal static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;

    internal static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"esc{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Protect();
        return s;
    }

    internal static string Step(Session s) => $"{s.Game.CurrentQuest}/{s.Game.CurrentStep}";

    internal static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    internal static void Go(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            if (player.World == world) player.Teleport(at);
            else player.ChangeWorld(world, at);
        }
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => s.Bot0.InWorld && player.World == world && !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(20));
        s.Bot0.MoveTo(player.Position);
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(500));
    }

    // The points of a world come in no fixed order: its main entrance, unless another is asked for.
    internal static void Go(Session s, WorldSno sno, int start = 172)
    {
        var world = s.Game.GetWorld(sno);
        Go(s, world, world.StartingPoints.OrderBy(p => p.TargetId == start ? 0 : 1).ThenBy(p => p.TargetId).First().Position);
    }

    internal static List<Minion> Escorts(Session s, ActorSno who) =>
        s.Game.Worlds.SelectMany(w => w.GetActorsBySNO(who)).OfType<Minion>().Where(m => m.QuestFollower).ToList();

    internal static bool Following(Session s, ActorSno who, int want)
    {
        var escorts = Escorts(s, who);
        var seen = escorts.Count(m => m.World == s.Bot0.Player.World && Shown(m) && m.IsRevealedToPlayer(s.Bot0.Player));
        return Scenarios.Expect(escorts.Count == want && seen == want && s.Bot0.Player.CountFollowers(who) == want,
            $"{Step(s)} {s.Bot0.Player.World.SNO}: {want} {who} follow ({escorts.Count} exist, {seen} seen, {s.Bot0.Player.CountFollowers(who)} counted)");
    }

    internal static bool Standing(Session s, World world, int want, params ActorSno[] who)
    {
        var shown = world.GetActorsBySNO(who).Where(Shown).ToList();
        return Scenarios.Expect(shown.Count == want,
            $"{Step(s)} {world.SNO}: {want} {string.Join("/", who)} shown ({string.Join(", ", shown.Select(a => $"{a.GetType().Name} at {a.Position}"))})");
    }

    public static bool Run(Options o) => VariantsLeaveEscortsAlone(o) & Leah(o) & Lorath(o) & Myriam(o);

    static bool VariantsLeaveEscortsAlone(Options o)
    {
        var ok = true;
        foreach (var act in new[] { 0, 100, 200, 300, 400 })
        {
            using var s = Start(o, act, -1, -1);
            var hero = s.Bot0.Player;
            var world = hero.World;
            var source = world.Actors.Values.OfType<InteractiveNPC>().Where(Shown).OrderBy(a => a.GlobalID).First();
            lock (s.Game.UpdateLock) hero.AddFollower(source);
            s.WaitUntil(() => Escorts(s, source.SNO) is [var m] && m.IsRevealedToPlayer(hero), TimeSpan.FromSeconds(5));
            Actor picked;
            lock (s.Game.UpdateLock) picked = world.ShowOnlyNumNPC(source.SNO, -1);
            ok &= Following(s, source.SNO, 1) & Scenarios.Expect(picked == null, $"act {act}: hiding every {source.SNO} picks no variant");
            lock (s.Game.UpdateLock) picked = world.ShowOnlyNumNPC(source.SNO, 0);
            ok &= Following(s, source.SNO, 1) & Scenarios.Expect(picked is not Minion, $"act {act}: the variant shown is not the escort");
        }
        return ok;
    }

    static bool Leah(Options o)
    {
        using var s = Start(o, 100, 57331, 18);
        Go(s, WorldSno.a2_belial_room_intro);
        Advance(s, 57331, 21);
        s.WaitUntil(() => Escorts(s, ActorSno._leah).Count == 1, TimeSpan.FromSeconds(5));
        var ok = Following(s, ActorSno._leah, 1);
        Advance(s, 57331, 31);
        Go(s, WorldSno.a2dun_cald);
        ok &= Following(s, ActorSno._leah, 1) & Standing(s, s.Bot0.Player.World, 1, ActorSno._leah);
        Advance(s, 57331, 34);
        ok &= Following(s, ActorSno._leah, 1);
        const int farFromLeah = 148, besideLeah = 149;
        Go(s, WorldSno.a2c1dun_swr_caldeum_01, farFromLeah);
        Advance(s, 78264, 9);
        ok &= Following(s, ActorSno._leah, 0) & Scenarios.Expect(!s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(57608) > 0, TimeSpan.FromSeconds(2)),
            "78264/9: Leah's words wait for a hero who is far from her") & Standing(s, s.Bot0.Player.World, 1, ActorSno._leah, ActorSno._leahsewer);
        Go(s, WorldSno.a2c1dun_swr_caldeum_01, besideLeah);
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(57608) == 1, TimeSpan.FromSeconds(5)) && s.Game.CurrentStep == 9,
                "78264/9: Leah tells of her mother with the objective already up") & Standing(s, s.Bot0.Player.World, 1, ActorSno._leah, ActorSno._leahsewer);
        Go(s, WorldSno.caout_town);
        Advance(s, 57339, 10);
        s.WaitUntil(() => Escorts(s, ActorSno._leah).Count > 0, TimeSpan.FromSeconds(5));
        ok &= Following(s, ActorSno._leah, 1) & Following(s, ActorSno._adria, 1);
        Go(s, WorldSno.a2dun_cald_uprising);
        Advance(s, 57339, 12);
        ok &= Following(s, ActorSno._leah, 1);
        Go(s, WorldSno.a2_belial_room_01);
        Advance(s, 57339, 29);
        return ok & Following(s, ActorSno._leah, 0) & Following(s, ActorSno._adria, 0);
    }

    static bool Lorath(Options o)
    {
        const ActorSno who = ActorSno._x1_npc_lorathnahr;
        using var s = Start(o, 400, 257120, -1);
        Go(s, WorldSno.x1_westmarch_hub);
        // A resumed game has no escort: the step that adds him runs with the hero there.
        if (Escorts(s, who).Count == 0) lock (s.Game.UpdateLock) s.Game.QuestProgress.AddUniqueFollower(s.Game.GetWorld(WorldSno.x1_westmarch_hub), who);
        Go(s, WorldSno.x1_bog_01);
        Advance(s, 257120, 73);
        var ok = Following(s, who, 1);
        var mark = s.Bot0.Client.MarkInbox();
        Go(s, WorldSno.x1_catacombs_level01);
        var ruins = s.Bot0.Player.World;
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 108, TimeSpan.FromSeconds(5)), $"257120/73: finding the passage ends the step ({Step(s)})");
        ok &= Following(s, who, 1);
        mark = s.Bot0.Client.MarkInbox();
        Go(s, WorldSno.x1_catacombs_level02);
        ruins = s.Bot0.Player.World;
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 10, TimeSpan.FromSeconds(5)), $"257120/108: entering the ruins ends the step ({Step(s)})");
        ok &= Following(s, who, 0) & Standing(s, ruins, 1, who);
        ok &= Scenarios.Expect(s.WaitUntil(() =>
        {
            var pets = s.Bot0.Client.MessagesAfter(mark).Where(m => m is PetMessage or PetDetachMessage).ToList();
            return pets.OfType<PetMessage>().LastOrDefault() is { } joined && pets.Skip(pets.IndexOf(joined)).OfType<PetDetachMessage>().Any(m => m.PetId == joined.PetId);
        }, TimeSpan.FromSeconds(5)), "257120/10: the client is told he no longer follows");
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(348502) == 1, TimeSpan.FromSeconds(10)), "257120/10: the hero tells him to wait");
        Go(s, WorldSno.x1_adria_boss_arena_02);
        Advance(s, 257120, 78);
        ok &= Following(s, who, 0) & Standing(s, s.Bot0.Player.World, 1, who);
        Advance(s, 257120, 115);
        ok &= Standing(s, s.Bot0.Player.World, 1, who);
        Go(s, WorldSno.x1_westmarch_hub);
        ok &= Standing(s, s.Bot0.Player.World, 1, who);
        Advance(s, 263851, 15);
        return ok & Following(s, who, 0) & Standing(s, s.Bot0.Player.World, 1, who);
    }

    static bool Myriam(Options o)
    {
        const ActorSno who = ActorSno._pt_mystic_novendor_nonglobalfollower;
        using var s = Start(o, 400, 284683, 30);
        Go(s, WorldSno.x1_westm_deathorb_gideonscourt);
        Advance(s, 284683, 32);
        s.WaitUntil(() => Escorts(s, who).Count == 1, TimeSpan.FromSeconds(5));
        var ok = Following(s, who, 1);
        Advance(s, 284683, 55);
        var courtyard = s.Game.GetWorld(WorldSno.x1_westm_deathorb_kerwinsrow);
        Go(s, courtyard, courtyard.GetStartingPointById(172).Position);
        ok &= Following(s, who, 1);
        // The data's own trigger for this objective, in the scene of the crucible.
        var crucible = courtyard.GetActorBySNO(ActorSno._x1_death_orb_master_monster);
        Go(s, courtyard, new Vector3D(crucible.Position.X + 103f, crucible.Position.Y + 95f, crucible.Position.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 49, TimeSpan.FromSeconds(5)), $"284683/55: reaching the courtyard ends the step ({Step(s)})");
        ok &= Following(s, who, 0) & Standing(s, courtyard, 1, who, ActorSno._pt_mystic_novendor);
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(249324) == 1, TimeSpan.FromSeconds(5)), "284683/49: she says she will wait there");
        Advance(s, 284683, 40);
        ok &= Following(s, who, 0) & Standing(s, courtyard, 1, who, ActorSno._pt_mystic_novendor);
        var myriam = courtyard.GetActorsBySNO(ActorSno._pt_mystic_novendor).OfType<InteractiveNPC>().FirstOrDefault(Shown);
        if (!Scenarios.Expect(myriam != null && myriam.OffersConversation(305871) && myriam.Attributes[GameAttributes.Conversation_Icon, s.Bot0.Player.PlayerIndex] == 2,
            "284683/40: she waits with her talk and the quest icon")) return false;
        Go(s, courtyard, myriam.Position);
        ok &= Scenarios.Expect(!s.Bot0.Player.Conversations.IsOpen(305871), "284683/40: walking up to her starts nothing");
        s.Bot0.Use(-1, myriam);
        return ok & Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 42 || s.Game.CurrentQuest != 284683, TimeSpan.FromSeconds(120)),
            $"284683/40: her talk ends the step ({Step(s)})");
    }

    // The arrival world of an act, reached from the act before it, against the same world in a new game.
    public static bool ActChange(Options o)
    {
        var ok = true;
        foreach (var (from, quest, step, act, first) in new[]
                 {
                     (0, 136656, 8, 100, 80322), (100, 57339, 14, 200, 93595), (200, 101758, -1, 300, 112498), (300, 114901, -1, 400, 251355),
                 })
        {
            SortedDictionary<string, string> fresh;
            using (var s = Start(o, act, -1, -1)) fresh = Offers(s);
            using var played = Start(o, from, quest, step);
            var mark = played.Bot0.Client.MarkInbox();
            lock (played.Game.UpdateLock) played.Game.ChangeAct(act);
            played.Bot0.CompleteLoad();
            played.WaitUntil(() => played.Bot0.InWorld, TimeSpan.FromSeconds(30));
            var continued = Offers(played);
            var differ = fresh.Keys.Union(continued.Keys).Where(k => fresh.GetValueOrDefault(k) != continued.GetValueOrDefault(k)).ToList();
            ok &= Scenarios.Expect(fresh.Count > 0 && played.Game.CurrentQuest == first && played.Game.CurrentStep == -1 && differ.Count == 0,
                $"act {from} to {act}: {Step(played)} offers what a new game does in {played.Bot0.Player.World.SNO} ({fresh.Count} NPCs, {differ.Count} differ: " +
                $"{string.Join("; ", differ.Select(k => $"{k}: new [{fresh.GetValueOrDefault(k)}], continued [{continued.GetValueOrDefault(k)}]"))})");
            ok &= Scenarios.Expect(played.WaitUntil(() => played.Bot0.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>().Any(m => m.snoQuest == first && m.StepID == -1),
                TimeSpan.FromSeconds(5)), $"act {from} to {act}: the client is told quest {first} begins");
            ok &= Scenarios.Expect(PlaysIntro(played, played.Bot0, mark, act), $"act {from} to {act}: the act's cinematic plays, then its map ({Intro(played.Bot0, mark)})");
            if (act != 100) continue;
            var leah = played.Bot0.Player.World.GetActorsBySNO(ActorSno._leahrefugeecamp).OfType<InteractiveNPC>().FirstOrDefault(Shown);
            ok &= Scenarios.Expect(leah != null && leah.OffersConversation(57401) && leah.Attributes[GameAttributes.Conversation_Icon, played.Bot0.Player.PlayerIndex] == 2,
                "80322/-1: Leah offers 57401 under the quest icon");
        }
        return ok & ActChangeParty(o);
    }

    // The client plays the act's cinematic for an ActTransitionMessage that is not OnJoin, and queues the map after it.
    static bool PlaysIntro(Session s, Bot bot, GameMessage mark, int act) => s.WaitUntil(() =>
        bot.Client.MessagesAfter(mark).Where(m => m is ActTransitionMessage or PlayCutsceneMessage).ToList() is
            [ActTransitionMessage { OnJoin: false } travel, PlayCutsceneMessage { Index: 0 }, ..] && travel.Act == act, TimeSpan.FromSeconds(5));

    static string Intro(Bot bot, GameMessage mark) => string.Join(", ", bot.Client.MessagesAfter(mark).Select(m => m switch
    {
        ActTransitionMessage t => $"act {t.Act} onjoin {t.OnJoin}",
        PlayCutsceneMessage c => $"cutscene {c.Index}",
        _ => null,
    }).Where(t => t != null));

    static bool ActChangeParty(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 3, $"escp{Guid.NewGuid():N}"), act: 0, quest: 136656, step: 8, level: 60);
        var (a, b, late) = (s.Bots[0], s.Bots[1], s.Bots[2]);
        s.Join(a, TimeSpan.FromSeconds(90));
        s.Join(b, TimeSpan.FromSeconds(90));
        var marks = new[] { a, b }.ToDictionary(x => x, x => x.Client.MarkInbox());
        lock (s.Game.UpdateLock) s.Game.ChangeAct(100);
        var ok = true;
        foreach (var bot in new[] { a, b })
        {
            ok &= Scenarios.Expect(PlaysIntro(s, bot, marks[bot], 100), $"party: {bot.Name} sees Cain's funeral, then the map ({Intro(bot, marks[bot])})");
            bot.CompleteLoad();
        }
        s.Join(late, TimeSpan.FromSeconds(90));
        var told = late.Client.Inbox.OfType<ActTransitionMessage>().ToList();
        return ok & Scenarios.Expect(told.Count > 0 && told.All(m => m.OnJoin && m.Act == 100),
            $"a hero who joins afterwards is not shown the cinematic ({Intro(late, null)})");
    }

    static SortedDictionary<string, string> Offers(Session s)
    {
        s.WaitUntil(() => false, TimeSpan.FromSeconds(1));
        var slot = s.Bot0.Player.PlayerIndex;
        // The artisans' shortcuts depend on the hero, not on the step.
        var offers = new SortedDictionary<string, string>();
        lock (s.Game.UpdateLock)
            foreach (var npc in s.Bot0.Player.World.Actors.Values.OfType<InteractiveNPC>().Where(npc => npc is not ArtisanShortcut))
                offers[$"{npc.SNO} {npc._questRange?.Header.SNOId} ({npc.Position.X:0},{npc.Position.Y:0})"] =
                    $"shown {Shown(npc)}, icon {npc.Attributes[GameAttributes.Conversation_Icon, slot]}, options {npc.Attributes[GameAttributes.NPC_Has_Interact_Options, slot]}, " +
                    $"talks {string.Join(",", npc.Conversations.Select(c => c.ConversationSNO).Order())}";
        return offers;
    }
}
