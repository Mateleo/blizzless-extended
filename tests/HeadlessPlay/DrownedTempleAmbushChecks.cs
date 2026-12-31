using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// D9: in the Drowned Temple (72738/103, trdun_cave_nephalem_03), Maghda's cultists begin spawning via
// TriuneCultist_magicSpawn_01 as soon as line 133487 ("No matter; your mother will soon share your fate...")
// starts and stagger across the line while her projection stays visible, vanishing when 133487 ends.
internal static class DrownedTempleAmbushChecks
{
    const int BrokenBlade = 72738;
    const int ConvTaunt = 198925;
    const int ConvFill = 133487;
    const int ExpectedAmbushCount = 9;
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        UninterruptedAmbushDuringLine(o) &
        KillAllBeforeLineEndsWaitsForLine(o) &
        SkipDialogueImmediateAndMidLine(o) &
        SecondPlayerLeaveReturnAndDeath(o) &
        ResumeAtStep103AndNeighbours(o);

    static bool IsAmbushSno(int sno) =>
        sno == (int)ActorSno._triunecultist_a || sno == (int)ActorSno._triunesummoner_a;

    static List<Monster> LivingAmbush(World temple) => temple.Actors.Values
        .OfType<Monster>()
        .Where(m => !m.Dead && IsAmbushSno((int)m.SNO) && m.Attributes[GameAttributes.Quest_Monster])
        .ToList();

    static int RevealedAmbushCount(Bot bot, TimeSpan since) => bot.Client.Since(since)
        .Select(e => e.Message)
        .OfType<ACDEnterKnownMessage>()
        .Where(m => IsAmbushSno(m.ActorSNOId))
        .Select(m => m.ActorID)
        .Distinct()
        .Count();

    static void Kill(Session s, params Actor[] victims)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
            foreach (var victim in victims.Where(v => v is { Dead: false }))
                new DeathPayload(new PowerContext { User = player, World = victim.World }, DamageType.Physical, victim).Apply();
    }

    static void EnterTempleAt(Session s, Bot bot, World temple, Vector3D pos)
    {
        var player = bot.Player;
        var dest = MovementHelpers.OnGround(temple, pos);
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            if (player.World != temple) player.ChangeWorld(temple, dest);
            else player.Teleport(dest);
        }
        s.WaitUntil(() => player.World == temple && !player.BetweenWorlds, Soon);
        bot.MoveTo(MovementHelpers.OnGround(temple, new Vector3D(dest.X + 0.5f, dest.Y, dest.Z)));
    }

    static void TriggerShard(Session s, Bot bot, World temple)
    {
        var shard = temple.GetActorBySNO(ActorSno._trdun_cave_swordofjustice_shard);
        var approach = MovementHelpers.OnGround(temple, new Vector3D(shard.Position.X + 8f, shard.Position.Y + 4f, shard.Position.Z));
        EnterTempleAt(s, bot, temple, new Vector3D(shard.Position.X + 20f, shard.Position.Y + 6f, shard.Position.Z));
        bot.MoveTo(approach);
        s.WaitUntil(() => bot.Player.Conversations.Plays(ConvTaunt) > 0, Soon);
    }

    static void SkipConversation(Session s, Bot bot, int conv)
    {
        var mark = BotClient.Now;
        s.WaitUntil(() => bot.Player.Conversations.Plays(conv) > 0, Soon);
        var deadline = DateTime.UtcNow + Soon;
        while (DateTime.UtcNow < deadline && bot.Player.Conversations.IsOpen(conv))
        {
            bot.Client.Send(new AdvanceConvMessage
            {
                Id = (int)Opcodes.AdvanceConvMessage,
                SNOConversation = conv,
                PlayLineParamsId = 0,
            });
            Thread.Sleep(60);
        }
        s.WaitUntil(() => bot.Client.Since(mark).Any(e => e.Message is EndConversationMessage end && end.SNOConversation == conv) ||
            !bot.Player.Conversations.IsOpen(conv), Soon);
    }

    static bool UninterruptedAmbushDuringLine(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9main{Guid.NewGuid():N}"[..20]),
            act: 0, quest: BrokenBlade, step: 103, level: 18);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
        var player = s.Bot0.Player;
        var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);

        var ok = Expect(maghda != null && (!maghda.Visible || maghda.Hidden), "uninterrupted: Maghda hidden before approaching shard");

        var beforeTrigger = BotClient.Now;
        TriggerShard(s, s.Bot0, temple);

        ok &= Expect(s.WaitUntil(() => maghda != null && maghda.IsRevealedToPlayer(player), Soon),
            "uninterrupted: Maghda revealed when 198925 starts");
        uint maghdaDynId = 0;
        maghda?.TryGetDynamicID(player, out maghdaDynId);

        var revealsDuring198925 = s.Bot0.Client.Since(beforeTrigger)
            .Select(e => e.Message).OfType<ACDEnterKnownMessage>()
            .Count(m => IsAmbushSno(m.ActorSNOId));
        ok &= Expect(revealsDuring198925 == 0, $"uninterrupted: zero ambush enemies revealed during 198925 (got {revealsDuring198925})");

        // Advance 198925 so 133487 starts cleanly, then let 133487 run uninterrupted to its natural end.
        var before133487 = BotClient.Now;
        SkipConversation(s, s.Bot0, ConvTaunt);

        ok &= Expect(s.WaitUntil(() => s.Bot0.Client.Since(before133487)
            .Any(e => e.Message is PlayConvLineMessage l && l.PlayLineParams.SNOConversation == ConvFill), Soon),
            "uninterrupted: client received PlayConvLineMessage for 133487");

        // Wait for 133487 to end naturally (~9.42s) and for Maghda's projection to be destroyed on the client.
        ok &= Expect(s.WaitUntil(() => s.Bot0.Client.Since(before133487)
            .Any(e => e.Message is EndConversationMessage end && end.SNOConversation == ConvFill), TimeSpan.FromSeconds(20)),
            "uninterrupted: client received EndConversationMessage for 133487");
        ok &= Expect(s.WaitUntil(() => s.Bot0.Client.Since(before133487)
            .Any(e => e.Message is ACDDestroyActorMessage d && d.ActorId == maghdaDynId), Soon),
            "uninterrupted: client received ACDDestroyActorMessage for Maghda's projection");

        var events = s.Bot0.Client.Since(before133487);
        var lineStart = events.First(e => e.Message is PlayConvLineMessage l && l.PlayLineParams.SNOConversation == ConvFill).At;
        var lineEnd = events.First(e => e.Message is EndConversationMessage end && end.SNOConversation == ConvFill).At;
        var projGone = events.First(e => e.Message is ACDDestroyActorMessage d && d.ActorId == maghdaDynId).At;
        var enemyReveals = events
            .Where(e => e.Message is ACDEnterKnownMessage enter && IsAmbushSno(enter.ActorSNOId))
            .Select(e => (e.At, Enter: (ACDEnterKnownMessage)e.Message))
            .DistinctBy(x => x.Enter.ActorID)
            .ToList();

        ok &= Expect(enemyReveals.Count == ExpectedAmbushCount,
            $"uninterrupted: client revealed {ExpectedAmbushCount} ambush enemies (got {enemyReveals.Count})");
        if (enemyReveals.Count > 0)
        {
            var firstDelay = (enemyReveals[0].At - lineStart).TotalSeconds;
            var lastDelay = (enemyReveals[^1].At - lineStart).TotalSeconds;
            var lineLen = (lineEnd - lineStart).TotalSeconds;
            var projLen = (projGone - lineStart).TotalSeconds;

            ok &= Expect(firstDelay >= -0.1 && firstDelay <= 2.0,
                $"uninterrupted: first enemy revealed within 2s of 133487 start (got {firstDelay:0.00}s, lineLen={lineLen:0.00}s, projGone={projLen:0.00}s)");
            ok &= Expect(enemyReveals[0].At < lineEnd && enemyReveals[0].At < projGone,
                $"uninterrupted: first enemy revealed BEFORE 133487 ends and BEFORE Maghda vanishes (first={firstDelay:0.00}s, lineEnd={lineLen:0.00}s, projGone={projLen:0.00}s)");
            ok &= Expect(projLen >= 7.0,
                $"uninterrupted: Maghda stays visible through 133487 instead of vanishing early (projGone={projLen:0.00}s)");
            ok &= Expect(lastDelay - firstDelay >= 3.0,
                $"uninterrupted: ambush spawns are staggered across the line, not all on one tick (span={lastDelay - firstDelay:0.00}s)");
            ok &= Expect(enemyReveals.All(r => r.Enter.ActorSNOId == (int)ActorSno._triunecultist_a),
                $"uninterrupted: ambush consists of Dark Zealots (_triunecultist_a), matching retail (snos={string.Join(",", enemyReveals.Select(r => r.Enter.ActorSNOId).Distinct())})");

            var enemyIds = enemyReveals.Select(r => r.Enter.ActorID).ToHashSet();
            var magicSpawns = events.Select(e => e.Message).OfType<PlayAnimationMessage>()
                .Where(a => enemyIds.Contains(a.ActorID) && a.tAnim.Any(spec => spec.AnimationSNO == (int)AnimationSno.triunecultist_magicspawn_01))
                .Select(a => a.ActorID).Distinct().Count();
            ok &= Expect(magicSpawns == ExpectedAmbushCount,
                $"uninterrupted: client received TriuneCultist_magicSpawn_01 for every cultist ({magicSpawns}/{ExpectedAmbushCount})");

            var allWalkable = enemyReveals.All(r => r.Enter.WorldLocation?.Transform?.Vector3D is { } p && MovementHelpers.IsWalkable(temple, p));
            ok &= Expect(allWalkable, "uninterrupted: every ambush reveal position is on walkable ground");
        }

        ok &= Expect(s.Game.CurrentStep == 103, $"uninterrupted: still on step 103 while cultists live (step={s.Game.CurrentStep})");
        Kill(s, LivingAmbush(temple).ToArray());
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 71, Soon),
            $"uninterrupted: killing all cultists advances to step 71 (step={s.Game.CurrentStep})");
        return ok;
    }

    static bool KillAllBeforeLineEndsWaitsForLine(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9kill{Guid.NewGuid():N}"[..20]),
            act: 0, quest: BrokenBlade, step: 103, level: 18);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);

        TriggerShard(s, s.Bot0, temple);
        SkipConversation(s, s.Bot0, ConvTaunt);
        var ok = Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(ConvFill), Soon),
            "early-kill: 133487 started");

        // Kill every cultist as soon as it spawns while 133487 is still playing.
        var killed = 0;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline && killed < ExpectedAmbushCount)
        {
            var alive = LivingAmbush(temple);
            if (alive.Count > 0)
            {
                Kill(s, alive.ToArray());
                killed += alive.Count;
                if (killed < ExpectedAmbushCount)
                    ok &= Expect(s.Game.CurrentStep == 103, $"early-kill: step stays 103 after {killed}/{ExpectedAmbushCount} kills");
            }
            Thread.Sleep(50);
        }

        ok &= Expect(killed == ExpectedAmbushCount, $"early-kill: killed all {ExpectedAmbushCount} cultists (killed={killed})");
        if (s.Bot0.Player.Conversations.IsOpen(ConvFill))
        {
            ok &= Expect(s.Game.CurrentStep == 103,
                $"early-kill: step stays 103 while 133487 is still open (step={s.Game.CurrentStep})");
        }
        ok &= Expect(s.WaitUntil(() => !s.Bot0.Player.Conversations.IsOpen(ConvFill) && s.Game.CurrentStep == 71, TimeSpan.FromSeconds(15)),
            $"early-kill: advances to step 71 once 133487 finishes (step={s.Game.CurrentStep})");
        ok &= Expect(temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).All(a => !a.Visible || a.Hidden),
            "early-kill: Maghda gone on step 71");
        return ok;
    }

    static bool SkipDialogueImmediateAndMidLine(Options o)
    {
        var ok = true;

        // Subcase A: skip 198925 and skip 133487 immediately.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9sk1{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 103, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);
            TriggerShard(s, s.Bot0, temple);
            uint maghdaDynId = 0;
            maghda?.TryGetDynamicID(s.Bot0.Player, out maghdaDynId);
            var mark = BotClient.Now;

            SkipConversation(s, s.Bot0, ConvTaunt);
            SkipConversation(s, s.Bot0, ConvFill);

            ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).Count == ExpectedAmbushCount, Soon),
                $"skip-immediate: all {ExpectedAmbushCount} cultists spawn immediately on skip (got {LivingAmbush(temple).Count})");
            ok &= Expect(s.WaitUntil(() => s.Bot0.Client.Since(mark).Any(e => e.Message is ACDDestroyActorMessage d && d.ActorId == maghdaDynId), Soon),
                "skip-immediate: client told Maghda vanished");
            Thread.Sleep(500);
            var revealedA = RevealedAmbushCount(s.Bot0, mark);
            ok &= Expect(revealedA == ExpectedAmbushCount,
                $"skip-immediate: ambush spawns exactly once ({revealedA})");
            Kill(s, LivingAmbush(temple).ToArray());
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 71, Soon), "skip-immediate: advances to step 71");
        }

        // Subcase B: skip 133487 partway through after 2 cultists spawned and 1 already died.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9sk2{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 103, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            var markB = BotClient.Now;
            TriggerShard(s, s.Bot0, temple);
            SkipConversation(s, s.Bot0, ConvTaunt);

            ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).Count >= 2, TimeSpan.FromSeconds(5)),
                $"skip-midline: at least 2 cultists spawned during 133487 (got {LivingAmbush(temple).Count})");
            var first = LivingAmbush(temple).FirstOrDefault();
            if (first != null) Kill(s, first);
            ok &= Expect(s.Game.CurrentStep == 103, "skip-midline: still step 103 after killing 1 early cultist");

            SkipConversation(s, s.Bot0, ConvFill);
            ok &= Expect(s.WaitUntil(() => RevealedAmbushCount(s.Bot0, markB) == ExpectedAmbushCount && LivingAmbush(temple).Count == ExpectedAmbushCount - 1, Soon),
                $"skip-midline: remaining cultists flushed without duplicates (revealed={RevealedAmbushCount(s.Bot0, markB)}, alive={LivingAmbush(temple).Count})");
            ok &= Expect(temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).All(a => !a.Visible || a.Hidden),
                "skip-midline: Maghda vanished on skip");
            Kill(s, LivingAmbush(temple).ToArray());
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 71, Soon), "skip-midline: advances to step 71");
        }

        return ok;
    }

    static bool SecondPlayerLeaveReturnAndDeath(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"d9mp{Guid.NewGuid():N}"[..20]),
            act: 0, quest: BrokenBlade, step: 103, level: 18);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var shard = temple.GetActorBySNO(ActorSno._trdun_cave_swordofjustice_shard);
        var p0 = s.Bot0.Player;
        var p1 = s.Bots[1].Player;

        // Place both heroes in the temple, P1 outside the 20 units at which any hero starts 198925: P0 has to be there to hear it.
        var markMp = BotClient.Now;
        EnterTempleAt(s, s.Bots[1], temple, new Vector3D(shard.Position.X + 26f, shard.Position.Y + 6f, shard.Position.Z));
        TriggerShard(s, s.Bot0, temple);
        var ok = Expect(s.WaitUntil(() => p1.Conversations.Plays(ConvTaunt) > 0, Soon),
            "co-op: second player also receives 198925");

        // P0 skips 198925 while P1 has not: both transition cleanly to 133487 and ambush starts once.
        SkipConversation(s, s.Bot0, ConvTaunt);
        ok &= Expect(s.WaitUntil(() => p0.Conversations.IsOpen(ConvFill) && p1.Conversations.IsOpen(ConvFill), Soon),
            "co-op: both players hear 133487");
        ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).Count >= 1, TimeSpan.FromSeconds(3)),
            "co-op: ambush starts during 133487");

        // P0 leaves to town during 133487 while P1 stays: Maghda remains visible for P1 until P1 finishes/skips 133487.
        lock (s.Game.UpdateLock) p0.ChangeWorld(town, town.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => p0.World == town && !p0.BetweenWorlds, Soon), "co-op: P0 left to town");
        ok &= Expect(p1.Conversations.IsOpen(ConvFill) &&
            temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).Any(a => a.Visible && !a.Hidden),
            "co-op: Maghda stays visible for P1 while P1 still hears 133487");

        // P1 skips 133487 -> Maghda vanishes and all 9 cultists are present once.
        SkipConversation(s, s.Bots[1], ConvFill);
        ok &= Expect(s.WaitUntil(() => RevealedAmbushCount(s.Bots[1], markMp) == ExpectedAmbushCount &&
            LivingAmbush(temple).Count == ExpectedAmbushCount &&
            temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).All(a => !a.Visible || a.Hidden), Soon),
            $"co-op: all {ExpectedAmbushCount} cultists exist once and Maghda vanished (revealed={RevealedAmbushCount(s.Bots[1], markMp)}, alive={LivingAmbush(temple).Count})");

        // P0 returns to temple, sees the cultists, dies and revives, then clears the ambush.
        EnterTempleAt(s, s.Bot0, temple, new Vector3D(shard.Position.X + 8f, shard.Position.Y + 4f, shard.Position.Z));
        ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).All(m => m.IsRevealedToPlayer(p0)), Soon),
            "co-op: returning P0 reveals all living ambush cultists");

        var firstHalf = LivingAmbush(temple).Take(4).ToArray();
        Kill(s, firstHalf);
        ok &= Expect(s.Game.CurrentStep == 103, "co-op: still step 103 after 4 kills");

        // Simulate P0 dying and reviving in place mid-fight.
        lock (s.Game.UpdateLock)
        {
            p0.Attributes[GameAttributes.Invulnerable] = false;
            var death = new DeathPayload(null, DamageType.Physical, p0, false);
            death.Apply();
            if (death.Successful) p0.Dead = true;
        }
        ok &= Expect(s.WaitUntil(() => p0.Dead, Soon), "co-op: P0 died mid-fight");
        ok &= Expect(CampaignNavigation.TryReviveAtCorpse(s, s.Bot0), "co-op: P0 revived at corpse");
        lock (s.Game.UpdateLock) p0.Attributes[GameAttributes.Invulnerable] = true;

        Kill(s, LivingAmbush(temple).ToArray());
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 71, Soon),
            $"co-op: clearing remaining cultists after leave/return/death advances to step 71 (step={s.Game.CurrentStep})");
        ok &= Expect(RevealedAmbushCount(s.Bots[1], markMp) == ExpectedAmbushCount,
            $"co-op: no duplicate ambush waves ({RevealedAmbushCount(s.Bots[1], markMp)})");
        return ok;
    }

    static bool ResumeAtStep103AndNeighbours(Options o)
    {
        var ok = true;

        // Resume at 99: Alaric visible, Maghda hidden; talk advances to 103 and ambush works once.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9r99{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 99, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            EnterTempleAt(s, s.Bot0, temple, new Vector3D(265f, 270f, -74f));
            var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);
            ok &= Expect(maghda != null && (!maghda.Visible || maghda.Hidden), "resume 99: Maghda hidden");
            ok &= Expect(s.WaitUntil(() => temple.GetActorsBySNO(ActorSno._ghostknight1_festering).Any(a => a.Visible && !a.Hidden), Soon),
                "resume 99: Alaric visible in temple");
        }

        // Resume at 103: wall door open, Maghda hidden until approach, ambush runs once and advances to 71.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9r103{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 103, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            EnterTempleAt(s, s.Bot0, temple, new Vector3D(245f, 265f, -74f));
            var door = temple.GetAllDoors(ActorSno._a1dun_caves_drownedtemple_walldoor).FirstOrDefault();
            ok &= Expect(s.WaitUntil(() => door?.isOpened == true, Soon), "resume 103: inner wall door opens on load");
            var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);
            ok &= Expect(maghda != null && (!maghda.Visible || maghda.Hidden), "resume 103: Maghda hidden before approaching shard");
            TriggerShard(s, s.Bot0, temple);
            SkipConversation(s, s.Bot0, ConvTaunt);
            ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).Count >= 1, TimeSpan.FromSeconds(3)),
                "resume 103: ambush starts during 133487");
            SkipConversation(s, s.Bot0, ConvFill);
            ok &= Expect(s.WaitUntil(() => LivingAmbush(temple).Count == ExpectedAmbushCount, Soon),
                $"resume 103: all {ExpectedAmbushCount} cultists present ({LivingAmbush(temple).Count})");
            Kill(s, LivingAmbush(temple).ToArray());
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 71, Soon), "resume 103: advances to step 71");
        }

        // Resume at 71: Maghda stays hidden, no ambush spawns, clicking shard advances to 56.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"d9r71{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 71, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            var shard = temple.GetActorBySNO(ActorSno._trdun_cave_swordofjustice_shard);
            var mark71 = BotClient.Now;
            EnterTempleAt(s, s.Bot0, temple, new Vector3D(shard.Position.X + 8f, shard.Position.Y + 4f, shard.Position.Z));
            var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);
            ok &= Expect(maghda != null && (!maghda.Visible || maghda.Hidden), "resume 71: Maghda stays hidden");
            ok &= Expect(RevealedAmbushCount(s.Bot0, mark71) == 0 && LivingAmbush(temple).Count == 0, "resume 71: no ambush spawns");
            s.Bot0.Use(-1, shard);
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 56, Soon), "resume 71: clicking shard advances to step 56");
        }

        return ok;
    }
}
