using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

internal static class ActOneCainParty
{
    public static bool Handoff(Options o)
    {
        using var s = Party(o, 32);
        var failure = ActOneCainRescue.Finish(s);
        return Scenarios.Expect(failure == null, failure ?? "both heroes received the next quest once");
    }

    public static bool Run(Options o)
    {
        var passed = true;
        using (var s = Party(o, 7))
        {
            (string Name, Func<Session, string> Play)[] route =
            {
                ("Leah opens the Old Tristram gate", ActOneStory.TakeWaypointToRuins),
                ("the party follows her", ActOneRescue.ReachGate),
                ("to Adria's hut", ActOneRescue.FindCellar),
                ("with Leah beside them", ActOneRescue.InspectHouse),
                ("and down into the cellar", ActOneRescue.EnterCellar),
                ("Daltyn and the Risen attack", ActOneRescue.InspectCauldron),
                ("they all die", x => ActOne.Fight(x, 45, null, ActorSno._unique_captaindaltyn, ActorSno._zombieskinny_a)),
                ("Leah walks to the book", ActOneRescue.TalkToLeah),
                ("to the Cathedral", ActOneRescue.ReachCathedral),
                ("inside it", ActOneRescue.EnterCathedral),
                ("into Leoric's Passage", ActOneCain.EnterEncounter),
                ("the ledge collapses, Leoric appears", ActOneCainRescue.WatchIntro),
                ("Cain's guard dies", ActOneCainRescue.DefeatSkeleton),
                ("Cain is free", ActOneCainRescue.TalkToCain),
                ("he leads the party out", ActOneCainRescue.FollowCain),
                ("one Leah and one Cain in town", ActOneCainRescue.Finish),
            };
            foreach (var (name, play) in route)
            {
                var clock = Stopwatch.StartNew();
                string failure;
                try { failure = play(s); }
                catch (Exception ex) { failure = ex.ToString(); }
                if (Scenarios.Expect(failure == null, $"{name} ({failure ?? $"{clock.Elapsed.TotalSeconds:0.0} s"})")) continue;
                passed = false;
                break;
            }
        }
        passed &= Interrupt(o, "skipped at the ledge", 8, SkipAsSecondHero);
        passed &= Interrupt(o, "skipped during Leoric's speech", 21, SkipAsSecondHero);
        passed &= Interrupt(o, "left by the whole party", 10, Leave);
        foreach (var step in new[] { 7, 28, 49, 39 })
            passed &= Resume(o, step, "Leah comes along", ActOneStory.LeahCameAlong);
        passed &= Resume(o, 41, "Leah climbs into the cellar first", s => ReachHut(s) ?? ActOneStory.LeahGoesDownFirst(s));
        passed &= Resume(o, 43, "Daltyn attacks, once", s => EnterCellar(s) ?? ActOneStory.LeahIsInTheCellar(s) ??
            ActOneStory.DaltynAndTheRisenAttack(s) ?? LeaveCellar(s) ?? EnterCellar(s) ?? FiveEnemies(s));
        passed &= Resume(o, 45, "Leah is at the book", s => EnterCellar(s) ?? LeahReads(s));
        passed &= Resume(o, 32, "one Leah and one Cain in town", ActOneStory.OneLeahAndOneCain);
        return passed;
    }

    static bool Resume(Options o, int step, string what, Func<Session, string> check)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: ActOneRescue.Quest, step: step, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.MoveTo(s.Bot0.Player.Position);
        s.WaitUntil(() => !s.Game.OnLoadWorldActions.TryGetValue(WorldSno.trout_town, out var actions) || actions.Count == 0, TimeSpan.FromSeconds(3));
        var failure = check(s);
        return Scenarios.Expect(failure == null, $"resumed at 72095/{step}: {what} ({failure ?? "yes"})");
    }

    static string ReachHut(Session s)
    {
        var portal = s.Bot0.Player.World.Portals.FirstOrDefault(p => p.Destination?.WorldSNO == (int)WorldSno.trout_adriascellar);
        if (portal == null) return "Adria's cellar portal is missing";
        lock (s.Game.UpdateLock) s.Bot0.Player.Teleport(portal.Position);
        return null;
    }

    static string EnterCellar(Session s) => Move(s, WorldSno.trout_adriascellar);

    static string LeaveCellar(Session s) => Move(s, WorldSno.trout_town);

    static string Move(Session s, WorldSno sno)
    {
        var world = s.Game.GetWorld(sno);
        lock (s.Game.UpdateLock) s.Bot0.Player.ChangeWorld(world, world.StartingPoints.First());
        if (!s.WaitUntil(() => s.Bot0.InWorld && s.Bot0.Player.World == world, TimeSpan.FromSeconds(5))) return $"did not enter {sno}";
        Thread.Sleep(300);
        s.Bot0.MoveTo(s.Bot0.Player.Position);
        Thread.Sleep(300);
        return null;
    }

    static string FiveEnemies(Session s)
    {
        var enemies = s.Bot0.Player.World.GetActorsBySNO(ActorSno._unique_captaindaltyn, ActorSno._zombieskinny_a).Count(a => !a.Dead);
        return enemies is > 0 and <= 5 ? null : $"{enemies} enemies in the cellar after coming back";
    }

    static string LeahReads(Session s)
    {
        var leahs = s.Bot0.Player.World.GetActorsBySNO(ActorSno._leah_adriacellar, ActorSno._leah).Where(a => a.IsRevealedToPlayer(s.Bot0.Player)).ToList();
        return leahs.Count == 1 && Math.Abs(leahs[0].Position.X - 71.57f) < 0.5f && Math.Abs(leahs[0].Position.Y - 67.17f) < 0.5f ? null
            : $"{leahs.Count} Leahs: {string.Join("; ", leahs.Select(l => l.Position))}";
    }

    static Session Party(Options o, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 2), act: 0, quest: ActOneRescue.Quest, step: step, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return s;
    }

    static bool Interrupt(Options o, string how, int seconds, Func<Session, World, string> interrupt)
    {
        using var s = Party(o, 11);
        var passage = s.Game.GetWorld(WorldSno.trdun_cain_intro);
        var errors = BotLogTarget.WarningCount;
        var since = BotClient.Now;
        lock (s.Game.UpdateLock)
            s.Game.TeleportToBossEncounter(168925);
        if (!Scenarios.Expect(s.WaitUntil(() => s.Bots.All(b => b.Client.Since(since).Any(e =>
                e.Message is CameraCriptedSequenceStartMessage { Activate: true })), TimeSpan.FromSeconds(10)), $"{how}: the scene starts")) return false;
        Thread.Sleep(seconds * 1000);
        var failure = s.Game.CurrentStep != 11 ? $"the quest is at step {s.Game.CurrentStep} during the scene" : interrupt(s, passage);
        var ended = BotClient.Now;
        Thread.Sleep(4000);
        failure ??= s.Game.CurrentQuest != ActOneRescue.Quest || s.Game.CurrentStep != 15 ? $"the quest is at {s.Game.CurrentQuest}/{s.Game.CurrentStep}" : null;
        failure ??= passage.GetActorsBySNO(ActorSno._skeleton_cain, ActorSno._skeletonking_ghost).Any(a => !a.Dead) ? "the cast is still there" : null;
        foreach (var bot in s.Bots)
        {
            if (failure != null) break;
            var stops = bot.Client.Since(since).Count(e => e.Message.Id == (int)Opcodes.CameraSriptedSequenceStopMessage);
            if (stops != 1) failure = $"{bot.Name} got {stops} camera stops";
            else if (bot.Client.Since(ended).Any(e => e.Message is PlayConvLineMessage line && line.PlayLineParams.SNOConversation is 80920 or 17692))
                failure = $"{bot.Name} still hears the scene";
        }
        return Scenarios.Expect(failure == null, $"{how}: the scene ends once, and the quest goes on ({failure ?? $"{BotLogTarget.WarningCount - errors} warnings"})");
    }

    static string SkipAsSecondHero(Session s, World passage)
    {
        s.Bots[1].Client.Send(new DeActivateCameraCutsceneMode { Id = (int)Opcodes.DeactivateCameraCutsceneMessage });
        if (!s.WaitUntil(() => s.Game.CurrentStep == 15, TimeSpan.FromSeconds(2))) return "skipping did not end the scene";
        foreach (var bot in s.Bots)
            if (ActOneStory.OneCain(s, bot) is { } cains) return $"{bot.Name} {cains}";
        var guards = passage.GetActorsBySNO(ActorSno._skeleton_a_cain).Count(a => !a.Dead);
        return guards == 4 ? null : $"{guards} skeletons guard Cain";
    }

    static string Leave(Session s, World passage)
    {
        var town = s.Game.GetWorld(WorldSno.trout_town);
        lock (s.Game.UpdateLock)
            foreach (var bot in s.Bots)
                bot.Player.ChangeWorld(town, town.GetStartingPointById(24) ?? town.StartingPoints.First());
        return s.WaitUntil(() => s.Game.CurrentStep == 15, TimeSpan.FromSeconds(2)) ? null : "the scene went on without the party";
    }
}
