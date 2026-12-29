using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// D8: at the Old Mill (72738/88-94), the Scoundrel walks to the closed gate while explaining Sasha (step 88),
// then runs up the hill ahead of the hero to Scoundrel_AmbPoint when the gate opens (step 90) and stands facing
// the brigands during their exchange rather than staying frozen at (1533, 875) until combat begins at step 92.
internal static class OldMillScoundrelChecks
{
    const int BrokenBlade = 72738;
    const int OldMillScene = 78212;
    const int ConvStartup = 111893, ConvGate = 167656, ConvConfrontation = 167677, ConvFinish = 111899;

    static readonly Vector3D ScoundrelAtGate = new(90.55f, 132.27f, 39.03f);
    static readonly Vector3D ScoundrelInCamp = new(54.83f, 115.95f, 40.1f);
    static readonly Vector3D EntranceGate = new(86.53f, 137.37f, 40f);
    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        WalkingHeroLeadsToGateAndCamp(o) &
        HeroJumpsAheadAndSecondPlayer(o) &
        SkippedLineLetsHimFinishHisStretch(o) &
        ResumeAtSteps88To94(o);

    static Vector3D MillOrigin(World town) => town.Scenes.Values.First(s => s.SceneSNO.Id == OldMillScene).Position;

    static Actor Scoundrel(World town) => town.GetActorBySNO(ActorSno._scoundrelnpc, true);

    static Door EntranceDoor(World town)
    {
        var at = MillOrigin(town) + EntranceGate;
        return town.GetAllDoors(ActorSno._trout_tristramfield_field_gate)
            .FirstOrDefault(d => d.Visible && MovementHelpers.GetDistance(d.Position, at) < 8f);
    }

    static bool VisibleCopies(World town) =>
        town.GetActorsBySNO(ActorSno._scoundrelnpc).Count(a => a.Visible && !a.Hidden) == 1;

    static List<ACDTranslateNormalMessage> MovesAfter(Bot bot, Actor actor, GameMessage mark) =>
        actor.TryGetDynamicID(bot.Player, out var id)
            ? bot.Client.MessagesAfter(mark).OfType<ACDTranslateNormalMessage>().Where(m => m.ActorId == id).ToList()
            : new List<ACDTranslateNormalMessage>();

    static float? LastClientFacing(Bot bot, Actor actor, GameMessage mark)
    {
        if (!actor.TryGetDynamicID(bot.Player, out var id)) return null;
        float? angle = null;
        foreach (var msg in bot.Client.MessagesAfter(mark))
        {
            if (msg is ACDTranslateNormalMessage move && move.ActorId == id) angle = move.Angle;
            else if (msg is ACDTranslateFacingMessage face && face.ActorId == (int)id) angle = face.Angle;
        }
        return angle;
    }

    static float AngleDiff(float a, float b)
    {
        var d = MathF.Abs((a - b) % (2f * MathF.PI));
        if (d > MathF.PI) d = 2f * MathF.PI - d;
        return d;
    }

    static bool Heard(Session s, int conv) =>
        s.Bot0.Client.Inbox.OfType<PlayConvLineMessage>().Any(m => m.PlayLineParams.SNOConversation == conv);

    static void WalkHero(Session s, World town, Vector3D to)
    {
        var player = s.Bot0.Player;
        var path = MovementHelpers.WalkablePath(town, player.Position, MovementHelpers.OnGround(town, to));
        foreach (var corner in path)
        {
            var start = new Vector3D(player.Position);
            var dist = MovementHelpers.GetDistance(start, corner);
            var steps = Math.Max(1, (int)Math.Ceiling(dist / 10f));
            for (var i = 1; i <= steps; i++)
            {
                var t = (float)i / steps;
                var hop = MovementHelpers.OnGround(town, new Vector3D(
                    start.X + (corner.X - start.X) * t,
                    start.Y + (corner.Y - start.Y) * t,
                    start.Z + (corner.Z - start.Z) * t));
                s.Bot0.MoveTo(hop);
                s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, hop) < 3f, TimeSpan.FromSeconds(2));
            }
        }
    }

    static bool CheckWalkMessages(World town, Vector3D from, Vector3D expectedDest, List<ACDTranslateNormalMessage> moves, string label)
    {
        var ok = Expect(moves.Count > 0, $"{label}: client received ACDTranslateNormalMessage moves ({moves.Count})");
        if (moves.Count == 0) return false;
        var prev = from;
        var maxSeg = 0f;
        var allWalkable = true;
        foreach (var m in moves)
        {
            var seg = MovementHelpers.GetDistance(prev, m.Position);
            if (seg > maxSeg) maxSeg = seg;
            if (!MovementHelpers.IsWalkable(town, m.Position)) allWalkable = false;
            prev = m.Position;
        }
        var endGap = MovementHelpers.GetDistance(moves[^1].Position, expectedDest);
        ok &= Expect(maxSeg <= SceneScript.MaxClientStep + 0.5f, $"{label}: client segments <= {SceneScript.MaxClientStep}u (max {maxSeg:0.0}u)");
        ok &= Expect(allWalkable, $"{label}: every client move lands on walkable ground");
        ok &= Expect(endGap < 2f, $"{label}: client destination is within 2u of marker ({endGap:0.0}u)");
        return ok;
    }

    static bool WalkingHeroLeadsToGateAndCamp(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"mill{Guid.NewGuid():N}"[..20]),
                act: 0, quest: BrokenBlade, step: 86, level: 18);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var scoundrel = Scoundrel(town);
            var mill = MillOrigin(town);
            var gateLoc = MovementHelpers.OnGround(town, mill + ScoundrelAtGate);
            var camp = MovementHelpers.OnGround(town, mill + ScoundrelInCamp);
            var brigand = town.GetActorBySNO(ActorSno._graverobber_d_npc, true);
            var startPos = new Vector3D(scoundrel.Position);

            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Teleport(MovementHelpers.OnGround(town, new Vector3D(startPos.X + 26f, startPos.Y - 22f, startPos.Z)));
            }
            s.WaitUntil(() => scoundrel.IsRevealedToPlayer(player), Soon);

            // Walk up to the Scoundrel on foot; no teleports from here on.
            WalkHero(s, town, new Vector3D(startPos.X + 5f, startPos.Y + 4f, startPos.Z));
            var ok = Expect(s.WaitUntil(() => Heard(s, ConvStartup), Soon), "step 86: Scoundrel plea plays");

            var mark88 = s.Bot0.Client.MarkInbox();
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 88, Soon), "advances to step 88 (Follow the Scoundrel)");

            // During step 88, while 167656 plays, he walks from Scoundrel_Scoundrel to Scoundrel_GateLoc.
            var reachedGate = s.WaitUntil(() =>
                s.Game.CurrentStep == 88 && MovementHelpers.GetDistance(scoundrel.Position, gateLoc) < 2f,
                TimeSpan.FromSeconds(8));
            ok &= Expect(reachedGate, $"step 88: Scoundrel walks to gate before step 90 (step={s.Game.CurrentStep}, pos=({scoundrel.Position.X:0.0},{scoundrel.Position.Y:0.0}), gate=({gateLoc.X:0.0},{gateLoc.Y:0.0}))");
            ok &= CheckWalkMessages(town, startPos, gateLoc, MovesAfter(s.Bot0, scoundrel, mark88), "step 88");
            ok &= Expect(VisibleCopies(town), "step 88: single visible Scoundrel");

            var mark90 = s.Bot0.Client.MarkInbox();
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 90, Soon), "advances to step 90 (Talk to the Brigand)");
            ok &= Expect(EntranceDoor(town)?.isOpened == true, "step 90: entrance gate opens");

            // Hero waits near the gate while Scoundrel runs up the hill ahead to Scoundrel_AmbPoint.
            var beforeCamp = new Vector3D(scoundrel.Position);
            var reachedCamp = s.WaitUntil(() =>
                s.Game.CurrentStep == 90 && MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f && !scoundrel.IsWalkingScripted,
                TimeSpan.FromSeconds(10));
            ok &= Expect(reachedCamp, $"step 90: Scoundrel runs ahead to Scoundrel_AmbPoint before Brigand talk (step={s.Game.CurrentStep}, pos=({scoundrel.Position.X:0.0},{scoundrel.Position.Y:0.0}))");
            ok &= Expect(!Heard(s, ConvConfrontation), "step 90: Scoundrel arrives before hero triggers Brigand exchange");
            ok &= CheckWalkMessages(town, beforeCamp, camp, MovesAfter(s.Bot0, scoundrel, mark90), "step 90");

            var expectedFace = MovementHelpers.GetFacingAngle(camp, brigand.Position);
            var clientFace = LastClientFacing(s.Bot0, scoundrel, mark90);
            ok &= Expect(clientFace.HasValue && AngleDiff(clientFace.Value, expectedFace) < 0.35f,
                $"step 90: client told Scoundrel faces Brigand (got {clientFace?.ToString("0.00") ?? "none"}, expected {expectedFace:0.00})");

            // Now hero walks up the hill to the Brigands; Scoundrel is already standing beside them during 167677.
            WalkHero(s, town, new Vector3D(brigand.Position.X + 8f, brigand.Position.Y + 6f, brigand.Position.Z));
            ok &= Expect(s.WaitUntil(() => Heard(s, ConvConfrontation), Soon), "step 90: Brigand confrontation starts");
            ok &= Expect(MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f &&
                         MovementHelpers.GetDistance(scoundrel.Position, player.Position) > 3f,
                $"step 90 during talk: Scoundrel stands in camp beside brigands, not inside hero (d_camp={MovementHelpers.GetDistance(scoundrel.Position, camp):0.0}, d_hero={MovementHelpers.GetDistance(scoundrel.Position, player.Position):0.0})");
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 92, Soon), "advances to step 92 (Kill the brigands)");
            ok &= Expect(MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f && VisibleCopies(town),
                "step 92: Scoundrel remains in camp as a single copy");

            var scFindings = PlaythroughWatch.Findings(s.Game)
                .Where(f => f.Sno == "_scoundrelnpc" && f.Rule is "npc-jump" or "npc-off-navmesh" or "npc-inside-hero")
                .ToList();
            ok &= Expect(scFindings.Count == 0, $"walking control: zero movement findings for Scoundrel ({string.Join("; ", scFindings)})");
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool HeroJumpsAheadAndSecondPlayer(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"jmp{Guid.NewGuid():N}"[..20]),
                act: 0, quest: BrokenBlade, step: 86, level: 18);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var p0 = s.Bot0.Player;
            var p1 = s.Bots[1].Player;
            var scoundrel = Scoundrel(town);
            var camp = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelInCamp);
            var brigand = town.GetActorBySNO(ActorSno._graverobber_d_npc, true);

            lock (s.Game.UpdateLock)
            {
                p0.Attributes[GameAttributes.Invulnerable] = true;
                p1.Attributes[GameAttributes.Invulnerable] = true;
                p0.Teleport(MovementHelpers.OnGround(town, new Vector3D(scoundrel.Position.X + 5f, scoundrel.Position.Y + 4f, scoundrel.Position.Z)));
            }
            var ok = Expect(s.WaitUntil(() => s.Game.CurrentStep == 90, TimeSpan.FromSeconds(25)), "jump test: reached step 90");

            var mark0 = s.Bot0.Client.MarkInbox();
            // Hero jumps straight to the Brigand immediately before Scoundrel finishes the hill walk.
            lock (s.Game.UpdateLock)
                p0.Teleport(MovementHelpers.OnGround(town, new Vector3D(brigand.Position.X + 6f, brigand.Position.Y + 5f, brigand.Position.Z)));

            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == 92, Soon), "jump test: quest does not stall when hero jumps ahead to Brigand");
            ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f && !scoundrel.IsWalkingScripted, Soon),
                $"jump test: Scoundrel still finishes walking to camp ({MovementHelpers.GetDistance(scoundrel.Position, camp):0.0}u)");
            var moves0 = MovesAfter(s.Bot0, scoundrel, mark0);
            ok &= Expect(moves0.Count > 0 && MovementHelpers.GetDistance(moves0[^1].Position, camp) < 2f,
                $"jump test: hero 0 client received Scoundrel walk to camp ({moves0.Count} moves)");

            // Second player arrives from New Tristram after Scoundrel is in camp: their reveal shows him at camp.
            var mark1 = s.Bots[1].Client.MarkInbox();
            lock (s.Game.UpdateLock)
                p1.Teleport(MovementHelpers.OnGround(town, new Vector3D(camp.X + 10f, camp.Y + 10f, camp.Z)));
            ok &= Expect(s.WaitUntil(() => scoundrel.IsRevealedToPlayer(p1), Soon), "jump test: second player reveals Scoundrel");
            var reveal1 = scoundrel.TryGetDynamicID(p1, out var dyn1)
                ? s.Bots[1].Client.MessagesAfter(mark1).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == dyn1)
                : null;
            var gap1 = reveal1?.WorldLocation?.Transform?.Vector3D is { } pos ? MovementHelpers.GetDistance(pos, camp).ToString("0.0") : "missing";
            ok &= Expect(reveal1?.WorldLocation?.Transform?.Vector3D is { } p1Pos && MovementHelpers.GetDistance(p1Pos, camp) < 2f,
                $"jump test: second player client told Scoundrel is at camp (gap={gap1})");

            // Hero 0 leaves to New Tristram (unrevealing Scoundrel) and returns: reveal still shows him at camp.
            var townWp = town.GetAllWaypoints().First(w => w.WaypointId == 0).Position;
            lock (s.Game.UpdateLock) p0.Teleport(MovementHelpers.OnGround(town, townWp));
            ok &= Expect(s.WaitUntil(() => !scoundrel.IsRevealedToPlayer(p0), Soon), "leave/return: Scoundrel unrevealed after leaving for town");
            var markReturn = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock) p0.Teleport(MovementHelpers.OnGround(town, new Vector3D(camp.X + 10f, camp.Y + 10f, camp.Z)));
            ok &= Expect(s.WaitUntil(() => scoundrel.IsRevealedToPlayer(p0), Soon), "leave/return: Scoundrel revealed again on return");
            var revealRet = scoundrel.TryGetDynamicID(p0, out var dynRet)
                ? s.Bot0.Client.MessagesAfter(markReturn).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == dynRet)
                : null;
            var gapRet = revealRet?.WorldLocation?.Transform?.Vector3D is { } rp ? MovementHelpers.GetDistance(rp, camp).ToString("0.0") : "missing";
            ok &= Expect(revealRet?.WorldLocation?.Transform?.Vector3D is { } retPos && MovementHelpers.GetDistance(retPos, camp) < 2f,
                $"leave/return: returning hero client told Scoundrel is at camp (gap={gapRet})");
            ok &= Expect(VisibleCopies(town), "jump test: single visible Scoundrel");
            var scFindings = PlaythroughWatch.Findings(s.Game)
                .Where(f => f.Sno == "_scoundrelnpc" && f.Rule is "npc-jump" or "npc-off-navmesh")
                .ToList();
            ok &= Expect(scFindings.Count == 0, $"jump test: zero movement findings for Scoundrel ({string.Join("; ", scFindings)})");
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    // The server is a whole stretch ahead of what the player sees. If the gate opens early because the line was skipped, the next
    // stretch has to wait for this one: the client warps an actor sent 15 or more units at once into something solid.
    static bool SkippedLineLetsHimFinishHisStretch(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"skp{Guid.NewGuid():N}"[..20]),
            act: 0, quest: BrokenBlade, step: 88, level: 18);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var player = s.Bot0.Player;
        var scoundrel = Scoundrel(town);
        var camp = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelInCamp);
        var from = new Vector3D(scoundrel.Position);
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            player.Teleport(MovementHelpers.OnGround(town, new Vector3D(from.X + 6f, from.Y + 5f, from.Z)));
        }

        var stretches = new List<(int Tick, float Length)>();
        var skipped = false;
        var arrived = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
            {
                var length = MovementHelpers.GetDistance(from, scoundrel.Position);
                if (length > 0.1f)
                {
                    stretches.Add((s.Game.TickCounter, length));
                    from = new Vector3D(scoundrel.Position);
                }
                if (!skipped && stretches.Count == 1)
                {
                    skipped = true;
                    s.Game.QuestManager.Advance();
                }
                return MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f;
            }
        }, Soon);
        var ok = Expect(arrived && skipped, $"skipped line: he still gets to camp ({stretches.Count} stretches)");
        if (stretches.Count < 2) return false;
        // His fastest is 0.35 units a tick. Updates are 3 ticks apart.
        var ticks = stretches[1].Tick - stretches[0].Tick;
        ok &= Expect(ticks >= stretches[0].Length / 0.35f - 6f,
            $"skipped line: he finishes the {stretches[0].Length:0.0} units he is on before the next stretch ({ticks} ticks later)");
        return ok;
    }

    static bool ResumeAtSteps88To94(Options o)
    {
        var ok = true;

        // Resume at step 88: captors non-hostile, approaching Scoundrel plays 167656 and walks him to gate.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"r88{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 88, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var scoundrel = Scoundrel(town);
            var gateLoc = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelAtGate);
            var brigand = town.GetActorBySNO(ActorSno._graverobber_d_npc, true);
            ok &= Expect(brigand.Attributes[GameAttributes.Untargetable], "resume 88: captors start untargetable");
            var startPos = new Vector3D(scoundrel.Position);
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Teleport(MovementHelpers.OnGround(town, new Vector3D(startPos.X + 8f, startPos.Y + 6f, startPos.Z)));
            }
            s.Bot0.MoveTo(MovementHelpers.OnGround(town, new Vector3D(startPos.X + 6f, startPos.Y + 5f, startPos.Z)));
            ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(scoundrel.Position, gateLoc) < 2f, Soon),
                $"resume 88: Scoundrel walks to gate ({MovementHelpers.GetDistance(scoundrel.Position, gateLoc):0.0}u)");
            ok &= CheckWalkMessages(town, startPos, gateLoc, MovesAfter(s.Bot0, scoundrel, mark), "resume 88");
        }

        // Resume at step 90: captors non-hostile, gate open, approaching mill walks Scoundrel to camp.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"r90{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 90, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var scoundrel = Scoundrel(town);
            var camp = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelInCamp);
            var brigand = town.GetActorBySNO(ActorSno._graverobber_d_npc, true);
            ok &= Expect(brigand.Attributes[GameAttributes.Untargetable], "resume 90: captors start untargetable");
            ok &= Expect(EntranceDoor(town)?.isOpened == true, "resume 90: entrance gate is open");
            var startPos = new Vector3D(scoundrel.Position);
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Teleport(MovementHelpers.OnGround(town, new Vector3D(startPos.X + 10f, startPos.Y + 6f, startPos.Z)));
            }
            s.Bot0.MoveTo(MovementHelpers.OnGround(town, new Vector3D(startPos.X + 8f, startPos.Y + 4f, startPos.Z)));
            ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f && !scoundrel.IsWalkingScripted, Soon),
                $"resume 90: Scoundrel runs to camp ({MovementHelpers.GetDistance(scoundrel.Position, camp):0.0}u)");
            ok &= CheckWalkMessages(town, startPos, camp, MovesAfter(s.Bot0, scoundrel, mark), "resume 90");
        }

        // Resume at step 92: gate open, approaching mill walks Scoundrel to camp.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"r92{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 92, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var scoundrel = Scoundrel(town);
            var camp = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelInCamp);
            ok &= Expect(EntranceDoor(town)?.isOpened == true, "resume 92: entrance gate is open");
            var startPos = new Vector3D(scoundrel.Position);
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Teleport(MovementHelpers.OnGround(town, new Vector3D(camp.X + 15f, camp.Y + 15f, camp.Z)));
            }
            ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(scoundrel.Position, camp) < 2f && !scoundrel.IsWalkingScripted, Soon),
                $"resume 92: Scoundrel reaches camp ({MovementHelpers.GetDistance(scoundrel.Position, camp):0.0}u)");
            ok &= CheckWalkMessages(town, startPos, camp, MovesAfter(s.Bot0, scoundrel, mark), "resume 92");
        }

        // Resume at step 94: gate open, Scoundrel already waits at camp facing Sasha and offers 111899.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"r94{Guid.NewGuid():N}"[..20]),
                   act: 0, quest: BrokenBlade, step: 94, level: 18))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var town = s.Game.GetWorld(WorldSno.trout_town);
            var player = s.Bot0.Player;
            var scoundrel = Scoundrel(town) as InteractiveNPC;
            var camp = MovementHelpers.OnGround(town, MillOrigin(town) + ScoundrelInCamp);
            var sasha = town.GetActorBySNO(ActorSno._scoundrel_farmers_daughter, true);
            ok &= Expect(EntranceDoor(town)?.isOpened == true, "resume 94: entrance gate is open");
            var mark = s.Bot0.Client.MarkInbox();
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Teleport(MovementHelpers.OnGround(town, new Vector3D(camp.X + 8f, camp.Y + 8f, camp.Z)));
            }
            ok &= Expect(s.WaitUntil(() => scoundrel.IsRevealedToPlayer(player), Soon), "resume 94: Scoundrel revealed at camp");
            var reveal = scoundrel.TryGetDynamicID(player, out var dyn)
                ? s.Bot0.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == dyn)
                : null;
            var gap94 = reveal?.WorldLocation?.Transform?.Vector3D is { } pos ? MovementHelpers.GetDistance(pos, camp).ToString("0.0") : "missing";
            ok &= Expect(reveal?.WorldLocation?.Transform?.Vector3D is { } r94Pos && MovementHelpers.GetDistance(r94Pos, camp) < 2f,
                $"resume 94: client told Scoundrel is at camp (gap={gap94})");
            ok &= Expect(scoundrel.Conversations.Any(c => c.ConversationSNO == ConvFinish) && VisibleCopies(town),
                "resume 94: single Scoundrel offers 111899 in camp");
            ok &= Expect(sasha != null && AngleDiff(scoundrel.FacingAngle, MovementHelpers.GetFacingAngle(camp, sasha.Position)) < 0.35f,
                "resume 94: Scoundrel faces Sasha");
        }

        return ok;
    }
}
