using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

internal static class ActOneStory
{
    const int OldRuinsWaypoint = 1;
    const int AdriaLine = 167034, GateLine = 166678, CainRunning = 80920, LeoricTaunt = 17692, PassageLine = 72496, FollowLine = 72498;
    static readonly Vector3D CellarLadder = new(149.85f, 60.33f, 0f), BookLocation = new(71.57f, 67.17f, 0f);
    static readonly Vector3D BridgeEdge = new(120.37f, 125.29f, 0.91f), CainRunTo = new(120.68f, 164.23f, 0.24f);
    // Retail (streamable yxncty), against the marker Cain runs to: where he gets up, and how far he backs away.
    static readonly Vector3D GetsUp = new(118.9f, 161.5f, 0.3f), BackedAway = new(118.8f, 167.7f, 0.2f), RubbleOnTheLedge = new(115.13f, 131.14f, 22.11f);
    const int WalkBack = 397344, Fall = 69808, GetUp = 69810;
    static readonly Vector3D KingGhost = new(119.92f, 116.08f, 1.27f);
    static readonly Vector3D Bookshelf = new(85.64f, 158.13f, 0.26f);
    static readonly Vector3D[] SkeletonSpots = { new(113.58f, 140.07f, 0f), new(115.74f, 133.24f, 0f), new(122.66f, 135.55f, 0f) };

    static float Distance(Vector3D a, Vector3D b) => PowerMath.Distance2D(a, b);

    static List<(TimeSpan At, uint Id, Vector3D Position)> Appeared(Bot bot, TimeSpan since, ActorSno sno) =>
        bot.Client.Since(since).Where(e => e.Message is ACDEnterKnownMessage known && known.ActorSNOId == (int)sno)
            .Select(e => (e.At, ((ACDEnterKnownMessage)e.Message).ActorID, ((ACDEnterKnownMessage)e.Message).WorldLocation.Transform.Vector3D)).ToList();

    static List<(TimeSpan At, ACDTranslateNormalMessage Move)> Walks(Bot bot, TimeSpan since, uint id) =>
        bot.Client.Since(since).Where(e => e.Message is ACDTranslateNormalMessage move && move.ActorId == id && move.Position != null)
            .Select(e => (e.At, (ACDTranslateNormalMessage)e.Message)).ToList();

    static TimeSpan? When(Bot bot, TimeSpan since, Func<GameMessage, bool> match) =>
        bot.Client.Since(since).Where(e => match(e.Message)).Select(e => (TimeSpan?)e.At).FirstOrDefault();

    static TimeSpan? Animated(Bot bot, TimeSpan since, uint id, AnimationSno animation) => When(bot, since, m =>
        m is PlayAnimationMessage play && play.ActorID == id && play.tAnim.Any(a => a.AnimationSNO == (int)animation));

    // The client goes back to the actor's idle only after a stated length.
    static bool Holds(Bot bot, TimeSpan since, uint id, AnimationSno animation) => When(bot, since, m =>
        m is PlayAnimationMessage play && play.ActorID == id && play.tAnim.Any(a => a.AnimationSNO == (int)animation && a.Duration <= 0)) != null;

    static TimeSpan? Spoken(Bot bot, TimeSpan since, int conversation, uint? speaker = null) => When(bot, since, m =>
        m is PlayConvLineMessage line && line.PlayLineParams.SNOConversation == conversation && (speaker == null || line.ActorID == speaker));

    static TimeSpan? Vanished(Bot bot, TimeSpan since, uint id) => When(bot, since, m => m is ACDDestroyActorMessage gone && gone.ActorId == id);

    // The client fades an actor out only if it is marked before it goes (#368).
    static bool FadesAway(Bot bot, TimeSpan since, uint id)
    {
        var told = bot.Client.Since(since).Select(e => e.Message).TakeWhile(m => m is not ACDDestroyActorMessage gone || gone.ActorId != id)
            .SelectMany(m => m switch
            {
                AttributeSetValueMessage one when one.ActorID == id => [one.Attribute],
                AttributesSetValuesMessage many when many.ActorID == id => many.atKeyVals,
                _ => Array.Empty<DiIiS_NA.GameServer.MessageSystem.Message.Fields.NetAttributeKeyValue>()
            }).ToList();
        return told.LastOrDefault(a => a.Attribute.Id == GameAttributes.Deleted_On_Server.Id)?.Int == 1 &&
            told.LastOrDefault(a => a.Attribute.Id == GameAttributes.Scripted_Fade_Time.Id)?.Int is >= 30 and <= 120;
    }

    static bool IsSmooth(ACDTranslateNormalMessage move) =>
        move.MovementSpeed > 0f && (move.MoveFlags ?? 0) == 0 && move.MoveType is null or 0;

    // The 2.8.0 client warps a remote actor straight to dest when a leg is >= 15 units and hits collision.
    static string MaxWalkStep(List<(TimeSpan At, ACDTranslateNormalMessage Move)> walks, Vector3D start, string who, float maxStep = 14.5f)
    {
        var prev = start;
        foreach (var (_, move) in walks)
        {
            var step = Distance(prev, move.Position);
            if (step > maxStep) return $"{who} had a {step:0.0}-unit walk leg ({prev} -> {move.Position}, max {maxStep})";
            prev = move.Position;
        }
        return null;
    }

    static string Jump(Bot bot, TimeSpan since, TimeSpan until, uint id) => bot.Client.Since(since).Where(e => e.At <= until)
        .Select(e => e.Message).FirstOrDefault(m => m is ACDTranslateSnappedMessage snapped && snapped.ActorId == (int)id ||
            m is ACDTranslateSyncMessage sync && sync.ActorId == id || m is ACDWorldPositionMessage placed && placed.ActorID == id)?.GetType().Name;

    static List<Actor> Revealed(Bot bot, params ActorSno[] snos) =>
        bot.Player.World.GetActorsBySNO(snos).Where(a => a.IsRevealedToPlayer(bot.Player)).ToList();

    static Minion Follower(World world, ActorSno sno) => world.GetActorsBySNO(sno).OfType<Minion>().FirstOrDefault();

    static string ForEachBot(Session s, Func<Bot, string> check)
    {
        foreach (var bot in s.Bots)
            if (check(bot) is { } failure) return $"{bot.Name}: {failure}";
        return null;
    }

    #region The Old Tristram gate

    public static string TakeWaypointToRuins(Session s)
    {
        var town = s.Bot0.Player.World;
        s.Bot0.MoveTo(s.Bot0.Player.Position);
        if (!s.WaitUntil(() => Follower(town, ActorSno._leah)?.IsRevealedToPlayer(s.Bot0.Player) == true, TimeSpan.FromSeconds(5)))
            return "Leah does not follow the party out of New Tristram";
        var since = BotClient.Now;
        var waypoint = town.GetActorBySNO(ActorSno._waypoint_oldtristram, true);
        var gate = town.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true) as Door;
        if (waypoint == null || gate == null) return "The Old Ruins have no waypoint or no gate";
        foreach (var bot in s.Bots)
        {
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, nWaypoint = OldRuinsWaypoint });
            if (!s.WaitUntil(() => bot.InWorld && Distance(bot.Player.Position, waypoint.Position) < 10f, TimeSpan.FromSeconds(10)))
                return $"{bot.Name} did not arrive at the Old Ruins waypoint (at {bot.Player.Position})";
        }
        if (!s.WaitUntil(() => gate.isOpened, TimeSpan.FromSeconds(12))) return "Nobody opened the gate for the party waiting at the waypoint";
        if (s.Bots.Any(b => Distance(b.Player.Position, gate.Position) < 30f)) return "A hero stands at the gate, which this check needs empty";
        if (s.Game.CurrentStep != 49) return $"Leah's line did not complete the step for the party at the waypoint (step {s.Game.CurrentStep})";
        Thread.Sleep(2500);
        if (Heard(s, AdriaLine)) return "Leah talks about Adria before anyone walks through the gate";
        return ForEachBot(s, bot => Appeared(bot, since, ActorSno._leah).All(a => Distance(a.Position, waypoint.Position) > 15f)
            ? "Leah did not appear beside the waypoint" : LeahOpenedTheGate(bot, since, gate));
    }

    public static string LeahOpenedTheGate(Session s, TimeSpan since)
    {
        var gate = s.Bot0.Player.World.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true) as Door;
        if (!s.WaitUntil(() => gate?.isOpened == true, TimeSpan.FromSeconds(10))) return "The Old Tristram gate did not open";
        Thread.Sleep(200);
        // Only the first bot is sure to be there: the others may still be on their way, out of earshot.
        return LeahOpenedTheGate(s.Bot0, since, gate);
    }

    // "Adria was my mother...": on the road, not while the party still stands before the open gate.
    public static string LeahTellsOfAdria(Session s) => Heard(s, AdriaLine) ? null : "Leah does not say 167034 on the road";

    static bool Heard(Session s, int conversation) => s.Bots.Any(b => Spoken(b, TimeSpan.Zero, conversation) != null);

    static string LeahOpenedTheGate(Bot bot, TimeSpan since, Door gate)
    {
        var leah = Follower(gate.World, ActorSno._leah);
        if (leah == null || !leah.TryGetDynamicID(bot.Player, out var id)) return "Leah is not in sight when the gate opens";
        var walk = Walks(bot, since, id).FirstOrDefault(w => Distance(w.Move.Position, gate.Position) <= 5f);
        if (walk.Move == null) return "Leah never walked up to the gate";
        if (!IsSmooth(walk.Move)) return $"Leah jumped to the gate (speed {walk.Move.MovementSpeed}, flags {walk.Move.MoveFlags:X})";
        if (Spoken(bot, since, GateLine, id) is not { } line) return "Leah did not say that she opens the gate";
        if (!gate.TryGetDynamicID(bot.Player, out var gateId)) return "The gate is not revealed";
        if (Animated(bot, since, gateId, AnimationSno.trout_oldtristram_exit_gate_opening) is not { } opening) return "The gate did not swing open";
        if (line > walk.At) return "Leah spoke only once she was at the gate, not as she set off";
        return opening > walk.At ? null : "The gate opened before Leah was there to open it";
    }

    public static string LeahCameAlong(Session s)
    {
        var leah = Follower(s.Bot0.Player.World, ActorSno._leah);
        if (leah == null) return "Leah did not come along to Adria's hut";
        return s.WaitUntil(() => leah.IsRevealedToPlayer(s.Bot0.Player) && Distance(leah.Position, s.Bot0.Player.Position) < 40f,
            TimeSpan.FromSeconds(10)) ? null : $"Leah stayed behind at {leah.Position}, {Distance(leah.Position, s.Bot0.Player.Position):0} units away";
    }

    public static string LeahSays(Session s, TimeSpan since, int conversation) => ForEachBot(s, bot =>
        s.WaitUntil(() => Spoken(bot, since, conversation) != null, TimeSpan.FromSeconds(10)) ? null : $"Leah does not say {conversation}");

    public static string LeahGoesDownFirst(Session s) =>
        LeahSays(s, TimeSpan.Zero, 167051) ?? (s.WaitUntil(() => Follower(s.Bot0.Player.World, ActorSno._leah) == null, TimeSpan.FromSeconds(20))
            ? null : "Leah does not climb down into the cellar");

    #endregion

    #region Adria's cellar

    public static string LeahIsInTheCellar(Session s)
    {
        var cellar = s.Bot0.Player.World;
        if (!s.WaitUntil(() => Follower(cellar, ActorSno._leah_adriacellar) != null, TimeSpan.FromSeconds(5)))
            return "Leah did not come down into the cellar";
        return ForEachBot(s, bot =>
        {
            s.WaitUntil(() => Revealed(bot, ActorSno._leah, ActorSno._leah_adriacellar).Count == 1, TimeSpan.FromSeconds(3));
            var leahs = Revealed(bot, ActorSno._leah, ActorSno._leah_adriacellar);
            return leahs.Count == 1 && leahs[0] is Minion ? null
                : $"sees {leahs.Count} Leahs in the cellar: {string.Join(", ", leahs.Select(l => $"{l.GetType().Name} at {l.Position}"))}";
        });
    }

    public static string DaltynAndTheRisenAttack(Session s)
    {
        var middle = new Vector3D(58f, 110f, 0f);
        var cellar = s.Bot0.Player.World;
        return ForEachBot(s, bot =>
        {
            int Risen() => Revealed(bot, ActorSno._zombieskinny_a).Count(a => Distance(a.Position, middle) <= 30f);
            if (s.WaitUntil(() => Risen() >= 3 && Revealed(bot, ActorSno._unique_captaindaltyn).Count == 1, TimeSpan.FromSeconds(3))) return null;
            return $"sees {Revealed(bot, ActorSno._unique_captaindaltyn).Count} Daltyn and {Risen()} Risen around {middle}; Risen at " +
                string.Join("; ", cellar.GetActorsBySNO(ActorSno._zombieskinny_a, ActorSno._unique_captaindaltyn).Select(a =>
                    $"{a.Position} visible={a.Visible}, dead={a.Dead}, revealed={a.IsRevealedToPlayer(bot.Player)}")) +
                $"; the bot is at {bot.Player.Position}, dead={bot.Player.Dead}, knows {bot.Player.RevealedObjects.Count} objects";
        });
    }

    public static string LeahFoughtAndWentToTheBook(Session s, TimeSpan since)
    {
        var cellar = s.Bot0.Player.World;
        if (cellar.GetActorsBySNO(ActorSno._zombieskinny_a, ActorSno._unique_captaindaltyn).Any(a => !a.Dead)) return "The quest went on before all of them were dead";
        var leah = cellar.GetActorsBySNO(ActorSno._leah_adriacellar).FirstOrDefault(a => a is not Minion);
        if (leah == null || Follower(cellar, ActorSno._leah_adriacellar) != null) return "The fighting Leah did not make way for the one at the book";
        if (!s.WaitUntil(() => !leah.IsWalkingScripted && Distance(leah.Position, BookLocation) < 0.5f, TimeSpan.FromSeconds(15)))
            return $"Leah did not reach the book; she is at {leah.Position}";
        Thread.Sleep(200);
        return ForEachBot(s, bot =>
        {
            if (!leah.TryGetDynamicID(bot.Player, out var id)) return "does not see Leah at the book";

            var leahs = Appeared(bot, since, ActorSno._leah_adriacellar);
            var setOut = leahs.LastOrDefault(a => a.Id == id);
            var fighter = leahs.Where(a => a.At < setOut.At).Select(a => a.Id).ToHashSet();
            var fight = fighter.SelectMany(f => Walks(bot, since, f)).Where(w => w.At < setOut.At).ToList();
            if (!fight.Any(w => w.Move.MovementSpeed > 0f && Distance(w.Move.Position, CellarLadder) > 20f))
                return $"Leah stayed at the ladder during the fight ({fighter.Count} Leahs, {fight.Count} moves)";
            if (!bot.Client.Since(since).Any(e => e.At < setOut.At && e.Message is PlayAnimationMessage play && fighter.Contains(play.ActorID)))
                return "Leah did not attack";

            var walks = Walks(bot, setOut.At, id);
            if (walks.Count == 0 && Distance(setOut.Position, BookLocation) < 0.5f) return "Leah popped up at the book";
            if (walks.Count == 0 || Distance(walks[^1].Move.Position, BookLocation) > 0.5f) return "Leah did not walk to the book";
            if (walks.Any(w => !IsSmooth(w.Move))) return "Leah jumped on her way to the book";
            if (MaxWalkStep(walks, setOut.Position, "Leah") is { } longLeg) return longLeg;
            return Jump(bot, setOut.At, BotClient.Now, id) is { } jump ? $"Leah was moved by {jump}" : null;
        });
    }

    #endregion

    #region The ledge in Leoric's Passage

    public static string CheckCollapse(Session s, TimeSpan since)
    {
        foreach (var bot in s.Bots)
        {
            if (CollapseFailure(bot, since) is { } failure) return $"{bot.Name}: {failure}";
            if (OneCain(s, bot) is { } cains) return $"{bot.Name}: {cains}";
        }
        return null;
    }

    static string CollapseFailure(Bot bot, TimeSpan since)
    {
        if (When(bot, since, m => m is CameraCriptedSequenceStartMessage { Activate: true }) is not { } start) return "The scripted camera did not start";
        if (When(bot, start, m => m.Id == (int)Opcodes.CameraSriptedSequenceStopMessage) is not { } stop) return "The scripted camera did not stop";

        var runner = Appeared(bot, since, ActorSno._cain_intro).LastOrDefault(a => a.Position.Y < 140f && a.At <= start + TimeSpan.FromSeconds(1));
        if (runner.Position == null) return "The running Cain did not appear";
        var cainWalks = Walks(bot, start, runner.Id);
        if (cainWalks.Count == 0 || cainWalks.Any(w => !IsSmooth(w.Move))) return $"Cain did not run smoothly ({cainWalks.Count} moves)";
        if (MaxWalkStep(cainWalks, runner.Position, "Cain") is { } cainLongLeg) return cainLongLeg;
        if (Animated(bot, start, runner.Id, AnimationSno.cain_emote_lookup) is not { } lookUp) return "Cain did not look up at the ledge";
        var beforeLookUp = cainWalks.Where(w => w.At < lookUp).ToList();
        var afterLookUp = cainWalks.Where(w => w.At >= lookUp).ToList();
        if (beforeLookUp.Count == 0 || Distance(beforeLookUp[^1].Move.Position, BridgeEdge) > 1f)
            return $"Cain first ran to {(beforeLookUp.Count == 0 ? "nowhere" : beforeLookUp[^1].Move.Position)}, not to the edge of the bridge";
        if (afterLookUp.Count == 0 || Distance(afterLookUp[^1].Move.Position, CainRunTo) > 0.5f)
            return $"Cain ended at {(afterLookUp.Count == 0 ? "nowhere" : afterLookUp[^1].Move.Position)}, not at {CainRunTo}";
        var arrival = beforeLookUp[0].At;
        var prev = runner.Position;
        foreach (var (_, move) in beforeLookUp)
        {
            arrival += TimeSpan.FromSeconds(Distance(prev, move.Position) / move.MovementSpeed.Value / 60f);
            prev = move.Position;
        }
        if (lookUp < arrival - TimeSpan.FromSeconds(0.25)) return $"Cain looked up {(arrival - lookUp).TotalSeconds:0.00} s before he arrived at the bridge";
        if (afterLookUp[0].At < lookUp + TimeSpan.FromSeconds(2.5)) return "Cain ran on before he had looked up";
        if (Jump(bot, start, stop, runner.Id) is { } cainJump) return $"Cain was moved by {cainJump}";

        var bridge = Appeared(bot, since, ActorSno._test_cainintro_greybox_bridge_trout_tempworking).LastOrDefault();
        if (Animated(bot, start, bridge.Id, AnimationSno.trdun_cath_cain_intro_bridge_falling) is not { } collapse) return "The bridge did not collapse";

        var skeletons = Appeared(bot, since, ActorSno._skeleton_cain).GroupBy(a => a.Id).Select(a => a.Last()).ToList();
        if (skeletons.Count != 3) return $"{skeletons.Count} skeletons chased Cain";
        var ends = new List<Vector3D>();
        foreach (var skeleton in skeletons)
        {
            var walks = Walks(bot, start, skeleton.Id);
            if (walks.Count == 0 || walks.Any(w => !IsSmooth(w.Move))) return $"A skeleton did not walk smoothly ({walks.Count} moves)";
            if (walks.Any(w => w.Move.AnimationTag == 70768)) return "A skeleton used Cain's run animation tag (70768)";
            if (MaxWalkStep(walks, skeleton.Position, "A skeleton") is { } skelLongLeg) return skelLongLeg;
            ends.Add(walks[^1].Move.Position);
            if (walks[0].At < cainWalks[0].At) return "A skeleton set out before Cain";
            if (Jump(bot, start, stop, skeleton.Id) is { } jump) return $"A skeleton was moved by {jump}";
            if (Animated(bot, start, skeleton.Id, AnimationSno.skeleton_death) is not { } gone) return "A skeleton survived the collapse";
            // The ledge's animation breaks the floor at tick 100; on retail the skeletons fall apart 0.15 s before that.
            if ((gone - collapse).TotalSeconds is < 1.43 or > 1.6)
                return $"A skeleton died {(gone - collapse).TotalSeconds:0.00} s after the bridge began to fall";
        }
        if (Closest(bot, start, collapse, skeletons) is { } closest && closest.Distance < 2f)
            return $"Two skeletons came within {closest.Distance:0.0} units of each other, {(closest.At - start).TotalSeconds:0.0} s into the scene";
        // He falls while he runs, slides on and gets up farther from the ledge. An animation played on top of a walk holds him on the spot.
        foreach (var stumble in new[] { AnimationSno.cain_stumble_forward_01_in, AnimationSno.cain_stumble_forward_01_out })
            if (Animated(bot, start, runner.Id, stumble) != null) return $"Cain does {stumble} on the spot";
        var fall = cainWalks.Where(w => w.Move.AnimationTag is Fall or GetUp).ToList();
        if (fall.Count(w => w.Move.AnimationTag == Fall) == 0 || fall[^1].Move.AnimationTag != GetUp) return "Cain did not fall and get up on his way";
        if (Math.Abs((fall[0].At - collapse).TotalSeconds) > 0.2) return $"Cain fell {(fall[0].At - collapse).TotalSeconds:0.0} s after the ledge began to break";
        if (Distance(fall[^1].Move.Position, GetsUp) > 1f) return $"Cain got up at {fall[^1].Move.Position}, not at {GetsUp}";
        if (At(runner.Position, cainWalks, fall[0].At) is var fell && Distance(fell, GetsUp) < 8f) return $"Cain fell at {fell} and did not slide on";
        var backToTheBridge = MathF.Atan2(KingGhost.Y - GetsUp.Y, KingGhost.X - GetsUp.X);
        if (When(bot, fall[^1].At, m => m is ACDTranslateFacingMessage turn && turn.ActorId == runner.Id && MathF.Cos(turn.Angle - backToTheBridge) > 0.9f) is not { } turned ||
            turned > collapse + TimeSpan.FromSeconds(1.8)) return "Cain did not turn round to the falling ledge";
        // He leans forward where he got up, then backs away from the king, and comes forward again as the guards are called.
        if (Animated(bot, turned, runner.Id, AnimationSno.cain_emote_lookdown_01) is not { } leans || leans > collapse + TimeSpan.FromSeconds(2.2))
            return "Cain did not lean forward to see who rises";
        if (cainWalks.Where(w => w.At > fall[^1].At).ToList() is not [{ Move.AnimationTag: WalkBack } back, .., { } forward]) return "Cain went somewhere else before he backed away from the king";
        if ((back.At - leans).TotalSeconds is < 3 or > 3.8) return $"Cain backed away {(back.At - leans).TotalSeconds:0.0} s after he had leaned forward, not 3.3";
        var backed = cainWalks.Last(w => w.Move.AnimationTag == WalkBack).Move.Position;
        if (Distance(backed, BackedAway) > 1f) return $"Cain backed away to {backed}, not to {BackedAway}";
        if (MathF.Cos(back.Move.Angle.Value - backToTheBridge) < 0.9f) return "Cain turned his back on the king";
        if ((forward.At - back.At).TotalSeconds is var stands and (< 13.9 or > 15.1)) return $"Cain came forward {stands:0.0} s after he had begun to back away, not 14.5";

        // Three lots of rubble fall into the pit; the one that hangs over the ledge comes down with it, not on Cain.
        var rubble = Appeared(bot, since, ActorSno._trdun_cain_intro_falling_rocks_a).DistinctBy(r => r.Id)
            .Select(r => (r.Position, Falls: bot.Client.Since(start).Where(e => e.Message is PlayAnimationMessage play && play.ActorID == r.Id).Select(e => e.At).ToList())).ToList();
        if (rubble.Any(r => r.Falls.Count > 1)) return "The same rubble falls twice";
        if (rubble.Where(r => Distance(r.Position, RubbleOnTheLedge) < 1f).SelectMany(r => r.Falls).ToList() is not [var onTheLedge] || onTheLedge < collapse + TimeSpan.FromSeconds(1))
            return "The rubble over the ledge did not fall with the ledge";
        if (rubble.Count(r => r.Falls.Count == 1 && r.Falls[0] < collapse) != 3) return "Three lots of rubble did not fall before the ledge gave way";

        if (SkeletonSpots.Any(spot => ends.Count(end => Distance(end, spot) <= 1f) != 1)) return $"The skeletons stopped at {string.Join("; ", ends)}";

        var ghost = Appeared(bot, start, ActorSno._skeletonking_ghost);
        if (ghost.Count != 1) return $"King Leoric's ghost appeared {ghost.Count} times: {string.Join("; ", ghost.Select(g => g.Position))}";
        if (Distance(ghost[0].Position, KingGhost) > 2f) return $"King Leoric's ghost appeared at {ghost[0].Position}";
        foreach (var pass in new[] { AnimationSno.skeletonking_ghost_spawn, AnimationSno.skeletonking_ghost_summon_short_01 })
            if (Holds(bot, start, ghost[0].Id, pass)) return $"King Leoric freezes after {pass}";
        var order = new (string What, TimeSpan? At)[]
        {
            ("Cain speaks", Spoken(bot, start, CainRunning, runner.Id)), ("the bridge falls", collapse), ("the ghost appears", ghost[0].At),
            ("it rises", Animated(bot, ghost[0].At, ghost[0].Id, AnimationSno.skeletonking_ghost_spawn)),
            ("they talk", Spoken(bot, start, LeoricTaunt)),
            ("the king speaks", Spoken(bot, start, LeoricTaunt, ghost[0].Id)),
            ("it summons", Animated(bot, start, ghost[0].Id, AnimationSno.skeletonking_ghost_summon_short_01)),
            ("it leaves", Animated(bot, start, ghost[0].Id, AnimationSno.skeletonking_ghost_despawn)), ("it is gone", Vanished(bot, ghost[0].At, ghost[0].Id)),
            ("the view fades", When(bot, start, m => m.Id == (int)Opcodes.CameraTriggerFadeToBlackMessage)),
            ("Cain is gone", Vanished(bot, start, runner.Id)), ("the camera stops", stop),
        };
        if ((order[2].At - collapse)?.TotalSeconds is not (> 1.8 and < 2.4)) return $"The king rose {(order[2].At - collapse)?.TotalSeconds:0.0} s after the ledge began to fall, not 2";
        for (var i = 0; i < order.Length; i++)
        {
            if (order[i].At == null) return $"Missing from the scene: {order[i].What}";
            if (i > 0 && order[i].At < order[i - 1].At) return $"In the scene, \"{order[i].What}\" comes before \"{order[i - 1].What}\"";
        }
        Log.Info($"{bot.Name}, seconds into the ledge scene: " + string.Join(", ", order.Select(o => $"{o.What} {(o.At.Value - start).TotalSeconds:0.0}")));
        return null;
    }

    static Vector3D At(Vector3D from, List<(TimeSpan At, ACDTranslateNormalMessage Move)> walks, TimeSpan time)
    {
        var place = from;
        foreach (var (at, move) in walks.Where(w => w.At <= time))
        {
            var way = Distance(place, move.Position);
            var done = way < 0.1f ? 1f : Math.Min(1f, (float)(time - at).TotalSeconds * 60f * move.MovementSpeed.Value / way);
            place = new Vector3D(place.X + (move.Position.X - place.X) * done, place.Y + (move.Position.Y - place.Y) * done, place.Z);
        }
        return place;
    }

    static (float Distance, TimeSpan At)? Closest(Bot bot, TimeSpan from, TimeSpan until, List<(TimeSpan At, uint Id, Vector3D Position)> actors)
    {
        var walks = actors.ToDictionary(a => a.Id, a => Walks(bot, from, a.Id));
        (float, TimeSpan)? closest = null;
        for (var time = from; time < until; time += TimeSpan.FromSeconds(0.1))
            for (var i = 0; i < actors.Count; i++)
                for (var j = 0; j < i; j++)
                {
                    var distance = Distance(At(actors[i].Position, walks[actors[i].Id], time), At(actors[j].Position, walks[actors[j].Id], time));
                    if (closest == null || distance < closest.Value.Item1) closest = (distance, time);
                }
        return closest;
    }

    // While Leoric's skeletons hold him he cowers, parries and swings his staff; afterwards he stands as he always does.
    public static string CainFightsBack(Session s) => ForEachBot(s, bot =>
    {
        const int cowers = 86016;
        var cains = Appeared(bot, TimeSpan.Zero, ActorSno._cain_intro).Select(c => c.Id).ToHashSet();
        var sent = bot.Client.Since(TimeSpan.Zero).Select(e => e.Message).ToList();
        var moves = sent.OfType<PlayAnimationMessage>().Where(m => cains.Contains(m.ActorID)).SelectMany(m => m.tAnim)
            .Select(a => ((AnimationSno)a.AnimationSNO, a.PermutationIndex)).ToHashSet();
        foreach (var move in new[] { (AnimationSno.cain_emote_cower_parry_01, 0), (AnimationSno.cain_emote_cower_parry_01, 1), (AnimationSno.cain_swing_01, 0) })
            if (!moves.Contains(move)) return $"Cain never did {move.Item1}, take {move.Item2 + 1}";
        if (!sent.OfType<PlayHitEffectMessage>().Any(hit => cains.Contains(hit.HitDealer))) return "Cain's staff hit no skeleton";
        var idles = sent.OfType<SetIdleAnimationMessage>().Where(m => cains.Contains(m.ActorID)).Select(m => m.AnimationSNO).ToList();
        if (!idles.Contains(cowers)) return "Cain did not cower between the blows";
        if (idles[^1] == cowers) return "Cain still cowers after the fight";
        // Not towards the last skeleton he parried, but to the stairs the heroes come from, as his marker has him.
        const float toTheStairs = 1.32f;
        return sent.OfType<ACDTranslateFacingMessage>().LastOrDefault(m => cains.Contains(m.ActorId)) is { } turn && MathF.Cos(turn.Angle - toTheStairs) > 0.95f
            ? null : "Cain did not turn back to the stairs after the fight";
    });

    public static string CainStraightensUp(Session s) => ForEachBot(s, bot =>
        Appeared(bot, TimeSpan.Zero, ActorSno._cain_intro).Any(cain => Holds(bot, TimeSpan.Zero, cain.Id, AnimationSno.cain_emote_cower_parry_01))
            ? "Cain stays bent over after a parry" : null);

    public static (int Guards, int Uniques) LeoricsGuardsRaisedFor(Bot bot) => (
        Appeared(bot, TimeSpan.Zero, ActorSno._skeleton_a_cain).Select(a => a.Id).Distinct().Count(),
        Uniques(bot));

    // Headcleaver's random affixes can include Illusionist, whose two copies are smaller than he is.
    static int Uniques(Bot bot)
    {
        var seen = bot.Client.Since(TimeSpan.Zero).Select(e => e.Message).OfType<ACDEnterKnownMessage>()
            .Where(m => m.ActorSNOId == (int)ActorSno._skeleton_a_cain_unique).DistinctBy(m => m.ActorID).ToList();
        return seen.Count(m => m.WorldLocation.Scale > seen.Max(o => o.WorldLocation.Scale) * 0.9f);
    }

    public static string OneCain(Session s, Bot bot)
    {
        s.WaitUntil(() => Revealed(bot, ActorSno._cain_intro).Count == 1, TimeSpan.FromSeconds(2));
        var cains = Revealed(bot, ActorSno._cain_intro);
        return cains.Count == 1 && Distance(cains[0].Position, CainRunTo) < 0.5f ? null
            : $"sees {cains.Count} Cains after the scene: {string.Join("; ", cains.Select(c => c.Position))}";
    }

    #endregion

    #region The way to New Tristram

    public static string CainOpensTheBookshelf(Session s, TimeSpan since)
    {
        var passage = s.Bot0.Player.World;
        if (!s.WaitUntil(() => passage.GetActorsBySNO(ActorSno._cain_intro).All(c => c.Hidden || !c.Visible), TimeSpan.FromSeconds(20)))
            return "Cain did not leave through the bookshelf";
        Thread.Sleep(200);
        return ForEachBot(s, bot =>
        {
            if (bot.Player.World != passage) return null;
            if (Revealed(bot, ActorSno._cain_intro).Count > 0) return "still sees Cain after he left";
            var moves = bot.Client.Since(since).Select(e => (e.At, Move: e.Message as ACDTranslateNormalMessage))
                .Where(e => e.Move?.Position != null && Distance(e.Move.Position, Bookshelf) <= 1f).ToList();
            var walk = moves.FirstOrDefault(e => IsSmooth(e.Move) && Vanished(bot, e.At, e.Move.ActorId) != null);
            if (walk.Move == null) return "Cain did not walk to the bookshelf";
            var opening = When(bot, walk.At, m => m is PlayAnimationMessage play && passage.GetAllDoors(ActorSno._trdun_cath_bookcaseshelf_door_reverse)
                .Any(d => d.TryGetDynamicID(bot.Player, out var id) && id == play.ActorID));
            if (opening == null) return "The bookshelf did not swing open";
            if (MaxWalkStep(Walks(bot, since, walk.Move.ActorId), CainRunTo, "Passage Cain") is { } passageLongLeg) return passageLongLeg;
            if (Spoken(bot, since, PassageLine, walk.Move.ActorId) == null) return "Cain did not speak about the secret passage";
            if (!FadesAway(bot, walk.At, walk.Move.ActorId)) return "Cain vanished at the bookshelf instead of fading";
            return Vanished(bot, walk.At, walk.Move.ActorId) > opening ? null : "Cain was gone before the bookshelf opened";
        });
    }

    public static string CainWalksToTheWaypoint(Session s, TimeSpan since)
    {
        var town = s.Bot0.Player.World;
        var cain = town.GetActorBySNO(ActorSno._caindungeon);
        var waypoint = town.GetActorsBySNO(ActorSno._waypoint).Where(w => w.Visible).OrderBy(w => Distance(w.Position, cain.Position)).First();
        if (s.Game.CurrentStep != 19) return $"The garden ended the step at once (now {s.Game.CurrentStep})";
        if (!s.WaitUntil(() => cain.Hidden, TimeSpan.FromSeconds(40))) return $"Cain is still in the garden, at {cain.Position}";
        Thread.Sleep(200);
        return ForEachBot(s, bot =>
        {
            var seen = Appeared(bot, since, ActorSno._caindungeon);
            if (seen.Count == 0) return "did not see Cain in the garden";
            var id = seen[^1].Id;
            var line = Spoken(bot, since, FollowLine, id);
            if (line == null) return $"did not hear Cain say \"{FollowLine}\" in the garden";
            var lines = bot.Client.Since(since).Count(e => e.Message is PlayConvLineMessage msg && msg.PlayLineParams.SNOConversation == FollowLine);
            if (lines != 1) return $"heard \"Follow me to Tristram\" {lines} times";
            var walks = Walks(bot, since, id);
            if (walks.Count == 0 || walks.Any(w => !IsSmooth(w.Move)) || Distance(walks[^1].Move.Position, waypoint.Position) > 3f) return "Cain did not walk to the waypoint";
            if (MaxWalkStep(walks, seen[^1].Position, "Garden Cain") is { } gardenLongLeg) return gardenLongLeg;
            if (walks[0].At > line + TimeSpan.FromSeconds(2)) return $"Cain waited {(walks[0].At - line.Value).TotalSeconds:0.0} s before walking to the waypoint";
            if (!FadesAway(bot, walks[^1].At, id)) return "Cain vanished at the waypoint instead of fading";
            return Vanished(bot, walks[^1].At, id) is { } gone && gone > walks[^1].At + TimeSpan.FromSeconds(1) ? null : "Cain did not leave at the waypoint";
        });
    }

    public static string OneLeahAndOneCain(Session s)
    {
        return ForEachBot(s, bot =>
        {
            List<Actor> Leahs() => Revealed(bot, ActorSno._leah, ActorSno._leah_adriacellar);
            List<Actor> Cains() => Revealed(bot, ActorSno._cain, ActorSno._cain_intro, ActorSno._caindungeon);
            if (bot.Player.World.SNO != WorldSno.trout_town) return $"is in {bot.Player.World.SNO}";
            if (s.WaitUntil(() => Leahs().Count == 1 && Cains().Count == 1, TimeSpan.FromSeconds(3)) && Leahs()[0].SNO == ActorSno._leah) return null;
            return $"sees {Leahs().Count} Leahs and {Cains().Count} Cains: " +
                string.Join("; ", Leahs().Concat(Cains()).Select(a => $"{a.SNO} at {a.Position}"));
        });
    }

    #endregion
}
