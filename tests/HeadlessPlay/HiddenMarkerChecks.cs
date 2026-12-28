using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Markers with the tag 526337 stay hidden until the story shows them. Each count is of what a hero in that world would see.
internal static class HiddenMarkerChecks
{
    static readonly TagKeyInt StartsHidden = new(526337);

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;
    static bool Tagged(Actor a) => a.Tags != null && a.Tags.ContainsKey(StartsHidden) && a.Tags[StartsHidden] == 1;

    static List<Actor> TaggedOf(World world, params ActorSno[] who) => world.GetActorsBySNO(who).Where(a => a is not Minion && Tagged(a)).ToList();

    // The markers must be there: a world without them would pass for the wrong reason.
    static bool TaggedShown(Session s, World world, int want, params ActorSno[] who)
    {
        var tagged = TaggedOf(world, who);
        var shown = tagged.Where(Shown).ToList();
        return Scenarios.Expect(tagged.Count >= Math.Max(want, 1) && shown.Count == want,
            $"{s.Game.CurrentQuest}/{s.Game.CurrentStep} {world.SNO}: {want} of {tagged.Count} tagged {string.Join(", ", who)} shown ({string.Join(", ", shown.Select(a => $"{a.SNO} at {a.Position}"))})");
    }

    static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"hid{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Invulnerable] = true;
        return s;
    }

    static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    static void Go(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            if (player.World == world) player.Teleport(at);
            else player.ChangeWorld(world, at);
        }
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => s.Bot0.InWorld && player.World == world, TimeSpan.FromSeconds(20));
    }

    static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;

    public static bool Run(Options o) => Prison(o) & SoulstoneChamber(o) & BelialsRoom(o) & BastionsKeep(o) & Westmarch(o) & MalthaelsArena(o) & AdventureMode(o);

    static bool Imperius(Options o)
    {
        using var s = Start(o, 400, 273790, 41);
        var world = s.Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook);
        var imperius = world.GetActorsBySNO(ActorSno._x1_imperius).FirstOrDefault(Shown);
        if (!Scenarios.Expect(imperius != null, "273790/41: Imperius is at the overlook")) return false;
        Go(s, world, new Vector3D(imperius.Position.X + 32, imperius.Position.Y, imperius.Position.Z));
        var ok = Scenarios.Expect(s.WaitUntil(() => imperius.IsRevealedToPlayer(s.Bot0.Player), TimeSpan.FromSeconds(5)) &&
            !QuestMarkerChecks.Marked(s.Bot0, imperius) && imperius.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Conversation_Icon, 0] == 0 &&
            s.Bot0.Player.Conversations.Plays(361245) == 0, "273790/41: Imperius has no quest icon or map marker");
        ok &= Scenarios.Expect(!s.WaitUntil(() => PlaythroughWatch.Findings(s.Game).Any(f => f.Rule == "no-marker"), TimeSpan.FromSeconds(6)),
            "273790/41: the detectors expect no marker on him either");
        Go(s, world, imperius.Position);
        return ok & Scenarios.Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(361245) == 1,
            TimeSpan.FromSeconds(5)), "273790/41: Imperius speaks on approach");
    }

    public static bool Dialogue(Options o) =>
        Imperius(o) &
        Sequence(o, 0, 72801, 11, WorldSno.a1dun_labyrinth_01, ActorSno._stranger_ritual, 136656, 119680, 97231, 120220, 120253) &
        Sequence(o, 100, 78266, 26, WorldSno.caout_refugeecamp, ActorSno._adria, 57335, 82727, 185928, 145891);

    static bool Sequence(Options o, int act, int quest, int step, WorldSno location, ActorSno speaker, int next, params int[] talks)
    {
        using var s = Start(o, act, quest, step);
        var world = s.Game.GetWorld(location);
        var npc = world.GetActorsBySNO(speaker).OfType<InteractiveNPC>().FirstOrDefault(Shown);
        if (!Scenarios.Expect(npc != null, $"{quest}/{step}: {speaker} is present in {location}")) return false;
        Go(s, world, npc.Position);
        var conversations = s.Bot0.Player.Conversations;
        if (!Scenarios.Expect(s.WaitUntil(() => npc.IsRevealedToPlayer(s.Bot0.Player) && QuestMarkerChecks.Marked(s.Bot0, npc),
                TimeSpan.FromSeconds(5)) && npc.OffersConversation(talks[0]) &&
                !s.WaitUntil(() => talks.Any(t => conversations.Plays(t) > 0), TimeSpan.FromSeconds(1)),
            $"{quest}/{step}: marked {speaker} waits for a click")) return false;
        s.Bot0.Use(-1, npc);
        for (var i = 0; i < talks.Length; i++)
        {
            var talk = talks[i];
            if (!Scenarios.Expect(s.WaitUntil(() => conversations.IsOpen(talk), TimeSpan.FromSeconds(5)) &&
                    (i == talks.Length - 1 ? At(s, next, -1) : At(s, quest, step)) &&
                    talks.Skip(i + 1).All(t => conversations.Plays(t) == 0),
                $"{quest}/{step}: {talk} plays in order at {s.Game.CurrentQuest}/{s.Game.CurrentStep}")) return false;
            lock (s.Game.UpdateLock) conversations.Stop(talk);
        }
        return Scenarios.Expect(s.Game.CurrentQuest == next && s.Game.CurrentStep != -1, $"{next}: the opening ended");
    }

    static bool Prison(Options o)
    {
        using var s = Start(o, 100, 78264, -1);
        var sewers = s.Game.GetWorld(WorldSno.a2dun_swr_adria_level01);
        Advance(s, 78264, 2);
        List<Actor> Adrias() => sewers.GetActorsBySNO(ActorSno._adria).Where(Shown).ToList();
        var ok = Scenarios.Expect(Adrias() is [InteractiveNPC], $"78264/2: one Adria in her prison, the one who talks ({string.Join(", ", Adrias().Select(a => a.GetType().Name))})");
        var adria = sewers.GetActorsBySNO(ActorSno._adria).OfType<InteractiveNPC>().First();
        Go(s, sewers, adria.Position);
        Advance(s, 78264, 15);
        ok &= Scenarios.Expect(adria.Conversations.Any(c => c.ConversationSNO == 81674), "78264/15: she offers her talk");
        Advance(s, 78264, 21);
        ok &= Scenarios.Expect(Adrias() is [InteractiveNPC], $"78264/21: one Adria leaves through the portal ({Adrias().Count})");
        ok &= Scenarios.Expect(!adria.Conversations.Any(c => c.ConversationSNO == 81674), "and her talk is over");
        Advance(s, 78266, 2);
        // Their quest range (214941, from the evacuation on) already hides them.
        return ok & TaggedShown(s, s.Game.GetWorld(WorldSno.a2_swr_fcauseway_01), 0, ActorSno._caldeumpoor_female_a_town, ActorSno._caldeumpoor_female_b_town,
            ActorSno._caldeumpoor_female_c_town, ActorSno._caldeumpoor_male_a_town, ActorSno._caldeumpoor_male_b_town, ActorSno._caldeumpoor_male_c_town,
            ActorSno._caldeumpoor_male_f_town, ActorSno._caldeumchild_male_a, ActorSno._caldeumchild_male_b, ActorSno._caldeumchild_male_a_town);
    }

    static bool SoulstoneChamber(Options o)
    {
        using var s = Start(o, 100, 57337, 26);
        var chamber = s.Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04);
        var allies = new[] { ActorSno._adria, ActorSno._leahrefugeecamp, ActorSno._tyrael };
        Advance(s, 57337, 27);
        var ok = TaggedShown(s, chamber, 0, allies);
        Advance(s, 57337, 33);
        foreach (var at in chamber.Actors.Values.Where(a => a is not DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player).Select(a => a.Position).DistinctBy(p => ((int)p.X / 5, (int)p.Y / 5)).ToList())
        {
            Go(s, chamber, at);
            s.WaitUntil(() => !At(s, 57337, 33) || s.Bot0.Player.Conversations.IsOpen(80513), TimeSpan.FromMilliseconds(400));
        }
        ok &= Scenarios.Expect(At(s, 57337, 33) && !s.Bot0.Player.Conversations.IsOpen(80513) && s.Bot0.Player.Conversations.Plays(80513) == 0,
            $"57337/33: nobody in the Soulstone Chamber gives Adria's talk (step {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!At(s, 57337, 33)) return false;
        var camp = s.Game.GetWorld(WorldSno.caout_refugeecamp);
        var adria = camp.GetActorBySNO(ActorSno._adria, true);
        if (!Scenarios.Expect(adria != null, "57337/33: Adria is in the Hidden Camp")) return false;
        Go(s, camp, adria.Position);
        ok &= Scenarios.Expect(adria is InteractiveNPC npc && npc.Conversations.Any(c => c.ConversationSNO == 80513) &&
            !s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(80513) > 0, TimeSpan.FromSeconds(1)),
            "57337/33: Adria waits for a click in camp");
        s.Bot0.Use(-1, adria);
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == 121792, TimeSpan.FromSeconds(120)),
            $"57337/33: talking to her there ends the quest (step {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        Advance(s, 121792, 21);
        return ok & TaggedShown(s, s.Game.GetWorld(WorldSno.caout_town), 0, ActorSno._adria_uprising, ActorSno._leah_in_caldeum_uprising);
    }

    static bool BelialsRoom(Options o)
    {
        using var s = Start(o, 100, 57339, 10);
        var room = s.Game.GetWorld(WorldSno.a2_belial_room_01);
        var allies = new[] { ActorSno._leah, ActorSno._leahrefugeecamp, ActorSno._tyrael, ActorSno._adria_azmodan_bss };
        Advance(s, 57339, 29);
        var ok = TaggedShown(s, room, 0, allies) & TaggedShown(s, s.Game.GetWorld(WorldSno.caout_town), 0, ActorSno._adria_uprising, ActorSno._leah_in_caldeum_uprising);
        Advance(s, 57339, 13);
        ok &= TaggedShown(s, room, 0, allies);
        Advance(s, 57339, 27);
        var camp = s.Game.GetWorld(WorldSno.caout_refugeecamp);
        var tyrael = camp.GetActorsBySNO(ActorSno._tyrael).OfType<InteractiveNPC>().FirstOrDefault(Shown);
        if (!Scenarios.Expect(tyrael != null, "57339/27: Tyrael is in the Hidden Camp")) return false;
        Go(s, camp, tyrael.Position);
        ok &= Scenarios.Expect(s.WaitUntil(() => tyrael.IsRevealedToPlayer(s.Bot0.Player) && tyrael.OffersConversation(80329), TimeSpan.FromSeconds(10)), "57339/27: he offers his talk");
        s.Bot0.Use(-1, tyrael);
        return ok & Scenarios.Expect(s.WaitUntil(() => At(s, 57339, 14), TimeSpan.FromSeconds(120)),
            $"57339/27: the talk in the Hidden Camp ends the step (step {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
    }

    static bool BastionsKeep(Options o)
    {
        bool ok;
        using (var s = Start(o, 200, 93595, 8))
        {
            var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
            ok = TaggedShown(s, hub, 0, ActorSno._demontrooper_a);
            if (s.Bot0.Player.World != hub) Go(s, hub, hub.StartingPoints.First().Position);
            Advance(s, 93697, 20);
            ok &= TaggedShown(s, hub, 3, ActorSno._demontrooper_a);
            var demon = TaggedOf(hub, ActorSno._demontrooper_a).First();
            Go(s, hub, demon.Position);
            ok &= Scenarios.Expect(s.WaitUntil(() => demon.IsRevealedToPlayer(s.Bot0.Player), TimeSpan.FromSeconds(10)), "93697/20: the hero sees them");
            Advance(s, 93697, 18);
            var left = hub.GetActorsBySNO(ActorSno._demontrooper_a).Count;
            ok &= Scenarios.Expect(left == 0, $"93697/18: none stays in town ({left})");
        }
        using var resumed = Start(o, 200, 93697, 22);
        var stay = resumed.Game.GetWorld(WorldSno.a3dun_hub_keep).GetActorsBySNO(ActorSno._demontrooper_a).Count(Shown);
        return ok & Scenarios.Expect(stay == 0, $"a game resumed at 93697/22 has none in town ({stay})");
    }

    static bool Westmarch(Options o)
    {
        using var s = Start(o, 400, 251355, 14);
        var town = s.Game.GetWorld(WorldSno.x1_westmarch_hub);
        var ok = true;
        foreach (var (quest, step) in new[] { (251355, 14), (251355, 67), (284683, 47) })
        {
            Advance(s, quest, step);
            ok &= TaggedShown(s, town, 0, ActorSno._pt_mystic_novendor_nonglobalfollower) & TaggedShown(s, town, 0, ActorSno._x1_npc_lorathnahr) &
                TaggedShown(s, town, 0, ActorSno._x1_tyrael_hurt);
            if (step == 14) continue;
            foreach (var who in new[] { ActorSno._x1_npc_lorathnahr, ActorSno._x1_tyrael_hurt })
            {
                var shown = town.GetActorsBySNO(who).Count(Shown);
                ok &= Scenarios.Expect(shown == 1, $"{quest}/{step}: one {who} in town ({shown})");
            }
        }
        return ok;
    }

    static bool MalthaelsArena(Options o)
    {
        using var s = Start(o, 400, 273408, 3);
        var arena = s.Game.GetWorld(WorldSno.x1_malthael_boss_arena);
        Advance(s, 273408, 8);
        var ok = TaggedShown(s, arena, 0, ActorSno._tyrael);
        var tyrael = arena.GetActorBySNO(ActorSno._tyrael);
        Go(s, arena, new Vector3D(tyrael.Position.X + 30f, tyrael.Position.Y, tyrael.Position.Z));
        ok &= TaggedShown(s, arena, 0, ActorSno._tyrael);
        Advance(s, 273408, 21);
        ok &= TaggedShown(s, arena, 1, ActorSno._tyrael) &
            Scenarios.Expect(s.WaitUntil(() => tyrael.IsRevealedToPlayer(s.Bot0.Player), TimeSpan.FromSeconds(10)), "273408/21: the hero sees Tyrael");
        Go(s, arena, tyrael.Position);
        ok &= Scenarios.Expect(tyrael is InteractiveNPC npc && npc.Conversations.Any(c => c.ConversationSNO == 351334) &&
            !s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(351334) > 0, TimeSpan.FromSeconds(1)),
            "273408/21: Tyrael waits for a click after Malthael");
        s.Bot0.Use(-1, tyrael);
        return ok & Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep != 21, TimeSpan.FromSeconds(120)),
            $"273408/21: talking to him ends the campaign (step {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
    }

    // No story shows them there.
    static bool AdventureMode(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"hid{Guid.NewGuid():N}"), act: 3000, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return TaggedShown(s, s.Game.GetWorld(WorldSno.x1_malthael_boss_arena), 0, ActorSno._tyrael) &
            TaggedShown(s, s.Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04), 0, ActorSno._adria, ActorSno._leahrefugeecamp, ActorSno._tyrael) &
            TaggedShown(s, s.Game.GetWorld(WorldSno.a3dun_hub_keep), 0, ActorSno._demontrooper_a);
    }
}
