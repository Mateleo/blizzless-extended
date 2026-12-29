using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

internal static class CainsHouseRitualChecks
{
    const int Quest = 73236, RitualStep = 69, NextQuest = 72546;
    const int EncounterSno = 159591;
    const int CommandSkeleton = 453801;
    const int LeahExplosionEffect = 130848;
    const int TargetBindEffect = 184602;
    const int FloorPortalEffect = 184365;
    const int SwordAssembleEffect = 182191;
    const int NegativeFlowRope = 184322;
    const int PositiveFlowRope = 184910;

    static readonly int[] SceneConversations =
    {
        143386, 165125, 190199, 190201, 165428, 129640, 178394, 165161, 165170, 120382, 121703, 187161
    };

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        RitualSceneAndCombatSuppression(o) & SkipAndPartyCleanup(o) & DepartedPlayerNoBlackScreen(o);

    static bool RitualSceneAndCombatSuppression(Options o)
    {
        var prevClass = o.ToonClass;
        o.ToonClass = "Necromancer";
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"cain{Guid.NewGuid():N}"),
                act: 0, quest: Quest, step: RitualStep, level: 25, difficulty: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));

            var bot = s.Bot0;
            var player = bot.Player;
            var ok = true;

            // Summon active Necromancer skeletons before entering Cain's House so minions enter the scene with the hero.
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Consume(player.InGameClient, new AssignSkillMessage { SNOSkill = CommandSkeleton, RuneIndex = -1, SkillIndex = 2 });
            }
            var hasSkeletons = s.WaitUntil(() => player.NecromancerSkeletons.Count > 0, TimeSpan.FromSeconds(10));
            ok &= Expect(hasSkeletons, $"Necromancer summoned skeletons before entering ({player.NecromancerSkeletons.Count})");

            var house = s.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event);
            var since = BotClient.Now;
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) s.Game.TeleportToBossEncounter(EncounterSno);

            ok &= Expect(s.WaitUntil(() => bot.InWorld && player.World == house &&
                bot.Client.MessagesAfter(mark).OfType<CameraCriptedSequenceStartMessage>().Any(m => m.Activate), Soon),
                "73236/69: entering Cain's House starts the scripted camera");
            if (!ok) return false;

            var cultists = house.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent).OfType<Monster>().ToList();
            var leah = house.GetActorBySNO(ActorSno._leahritual);
            var cain = house.GetActorsBySNO(ActorSno._cainritual).FirstOrDefault(a => a.Visible);
            var maghda = house.GetActorBySNO(ActorSno._maghda_nolaugh);
            var stranger = house.GetActorBySNO(ActorSno._stranger_event_readscroll);

            ok &= Expect(cultists.Count == 5, $"73236/69: 5 cultists spawned (got {cultists.Count})");
            ok &= Expect(leah != null && cain != null && maghda != null && stranger != null,
                $"73236/69: ritual cast present (leah={leah != null}, cain={cain != null}, maghda={maghda != null}, stranger={stranger != null})");
            if (cultists.Count != 5 || leah == null || cain == null || maghda == null || stranger == null) return false;

            ok &= Expect(cultists.All(c => c.Attributes[GameAttributes.Untargetable] && c.Attributes[GameAttributes.Invulnerable]),
                "73236/69: cultists are untargetable and invulnerable during the scene");

            // Red ritual arcs (3 converging onto Leah plus Cain's and Stranger's cultists) and bind effects on Cain and Stranger.
            var gotArcs = s.WaitUntil(() =>
            {
                var ropes = bot.Client.MessagesAfter(mark).OfType<RopeEffectMessageACDToACD>()
                    .Where(r => r.RopeSNO is NegativeFlowRope or PositiveFlowRope).ToList();
                var toLeah = ropes.Count(r => (uint)r.DestinationActorId == leah.DynamicID(player));
                return ropes.Count >= 5 && toLeah >= 3;
            }, TimeSpan.FromSeconds(5));
            var allRopes = bot.Client.MessagesAfter(mark).OfType<RopeEffectMessageACDToACD>()
                .Where(r => r.RopeSNO is NegativeFlowRope or PositiveFlowRope).ToList();
            ok &= Expect(gotArcs,
                $"73236/69: red ritual arcs sent (total={allRopes.Count}, toLeah={allRopes.Count(r => (uint)r.DestinationActorId == leah.DynamicID(player))})");

            var bindEffects = bot.Client.MessagesAfter(mark).OfType<PlayEffectMessage>()
                .Count(m => m.Effect == Effect.PlayEffectGroup && m.OptionalParameter == TargetBindEffect);
            ok &= Expect(bindEffects >= 2, $"73236/69: bind effects played on Cain and Stranger (count={bindEffects})");

            // Attempt player attack on a cultist and direct click on Cain while skeletons stand in the room.
            var hpBefore = cultists.ToDictionary(c => c.GlobalID, c => c.Attributes[GameAttributes.Hitpoints_Cur]);
            var firstCultist = cultists[0];
            bot.Client.Send(new TargetMessage
            {
                Id = (int)Opcodes.TargetMessage,
                TargetID = firstCultist.DynamicID(player),
                PowerSNO = 30592,
                Place = new WorldPlace { Position = firstCultist.Position, WorldID = house.GlobalID },
            });
            bot.Client.Send(new TargetMessage
            {
                Id = (int)Opcodes.TargetMessage,
                TargetID = cain.DynamicID(player),
                PowerSNO = 30021,
                Place = new WorldPlace { Position = cain.Position, WorldID = house.GlobalID },
            });
            Thread.Sleep(1500);

            var damaged = cultists.Count(c => c.Dead || c.Attributes[GameAttributes.Hitpoints_Cur] < hpBefore[c.GlobalID]);
            ok &= Expect(damaged == 0,
                $"73236/69: player/minion combat suppressed before blast ({damaged} cultists damaged/killed)");
            var prematureConv = bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation is 120382 or 121703);
            ok &= Expect(!prematureConv, "73236/69: clicking Cain during cutscene does not trigger out-of-order dialogue");

            // Walk through retail dialogue order until Leah's blast (165428).
            if (!AdvanceConv(s, 143386)) return false;
            if (!AdvanceConv(s, 165125, advanceTwoLines: true)) return false;
            if (!AdvanceConv(s, 190199)) return false;
            if (!AdvanceConv(s, 190201)) return false;

            var blastConv = s.WaitUntil(() => player.Conversations.IsOpen(165428), Soon);
            ok &= Expect(blastConv, "73236/69: conversation 165428 started");
            if (!blastConv) return false;

            var cleared = s.WaitUntil(() => cultists.All(c => c.Dead), TimeSpan.FromSeconds(3));
            var survivors = cultists.Count(c => !c.Dead);
            ok &= Expect(cleared, $"73236/69: Leah's blast killed all 5 cultists at level 25 Hard (survivors={survivors})");

            var gotBoom = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PlayEffectMessage>()
                .Any(m => m.Effect == Effect.PlayEffectGroup && m.OptionalParameter == LeahExplosionEffect), TimeSpan.FromSeconds(3));
            ok &= Expect(gotBoom, "73236/69: Leah explosion effect group 130848 played");

            var lingeringBeams = house.Actors.Values.OfType<EffectActor>().Count();
            ok &= Expect(lingeringBeams == 0, $"73236/69: ritual beam and bind proxies cleared on blast (remaining={lingeringBeams})");

            var tableAlive = house.GetActorsBySNO(ActorSno._cainshouse_tablegroup_d).Any();
            ok &= Expect(!tableAlive, "73236/69: table beside Leah was destroyed by the blast");

            StopConv(s, 165428);

            // Maghda monologue (129640) then floor opening and Stranger abduction (178394).
            if (!AdvanceConv(s, 129640)) return false;

            var portalMark = bot.Client.MarkInbox();
            var got178394 = s.WaitUntil(() => player.Conversations.IsOpen(178394), Soon);
            ok &= Expect(got178394, "73236/69: conversation 178394 started");
            if (!got178394) return false;

            var gotPortal = s.WaitUntil(() => bot.Client.MessagesAfter(portalMark).OfType<PlayEffectMessage>()
                .Any(m => m.Effect == Effect.PlayEffectGroup && m.OptionalParameter == FloorPortalEffect), TimeSpan.FromSeconds(4));
            ok &= Expect(gotPortal, "73236/69: red-black floor opening effect 184365 played");

            var pulledDown = s.WaitUntil(() => bot.Client.MessagesAfter(portalMark).OfType<PlayAnimationMessage>()
                .Any(m => m.ActorID == stranger.DynamicID(player) &&
                    m.tAnim.Any(a => a.AnimationSNO == (int)AnimationSno.omninpc_stranger_event_readscroll_pulleddown)), TimeSpan.FromSeconds(4));
            ok &= Expect(pulledDown, "73236/69: Stranger played pulled-down animation into floor opening");

            StopConv(s, 178394);

            // Wait for Leah's post-abduction line (165161); Maghda and Stranger must have departed.
            var got165161 = s.WaitUntil(() => player.Conversations.IsOpen(165161), Soon);
            ok &= Expect(got165161, "73236/69: conversation 165161 started after Maghda departed");
            if (!got165161) return false;

            ok &= Expect(!maghda.Visible || !maghda.IsRevealedToPlayer(player),
                "73236/69: Maghda_NoLaugh departed cleanly before Leah runs to Cain");
            ok &= Expect(!stranger.Visible || !stranger.IsRevealedToPlayer(player),
                "73236/69: Stranger vanished into floor portal before Leah runs to Cain");

            StopConv(s, 165161);
            if (!AdvanceConv(s, 165170)) return false;

            var swordMark = bot.Client.MarkInbox();
            if (!AdvanceConv(s, 120382)) return false;

            // Sword fusion flash, broken shards hidden, complete Event_SwordOfJustice spawned before 121703.
            if (!AdvanceConv(s, 121703)) return false;

            var gotSwordFx = bot.Client.MessagesAfter(swordMark).OfType<PlayEffectMessage>()
                .Any(m => m.Effect == Effect.PlayEffectGroup && m.OptionalParameter == SwordAssembleEffect);
            var shardsVisible = house.GetActorsBySNO(ActorSno._event_swordblade, ActorSno._event_swordhilt, ActorSno._event_swordshard)
                .Count(a => a.Visible);
            var assembledSword = house.GetActorBySNO(ActorSno._event_swordofjustice);
            ok &= Expect(gotSwordFx && shardsVisible == 0 && assembledSword != null,
                $"73236/69: sword fused cleanly (fx={gotSwordFx}, visibleShards={shardsVisible}, sword={assembledSword != null})");

            // Leah's final cry "Uncle Deckard!!!" (187161) as Cain dies.
            if (!AdvanceConv(s, 187161)) return false;

            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == NextQuest && s.Game.CurrentStep == -1, Soon),
                $"73236/69: scene completed and advanced to 72546/-1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

            var stoppedAt = BotClient.Now;
            var stops = bot.Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraSriptedSequenceStopMessage);
            var faded = bot.Client.Since(since).Any(e => e.Message.Id == (int)Opcodes.CameraTriggerFadeToBlackMessage);
            ok &= Expect(stops == 1 && faded, $"73236/69: scene faded and stopped camera once (stops={stops}, faded={faded})");
            ok &= Expect(!s.Game.CurrentEncounter.Activated, "73236/69: CurrentEncounter cleared at scene end");
            ok &= Expect(!cain.Attributes[GameAttributes.Untargetable] && !cain.Attributes[GameAttributes.Invulnerable],
                "73236/69: surviving stage actor flags restored at scene end");
            ok &= Expect(!house.Actors.Values.OfType<EffectActor>().Any(), "73236/69: no EffectActor proxies left after scene end");

            Thread.Sleep(1500);
            var leaked = bot.Client.Since(stoppedAt).Any(e => e.Message is PlayConvLineMessage line &&
                SceneConversations.Contains(line.PlayLineParams.SNOConversation));
            ok &= Expect(!leaked, "73236/69: no ritual dialogue leaked after scene ended");

            return ok;
        }
        finally
        {
            o.ToonClass = prevClass;
        }
    }

    static bool SkipAndPartyCleanup(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"cskip{Guid.NewGuid():N}"),
            act: 0, quest: Quest, step: RitualStep, level: 25, difficulty: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));

        var house = s.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event);
        var since = BotClient.Now;
        lock (s.Game.UpdateLock) s.Game.TeleportToBossEncounter(EncounterSno);

        var ok = Expect(s.WaitUntil(() => s.Bots.All(b => b.InWorld && b.Player.World == house &&
            b.Client.Since(since).Any(e => e.Message is CameraCriptedSequenceStartMessage { Activate: true })), Soon),
            "skip: both heroes started the Cain's House cinematic");
        if (!ok) return false;

        ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(143386), Soon),
            "skip: intro conversation 143386 opened before skip");

        s.Bots[1].Client.Send(new DeActivateCameraCutsceneMode { Id = (int)Opcodes.DeactivateCameraCutsceneMessage });

        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == NextQuest && s.Game.CurrentStep == -1, TimeSpan.FromSeconds(5)),
            $"skip: ESC advanced quest to 72546/-1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var skippedAt = BotClient.Now;
        Thread.Sleep(2000);

        var survivingCultists = house.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent).OfType<Monster>().Count(m => !m.Dead);
        var maghda = house.GetActorBySNO(ActorSno._maghda_nolaugh);
        var stranger = house.GetActorBySNO(ActorSno._stranger_event_readscroll);
        var proxies = house.Actors.Values.OfType<EffectActor>().Count();
        var assembledSword = house.GetActorBySNO(ActorSno._event_swordofjustice);

        ok &= Expect(survivingCultists == 0, $"skip: all cultists cleared (surviving={survivingCultists})");
        ok &= Expect(proxies == 0, $"skip: all ritual proxies destroyed (remaining={proxies})");
        ok &= Expect(maghda == null || !maghda.Visible, "skip: Maghda_NoLaugh hidden on skip");
        ok &= Expect(stranger == null || !stranger.Visible, "skip: Stranger hidden on skip");
        ok &= Expect(assembledSword != null, "skip: Event_SwordOfJustice assembled on skip");
        ok &= Expect(!s.Game.CurrentEncounter.Activated, "skip: CurrentEncounter cleared on skip");

        foreach (var bot in s.Bots)
        {
            var stops = bot.Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraSriptedSequenceStopMessage);
            var openSceneConvs = SceneConversations.Where(c => bot.Player.Conversations.IsOpen(c)).ToList();
            var leaked = bot.Client.Since(skippedAt).Any(e => e.Message is PlayConvLineMessage line &&
                SceneConversations.Contains(line.PlayLineParams.SNOConversation));
            ok &= Expect(stops == 1 && openSceneConvs.Count == 0 && !leaked,
                $"skip ({bot.Name}): single camera stop and no leaked scene dialogue (stops={stops}, open={string.Join(",", openSceneConvs)}, leaked={leaked})");
        }
        return ok;
    }

    static bool DepartedPlayerNoBlackScreen(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"cdep{Guid.NewGuid():N}"),
            act: 0, quest: Quest, step: RitualStep, level: 25, difficulty: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));

        var house = s.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var since = BotClient.Now;
        lock (s.Game.UpdateLock) s.Game.TeleportToBossEncounter(EncounterSno);

        var ok = Expect(s.WaitUntil(() => s.Bots.All(b => b.InWorld && b.Player.World == house &&
            b.Client.Since(since).Any(e => e.Message is CameraCriptedSequenceStartMessage { Activate: true })), Soon),
            "depart: both heroes started the Cain's House cinematic");
        if (!ok) return false;

        ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(143386), Soon),
            "depart: intro conversation 143386 opened");

        // Second hero leaves Cain's House mid-scene while first hero remains.
        lock (s.Game.UpdateLock)
            s.Bots[1].Player.ChangeWorld(town, town.StartingPoints.First());

        ok &= Expect(s.WaitUntil(() => s.Bots[1].Player.World == town &&
            s.Bots[1].Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraSriptedSequenceStopMessage) == 1,
            TimeSpan.FromSeconds(5)), "depart: leaving hero got CameraSriptedSequenceStopMessage immediately");
        var bot1Fades = s.Bots[1].Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraTriggerFadeToBlackMessage);
        ok &= Expect(bot1Fades == 0 && !s.Bots[1].Player.Conversations.IsOpen(143386),
            $"depart: leaving hero received no FadeToBlack and stopped scene dialogue (fades={bot1Fades})");
        ok &= Expect(s.Game.HasActiveCinematic(house) && s.Game.CurrentStep == RitualStep,
            "depart: scene continues while first hero remains in Cain's House");

        // First hero also leaves Cain's House; neither hero may receive FadeToBlack and stage cleans up.
        lock (s.Game.UpdateLock)
            s.Bot0.Player.ChangeWorld(town, town.StartingPoints.First());

        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == NextQuest && s.Game.CurrentStep == -1, TimeSpan.FromSeconds(5)),
            $"depart: empty house ended scene and advanced to 72546/-1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        Thread.Sleep(500);

        foreach (var bot in s.Bots)
        {
            var stops = bot.Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraSriptedSequenceStopMessage);
            var fades = bot.Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraTriggerFadeToBlackMessage);
            ok &= Expect(stops == 1 && fades == 0,
                $"depart ({bot.Name}): single camera stop and zero FadeToBlack after departure (stops={stops}, fades={fades})");
        }
        ok &= Expect(!s.Game.HasActiveCinematic(house) && !s.Game.CurrentEncounter.Activated &&
            !house.Actors.Values.OfType<EffectActor>().Any() &&
            house.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent).OfType<Monster>().All(m => m.Dead),
            "depart: house stage fully cleaned up when party leaves");
        return ok;
    }

    static bool AdvanceConv(Session s, int conv, bool advanceTwoLines = false)
    {
        var player = s.Bot0.Player;
        if (!Expect(s.WaitUntil(() => player.Conversations.IsOpen(conv), Soon), $"73236/69: conv {conv} opened"))
            return false;
        if (advanceTwoLines)
        {
            s.Bot0.Client.Send(new AdvanceConvMessage { Id = (int)Opcodes.AdvanceConvMessage, SNOConversation = conv });
            Thread.Sleep(200);
        }
        StopConv(s, conv);
        return true;
    }

    static void StopConv(Session s, int conv)
    {
        lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.Stop(conv);
    }
}
