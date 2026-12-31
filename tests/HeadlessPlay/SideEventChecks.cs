using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using static HeadlessPlay.ActThreeMechanicsChecks;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The events of Acts I to III that belong to a scene of a random level. The checks make games until one has the scene.
internal static class SideEventChecks
{
    const int JarOfSouls = 84767, StrangerInNeed = 221565, GuardianSpirits = 87614, ForgedInBattle = 148860, CursedGlacier = 368056;

    public static bool ActsOneAndTwo(Options o) => Each(o, options => Jar(options, 0), Stranger, Spirits, Lugo);

    public static bool ActThree(Options o) => Each(o, options => Glacier(options, 200), options => Glacier(options, 3000), Forge, Prisoner);

    // The hero's remarks that come with an ambush.
    public static bool Callouts(Options o) => Each(o, Coffin, Hermit, SwarmCorpse, BloodCellar);

    static bool Each(Options o, params Func<Options, bool>[] checks)
    {
        var ok = true;
        foreach (var check in checks)
            try
            {
                ok &= check(o);
            }
            catch (Exception e)
            {
                ok &= Expect(false, $"{check.Method.Name}: {e}");
            }
        return ok;
    }

    sealed class Stage(Session session, World world, Vector3D origin) : IDisposable
    {
        public readonly Session Session = session;
        public readonly World World = world;
        public readonly GameMessage Mark = session.Bot0.Client.MarkInbox();
        public Vector3D At(float x, float y, float z = 0f) => origin + new Vector3D(x, y, z);
        public Actor Find(ActorSno who) => World.GetActorsBySNO(who).Where(a => a is not Minion).MinBy(a => PowerMath.Distance2D(a.Position, At(100f, 100f)));
        public void Go(Vector3D place) => ActThreeMechanicsChecks.Go(Session, World, place);
        public bool Hears(int line, int seconds = 10) => Eventually(() => Session.Bot0.Player.Conversations.Plays(line) > 0, seconds);
        public bool Eventually(Func<bool> what, int seconds) => Session.WaitUntil(what, TimeSpan.FromSeconds(seconds));
        public bool On(int quest, int step) => Session.Game.CurrentSideQuest == quest && Session.Game.CurrentSideStep == step;
        public string Now => $"now {Session.Game.CurrentSideQuest}/{Session.Game.CurrentSideStep}";

        public bool Reaches(int quest, int step, string how, int seconds = 6) =>
            Expect(Eventually(() => On(quest, step), seconds), $"{quest}/{step}: {how} ({Now})");

        // Kills what comes at the hero until it is over.
        public bool Fight(Func<bool> isOver, int seconds, params ActorSno[] foes)
        {
            return Eventually(() =>
            {
                if (isOver()) return true;
                foreach (var foe in World.GetActorsBySNO(foes).Where(Shown).ToList()) Kill(Session, foe);
                return false;
            }, seconds);
        }

        public bool IsWon(int quest, int boxes = 1)
        {
            var isOver = Eventually(() => Session.Game.QuestManager.SideQuests[quest].Completed && Session.Game.CurrentSideQuest == -1, 5);
            return Expect(isOver && Eventually(() => Boxes(quest) >= boxes, 3),
                $"{quest}: the event is over and pays (boxes {Boxes(quest)}, {Now})");
        }

        int Boxes(int quest) => Session.Bot0.Client.MessagesAfter(Mark).OfType<QuestStepCompleteMessage>().Count(m => m.QuestStepComplete.Reward.SnoQuest == quest);

        public TimedEventStartedMessage Clock(int timer) => Session.Bot0.Client.MessagesAfter(Mark).OfType<TimedEventStartedMessage>()
            .LastOrDefault(m => m.Event.snoTimedEvent == timer);

        public void Dispose() => Session.Dispose();
    }

    static Stage Set(Options o, int act, int quest, int step, WorldSno where, int scene)
    {
        for (var i = 0; i < 60; i++)
        {
            var s = Start(o, quest, step, act);
            var world = s.Game.GetWorld(where);
            if (world?.Scenes.Values.Where(x => x.SceneSNO.Id == scene).MinBy(x => x.Position.X) is { } found) return new Stage(s, world, found.Position);
            s.Dispose();
        }
        throw new InvalidOperationException($"no game has scene {scene} in {where}");
    }

    #region Acts I and II

    static bool Jar(Options o, int act)
    {
        using var stage = Set(o, act, 72221, 59, WorldSno.trdun_crypt_falsepassage_01, 82768);
        var gates = stage.World.GetActorsBySNO(ActorSno._trdun_cath_gate_d).OfType<Door>().Where(g => PowerMath.Distance2D(g.Position, stage.At(100f, 100f)) < 100f).ToList();
        Actor jar = stage.Find(ActorSno._a1dun_crypts_jar_of_souls), spent = stage.Find(ActorSno._a1dun_crypts_jar_of_souls_02);
        stage.Go(stage.At(90f, 90f));
        var ok = Expect(gates.Count == 4 && stage.Eventually(() => gates.All(g => g.isOpened), 5), $"{JarOfSouls}: the four gates of the crypt stand open ({gates.Count(g => g.isOpened)} of {gates.Count})");
        ok &= Expect(Shown(jar) && !Shown(spent), $"{JarOfSouls}: one jar stands in the middle");
        stage.Session.Bot0.Use(-1, jar);
        if (!stage.Reaches(JarOfSouls, 1, "the jar starts the event")) return false;
        ok &= Expect(stage.Hears(138358, 5) && gates.All(g => !g.isOpened), $"{JarOfSouls}: \"It's a trap!\" (138358), and the gates shut");
        ok &= Expect(stage.Clock(85007) is { } clock && clock.Event.ExpirationTime - clock.Event.StartTime == 60 * 60, $"{JarOfSouls}: the clock 85007 runs for 60 seconds");
        var opening = stage.Session.Bot0.Client.MessagesAfter(stage.Mark).OfType<PlayAnimationMessage>().FirstOrDefault(m => m.ActorID == jar.DynamicID(stage.Session.Bot0.Player));
        ok &= Expect(opening?.tAnim[0].Duration == 3600, $"{JarOfSouls}: souls rise out of the jar for the whole minute ({opening?.tAnim[0].Duration} ticks)");
        ActorSno[] dead = { ActorSno._skeleton_a, ActorSno._skeleton_twohander_b, ActorSno._p2_ghost_a_jarofsouls };
        List<Monster> Dead() => stage.World.GetActorsBySNO(dead).OfType<Monster>().Where(m => !m.Dead).ToList();
        ok &= Expect(stage.Eventually(() => Dead().Count > 0, 5) && Dead().All(m => !m.Attributes[GameAttributes.Quest_Monster]), $"{JarOfSouls}: nobody is marked as a target while the hero only has to survive");
        var isTooEarly = stage.Fight(() => stage.On(JarOfSouls, 8), 45, dead);
        ok &= Expect(!isTooEarly && stage.Hears(138371, 2), $"{JarOfSouls}: killing them all does not shorten it, and after 26 seconds the hero says 138371");
        ok &= Expect(stage.World.GetActorBySNO(ActorSno._p2_ghost_a_jarofsouls) == null, $"{JarOfSouls}: Tartus is not there yet");
        ok &= Expect(stage.Eventually(() => stage.On(JarOfSouls, 8), 25) && stage.Eventually(() => Dead().Any(m => m.SNO == ActorSno._p2_ghost_a_jarofsouls), 2) &&
            Dead().All(m => m.Attributes[GameAttributes.Quest_Monster]), $"{JarOfSouls}: when the time is up Tartus comes, and all who are left are marked");
        var bar = stage.Session.Bot0.Client.MessagesAfter(stage.Mark).OfType<QuestMeterMessage>().Where(m => m.snoQuest == JarOfSouls && m.annMeter == -1).Select(m => m.flMeter).ToList();
        ok &= Expect(bar.Count is >= 59 and <= 62 && bar[0] > 0.98f && bar[^1] < 0.03f && bar.Zip(bar.Skip(1)).All(p => p.Second < p.First), $"{JarOfSouls}: its bar runs down once a second ({bar.Count} steps)");
        stage.Fight(() => stage.On(JarOfSouls, 6), 25, dead);
        ok &= stage.Reaches(JarOfSouls, 6, "with the last of them dead, the jar can be destroyed");
        ok &= Expect(stage.Eventually(() => Shown(spent) && !Shown(jar) && gates.All(g => g.isOpened), 2), $"{JarOfSouls}: its magic is spent and the gates open");
        stage.Session.Bot0.Use(-1, spent);
        return ok & stage.IsWon(JarOfSouls);
    }

    static bool Stranger(Options o)
    {
        using var stage = Set(o, 0, 72801, 11, WorldSno.trdun_leoric_level02, 80422);
        var maiden = (Door)stage.Find(ActorSno._a1dun_leoric_ironmaiden_event);
        var merhan = stage.Find(ActorSno._omninpc_tristram_male_leoric_rescueevent);
        Actor Boss() => stage.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).FirstOrDefault(Shown);
        var ok = Expect(!Shown(merhan), $"{StrangerInNeed}: Merhan is out of sight");
        stage.Go(stage.At(102f, 120f, 0.1f));
        ok &= stage.Reaches(StrangerInNeed, 1, "the hero comes to the pit");
        ok &= Expect(stage.Hears(218060, 5), $"{StrangerInNeed}: Merhan calls for help from inside the iron maiden (218060)");

        // The catacombs are random: one of their entrances can be so close to the pit that the event goes on.
        stage.Go(stage.World.StartingPoints.MaxBy(start => PowerMath.Distance2D(start.Position, stage.At(102f, 84f))).Position);
        var away = PowerMath.Distance2D(stage.Session.Bot0.Player.Position, stage.At(102f, 84f));
        ok &= Expect(away > 115f, $"{StrangerInNeed}: the hero is far from the pit ({away:0})");
        ok &= Expect(stage.Eventually(() => stage.Session.Game.CurrentSideQuest == -1, 30) && !stage.Session.Game.QuestManager.SideQuests[StrangerInNeed].Completed,
            $"{StrangerInNeed}: the event ends unwon when the hero leaves ({stage.Now})");
        stage.Go(stage.At(102f, 120f, 0.1f));
        ok &= stage.Reaches(StrangerInNeed, 1, "and starts again when they come back");

        stage.Go(stage.At(80f, 80f, -20.5f));
        ok &= stage.Reaches(StrangerInNeed, 3, "in the pit the Tormented Behemoth comes") & Expect(Boss() != null, $"{StrangerInNeed}: it is there");
        stage.Session.Bot0.Use(-1, maiden);
        ok &= Expect(!stage.Eventually(() => maiden.isOpened, 1), $"{StrangerInNeed}: the iron maiden stays shut until it is dead");
        stage.Fight(() => stage.On(StrangerInNeed, 6), 8, ActorSno._unburied_a_unique_leoricboss, ActorSno._zombie_inferno_c);
        ok &= stage.Reaches(StrangerInNeed, 6, "then it can be opened");
        stage.Go(maiden.Position);
        stage.Session.Bot0.Use(-1, maiden);
        ok &= stage.Reaches(StrangerInNeed, 8, "which frees Merhan");
        ok &= Expect(stage.Hears(218062) && Shown(merhan), $"{StrangerInNeed}: he comes out and thanks the hero (218062)");
        ok &= Expect(stage.Hears(218064, 15), $"{StrangerInNeed}: and tells his story (218064)");
        End(stage.Session, 218064);
        return ok & stage.IsWon(StrangerInNeed);
    }

    static bool Spirits(Options o)
    {
        using var stage = Set(o, 100, 80322, 91, WorldSno.caout_town, 31623);
        var necromancer = (InteractiveNPC)stage.Find(ActorSno._a2c2dyingghostguy);
        stage.Go(necromancer.Position);
        stage.Eventually(() => necromancer.OffersConversation(17971) && necromancer.IsRevealedToPlayer(stage.Session.Bot0.Player), 5);
        stage.Session.Bot0.Use(-1, necromancer);
        var ok = Expect(stage.Hears(17971, 5), $"{GuardianSpirits}: the dying necromancer has a talk (17971)");
        End(stage.Session, 17971);
        ok &= stage.Reaches(GuardianSpirits, 1, "which starts the event");
        ActorSno[] spirits = { ActorSno._ghost_c, ActorSno._skeleton_c };
        foreach (var prison in stage.World.GetActorsBySNO(ActorSno._ghosttotem).Where(p => PowerMath.Distance2D(p.Position, necromancer.Position) < 100f).ToList())
        {
            stage.Go(prison.Position);
            stage.Session.Bot0.Use(-1, prison);
            ok &= Expect(stage.Eventually(() => stage.World.GetActorsBySNO(spirits).Any(Shown), 3), $"{GuardianSpirits}: a soul prison lets its spirits out");
            stage.Fight(() => !stage.World.GetActorsBySNO(spirits).Any(Shown), 4, spirits);
        }
        ok &= stage.Reaches(GuardianSpirits, 7, "with both prisons emptied, Ghezrim is free");
        ok &= Expect(stage.Hears(186695) && stage.Hears(186677), $"{GuardianSpirits}: the necromancer feels it (186695) and Ghezrim says so (186677)");
        stage.Fight(() => stage.Session.Game.CurrentSideQuest == -1, 8, ActorSno._skeletonmage_lightning_b_ghezrim);
        return ok & stage.IsWon(GuardianSpirits);
    }

    static bool Lugo(Options o)
    {
        using var stage = Set(o, 100, 57335, 34, WorldSno.caout_oasis_randomcellar_1, 129967);
        var lugo = stage.Find(ActorSno._a2_uniquevendor_curios);
        stage.Go(lugo.Position);
        var ok = Expect(stage.Hears(161807), "Lugo the Miner calls for help (161807)");
        stage.Fight(() => stage.Session.Bot0.Player.Conversations.Plays(161840) > 0, 15, ActorSno._fallengrunt_b, ActorSno._fallenchampion_b);
        return ok & Expect(stage.Hears(161840, 2), "and thanks the hero when the last fallen is dead (161840)");
    }

    #endregion

    #region Act III

    static bool Glacier(Options o, int act)
    {
        const ActorSno lacuni = ActorSno._lacunifemale_c, hunter = ActorSno._lacunimale_c, summoner = ActorSno._creepmob_a;
        using var stage = Set(o, act, 93684, 18, WorldSno.a3dun_icecaves_timed_01_level_02, 188826);
        var chest = stage.World.GetActorsBySNO(ActorSno._x1_global_chest_cursedchest_b).MinBy(c => PowerMath.Distance2D(c.Position, stage.At(85f, 135f)));
        foreach (var native in stage.World.GetActorsBySNO(lacuni, hunter, summoner).ToList()) native.Destroy();
        stage.Go(chest.Position);
        var ok = stage.Reaches(CursedGlacier, 13, $"the cursed chest of the Icefall Caves holds the Cursed Glacier (act {act})");
        ok &= Expect(chest.IsRevealedToPlayer(stage.Session.Bot0.Player), $"{CursedGlacier}: the chest is always there");
        stage.Session.Bot0.Use(-1, chest);
        ok &= stage.Reaches(CursedGlacier, 1, "opening it wakes the first wave");
        stage.Fight(() => stage.On(CursedGlacier, 9), 40, lacuni, hunter, summoner);
        ok &= stage.Reaches(CursedGlacier, 9, "five waves later it can be opened");
        var counts = stage.Session.Bot0.Client.MessagesAfter(stage.Mark).OfType<QuestCounterMessage>()
            .Where(m => m.snoQuest == CursedGlacier && m.StepID == 1 && m.TaskIndex == 1).Select(m => m.Counter).ToList();
        ok &= Expect(counts.SequenceEqual(new[] { 1, 2, 3, 4, 5 }), $"{CursedGlacier}: the tracker counts the waves ({string.Join(",", counts)})");
        var bonus = stage.Find(ActorSno._x1_global_chest_startsclean);
        ok &= Expect(stage.Eventually(() => bonus.IsRevealedToPlayer(stage.Session.Bot0.Player), 3), $"{CursedGlacier}: in time, so the bonus chest shows");
        stage.Session.Bot0.Use(-1, chest);
        return ok & stage.IsWon(CursedGlacier, 2) & Expect(chest.World == null, $"{CursedGlacier}: the chest is spent");
    }

    static bool Forge(Options o)
    {
        const int timer = 148869;
        using var stage = Set(o, 200, 93697, 20, WorldSno.a3dun_keep_random_04, 79983);
        var maldonado = (InteractiveNPC)stage.Find(ActorSno._a3_uniquevendor_weaponsmith);
        stage.Go(maldonado.Position);
        stage.Eventually(() => maldonado.OffersConversation(148864) && maldonado.IsRevealedToPlayer(stage.Session.Bot0.Player), 5);
        stage.Session.Bot0.Use(-1, maldonado);
        var ok = Expect(stage.Hears(148864, 5), $"{ForgedInBattle}: Maldonado asks for protection (148864)");
        End(stage.Session, 148864);
        ok &= stage.Reaches(ForgedInBattle, 1, "which starts the event");
        ok &= Expect(stage.Hears(149322, 3) && stage.Eventually(() => stage.Clock(timer) != null, 2), $"{ForgedInBattle}: he heads to the anvil (149322) and the clock runs");
        ok &= Expect(stage.Hears(178546, 40), $"{ForgedInBattle}: he complains when they reach him (178546)");
        ActorSno[] skeletons = { ActorSno._skeleton_d_fire, ActorSno._skeleton_d_fire_blacksmithevent_unique };
        stage.Fight(() => stage.On(ForgedInBattle, 3), 80, skeletons);
        ok &= stage.Reaches(ForgedInBattle, 3, "with the last skeleton dead, his work is done");
        stage.Go(maldonado.Position);
        stage.Session.Bot0.Use(-1, maldonado);
        ok &= Expect(stage.Hears(148866), $"{ForgedInBattle}: he thanks the hero (148866)");
        End(stage.Session, 148866);
        return ok & stage.IsWon(ForgedInBattle);
    }

    static bool Prisoner(Options o)
    {
        const ActorSno thrall = ActorSno._crater_st_succubusprison_male_a;
        using var stage = Set(o, 200, 101758, 10, WorldSno.a3dun_crater_st_level02b, 131458);
        stage.Go(stage.At(258f, 126f, -10f));
        var ok = Expect(!stage.Hears(191325, 3), "the submissive prisoners serve the succubi while they live");
        stage.Fight(() => stage.Session.Bot0.Player.Conversations.Plays(191325) > 0, 10, ActorSno._succubus_a);
        ok &= Expect(stage.Hears(191325, 3), "one comes to his senses when his succubus dies (191325)");
        ok &= Expect(stage.Hears(191293) && stage.Eventually(() => stage.Session.Game.SideQuestProgress.HasFollower(thrall), 5), "and leads the way (191293)");
        ok &= Expect(stage.Hears(191690, 40), "he tells of Cydaea on the way (191690)");
        stage.Go(stage.At(350f, 180f, -10f));
        ok &= Expect(stage.Hears(191301, 15), "at the stairs he goes no further (191301)");
        return ok & Expect(stage.Eventually(() => !stage.Session.Game.SideQuestProgress.HasFollower(thrall), 10), "and leaves");
    }

    #endregion

    #region Callouts

    static bool Coffin(Options o)
    {
        using var stage = Set(o, 0, 72738, 8, WorldSno.trout_town, 74383);
        var coffin = stage.World.GetActorsBySNO(ActorSno._trout_wilderness_hangingtree_gravechest).MinBy(a => PowerMath.Distance2D(a.Position, stage.At(44f, 41f)));
        stage.Go(coffin.Position);
        var ok = Expect(stage.Hears(134777), "the hero remarks on the disturbed grave (134777)");
        End(stage.Session, 134777);
        stage.Session.Bot0.Use(-1, coffin);
        ok &= Expect(stage.Hears(138273), "the coffin wakes the dead, and the hero remarks on it (138273)");
        stage.Fight(() => stage.Session.Bot0.Player.Conversations.Plays(140481) > 0, 12, ActorSno._zombieskinny_a);
        return ok & Expect(stage.Hears(140481, 2), "back to their graves (140481)");
    }

    static bool Hermit(Options o)
    {
        using var stage = Set(o, 0, 72546, 23, WorldSno.a1dun_spidercave_01, 123573);
        stage.Go(stage.At(118f, 122f, 10f));
        var ok = Expect(stage.Hears(123577), "the hermit of the caves speaks of his mistress (123577)");
        ok &= Expect(stage.Eventually(() => !stage.World.GetActorsBySNO(ActorSno._spidercavehermit).Any(a => Shown(a) && PowerMath.Distance2D(a.Position, stage.At(120f, 126f)) < 10f), 12),
            "he bursts");
        return ok & Expect(stage.Hears(137582), "\"Some mistress...\" (137582)");
    }

    static bool SwarmCorpse(Options o)
    {
        using var stage = Set(o, 100, 57335, 34, WorldSno.caout_town, 74182);
        stage.Go(stage.At(66f, 65f));
        var ok = Expect(stage.Hears(114739), "the hero notices the crawling corpse of the oasis (114739)");
        return ok & Expect(stage.Eventually(() => stage.World.GetActorsBySNO(ActorSno._swarm_a).Count(a => Shown(a) && PowerMath.Distance2D(a.Position, stage.At(66f, 71f)) < 60f) >= 5, 5),
            "and swarms come out of it");
    }

    static bool BloodCellar(Options o)
    {
        using var stage = Set(o, 100, 93396, 30, WorldSno.caout_alcarnus_randomcellar_1, 51245);
        stage.Go(stage.At(160f, 112f));
        var ok = Expect(stage.Hears(144295), "the hero remarks on the feeding hounds (144295)");
        stage.Fight(() => stage.Session.Bot0.Player.Conversations.Plays(220090) > 0, 15, ActorSno._fallenhound_a);
        ok &= Expect(stage.Hears(220090, 5), "the survivor crawls out when they are dead (220090)");
        End(stage.Session, 220090);
        return ok & Expect(stage.Eventually(() => !stage.World.GetActorsBySNO(ActorSno._caldeumtortured_poor_male_c_dogbite).Any(), 20), "and leaves the cellar");
    }

    #endregion
}
