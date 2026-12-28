using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.MessageSystem;
using static HeadlessPlay.ActThreeMechanicsChecks;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The lines the story of Acts I to III says on the way, and the hero's own remarks (docs/retail-parity.md).
internal static class StoryLineChecks
{
    // A line, when and where it is said, who or what the hero stands next to, the talk before it, what dies first and the
    // objectives of the step that are done first.
    sealed record Line(int Conversation, int Quest, int Step, WorldSno World, ActorSno Next = ActorSno.__NONE, int After = 0,
        ActorSno Prey = ActorSno.__NONE, int Kills = 0, int Done = 0, int Delay = 0, (int Scene, float X, float Y)? Spot = null,
        Func<World, Vector3D> Place = null, bool Hireling = false, ActorSno Escort = ActorSno.__NONE, float Away = 0f);

    const WorldSno Tristram = WorldSno.trout_town, Caldeum = WorldSno.caout_town, Keep = WorldSno.a3dun_hub_keep;

    public static bool Callouts(Options o) => All(o, 0,
            new(96958, 87700, 55, Tristram, Prey: ActorSno._zombiefemale_a_tristramquest_unique, Kills: 3),
            new(134987, 87700, 55, Tristram, Spot: (90295, 76.15f, 228.11f)),
            new(138995, 72061, 1, WorldSno.a1trdun_level06, Spot: (32958, 99.48f, 99.81f)),
            new(132531, 117779, 18, WorldSno.fields_cave_swordofjustice_level01, Prey: ActorSno._triunecultist_e, Kills: 6),
            new(131925, 72546, 36, Tristram, ActorSno._trout_highlands_goatmen_summoningmachine_a_node),
            new(131927, 72546, 36, Tristram, ActorSno._trout_highlands_goatmen_summoningmachine_a_node,
                Prey: ActorSno._trout_highlands_goatmen_summoningmachine_a_node, Kills: 99)) &
        All(o, 100, new Line(204930, 78266, 4, Caldeum, Place: world => world.Portals.First(p => p.Destination?.DestLevelAreaSNO == 61632).Position)) &
        All(o, 200, new Line(195284, 93595, 8, WorldSno.a3dun_rmpt_level01, ActorSno._thousandpounder)) &
        SecondFalseCrypt(o) & SaidOnce(o) & SilentInAdventureMode(o) & SideEventChecks.Callouts(o);

    public static bool ActOne(Options o) => All(o, 0,
        new(110948, 87700, 60, Tristram, ActorSno._tristramgateguardr),
        new(198307, 72221, 43, Tristram, ActorSno._pt_blacksmith_nonvendor, After: 198292),
        new(198327, 72221, 35, WorldSno.trout_oldtristram_cellar_f, After: 198312),
        new(174019, 72221, 35, Tristram, ActorSno._blacksmith_apprentice_corpse),
        new(175405, 72221, 59, WorldSno.trdun_crypt_skeletonkingcrown_02, ActorSno._ghost_a_unique_chancellor),
        new(132494, 117779, 18, WorldSno.fields_cave_swordofjustice_level01, ActorSno._triunecultist_e),
        new(131113, 117779, 18, WorldSno.fields_cave_swordofjustice_level01, ActorSno._triunesummoner_a_unique_swordofjustice),
        new(198715, 72738, 86, Tristram, Delay: 8, Escort: ActorSno._leah),
        new(200097, 72738, 86, Tristram, After: 198715, Delay: 4, Escort: ActorSno._leah),
        new(194286, 72738, 8, Tristram, ActorSno._ghostknight1_festering, Away: 60f, Escort: ActorSno._leah),
        new(136633, 72738, 28, Tristram, ActorSno._ghostknight1_festering, After: 81576),
        new(81590, 72738, 28, Tristram, ActorSno._ghostknight1_festering, After: 136633, Delay: 2),
        new(140691, 72738, 14, Tristram, ActorSno._fleshpitflyer_b, Escort: ActorSno._leah),
        new(129554, 72738, 12, WorldSno.trdun_cave_nephalem_01, Delay: 3, Hireling: true, Escort: ActorSno._leah),
        new(119497, 72738, 12, WorldSno.trdun_cave_nephalem_01, Delay: 40, Escort: ActorSno._leah),
        new(129624, 72738, 12, Tristram, Done: 1, Delay: 5, Escort: ActorSno._leah),
        new(119511, 72738, 14, Tristram, Delay: 10, Escort: ActorSno._leah),
        new(81601, 72738, 30, Tristram, ActorSno._ghostknight1_festering),
        new(129632, 72738, 38, WorldSno.trdun_cave_nephalem_03, Delay: 2, Hireling: true, Escort: ActorSno._leah),
        new(102187, 73236, 11, WorldSno.trout_townattack, ActorSno._omninpc_tristram_male_b),
        new(91032, 73236, 11, WorldSno.trout_townattack, ActorSno._omninpc_tristram_male_b, After: 102187, Delay: 5),
        new(102352, 73236, 16, WorldSno.trout_townattack),
        new(148646, 72546, 19, WorldSno.a1dun_spidercave_02, After: 191494),
        new(191500, 72546, 21, WorldSno.a1dun_spidercave_02, ActorSno._a2dun_spider_queen_web_door, Delay: 2),
        new(191507, 72546, 26, WorldSno.a1dun_spidercave_02, ActorSno._mystic_b),
        new(129247, 72546, 36, Tristram, ActorSno._goatman_shaman_highlands_barricade),
        new(129259, 72546, 10, Tristram, ActorSno._goatman_shaman_highlands_barricade),
        new(134366, 72546, 34, WorldSno.a1dun_leor_manor, ActorSno._triunecultist_a),
        new(134972, 72546, 43, WorldSno.a1dun_leor_manor, ActorSno._maghda_a_tempprojection, After: 134565),
        new(101445, 72801, 19, WorldSno.trdun_jail_level01),
        new(103239, 72801, 19, WorldSno.trdun_jail_level01, ActorSno._gravedigger_warden),
        new(103303, 72801, 19, WorldSno.trdun_jail_level01, ActorSno._gravedigger_warden),
        new(103321, 72801, 19, WorldSno.trdun_jail_level01, ActorSno._gravedigger_warden),
        new(109728, 72801, 19, WorldSno.trdun_jail_level01, ActorSno._ghost_queen_leoric),
        new(211984, 72801, 7, WorldSno.trdun_butcherslair_02, ActorSno._butcher, Delay: 10));

    public static bool ActTwo(Options o) => All(o, 100,
        new(169954, 80322, 50, Caldeum, ActorSno._tyraelcaldeumnofight),
        new(198505, 80322, 102, Caldeum, After: 85832, Escort: ActorSno._enchantressnpc),
        new(173255, 80322, 102, Caldeum, ActorSno._caldeumguard_cleaver_a_jarulf),
        new(201367, 80322, 91, Caldeum, ActorSno._caldeumguard_cleaver_a_jarulf, After: 169938, Escort: ActorSno._enchantressnpc),
        new(169944, 80322, 91, Caldeum, After: 201367, Delay: 3, Escort: ActorSno._enchantressnpc),
        new(178375, 80322, 91, Caldeum, ActorSno._scryingarrow_c, Done: 1, Escort: ActorSno._enchantressnpc),
        new(86365, 80322, 91, Caldeum, Place: world => world.Portals.First(p => p.Destination?.WorldSNO == (int)WorldSno.caout_interior_d).Position, Escort: ActorSno._enchantressnpc),
        new(201232, 80322, 58, Caldeum, Delay: 3),
        new(60608, 93396, 30, WorldSno.caout_khamsin_mine, Done: 2),
        new(185616, 57331, 38, Caldeum, ActorSno._caldeumguard_captain_b_ravd, After: 201285, Away: 45f),
        new(165807, 57331, 38, Caldeum, ActorSno._caldeumguard_captain_b_ravd, After: 185616, Away: 45f),
        new(201393, 57331, 2, WorldSno.a2_belial_room_intro, Delay: 1),
        new(160477, 57331, 31, WorldSno.a2dun_cald, Delay: 1),
        new(186486, 57331, 31, WorldSno.a2dun_cald, ActorSno._a2dun_cald_belial_summoningmachine_node_monster),
        new(160703, 57331, 34, WorldSno.a2dun_cald, Delay: 1),
        new(160695, 57331, 34, WorldSno.a2dun_cald, Place: world => world.Portals.First(p => p.Destination?.DestLevelAreaSNO == 19791).Position),
        new(145873, 78264, 9, WorldSno.a2dun_swr_swr_to_oasis_level01, ActorSno._leahsewer, After: 57608),
        new(188329, 78264, 2, WorldSno.a2dun_swr_adria_level01, After: 81197),
        new(201406, 78264, 2, WorldSno.a2dun_swr_adria_level01, After: 188329),
        new(142679, 78266, 4, Caldeum, ActorSno._hester),
        new(201872, 78266, 31, WorldSno.a2_swr_fcauseway_01, After: 180063),
        new(102653, 78266, 4, Caldeum, ActorSno._snakeman_caster_a),
        new(171281, 57335, 54, WorldSno.a2dun_aqd_oasis_level00, ActorSno._spawner_leor_iron_maiden_jewelerquest),
        new(193709, 57335, 56, WorldSno.a2dun_aqd_oasis_level00, After: 171281),
        new(195897, 57335, 60, WorldSno.a2dun_aqd_oasis_level00, Delay: 1),
        new(168703, 57335, 60, WorldSno.a2dun_aqd_oasis_level00, After: 195897, Delay: 8),
        new(195920, 57335, 60, WorldSno.a2dun_aqd_oasis_level00, After: 168703, Delay: 15),
        new(171374, 57335, 60, WorldSno.a2dun_aqd_oasis_level00, After: 195920, Delay: 20),
        new(171414, 57335, 62, WorldSno.a2dun_aqd_oasis_level01, ActorSno._zombie_unique_jewelerquest),
        new(171557, 57335, 64, WorldSno.a2dun_aqd_oasis_level01, Escort: ActorSno._intro_jeweler),
        new(166089, 57337, 35, WorldSno.a2dun_zolt_lobby, ActorSno._leah, After: 61866),
        new(168566, 121792, 34, Caldeum, ActorSno._leahrefugeecamp),
        new(162314, 121792, 23, Caldeum, ActorSno._leah_in_caldeum_uprising)) & UnderTheCarts(o);

    public static bool ActThree(Options o) => All(o, 200,
        new(206734, 93595, 8, WorldSno.a3dun_hub_adria_tower_intro, After: 204915),
        new(200867, 93595, 8, Keep, ActorSno._bastionskeepguard_melee_a_01_bennoc),
        new(204888, 93595, 8, Keep, ActorSno._bastionskeepguard_melee_a_02_npc_beginningguard),
        new(191615, 93595, 8, Keep, ActorSno._bastionskeepguard_melee_a_01_npc_gate1),
        new(159119, 93595, 8, WorldSno.a3dun_rmpt_level01, ActorSno._bastionskeepguard_melee_a_01_rmpt_atk_warning),
        new(153442, 101756, 1, WorldSno.a3_battlefields_02, ActorSno._bastionskeepguard_lieutenant_reinforcement_event),
        new(160091, 93697, 20, Keep, ActorSno._a3_hub_messenger_raisethecatapults),
        new(202801, 93697, 20, Keep, ActorSno._bastionskeepguard_melee_a_01_krist),
        new(159960, 93697, 20, Keep, ActorSno._a3_hub_oldcouple_rondal),
        new(195512, 101758, 10, WorldSno.a3dun_crater_st_level01, Prey: ActorSno._succubus_a, Kills: 1));

    static bool All(Options o, int act, params Line[] lines)
    {
        var ok = true;
        foreach (var step in lines.GroupBy(line => (line.Quest, line.Step)))
        {
            using var s = Start(o, step.Key.Quest, step.Key.Step, act);
            foreach (var line in step) ok &= IsSaid(s, line);
        }
        return ok;
    }

    // The same one each time: a world can have several, in no fixed order.
    static Vector3D Entrance(World world) => world.StartingPoints.MinBy(start => start.GlobalID).Position;

    static Vector3D PlaceOf(Line line, World world)
    {
        if (line.Place != null) return line.Place(world);
        if (line.Spot is { } spot)
            return world.Scenes.Values.First(scene => scene.SceneSNO.Id == spot.Scene).Position + new Vector3D(spot.X, spot.Y, 0f);
        if (line.Next != ActorSno.__NONE)
            return world.GetActorsBySNO(line.Next).OrderBy(actor => Shown(actor) ? 0 : 1).First().Position;
        return Entrance(world);
    }

    static bool IsSaid(Session s, Line line)
    {
        var what = $"{line.Quest}/{line.Step} {line.World}: {line.Conversation}";
        var talks = s.Bot0.Player.Conversations;
        try
        {
            var world = s.Game.GetWorld(line.World);
            // The heroes' arrival sets the scene.
            if (s.Bot0.Player.World != world) Go(s, world, Entrance(world));
            if (line.Next != ActorSno.__NONE) s.WaitUntil(() => world.GetActorsBySNO(line.Next).Any(), Soon);
            var place = PlaceOf(line, world);
            Go(s, world, new Vector3D(place.X - line.Away, place.Y, place.Z));
            if (line.Escort != ActorSno.__NONE) Escort(s, line.Escort);
            if (line.Hireling) Hire(s);
            if (line.Done > 0)
                lock (s.Game.UpdateLock)
                    foreach (var goal in s.Game.QuestManager.Quests[line.Quest].Steps[line.Step].Objectives.Take(line.Done)) goal.Counter = goal.Limit;
            if (line.After > 0 && talks.Plays(line.After) == 0)
                lock (s.Game.UpdateLock) talks.StartConversation(line.After);
            if (line.After > 0) End(s, line.After);
            foreach (var prey in world.GetActorsBySNO(line.Prey).Where(actor => !actor.Dead).Take(line.Kills).ToList()) Kill(s, prey);
            var isSaid = false;
            for (var i = 0; i < 3 && !isSaid; i++)
            {
                isSaid = s.WaitUntil(() => talks.Plays(line.Conversation) > 0, TimeSpan.FromSeconds(4 + line.Delay));
                if (!isSaid) lock (s.Game.UpdateLock) talks.StopAll();
            }
            var ok = Expect(isSaid, $"{what} is said ({Now(s)})");
            End(s, line.Conversation);
            return ok;
        }
        catch (Exception e)
        {
            return Expect(false, $"{what}: {e.Message}");
        }
    }

    // Who follows the hero there already, when the story comes to the step by itself.
    static void Escort(Session s, ActorSno who)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
            if (!player.World.GetActorsBySNO(who).Any(a => a is Minion)) player.AddFollower(player.World.SpawnMonster(who, player.Position));
        s.WaitUntil(() => player.World.GetActorsBySNO(who).Any(a => a.IsRevealedToPlayer(player)), Soon);
    }

    static void Hire(Session s)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            var scoundrel = new Scoundrel(player.World, ActorSno._hireling_scoundrel, new TagMap());
            scoundrel.GBHandle.Type = 4;
            scoundrel.GBHandle.GBID = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("Scoundrel");
            scoundrel.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
            scoundrel.Attributes[GameAttributes.Pet_Type] = 1;
            scoundrel.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
            scoundrel.EnterWorld(player.Position);
            scoundrel.Brain = new DiIiS_NA.GameServer.GSSystem.AISystem.Brains.HirelingBrain(scoundrel, player);
            player.ActiveHireling = scoundrel;
        }
    }

    static bool UnderTheCarts(Options o)
    {
        const int plea = 161579, thanks = 156155;
        using var s = Start(o, 121792, -1, 100);
        var (town, talks) = (s.Game.GetWorld(Caldeum), s.Bot0.Player.Conversations);
        Go(s, town, town.GetActorsBySNO(ActorSno._g_portal_circle_blue_evacuation).First().Position);
        // The quest's opening talk may already have led there.
        lock (s.Game.UpdateLock)
            if (s.Game.CurrentQuest == 121792 && s.Game.CurrentStep != 21) s.Game.QuestManager.AdvanceTo(121792, 21);
        var cart = town.GetActorsBySNO(ActorSno._evacuation_refugee_cart).First(Shown);
        Go(s, town, cart.Position);
        var ok = Expect(s.WaitUntil(() => talks.Plays(plea) > 0, TimeSpan.FromSeconds(30)), $"121792/21: someone calls from under a cart ({plea}, {Now(s)})");
        s.Bot0.Use(-1, cart);
        return ok & Expect(s.WaitUntil(() => talks.Plays(thanks) > 0, TimeSpan.FromSeconds(30)), $"121792/21: and wonders what is happening ({thanks}, {Now(s)})");
    }

    static bool SecondFalseCrypt(Options o)
    {
        const int first = 123267, second = 123280;
        using var s = Start(o, 72221, 59, 0);
        var talks = s.Bot0.Player.Conversations;
        var ok = true;
        foreach (var (crypt, line) in new[] { (WorldSno.trdun_crypt_falsepassage_01, first), (WorldSno.trdun_crypt_falsepassage_02, second) })
        {
            var world = s.Game.GetWorld(crypt);
            var trigger = world.Actors.Values.First(a => a.Tags != null && a.Tags.ContainsKey(MarkerKeys.TriggeredConversation) && a.Tags[MarkerKeys.TriggeredConversation].Id == first);
            Go(s, world, trigger.Position);
            ok &= Expect(s.WaitUntil(() => talks.Plays(line) == 1, Soon), $"{crypt}: the hero says {line} at the end of the crypt without the crown");
            lock (s.Game.UpdateLock) talks.StopAll();
        }
        return ok & Expect(talks.Plays(first) == 1, $"the first crypt's line {first} is not said again in the second ({talks.Plays(first)})");
    }

    static bool SaidOnce(Options o)
    {
        const int tree = 134987;
        using var s = Start(o, 87700, 55, 0);
        var world = s.Game.GetWorld(Tristram);
        var talks = s.Bot0.Player.Conversations;
        var place = PlaceOf(new Line(tree, 87700, 55, Tristram, Spot: (90295, 76.15f, 228.11f)), world);
        Go(s, world, place);
        s.WaitUntil(() => talks.Plays(tree) > 0, Soon);
        End(s, tree);
        Go(s, world, new Vector3D(place.X + 100f, place.Y, place.Z));
        Go(s, world, place);
        s.WaitUntil(() => talks.Plays(tree) > 1, TimeSpan.FromSeconds(3));
        return Expect(talks.Plays(tree) == 1, $"{tree} is said once a game ({talks.Plays(tree)})");
    }

    static bool SilentInAdventureMode(Options o)
    {
        using var s = Start(o, 0, 0, 3000);
        var world = s.Game.GetWorld(Tristram);
        var place = PlaceOf(new Line(134987, 0, 0, Tristram, Spot: (90295, 76.15f, 228.11f)), world);
        Go(s, world, place);
        return Expect(!s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(134987) > 0, TimeSpan.FromSeconds(4)), "the story's lines are not said in Adventure Mode");
    }
}
