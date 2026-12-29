using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using static HeadlessPlay.ActThreeMechanicsChecks;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Regression checks for the Act I side event "A Stranger in Need" (scene 80422 in trdun_leoric_level02, quest 221565):
// - Merhan stays hidden inside the closed iron maiden during 218060 (no floating ConversationStandIn, line attached to maiden with Merhan's SNO).
// - The static _a1dun_leoric_unburied_a_unique spawner is never revealed to clients and is hidden when Tormented Behemoth spawns (restored on reset).
// - Tormented Behemoth keeps its Monster data affixes (M18).
// - Both approaches, passing without triggering, leaving/returning after opening the iron maiden, two players with one dying, and Adventure Mode.
internal static class StrangerInNeedChecks
{
    const int StrangerInNeed = 221565;
    const int SceneId = 80422;
    const int ConvTrapped = 218060, ConvThanks = 218062, ConvStory = 218064;
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    public static bool Run(Options o)
    {
        var checks = new Func<Options, bool>[]
        {
            CampaignMainAndPassing,
            LeaveAfterOpeningAndReturn,
            TwoPlayersAndDeath,
            AdventureMode
        };
        var ok = true;
        foreach (var check in checks)
        {
            Console.WriteLine($"-- {check.Method.Name}");
            try
            {
                ok &= check(o);
            }
            catch (Exception e)
            {
                ok &= Expect(false, $"{check.Method.Name}: {e}");
            }
        }
        return ok;
    }

    sealed class Arena(Session session, World world, Vector3D origin) : IDisposable
    {
        public readonly Session Session = session;
        public readonly World World = world;
        public readonly Vector3D Origin = origin;
        public Vector3D At(float x, float y, float z = 0f) => Origin + new Vector3D(x, y, z);
        public Actor Nearest(ActorSno sno) => World.Actors.Values
            .Where(a => a.SNO == sno && a is not Minion && a is not ConversationStandIn)
            .MinBy(a => PowerMath.Distance2D(a.Position, At(100f, 100f)));

        public void MoveBot(Bot bot, Vector3D place)
        {
            var player = bot.Player;
            lock (Session.Game.UpdateLock) player.ArriveAt(World, place);
            bot.CompleteLoad();
            Session.WaitUntil(() => bot.InWorld && player.World == World, TimeSpan.FromSeconds(20));
            bot.MoveTo(new Vector3D(place.X + 1f, place.Y, place.Z));
        }

        public bool On(int step) => Session.Game.CurrentSideQuest == StrangerInNeed && Session.Game.CurrentSideStep == step;
        public string Now => $"now {Session.Game.CurrentSideQuest}/{Session.Game.CurrentSideStep}";
        public void Dispose() => Session.Dispose();
    }

    static Arena FindArena(Options o, int act, int bots = 1, int level = 24)
    {
        for (var i = 0; i < 60; i++)
        {
            var s = new Session(o, HostSetup.EnsureToons(o, bots, $"sin{Guid.NewGuid():N}"),
                act: act, quest: act == 3000 ? null : 72801, step: act == 3000 ? null : 11, level: level);
            s.JoinAll(TimeSpan.FromSeconds(90));
            foreach (var bot in s.Bots) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
            var world = s.Game.GetWorld(WorldSno.trdun_leoric_level02);
            if (world?.Scenes.Values.Where(x => x.SceneSNO.Id == SceneId).MinBy(x => x.Position.X) is { } found)
                return new Arena(s, world, found.Position);
            s.Dispose();
        }
        throw new InvalidOperationException($"no game has scene {SceneId} in trdun_leoric_level02 (act={act})");
    }

    static int RewardBoxes(Bot bot, GameMessage mark) =>
        bot.Client.MessagesAfter(mark).OfType<QuestStepCompleteMessage>()
            .Count(m => m.QuestStepComplete.Reward.SnoQuest == StrangerInNeed);

    static List<ACDEnterKnownMessage> RevealsOf(Bot bot, GameMessage mark, ActorSno sno) =>
        bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>()
            .Where(m => (ActorSno)m.ActorSNOId == sno).ToList();

    static PlayConvLineMessage LastConv(Bot bot, GameMessage mark, int conv) =>
        bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .LastOrDefault(m => m.PlayLineParams.SNOConversation == conv);

    static bool CampaignMainAndPassing(Options o)
    {
        using var arena = FindArena(o, act: 0, bots: 1, level: 24);
        var s = arena.Session;
        var bot = s.Bot0;
        var player = bot.Player;
        var mark = bot.Client.MarkInbox();

        // Enter from the Highlands Passage exit side (Start_Location_1 at (39.52, 98.14, 0), > 55u from trigger center).
        arena.MoveBot(bot, arena.At(39.52f, 98.14f, 0f));
        var maiden = arena.Nearest(ActorSno._a1dun_leoric_ironmaiden_event) as Door;
        var merhan = arena.Nearest(ActorSno._omninpc_tristram_male_leoric_rescueevent);
        var unburiedSpawner = arena.Nearest(ActorSno._a1dun_leoric_unburied_a_unique);

        var ok = Expect(maiden != null && merhan != null && unburiedSpawner != null,
            $"campaign: scene {SceneId} has maiden, Merhan, and unburied spawner");
        if (maiden == null || merhan == null || unburiedSpawner == null) return false;

        ok &= Expect(!s.WaitUntil(() => s.Game.CurrentSideQuest == StrangerInNeed, TimeSpan.FromSeconds(1.5)),
            "passing: staying > 55u away on Highlands Passage side does not trigger event");
        ok &= Expect(merhan.Hidden && !merhan.Visible && !merhan.IsRevealedToPlayer(player),
            "before trigger: Merhan starts hidden and unrevealed");
        ok &= Expect(!unburiedSpawner.IsRevealedToPlayer(player) &&
            RevealsOf(bot, mark, ActorSno._a1dun_leoric_unburied_a_unique).Count == 0,
            "before trigger: static _a1dun_leoric_unburied_a_unique is never revealed to client");
        ok &= Expect(!maiden.isOpened, "before trigger: iron maiden is closed");

        // Approach from the Highlands Passage side into trigger range on the upper walkway (Z = 0, not in pit).
        var beforeTriggerMark = bot.Client.MarkInbox();
        arena.MoveBot(bot, arena.At(58f, 98f, 0f));
        ok &= Expect(s.WaitUntil(() => arena.On(1), Soon), $"step 1: event launches on approach ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => LastConv(bot, beforeTriggerMark, ConvTrapped) != null, Soon),
            "step 1: client receives PlayConvLineMessage for 218060");

        var standIns = arena.World.Actors.Values.OfType<ConversationStandIn>().ToList();
        var merhanRevealsBeforeOpen = RevealsOf(bot, mark, ActorSno._omninpc_tristram_male_leoric_rescueevent);
        var proxyReveals = bot.Client.MessagesAfter(beforeTriggerMark).OfType<ACDEnterKnownMessage>()
            .Where(m => (ActorSno)m.ActorSNOId == ActorSno._generic_proxy &&
                (ActorSno)m.snoHandle == ActorSno._omninpc_tristram_male_leoric_rescueevent)
            .ToList();
        var line218060 = LastConv(bot, beforeTriggerMark, ConvTrapped);

        ok &= Expect(merhanRevealsBeforeOpen.Count == 0 && merhan.Hidden && !merhan.Visible && !merhan.IsRevealedToPlayer(player),
            $"part A: client receives zero visible Merhan ACDEnterKnown while maiden is closed (reveals={merhanRevealsBeforeOpen.Count}, hidden={merhan.Hidden}, revealed={merhan.IsRevealedToPlayer(player)})");
        ok &= Expect(standIns.Count == 1 && PowerMath.Distance2D(standIns[0].Position, maiden.Position) < 1f &&
            Math.Abs(standIns[0].Position.Z - maiden.Position.Z) < 1f,
            $"part A: stand-in sits at closed maiden instead of Z+150 (count={standIns.Count}, pos={standIns.FirstOrDefault()?.Position}, maiden={maiden.Position})");
        ok &= Expect(proxyReveals.Count == 1 && line218060 != null && line218060.ActorID == proxyReveals[0].ActorID &&
            (ActorSno)line218060.PlayLineParams.SNOSpeakerActor == ActorSno._omninpc_tristram_male_leoric_rescueevent,
            $"part A: 218060 reveals invisible _generic_proxy named Merhan at maiden (proxies={proxyReveals.Count}, lineActor={line218060?.ActorID}, proxyActor={proxyReveals.FirstOrDefault()?.ActorID})");
        ok &= Expect(!maiden.isOpened && !maiden.Attributes[GameAttributes.Chest_Open, 0xFFFFFF],
            "step 1: iron maiden stays closed and does not set Chest_Open");

        // Descend into the pit -> spawns Tormented Behemoth + 4 Inferno Zombies and hides static spawner.
        arena.MoveBot(bot, arena.At(80f, 80f, -20.5f));
        ok &= Expect(s.WaitUntil(() => arena.On(3), Soon), $"step 3: descending into pit starts Behemoth fight ({arena.Now})");

        var behemoths = arena.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).Where(Shown).ToList();
        var zombies = arena.World.GetActorsBySNO(ActorSno._zombie_inferno_c)
            .Where(a => Shown(a) && a.Attributes[GameAttributes.Quest_Monster] &&
                PowerMath.Distance2D(a.Position, arena.At(102.34f, 83.5f)) < 100f)
            .ToList();
        ok &= Expect(s.WaitUntil(() =>
            (behemoths = arena.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).Where(Shown).ToList()).Count == 1, Soon),
            $"part B: exactly one Tormented Behemoth spawns (got {behemoths.Count})");
        ok &= Expect(s.WaitUntil(() =>
            (zombies = arena.World.GetActorsBySNO(ActorSno._zombie_inferno_c)
                .Where(a => Shown(a) && a.Attributes[GameAttributes.Quest_Monster] &&
                    PowerMath.Distance2D(a.Position, arena.At(102.34f, 83.5f)) < 100f)
                .ToList()).Count == 4, Soon),
            $"step 3: four quest Inferno Zombies spawn in the pit (got {zombies.Count})");
        ok &= Expect(unburiedSpawner.Hidden && !unburiedSpawner.Visible && !unburiedSpawner.IsRevealedToPlayer(player) &&
            RevealsOf(bot, mark, ActorSno._a1dun_leoric_unburied_a_unique).Count == 0,
            $"part B: static _a1dun_leoric_unburied_a_unique is hidden and never revealed (hidden={unburiedSpawner.Hidden}, vis={unburiedSpawner.Visible}, revealed={unburiedSpawner.IsRevealedToPlayer(player)})");

        if (behemoths.Count == 1)
        {
            var behemoth = behemoths[0];
            var affixes = behemoth.AffixList.Where(a => !MonsterAffixGenerator.IsMarkerAffix(a.AffixGbid)).ToList();
            ok &= Expect(behemoth is Unique && affixes.Count == 1,
                $"M18: Tormented Behemoth keeps its 1 random Unique affix at level 24 (type={behemoth.GetType().Name}, affixes={affixes.Count})");
            ok &= Expect(s.WaitUntil(() => behemoth.IsRevealedToPlayer(player), Soon),
                "part B: Tormented Behemoth is revealed to client");

            // Iron maiden cannot be opened while Behemoth is alive.
            bot.Use(-1, maiden);
            ok &= Expect(!s.WaitUntil(() => maiden.isOpened, TimeSpan.FromSeconds(1)),
                "step 3: iron maiden stays locked while Behemoth lives");

            Kill(s, behemoth);
        }

        ok &= Expect(s.WaitUntil(() => arena.On(6), Soon), $"step 6: killing Behemoth unlocks iron maiden ({arena.Now})");
        ok &= Expect(merhan.Hidden && !merhan.IsRevealedToPlayer(player),
            "step 6: Merhan stays hidden until iron maiden is opened");

        // Open iron maiden -> Merhan appears and speaks 218062 then 218064.
        arena.MoveBot(bot, maiden.Position);
        bot.Use(-1, maiden);
        ok &= Expect(s.WaitUntil(() => arena.On(8) && maiden.isOpened, Soon),
            $"step 8: opening maiden advances to Talk to Merhan ({arena.Now}, open={maiden.isOpened})");
        ok &= Expect(s.WaitUntil(() => Shown(merhan) && merhan.IsRevealedToPlayer(player) &&
            RevealsOf(bot, mark, ActorSno._omninpc_tristram_male_leoric_rescueevent).Count == 1, Soon),
            $"step 8: real Merhan is revealed once when maiden opens (reveals={RevealsOf(bot, mark, ActorSno._omninpc_tristram_male_leoric_rescueevent).Count})");

        var line218062 = s.WaitUntil(() => LastConv(bot, mark, ConvThanks) != null, Soon) ? LastConv(bot, mark, ConvThanks) : null;
        ok &= Expect(line218062 != null && merhan.TryGetDynamicID(player, out var merhanDynId) && line218062.ActorID == merhanDynId,
            $"step 8: 218062 plays on real Merhan (actorId={line218062?.ActorID})");

        ok &= Expect(s.WaitUntil(() => player.Conversations.Plays(ConvStory) > 0, TimeSpan.FromSeconds(15)),
            "step 8: Merhan tells his story (218064)");
        End(s, ConvStory);

        ok &= Expect(s.WaitUntil(() => s.Game.QuestManager.SideQuests[StrangerInNeed].Completed && s.Game.CurrentSideQuest == -1, Soon),
            $"win: event completes ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => RewardBoxes(bot, mark) == 1, TimeSpan.FromSeconds(3)),
            $"win: pays reward exactly once (boxes={RewardBoxes(bot, mark)})");
        return ok;
    }

    static bool LeaveAfterOpeningAndReturn(Options o)
    {
        using var arena = FindArena(o, act: 0, bots: 1, level: 24);
        var s = arena.Session;
        var bot = s.Bot0;
        var player = bot.Player;
        var mark = bot.Client.MarkInbox();

        var maiden = arena.Nearest(ActorSno._a1dun_leoric_ironmaiden_event) as Door;
        var merhan = arena.Nearest(ActorSno._omninpc_tristram_male_leoric_rescueevent);
        var unburiedSpawner = arena.Nearest(ActorSno._a1dun_leoric_unburied_a_unique);
        if (maiden == null || merhan == null || unburiedSpawner == null)
            return Expect(false, "reset: missing event actors");

        // Trigger, descend, kill Behemoth, open iron maiden (step 8).
        arena.MoveBot(bot, arena.At(80f, 80f, -20.5f));
        Actor Boss() => arena.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).FirstOrDefault(Shown);
        var ok = Expect(s.WaitUntil(() => arena.On(3) && Boss() != null, Soon), $"reset: reaches step 3 ({arena.Now})");
        if (Boss() is { } boss) Kill(s, boss);
        ok &= Expect(s.WaitUntil(() => arena.On(6), Soon), $"reset: reaches step 6 ({arena.Now})");
        arena.MoveBot(bot, maiden.Position);
        bot.Use(-1, maiden);
        ok &= Expect(s.WaitUntil(() => arena.On(8) && maiden.isOpened && Shown(merhan), Soon),
            $"reset: maiden opened and Merhan visible at step 8 ({arena.Now})");

        // Leave far away before finishing 218064 until the event resets.
        var far = arena.World.StartingPoints.MaxBy(sp => PowerMath.Distance2D(sp.Position, arena.At(102f, 84f))).Position;
        arena.MoveBot(bot, far);
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentSideQuest == -1, TimeSpan.FromSeconds(30)) &&
            !s.Game.QuestManager.SideQuests[StrangerInNeed].Completed,
            $"reset: event abandons unwon after leaving at step 8 ({arena.Now})");
        ok &= Expect(!maiden.isOpened && merhan.Hidden && !merhan.Visible && !merhan.IsRevealedToPlayer(player) && !unburiedSpawner.Hidden,
            $"reset: Undo closes maiden, hides Merhan, and restores spawner (open={maiden.isOpened}, merhanHidden={merhan.Hidden}, spawnerHidden={unburiedSpawner.Hidden})");

        // Return and finish cleanly, paying reward exactly once.
        arena.MoveBot(bot, arena.At(80f, 80f, -20.5f));
        ok &= Expect(s.WaitUntil(() => arena.On(3) && Boss() != null, Soon), $"reset: returning restarts to step 3 ({arena.Now})");
        if (Boss() is { } boss2) Kill(s, boss2);
        ok &= Expect(s.WaitUntil(() => arena.On(6) && !maiden.isOpened, Soon),
            $"reset: step 6 requires re-opening closed maiden ({arena.Now}, open={maiden.isOpened})");
        arena.MoveBot(bot, maiden.Position);
        bot.Use(-1, maiden);
        ok &= Expect(s.WaitUntil(() => arena.On(8) && Shown(merhan), Soon), $"reset: re-opening frees Merhan ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => player.Conversations.Plays(ConvStory) > 0, TimeSpan.FromSeconds(15)),
            "reset: Merhan tells 218064 on second try");
        End(s, ConvStory);
        ok &= Expect(s.WaitUntil(() => s.Game.QuestManager.SideQuests[StrangerInNeed].Completed && s.Game.CurrentSideQuest == -1, Soon) &&
            s.WaitUntil(() => RewardBoxes(bot, mark) == 1, TimeSpan.FromSeconds(3)),
            $"reset: completes and pays once (boxes={RewardBoxes(bot, mark)})");
        return ok;
    }

    static bool TwoPlayersAndDeath(Options o)
    {
        using var arena = FindArena(o, act: 0, bots: 2, level: 24);
        var s = arena.Session;
        var (b0, b1) = (s.Bot0, s.Bots[1]);
        var (m0, m1) = (b0.Client.MarkInbox(), b1.Client.MarkInbox());

        var maiden = arena.Nearest(ActorSno._a1dun_leoric_ironmaiden_event) as Door;
        var merhan = arena.Nearest(ActorSno._omninpc_tristram_male_leoric_rescueevent);
        if (maiden == null || merhan == null) return Expect(false, "coop: missing actors");

        // Both players enter the upper walkway -> both hear 218060 from maiden with zero stand-ins.
        arena.MoveBot(b1, arena.At(102f, 120f, 0.1f));
        arena.MoveBot(b0, arena.At(102f, 120f, 0.1f));
        var ok = Expect(s.WaitUntil(() => arena.On(1), Soon), $"coop: event launches ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => LastConv(b0, m0, ConvTrapped) != null && LastConv(b1, m1, ConvTrapped) != null, Soon),
            "coop: both players receive 218060");
        var merhanModelReveals0 = RevealsOf(b0, m0, ActorSno._omninpc_tristram_male_leoric_rescueevent).Count;
        var merhanModelReveals1 = RevealsOf(b1, m1, ActorSno._omninpc_tristram_male_leoric_rescueevent).Count;
        var standIns = arena.World.Actors.Values.OfType<ConversationStandIn>().ToList();
        ok &= Expect(merhanModelReveals0 == 0 && merhanModelReveals1 == 0 && merhan.Hidden &&
            standIns.All(st => PowerMath.Distance2D(st.Position, maiden.Position) < 1f && Math.Abs(st.Position.Z - maiden.Position.Z) < 1f),
            $"coop: zero visible Merhan models with two players and proxies at maiden (reveals={merhanModelReveals0}/{merhanModelReveals1}, standIns={standIns.Count}, merhanHidden={merhan.Hidden})");

        // Both descend; bot 0 dies in the pit while bot 1 stays alive and finishes the fight.
        arena.MoveBot(b0, arena.At(80f, 80f, -20.5f));
        arena.MoveBot(b1, arena.At(80f, 80f, -20.5f));
        Actor Boss() => arena.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).FirstOrDefault(Shown);
        ok &= Expect(s.WaitUntil(() => arena.On(3) && Boss() != null, Soon), $"coop: Behemoth spawns ({arena.Now})");

        lock (s.Game.UpdateLock)
        {
            b0.Player.Attributes[GameAttributes.Invulnerable] = false;
            var death = new DeathPayload(null, DamageType.Physical, b0.Player, false);
            if (death.Successful) b0.Player.Dead = true;
        }
        ok &= Expect(s.WaitUntil(() => b0.Player.Dead, Soon), "coop: bot 0 is dead in pit");

        if (Boss() is { } boss) Kill(s, boss);
        ok &= Expect(s.WaitUntil(() => arena.On(6), Soon), $"coop: event continues after bot 0 dies and reaches step 6 ({arena.Now})");

        arena.MoveBot(b1, maiden.Position);
        b1.Use(-1, maiden);
        ok &= Expect(s.WaitUntil(() => arena.On(8) && Shown(merhan), Soon), $"coop: bot 1 opens iron maiden ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => b1.Player.Conversations.Plays(ConvStory) > 0, TimeSpan.FromSeconds(15)),
            "coop: bot 1 hears 218064");
        lock (s.Game.UpdateLock) b1.Player.Conversations.Stop(ConvStory);

        ok &= Expect(s.WaitUntil(() => s.Game.QuestManager.SideQuests[StrangerInNeed].Completed && s.Game.CurrentSideQuest == -1, Soon),
            $"coop: event completes ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => RewardBoxes(b0, m0) == 1 && RewardBoxes(b1, m1) == 1, TimeSpan.FromSeconds(3)),
            $"coop: each player paid once (b0={RewardBoxes(b0, m0)}, b1={RewardBoxes(b1, m1)})");
        return ok;
    }

    static bool AdventureMode(Options o)
    {
        using var arena = FindArena(o, act: 3000, bots: 1, level: 24);
        var s = arena.Session;
        var bot = s.Bot0;
        var player = bot.Player;
        var mark = bot.Client.MarkInbox();

        var maiden = arena.Nearest(ActorSno._a1dun_leoric_ironmaiden_event) as Door;
        var merhan = arena.Nearest(ActorSno._omninpc_tristram_male_leoric_rescueevent);
        var unburiedSpawner = arena.Nearest(ActorSno._a1dun_leoric_unburied_a_unique);
        if (maiden == null || merhan == null || unburiedSpawner == null)
            return Expect(false, "adventure: missing event actors in scene 80422");

        arena.MoveBot(bot, arena.At(102f, 120f, 0.1f));
        var ok = Expect(s.WaitUntil(() => arena.On(1) && LastConv(bot, mark, ConvTrapped) != null, Soon),
            $"adventure: event launches and plays 218060 ({arena.Now})");
        ok &= Expect(RevealsOf(bot, mark, ActorSno._omninpc_tristram_male_leoric_rescueevent).Count == 0 && merhan.Hidden &&
            arena.World.Actors.Values.OfType<ConversationStandIn>().All(st => Math.Abs(st.Position.Z - maiden.Position.Z) < 1f),
            "adventure: zero visible Merhan models during 218060 and proxy sits at maiden");

        arena.MoveBot(bot, arena.At(80f, 80f, -20.5f));
        Actor Boss() => arena.World.GetActorsBySNO(ActorSno._unburied_a_unique_leoricboss).FirstOrDefault(Shown);
        ok &= Expect(s.WaitUntil(() => arena.On(3) && Boss() != null, Soon), $"adventure: Behemoth spawns ({arena.Now})");
        ok &= Expect(unburiedSpawner.Hidden && !unburiedSpawner.IsRevealedToPlayer(player),
            "adventure: static unburied spawner hidden and unrevealed");

        if (Boss() is { } boss) Kill(s, boss);
        ok &= Expect(s.WaitUntil(() => arena.On(6), Soon), $"adventure: Behemoth killed ({arena.Now})");

        arena.MoveBot(bot, maiden.Position);
        bot.Use(-1, maiden);
        ok &= Expect(s.WaitUntil(() => arena.On(8) && Shown(merhan), Soon), $"adventure: maiden opened and Merhan shown ({arena.Now})");
        ok &= Expect(s.WaitUntil(() => player.Conversations.Plays(ConvStory) > 0, TimeSpan.FromSeconds(15)),
            "adventure: Merhan tells 218064");
        End(s, ConvStory);
        ok &= Expect(s.WaitUntil(() => s.Game.QuestManager.SideQuests[StrangerInNeed].Completed && s.Game.CurrentSideQuest == -1, Soon) &&
            s.WaitUntil(() => RewardBoxes(bot, mark) == 1, TimeSpan.FromSeconds(3)),
            $"adventure: completes and pays once (boxes={RewardBoxes(bot, mark)})");
        return ok;
    }
}
