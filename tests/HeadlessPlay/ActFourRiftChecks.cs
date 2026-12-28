using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

/// <summary>Act IV against retail: both Hell Rifts, the lines of its encounters and the way to Act V.</summary>
internal static class ActFourRiftChecks
{
    const WorldSno FirstGarden = WorldSno.a4dun_garden_of_hope_01, SecondGarden = WorldSno.a4dun_garden_of_hope_random;
    const WorldSno FirstRift = WorldSno.a4dun_hell_portal_01, SecondRift = WorldSno.a4dun_hell_portal_02;
    const WorldSno Vestibule = WorldSno.a4dun_heaven_1000_monsters_fight, Colonnade = WorldSno.a4dun_garden3_spireentrance;
    const WorldSno Span = WorldSno.a4dun_spire_exterior, Arch = WorldSno.a4dun_diablo_arena_phase3, Keep = WorldSno.a4dun_heaven_hub_keep;
    const ActorSno Growth = ActorSno._a4dun_garden_corruption_hellrift_monster, RiftPortal = ActorSno._a4_heaven_gardens_hellportal;

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(5), Line = TimeSpan.FromSeconds(20);

    // Every part runs, so that a failure reports all that is missing.
    public static bool Run(Options o) => Rifts(o) & KeepFallback(o) & Encounters(o) & NextAct(o) & Adventure(o);

    static bool Rifts(Options o)
    {
        using var s = Start(o, 113910, 42);
        Go(s, FirstGarden);
        var ok = Reveal(s, FirstGarden, 42, 44, FirstRift, 217226);
        ok &= Close(s, FirstRift, 44, 62, 219660, 217230);
        Go(s, FirstGarden);
        Enter(s, 109514);
        ok &= At(s, 50, "Auriel's portal leads out of the first rift");
        ok &= Says(s, 217230, ActorSno._diablo_vo, "Diablo answers in the Gardens");

        At(s, 52, null);
        Go(s, FirstGarden);
        var first = s.Bot0.Player.World.GetActorBySNO(RiftPortal);
        ok &= Expect(first != null, "the first rift is still open at 113910/52");
        if (first != null) Go(s, FirstGarden, first.Position);
        ok &= Expect(s.Game.CurrentStep == 52, $"standing at the first rift does not end 113910/52 (now {Step(s)})");
        ok &= Expect(!PointsAtFirstRift(s), $"113910/52 does not point at the first rift from {FirstGarden}");
        Go(s, FirstRift);
        Enter(s, 109526);
        ok &= Expect(s.Game.CurrentStep == 52, $"entering the first rift again does not end 113910/52 (now {Step(s)})");
        ok &= Expect(!PointsAtFirstRift(s), $"113910/52 does not point at the first rift from {FirstRift}");
        At(s, 52, null);
        Go(s, SecondGarden);
        ok &= Reveal(s, SecondGarden, 52, 48, SecondRift, 217228);
        ok &= Close(s, SecondRift, 48, 60, 219663, 217232);
        Go(s, SecondGarden);
        Enter(s, 109516);
        // The guard of the next portal can stand at the arrival, which ends 113910/56 at once.
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep is 56 or 54, Soon), $"Auriel's portal leads out of the second rift (now {Step(s)})");
        return ok & Says(s, 217232, ActorSno._diablo_vo, "Diablo answers in the Gardens");
    }

    // The growth stands on ground no hero can reach: the kill is what counts, and the rift has to open where one can go.
    static bool Reveal(Session s, WorldSno garden, int from, int to, WorldSno rift, int taunt)
    {
        var player = s.Bot0.Player;
        var world = player.World;
        var growth = (Monster)world.GetActorsBySNO(Growth).FirstOrDefault(a => !world.CheckLocationForFlag(a.Position, Walk)) ??
            (Monster)world.GetActorBySNO(Growth);
        if (!Expect(world.SNO == garden && growth != null, $"{garden} has a Corrupt Growth that hides the rift")) return false;
        if (s.Game.CurrentStep != from) lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(113910, from);
        lock (s.Game.UpdateLock) Kill(s, growth);
        var ok = Expect(MovementHelpers.GetDistance(player.Position, growth.Position) > 20f, "the hero is out of the growth's reach");
        ok &= At(s, to, $"the growth's death reveals the rift and ends 113910/{from}");
        var portal = world.GetActorBySNO(RiftPortal) as Portal;
        ok &= Expect(portal?.Destination?.WorldSNO == (int)rift && portal.Visible, $"the rift in {garden} leads to {rift}");
        ok &= Expect(portal != null && world.CheckLocationForFlag(portal.Position, Walk),
            $"the rift of a growth at {growth.Position} opens on ground a hero can stand on ({portal?.Position})");
        ok &= Says(s, taunt, ActorSno._diablo_vo, "Diablo taunts at the rift");
        if (s.Game.CurrentStep != to) lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(113910, to);
        return ok;
    }

    static bool Close(Session s, WorldSno rift, int from, int to, int auriel, int diablo)
    {
        Go(s, rift);
        var player = s.Bot0.Player;
        var world = player.World;
        var pillar = (Monster)world.GetActorBySNO(ActorSno._a4dun_garden_hellportal_pillar);
        if (!Expect(pillar != null, $"{rift} has its Oculus")) return false;
        Go(s, rift, pillar.Position);
        bool Shown(ActorSno sno) => world.GetActorsBySNO(sno).Any(a => a.Visible && !a.Hidden && a.IsRevealedToPlayer(player));
        var ok = Expect(!Shown(ActorSno._hope) && !Shown(ActorSno._g_portal_heaventeal), $"{rift}: Auriel and her portal wait for the Oculus");
        var mark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock) Kill(s, pillar);
        ok &= At(s, to, $"the Oculus ends 113910/{from}");
        ok &= Says(s, auriel, ActorSno._hope, "Auriel closes the rift", mark, inPerson: true);
        ok &= Expect(player.Conversations.Plays(diablo) == 0, $"Diablo waits for her ({diablo})");
        ok &= Expect(s.WaitUntil(() => Shown(ActorSno._g_portal_heaventeal), Line) && !player.Conversations.IsOpen(auriel),
            $"{rift}: her portal opens when she is done");
        return ok & Expect(player.Conversations.Plays(auriel) == 1, $"she says {auriel} once");
    }

    static bool KeepFallback(Options o)
    {
        using var s = Start(o, 113910, 62);
        Go(s, Keep);
        Enter(s, 197101);
        var ok = At(s, 50, "leaving the first rift for Bastion's Keep ends 113910/62");
        Go(s, FirstGarden);
        ok &= Says(s, 217230, ActorSno._diablo_vo, "Diablo answers on the way back through the Gardens");
        Go(s, Keep);
        Enter(s, 197101);
        ok &= Expect(s.Game.CurrentStep == 50, $"the Keep again changes nothing (now {Step(s)})");
        At(s, 60, null);
        Go(s, Keep);
        Enter(s, 197101);
        ok &= At(s, 56, "leaving the second rift for Bastion's Keep ends 113910/60");
        Enter(s, 197101);
        return ok & Expect(s.Game.CurrentStep == 56, $"the Keep again changes nothing (now {Step(s)})");
    }

    static bool Encounters(Options o)
    {
        using var s = Start(o, 112498, 17);
        var player = s.Bot0.Player;
        var lines = player.Conversations;
        Go(s, Vestibule);
        At(s, 15, null);
        var ok = Says(s, 217187, ActorSno._diablo_vo, "112498/15: Diablo sends Iskatu");
        ok &= Expect(player.World.GetActorsBySNO(ActorSno._shadowvermin_a).Count == 0, "the fight waits for his order");
        ok &= Expect(s.WaitUntil(() => player.World.GetActorsBySNO(ActorSno._shadowvermin_a).Count > 0, Line) && !lines.IsOpen(217187),
            "the fight begins after it");

        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(114795, 14);
        Go(s, Colonnade, new Vector3D(450f, 460f, 0.2f));
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 16, TimeSpan.FromSeconds(45)), $"114795: the scene with Imperius ends (now {Step(s)})");
        ok &= Says(s, 196583, ActorSno._hope, "114795/16: Auriel reassures the hero", inPerson: true);
        ok &= Expect(s.WaitUntil(() => Lines(s, null).Any(m => m.PlayLineParams.SNOConversation == 196583 &&
                m.PlayLineParams.SNOSpeakerActor == (int)ActorSno._tyrael_heaven_spire && InPerson(player.World, ActorSno._tyrael_heaven_spire, player)), Line),
            "114795/16: Tyrael answers her, in sight");
        ok &= Expect(s.WaitUntil(() => !lines.IsOpen(196583), Line) && lines.Plays(196583) == 1, "they talk once");

        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(114901, 26);
        Go(s, Span);
        ok &= Expect(lines.Plays(149890) == 0, "114901/26: Izual says nothing across the span");
        var izual = (Monster)player.World.GetActorBySNO(ActorSno._bigred_izual);
        if (!Expect(izual != null, "Izual waits on the Great Span")) return false;
        Go(s, Span, new Vector3D(izual.Position.X + 30f, izual.Position.Y, izual.Position.Z));
        ok &= Says(s, 149890, ActorSno._bigred_izual, "114901/26: Izual greets Tyrael", inPerson: true);
        lock (s.Game.UpdateLock) Kill(s, izual);
        ok &= At(s, 7, "Izual's death ends 114901/26");
        ok &= Expect(!lines.IsOpen(149890), "his line ends with him");
        return ok & Says(s, 217239, ActorSno._diablo_vo, "114901/7: Diablo shows the ruin of Heaven");
    }

    static bool NextAct(Options o)
    {
        var ok = true;
        using (var s = Start(o, 114901, 3))
        {
            Go(s, Arch);
            At(s, 17, null);
            Travel(s, 199726);
            ok &= Expect(s.Game.CurrentAct == 300, "the way to Act V is shut until Auriel has spoken");
            foreach (var other in new[] { 177564, 177669 }) Travel(s, other);
            ok &= Expect(s.Game.CurrentAct == 300, $"other acts' farewells lead nowhere (act {s.Game.CurrentAct})");
            Hear(s, 199726);
            ok &= At(s, 5, "her farewell ends the act");
            ok &= Expect(s.Game.CurrentAct == 300, "the client asks before it leaves");
            // The hero said no, and talks to her again.
            var plays = s.Bot0.Player.Conversations.Plays(199726);
            var hope = s.Bot0.Player.World.GetActorBySNO(ActorSno._hope, true);
            if (hope != null)
            {
                Go(s, Arch, hope.Position);
                s.Bot0.Use(-1, hope);
            }
            ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(199726) > plays, Soon), "after a refusal she can be asked again");
            Hear(s, 199726);
            var mark = s.Bot0.Client.MarkInbox();
            Travel(s, 199726);
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentAct == 400 && s.Game.CurrentQuest == 251355, Soon) &&
                s.Bot0.Client.MessagesAfter(mark).Any(m => m is ActTransitionMessage { Act: 400 }), $"Ok in the client's question leads to Act V (act {s.Game.CurrentAct}, {Step(s)})");
            s.Bot0.CompleteLoad();
            ok &= Expect(s.WaitUntil(() => s.Bot0.Player.World?.SNO == WorldSno.x1_westmarch_overlook_d, Line), "the hero lands above Westmarch");
            Travel(s, 199726);
            ok &= Expect(s.Game.CurrentAct == 400 && s.Game.CurrentQuest == 251355, "a second Ok does nothing");
        }
        foreach (var (act, quest, step, line, next, first) in new[] { (0, 136656, 8, 177564, 100, 80322), (100, 57339, 14, 177669, 200, 93595) })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"act{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            Travel(s, line);
            ok &= Expect(s.Game.CurrentAct == act, $"act {act}: {line} unheard leads nowhere");
            Hear(s, line);
            Travel(s, line);
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentAct == next && s.Game.CurrentQuest == first, Soon), $"act {act}: {line} leads to act {next} once ({Step(s)})");
            Travel(s, 300);
            ok &= Expect(s.Game.CurrentAct == next, $"a bare act number leads nowhere (act {s.Game.CurrentAct})");
        }
        return ok;
    }

    static bool Adventure(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"adv{Guid.NewGuid():N}"), act: 3000, mode: Game.Mode.Bounties, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        var player = s.Bot0.Player;
        var before = (s.Game.CurrentQuest, s.Game.CurrentStep);
        var ok = true;
        foreach (var (sno, victim) in new[] { (FirstGarden, Growth), (FirstRift, ActorSno._a4dun_garden_hellportal_pillar), (Span, ActorSno._bigred_izual), (Vestibule, ActorSno.__NONE), (Colonnade, ActorSno.__NONE) })
        {
            Go(s, sno);
            if (victim == ActorSno.__NONE) continue;
            lock (s.Game.UpdateLock) Kill(s, (Monster)(player.World.GetActorBySNO(victim) ?? player.World.SpawnMonster(victim, player.Position)));
            if (sno == FirstGarden) ok &= Expect(player.World.GetActorBySNO(RiftPortal) != null, "Adventure Mode still opens the rift");
        }
        s.WaitUntil(() => false, TimeSpan.FromSeconds(2));
        var story = new[] { 217226, 217228, 217230, 217232, 219660, 219663, 217187, 196583, 149890, 217239 };
        ok &= Expect(story.All(c => player.Conversations.Plays(c) == 0), $"Adventure Mode has none of the story's lines ({string.Join(",", story.Where(c => player.Conversations.Plays(c) > 0))})");
        Travel(s, 199726);
        return ok & Expect(before == (s.Game.CurrentQuest, s.Game.CurrentStep) && s.Game.CurrentAct == 3000, "Adventure Mode keeps its act and quest");
    }

    const DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags Walk = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk;

    static Session Start(Options o, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"af{Guid.NewGuid():N}"), act: 300, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    static string Step(Session s) => $"{s.Game.CurrentQuest}/{s.Game.CurrentStep}";

    // Without a claim it only brings the quest there, so that one failure leaves the later checks their own.
    static bool At(Session s, int step, string claim)
    {
        var reached = claim != null && s.WaitUntil(() => s.Game.CurrentStep == step, Soon);
        var now = Step(s);
        if (!reached && s.Game.CurrentStep != step) lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(s.Game.CurrentQuest, step);
        return claim == null || Expect(reached, $"{claim} (now {now})");
    }

    static void Go(Session s, WorldSno sno, Vector3D at = null)
    {
        var world = s.Game.GetWorld(sno);
        var player = s.Bot0.Player;
        at ??= world.StartingPoints.First().Position;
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

    // What a portal does after it moved the hero.
    static void Enter(Session s, int area)
    {
        lock (s.Game.UpdateLock)
            if (s.Game.QuestProgress.QuestTriggers.TryGetValue(area, out var trigger)) trigger.QuestEvent.Execute(s.Bot0.Player.World);
    }

    static void Kill(Session s, Monster target) =>
        new DeathPayload(new PowerContext { User = s.Bot0.Player, World = target.World }, DamageType.Physical, target).Apply();

    static void Travel(Session s, int sno)
    {
        s.Bot0.Client.Send(new SNODataMessage(Opcodes.ActTransitionRequestMessagge) { Field0 = sno });
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(500));
    }

    static void Hear(Session s, int line)
    {
        lock (s.Game.UpdateLock)
        {
            if (!s.Bot0.Player.Conversations.IsOpen(line)) s.Bot0.Player.Conversations.StartConversation(line);
            s.Bot0.Player.Conversations.Stop(line);
        }
        s.WaitUntil(() => !s.Bot0.Player.Conversations.IsOpen(line), Soon);
    }

    static bool PointsAtFirstRift(Session s)
    {
        var rift = s.Game.GetWorld(FirstRift);
        lock (s.Game.UpdateLock)
            return s.Game.QuestManager.QuestMarkerTargets(s.Bot0.Player.World)
                .Any(a => a.World == rift || a is Portal p && p.Destination?.WorldSNO == (int)FirstRift);
    }

    static IEnumerable<PlayConvLineMessage> Lines(Session s, GameMessage mark) => s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>();

    static bool InPerson(World world, ActorSno who, DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player) =>
        world.GetActorsBySNO(who).Any(a => a.Visible && !a.Hidden && a.IsRevealedToPlayer(player) &&
            Math.Abs(a.Position.Z - player.Position.Z) < 40f && MovementHelpers.GetDistance(a.Position, player.Position) < 120f);

    static bool Says(Session s, int conversation, ActorSno who, string claim, GameMessage mark = null, bool inPerson = false)
    {
        var player = s.Bot0.Player;
        var heard = s.WaitUntil(() => Lines(s, mark).Any(m => m.PlayLineParams.SNOConversation == conversation &&
            m.PlayLineParams.SNOSpeakerActor == (int)who && m.ActorID is not (0 or uint.MaxValue)), Soon);
        var plays = player.Conversations.Plays(conversation);
        return Expect(heard && plays == 1 && (!inPerson || InPerson(player.World, who, player)), $"{claim}: {conversation} by {who}, once{(inPerson ? " and in sight" : "")} ({plays} plays)");
    }
}
