using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

internal static class SpeakerResolutionChecks
{
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o)
    {
        var checks = new Func<Options, bool>[]
        {
            CainHouseMaghda,
            FallbackStandInIsInert,
            AnalogousStoryAliases
        };
        var ok = true;
        foreach (var check in checks)
        {
            Console.WriteLine($"-- {check.Method.Name}");
            ok &= check(o);
        }
        return ok;
    }

    static bool CainHouseMaghda(Options o)
    {
        using var s = Start(o, act: 0, quest: 73236, step: 69, level: 20);
        var house = s.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event);
        var spawn = house.GetStartingPointById(172)?.Position
            ?? house.GetActorBySNO(ActorSno._cainritual)?.Position
            ?? new Vector3D(82.8f, 142.2f, 0.1f);
        Go(s, house, spawn);

        var player = s.Bot0.Player;
        var ok = true;
        var sceneMaghda = house.GetActorsBySNO(ActorSno._maghda_nolaugh)
            .FirstOrDefault(a => a.Visible && !a.Hidden && a.IsRevealedToPlayer(player));
        ok &= Expect(sceneMaghda != null, "73236/69: _maghda_nolaugh is present and revealed in Cain's House");
        if (sceneMaghda == null) return false;

        var sequence = new[]
        {
            143386, 165125, 190199, 190201, 165428, 129640, 178394, 165161, 165170, 120382, 121703, 187161
        };

        foreach (var conv in sequence)
        {
            var heard = s.WaitUntil(() => player.Conversations.IsOpen(conv) && LastLine(s, conv) != null, Soon);
            ok &= Expect(heard, $"73236/69: conversation {conv} started");
            if (!heard) return false;

            if (conv == 165125)
            {
                // Advance from line 0 (Cain) to line 1 (Maghda_NoLaugh) before closing.
                AdvanceLine(s, conv);
                var line1 = s.WaitUntil(() => s.Bot0.Client.Inbox.OfType<PlayConvLineMessage>()
                    .Any(m => m.PlayLineParams.SNOConversation == conv && m.PlayLineParams.LineID == 1), Soon);
                ok &= Expect(line1, "73236/69: 165125 plays line 1 on _maghda_nolaugh");
            }

            if (conv is 143386 or 129640 or 178394)
            {
                var line = LastLine(s, conv);
                var bosses = house.Actors.Values.Where(a => a.SNO == ActorSno._maghda || a is Boss && !a.Dead).ToList();
                var sceneCount = house.Actors.Values.Count(a => a.SNO == ActorSno._maghda_nolaugh);
                ok &= Expect(line != null && line.ActorID == sceneMaghda.DynamicID(player) &&
                    (ActorSno)line.PlayLineParams.SNOSpeakerActor == ActorSno._maghda_nolaugh,
                    $"73236/69: conv {conv} uses existing _maghda_nolaugh (got actor={line?.ActorID}, sno={(ActorSno?)line?.PlayLineParams.SNOSpeakerActor})");
                ok &= Expect(bosses.Count == 0,
                    $"73236/69: conv {conv} spawns no live _maghda boss (found {string.Join(", ", bosses.Select(b => $"{b.GetType().Name}:{b.SNO}@z={b.Position.Z:F1}"))})");
                ok &= Expect(sceneCount == 1,
                    $"73236/69: conv {conv} keeps a single _maghda_nolaugh (got {sceneCount})");
            }

            Stop(s, conv);
        }

        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == 72546 && s.Game.CurrentStep == -1, Soon),
            $"73236/69: cutscene advances to 72546/-1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Expect(!sceneMaghda.Visible || !sceneMaghda.IsRevealedToPlayer(player),
            "72546/-1: _maghda_nolaugh is hidden once QuestRange 129775 ends");

        // 138268 (Leah_AfterDeath_Exit) uses an inert stand-in and finishes cleanly without leaking actors.
        var exitHeard = s.WaitUntil(() => player.Conversations.IsOpen(138268) && LastLine(s, 138268) != null, Soon);
        ok &= Expect(exitHeard, "72546/-1: 138268 plays");
        if (exitHeard)
        {
            var exitSpeakers = house.Actors.Values.Where(a => a.SNO == ActorSno._leah_afterevent31_exit).ToList();
            ok &= Expect(exitSpeakers.All(a => a is not Monster && a is not InteractiveNPC),
                $"72546/-1: 138268 stand-in is inert (types={string.Join(", ", exitSpeakers.Select(a => a.GetType().Name))})");
            Stop(s, 138268);
        }
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == 72546 && s.Game.CurrentStep == 1, Soon),
            $"72546/-1: 138268 advances to 72546/1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Expect(!house.Actors.Values.Any(a => a.SNO == ActorSno._leah_afterevent31_exit),
            "72546/1: 138268 stand-in is destroyed after conversation ends");

        // Replaying 165125 after QuestRange 129775 ends must not spawn a stand-in _maghda_nolaugh or leak line 1.
        var mark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock) player.Conversations.StartConversation(165125);
        var cainLine = s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == 165125 && m.PlayLineParams.LineID == 0), Soon);
        ok &= Expect(cainLine, "72546/1: 165125 starts on Cain");
        AdvanceLine(s, 165125);
        ok &= Expect(s.WaitUntil(() => !player.Conversations.IsOpen(165125), Soon),
            "72546/1: 165125 ends cleanly when Maghda is out of QuestRange");
        var leakedMaghdaLine = s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == 165125 &&
                (m.PlayLineParams.LineID == 1 || (ActorSno)m.PlayLineParams.SNOSpeakerActor == ActorSno._maghda_nolaugh));
        var extraMaghda = house.Actors.Values.Count(a => a.SNO == ActorSno._maghda_nolaugh);
        ok &= Expect(!leakedMaghdaLine && extraMaghda == 1,
            $"72546/1: no leaked Maghda voice line or stand-in after cutscene (leaked={leakedMaghdaLine}, count={extraMaghda})");
        return ok;
    }

    static bool FallbackStandInIsInert(Options o)
    {
        using var s = Start(o, act: 0, quest: 87700, step: 42, level: 20);
        var player = s.Bot0.Player;
        var town = player.World;
        var ok = true;

        var cases = new[]
        {
            (Conv: 129640, Sno: ActorSno._maghda, Label: "Boss _maghda"),
            (Conv: 217187, Sno: ActorSno._diablo_vo, Label: "Demon VO _diablo_vo"),
            (Conv: 103239, Sno: ActorSno._voiceover_jailwarden, Label: "Monster VO _voiceover_jailwarden")
        };

        foreach (var (conv, sno, label) in cases)
        {
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock) player.Conversations.StartConversation(conv);
            var heard = s.WaitUntil(() => player.Conversations.IsOpen(conv) &&
                s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                    .Any(m => m.PlayLineParams.SNOConversation == conv), Soon);
            ok &= Expect(heard, $"{label}: conv {conv} played via fallback stand-in");
            if (!heard) continue;

            var matches = town.Actors.Values.Where(a => a.SNO == sno).ToList();
            ok &= Expect(matches.Count == 1, $"{label}: exactly one stand-in spawned (got {matches.Count})");
            if (matches.Count == 1)
            {
                var standIn = matches[0];
                ok &= Expect(standIn is not Boss && standIn is not Monster && standIn is not InteractiveNPC,
                    $"{label}: stand-in is not Boss/Monster/InteractiveNPC (got {standIn.GetType().Name})");
                ok &= Expect((standIn as Living)?.Brain == null &&
                    standIn.Attributes[GameAttributes.TeamID] == 2 &&
                    standIn.Attributes[GameAttributes.Invulnerable] &&
                    standIn.Attributes[GameAttributes.Untargetable] &&
                    !standIn.Attributes[GameAttributes.using_Bossbar] &&
                    !standIn.Attributes[GameAttributes.InBossEncounter],
                    $"{label}: stand-in is inert (brain={(standIn as Living)?.Brain?.GetType().Name ?? "null"}, team={standIn.Attributes[GameAttributes.TeamID]}, invuln={standIn.Attributes[GameAttributes.Invulnerable]}, untargetable={standIn.Attributes[GameAttributes.Untargetable]}, bossbar={standIn.Attributes[GameAttributes.using_Bossbar]})");
                ok &= Expect(town.GetActorBySNO(sno) == null && town.GetActorsBySNO(sno).Count == 0,
                    $"{label}: stand-in is excluded from World.GetActorBySNO/GetActorsBySNO");
            }

            Stop(s, conv);
            ok &= Expect(s.WaitUntil(() => !town.Actors.Values.Any(a => a.SNO == sno), Soon),
                $"{label}: stand-in destroyed when conv {conv} ends");
        }

        // Chained HadConversation trigger must destroy the first conversation's stand-in before starting the next.
        var chainMark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            s.Game.QuestProgress.QuestTriggers[129640] = new QuestRegistry.QuestTrigger
            {
                TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.HadConversation,
                Count = 1,
                Counter = 0,
                QuestEvent = new LaunchConversation(178394)
            };
            player.Conversations.StartConversation(129640);
        }

        var firstHeard = s.WaitUntil(() => player.Conversations.IsOpen(129640) &&
            s.Bot0.Client.MessagesAfter(chainMark).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == 129640), Soon);
        ok &= Expect(firstHeard, "chained stand-in: first conv 129640 started");
        if (firstHeard)
        {
            var id1 = s.Bot0.Client.MessagesAfter(chainMark).OfType<PlayConvLineMessage>()
                .Last(m => m.PlayLineParams.SNOConversation == 129640).ActorID;
            var actor1 = town.Actors.Values.FirstOrDefault(a => a.SNO == ActorSno._maghda &&
                a.TryGetDynamicID(player, out var dyn) && dyn == id1);
            var gid1 = actor1?.GlobalID ?? 0;
            Stop(s, 129640);
            var secondHeard = s.WaitUntil(() => player.Conversations.IsOpen(178394) &&
                s.Bot0.Client.MessagesAfter(chainMark).OfType<PlayConvLineMessage>()
                    .Any(m => m.PlayLineParams.SNOConversation == 178394), Soon);
            ok &= Expect(secondHeard, "chained stand-in: second conv 178394 started");
            if (secondHeard)
            {
                var id2 = s.Bot0.Client.MessagesAfter(chainMark).OfType<PlayConvLineMessage>()
                    .Last(m => m.PlayLineParams.SNOConversation == 178394).ActorID;
                var live2 = town.Actors.Values.FirstOrDefault(a => a.SNO == ActorSno._maghda &&
                    a.TryGetDynamicID(player, out var dyn) && dyn == id2);
                ok &= Expect(gid1 != 0 && live2 != null && live2.GlobalID != gid1,
                    $"chained stand-in: second conv owns a fresh live stand-in instead of reusing the destroyed first one (gid1={gid1}, gid2={live2?.GlobalID ?? 0}, live2={live2 != null})");
                Stop(s, 178394);
            }
            ok &= Expect(s.WaitUntil(() => !town.Actors.Values.Any(a => a.SNO == ActorSno._maghda), Soon),
                "chained stand-in: no stand-ins remain after chained conversation ends");
        }

        lock (s.Game.UpdateLock) s.Game.QuestProgress.QuestTriggers.Remove(129640);
        return ok;
    }

    static bool AnalogousStoryAliases(Options o)
    {
        var ok = true;

        // Act I 72801/11: Cells of the Condemned has _stranger_ritual while 97231 names _stranger.
        using (var s = Start(o, act: 0, quest: 72801, step: 11, level: 25))
        {
            var world = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var stranger = world.GetActorsBySNO(ActorSno._stranger_ritual).FirstOrDefault(a => a.Visible && !a.Hidden);
            ok &= Expect(stranger != null, "72801/11: _stranger_ritual is in Cells of the Condemned");
            if (stranger != null)
            {
                Go(s, world, stranger.Position);
                var player = s.Bot0.Player;
                ok &= Expect(s.WaitUntil(() => stranger.IsRevealedToPlayer(player), Soon),
                    "72801/11: _stranger_ritual is revealed");
                var mark = s.Bot0.Client.MarkInbox();
                lock (s.Game.UpdateLock) player.Conversations.StartConversation(97231);
                var heard = s.WaitUntil(() => player.Conversations.IsOpen(97231) &&
                    s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                        .Any(m => m.PlayLineParams.SNOConversation == 97231), Soon);
                var line = s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                    .LastOrDefault(m => m.PlayLineParams.SNOConversation == 97231);
                var stray = world.Actors.Values.Count(a => a.SNO == ActorSno._stranger);
                ok &= Expect(heard && line != null && line.ActorID == stranger.DynamicID(player) &&
                    (ActorSno)line.PlayLineParams.SNOSpeakerActor == ActorSno._stranger_ritual && stray == 0,
                    $"72801/11: 97231 uses _stranger_ritual with no _stranger stand-in (sno={(ActorSno?)line?.PlayLineParams.SNOSpeakerActor}, stray={stray})");
                Stop(s, 97231);
            }
        }

        // Act V 273790/11: Pandemonium Overlook has _x1_imperius while 361275 names _x1_heaven_imperiusvo.
        using (var s = Start(o, act: 400, quest: 273790, step: 11, level: 65))
        {
            var world = s.Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook);
            var imperius = world.GetActorsBySNO(ActorSno._x1_imperius).FirstOrDefault(a => a.Visible && !a.Hidden);
            ok &= Expect(imperius != null, "273790/11: _x1_imperius is at the overlook");
            if (imperius != null)
            {
                Go(s, world, imperius.Position);
                var player = s.Bot0.Player;
                ok &= Expect(s.WaitUntil(() => imperius.IsRevealedToPlayer(player), Soon),
                    "273790/11: _x1_imperius is revealed");
                var mark = s.Bot0.Client.MarkInbox();
                lock (s.Game.UpdateLock) player.Conversations.StartConversation(361275);
                var heard = s.WaitUntil(() => player.Conversations.IsOpen(361275) &&
                    s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                        .Any(m => m.PlayLineParams.SNOConversation == 361275), Soon);
                var line = s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                    .LastOrDefault(m => m.PlayLineParams.SNOConversation == 361275);
                var stray = world.Actors.Values.Count(a => a.SNO == ActorSno._x1_heaven_imperiusvo);
                ok &= Expect(heard && line != null && line.ActorID == imperius.DynamicID(player) &&
                    (ActorSno)line.PlayLineParams.SNOSpeakerActor == ActorSno._x1_imperius && stray == 0,
                    $"273790/11: 361275 uses _x1_imperius with no _x1_heaven_imperiusvo stand-in (sno={(ActorSno?)line?.PlayLineParams.SNOSpeakerActor}, stray={stray})");
                Stop(s, 361275);
            }
        }

        return ok;
    }

    static Session Start(Options o, int act, int quest, int step, int level)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"spk{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: level);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    static void Go(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock) player.ArriveAt(world, at);
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => s.Bot0.InWorld && player.World == world, TimeSpan.FromSeconds(20));
    }

    static PlayConvLineMessage LastLine(Session s, int conversation) =>
        s.Bot0.Client.Inbox.OfType<PlayConvLineMessage>()
            .LastOrDefault(m => m.PlayLineParams.SNOConversation == conversation);

    static void AdvanceLine(Session s, int conversation)
    {
        s.Bot0.Client.Send(new AdvanceConvMessage
        {
            Id = (int)Opcodes.AdvanceConvMessage,
            SNOConversation = conversation
        });
    }

    static void Stop(Session s, int conversation)
    {
        lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.Stop(conversation);
    }
}
