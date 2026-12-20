using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;

namespace HeadlessPlay;

/// <summary>
/// What a party votes on (#182): the Greater Rift invitation (accept, decline, continue without, cancel, a player who
/// leaves or never answers, paying to join late), the vote to kick a player, and who is the party guide.
/// </summary>
internal static class PartyVoteChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>Everyone but the leader (bot 0) gets the Greater Rift invitation and accepts it.</summary>
    internal static bool AcceptInvitations(Session s)
    {
        var ok = true;
        foreach (var bot in s.Bots.Skip(1))
        {
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.Inbox.OfType<RiftJoinMessage>().Any(), Wait), $"bot{bot.Index} is invited to the Greater Rift");
            bot.Client.Send(new BoolDataMessage(Opcodes.RiftJoinAcceptedMessage));
        }
        return ok;
    }

    public static bool Run(Options o) => Rift(o) & Kick(o) & PublicGame(o);

    static bool Rift(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 4, $"pvr{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var (leader, yes, no, gone) = (s.Bots[0], s.Bots[1], s.Bots[2], s.Bots[3]);
        foreach (var bot in s.Bots)
        {
            EndgameChecks.LevelTo(bot.Player, 70);
            bot.Toon.GameAccount.BigPortalKey = 1;
        }
        var ok = true;
        var marks = new Dictionary<Bot, GameMessage>();
        void Mark() { foreach (var bot in s.Bots) marks[bot] = bot.Client.MarkInbox(); }
        bool Got(Bot bot, Func<GameMessage, bool> which) => s.WaitUntil(() => bot.Client.MessagesAfter(marks[bot]).Any(which), Wait);
        bool GotId(Bot bot, Opcodes id) => Got(bot, m => m.Id == (int)id);
        bool Declined(Bot bot, int mask) => Got(bot, m => m is IntDataMessage { Id: (int)Opcodes.RiftOneDeclinedMessage } i && i.Field0 == mask);
        int Bit(Bot bot) => 1 << bot.Player.PlayerIndex;
        void Ask()
        {
            Mark();
            leader.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = 0, Field1 = false });
            foreach (var bot in s.Bots.Where(b => b != leader && b.Player != null)) GotId(bot, Opcodes.RiftJoinMessage); // answers go over other connections
        }
        void Answer(Bot bot, bool accept, bool empower = false) => bot.Client.Send(accept
            ? new BoolDataMessage(Opcodes.RiftJoinAcceptedMessage) { Field0 = empower }
            : new SimpleMessage(Opcodes.RiftJoinDeclinedMessage));
        bool Untouched(params Bot[] bots) => !game.ActiveNephalemPortal && !game.Votes.RiftVoteOpen && bots.All(b => b.Toon.GameAccount.BigPortalKey == 1);

        // A player who leaves while the party is asked: mask 0 reads "A player has disconnected" on the client.
        Ask();
        ok &= Scenarios.Expect(new[] { yes, no, gone }.All(b => Got(b, m => m is RiftJoinMessage j && j.PlayerIndex == leader.Player.PlayerIndex && j.RiftTier == 0)) &&
            !leader.Client.MessagesAfter(marks[leader]).OfType<RiftJoinMessage>().Any(), "the Greater Rift invitation reaches everyone but the leader");
        ok &= Scenarios.Expect(Got(leader, m => m is EncounterInviteStateMessage { Id: (int)Opcodes.RiftInviteStateMessage } state &&
            state.AcceptedPlayers == Bit(leader) && state.PendingPlayers == (Bit(yes) | Bit(no) | Bit(gone)) && state.DeclinedPlayers == 0), "the portraits show who has accepted");
        yes.Client.Send(new SimpleMessage(Opcodes.RiftStartDeclinedMessageg)); // the invitation closes an open obelisk window: not an answer
        Answer(yes, true);
        Answer(no, true);
        gone.Leave();
        ok &= Scenarios.Expect(Declined(leader, 0) && !game.ActiveNephalemPortal, "the party is asked to continue without the player who left");
        leader.Client.Send(new SimpleMessage(Opcodes.RiftVoteCancelMessage));
        ok &= Scenarios.Expect(new[] { leader, yes, no }.All(b => GotId(b, Opcodes.RiftCanceledMessage)) && Untouched(leader, yes, no), "Cancel closes the vote for everyone, no keystone spent");
        s.WaitUntil(() => game.Players.Count == 3, Wait);

        // The leader takes the invitations back (the obelisk window's close button).
        Ask();
        ok &= Scenarios.Expect(GotId(yes, Opcodes.RiftJoinMessage), "a cancelled vote can be asked again");
        leader.Client.Send(new SimpleMessage(Opcodes.RiftStartDeclinedMessageg));
        ok &= Scenarios.Expect(GotId(yes, Opcodes.RiftCanceledMessage) && Untouched(leader, yes, no), "the leader closing the rift window withdraws the invitations");

        // No answer at all is a decline, and so is no answer to "continue?".
        var (answer, carryOn) = (PartyVotes.RiftAnswerTime, PartyVotes.RiftContinueTime);
        (PartyVotes.RiftAnswerTime, PartyVotes.RiftContinueTime) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Ask();
        Answer(yes, true);
        ok &= Scenarios.Expect(Declined(yes, Bit(no)), "a player who never answers counts as declined");
        ok &= Scenarios.Expect(GotId(leader, Opcodes.RiftCanceledMessage) && Untouched(leader, yes, no), "nobody answering \"continue?\" cancels the rift");
        (PartyVotes.RiftAnswerTime, PartyVotes.RiftContinueTime) = (answer, carryOn);

        // One declines, the other accepts and empowers; the rift opens for two.
        var cost = (int)Game.GreaterRiftLevels[0].EmpowerCost;
        lock (RiftPartyChecks.UpdateLock.GetValue(game)!) yes.Player.Inventory.AddGoldAmount(cost);
        var gold = yes.Player.Inventory.GetGoldAmount();
        Ask();
        Answer(yes, true, empower: true);
        Answer(no, false);
        ok &= Scenarios.Expect(Declined(leader, Bit(no)) && Declined(yes, Bit(no)) && !game.ActiveNephalemPortal, "those who accepted are asked to continue without the one who declined");
        Answer(no, true); // too late
        no.Client.Send(new BoolDataMessage(Opcodes.RiftVoteContinueMessage)); // not theirs to answer
        Thread.Sleep(500);
        ok &= Scenarios.Expect(!game.ActiveNephalemPortal, "the player who declined cannot continue the vote");
        leader.Client.Send(new BoolDataMessage(Opcodes.RiftVoteContinueMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => leader.Toon.GameAccount.BigPortalKey == 0 && yes.Toon.GameAccount.BigPortalKey == 0, TimeSpan.FromSeconds(15)) &&
            no.Toon.GameAccount.BigPortalKey == 1, "Continue opens the Greater Rift and charges the two who accepted");
        // Each keystone is spent before that hero's gold, in one tick action: under the game's lock that action is over (#207).
        lock (RiftPartyChecks.UpdateLock.GetValue(game)!)
            ok &= Scenarios.Expect(yes.Player.EmpoweredRift && !leader.Player.EmpoweredRift && gold - yes.Player.Inventory.GetGoldAmount() == cost,
                $"the member who ticked Empower paid for it ({gold - yes.Player.Inventory.GetGoldAmount()} of {cost} gold), the leader did not");
        if (!RiftPartyChecks.Enter(s, yes, ActorSno._x1_openworld_tiered_rifts_portal, "party vote")) return false;

        // The one who declined changes their mind: the portal asks for a keystone, and lets them in once paid.
        var portal = no.Player.World.GetActorsBySNO(ActorSno._x1_openworld_tiered_rifts_portal).OfType<Portal>().First(p => p.Visible);
        ok &= Scenarios.Expect(CampaignNavigation.ApproachWithRecovery(s, no, portal.Position, 6f, out var walk), $"the player who declined walked to the portal ({walk ?? "ok"})");
        s.WaitUntil(() => portal.TryGetDynamicID(no.Player, out _), Wait);
        Mark();
        no.Client.Send(new BoolDataMessage(Opcodes.RiftPaymentAcceptedMessage) { Field0 = true });
        Thread.Sleep(300);
        ok &= Scenarios.Expect(no.Toon.GameAccount.BigPortalKey == 1, "a payment nobody asked for is ignored");
        no.Use(-1, portal);
        ok &= Scenarios.Expect(Got(no, m => m is PlayerIndexMessage { Id: (int)Opcodes.RiftPaymentWarningMessage, PlayerIndex: -1 }) &&
            no.Player.World == portal.World, "the portal asks them for a keystone first");
        no.Client.Send(new BoolDataMessage(Opcodes.RiftPaymentAcceptedMessage) { Field0 = true });
        ok &= Scenarios.Expect(s.WaitUntil(() => game.InGreaterRift(no.Player.World), TimeSpan.FromSeconds(15)) && no.Toon.GameAccount.BigPortalKey == 0 &&
            game.RiftHeroes.Contains((long)no.Toon.PersistentID), $"paying spends it and takes them in ({no.Player.World?.SNO})");

        // Someone who joins the game later teleports to a player in the rift: the same question, and the client repeats the teleport once paid.
        s.Join(gone, TimeSpan.FromSeconds(90));
        Mark();
        void Follow() => gone.Client.Send(new PlayerIndexMessage(Opcodes.TeleportToPlayerMessage) { PlayerIndex = yes.Player.PlayerIndex });
        Follow();
        ok &= Scenarios.Expect(Got(gone, m => m is PlayerIndexMessage { Id: (int)Opcodes.RiftPaymentWarningMessage } w && w.PlayerIndex == yes.Player.PlayerIndex) &&
            gone.Toon.GameAccount.BigPortalKey == 1, "teleporting into the rift asks for a keystone first");
        gone.Client.Send(new BoolDataMessage(Opcodes.RiftPaymentAcceptedMessage));
        Follow();
        ok &= Scenarios.Expect(s.WaitUntil(() => game.InGreaterRift(gone.Player.World), TimeSpan.FromSeconds(15)) && gone.Toon.GameAccount.BigPortalKey == 0,
            $"paying takes them to that player ({gone.Player.World?.SNO})");
        return ok;
    }

    static bool Kick(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 4, $"pvk{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var (a, b, c, d) = (s.Bots[0], s.Bots[1], s.Bots[2], s.Bots[3]);
        var ok = true;
        var marks = new Dictionary<Bot, GameMessage>();
        void Mark() { foreach (var bot in s.Bots) marks[bot] = bot.Client.MarkInbox(); }
        bool Has(Bot bot, Func<GameMessage, bool> which) => bot.Client.MessagesAfter(marks[bot]).Any(which);
        bool Got(Bot bot, Func<GameMessage, bool> which) => s.WaitUntil(() => Has(bot, which), Wait);
        bool Told(Bot bot, string text) => Got(bot, m => m is BroadcastTextMessage t && t.Field0.Contains(text));
        static Func<GameMessage, bool> About(Opcodes id, int index) => m => m is PlayerIndexMessage p && p.Id == (int)id && p.PlayerIndex == index;
        void Vote(Bot bot, bool yes) => bot.Client.Send(new BoolDataMessage(Opcodes.ClientVoteKickVote) { Field0 = yes });
        void Start(Bot bot, int index, string why) => bot.Client.Send(new VoteKickMessage(Opcodes.StartVoteKick)
            { PlayerIndexToKick = index, PlayerIndexInitiating = bot.Player.PlayerIndex, Message = why });

        // Adventure Mode with four players (#205): only the first one starts the open-world quest. Before, every join
        // advanced it, the third one ran its start again and drew the crypt portals a second time.
        ok &= Scenarios.Expect(game.CurrentQuest == 312429 && game.CurrentStep == 2 && !game.QuestManager.Quests[312429].Completed,
            $"four players in, the open-world quest was started once and still runs (step {game.CurrentStep}, completed {game.QuestManager.Quests[312429].Completed})");
        var crypt = game.GetWorld(WorldSno.trout_town).Portals
            .Where(p => p.Destination?.DestLevelAreaSNO is 154588 or 145182).DistinctBy(p => p.Position).ToList();
        int real = crypt.Count(p => p.Destination.DestLevelAreaSNO == 154588);
        ok &= Scenarios.Expect(crypt.Count > 0 && real == Math.Max(0, crypt.Count - 3),
            $"the crypt portals were drawn once: {real} of {crypt.Count} still lead to the crypt");

        // Party guide: the first player in, until they promote someone.
        long Hero(Bot bot) => (long)bot.Toon.PersistentID;
        bool GuideTold(Bot bot, Bot guide) => Got(bot, m => m is GameSyncedDataMessage g && g.SyncedData.PartyGuideHeroId == Hero(guide) && g.SyncedData.Act == 3000);
        ok &= Scenarios.Expect(game.Votes.Guide == a.Player && s.Bots.All(x => x.Client.Inbox.OfType<GameSyncedDataMessage>().Any(g => g.SyncedData.PartyGuideHeroId == Hero(a))),
            "the first player in is the party guide, and everyone is told on joining");
        void Promote(Bot by, Bot who)
        {
            uint id = 0;
            s.WaitUntil(() => who.Player.TryGetDynamicID(by.Player, out id), Wait);
            by.Client.Send(new ANNDataMessage(Opcodes.RequestPromoteToPartyGuide) { ActorID = id });
        }
        Mark();
        Promote(b, c);
        Thread.Sleep(300);
        ok &= Scenarios.Expect(game.Votes.Guide == a.Player, "only the guide can promote another player");
        Promote(a, d);
        ok &= Scenarios.Expect(s.Bots.All(x => GuideTold(x, d)) && game.Votes.Guide == d.Player, "Promote to Party Guide tells everyone the new guide");

        // Vote kick: A asks, B agrees, which is more than half of A, B and C.
        var (target, starter) = (d.Player.PlayerIndex, a.Player.PlayerIndex);
        Mark();
        a.Client.Send(new PlayerIndexMessage(Opcodes.TryVoteKick) { PlayerIndex = target });
        ok &= Scenarios.Expect(Got(a, About(Opcodes.CanVoteKick, target)), "Vote Kick is allowed, which opens the reason box");
        Start(a, target, "standing in town");
        ok &= Scenarios.Expect(new[] { b, c }.All(x => Got(x, m => m is VoteKickMessage { Id: (int)Opcodes.ServerVoteKickVote } v && v.PlayerIndexToKick == target &&
            v.PlayerIndexInitiating == starter && v.Message == "standing in town")), "the other players are asked, with the reason");
        ok &= Scenarios.Expect(!new[] { a, d }.Any(x => Has(x, m => m is VoteKickMessage)) && Got(a, m => m is PlayerKickTimerMessage t && t.LastKickAttempt > 0),
            "the target and the player asking are not; the latter's cooldown starts");
        Start(b, c.Player.PlayerIndex, "");
        ok &= Scenarios.Expect(Told(b, "already in progress"), "one kick vote at a time");
        Vote(d, false); // no vote for the target
        Vote(b, true);
        ok &= Scenarios.Expect(new[] { a, b, c }.All(x => Got(x, About(Opcodes.VoteKickPassed, target))) &&
            Got(d, m => m is QuitGameMessage { Reason: QuitGameMessage.RemovedFromGame }), "a majority passes it: everyone is told and the target is removed");
        ok &= Scenarios.Expect(s.WaitUntil(() => game.Players.Count == 3, TimeSpan.FromSeconds(12)), $"the kicked hero left the game ({game.Players.Count} players)");
        ok &= Scenarios.Expect(new[] { a, b, c }.All(x => GuideTold(x, a)) && game.Votes.Guide == a.Player, "the guide having left, the first player is the guide again");

        target = c.Player.PlayerIndex;
        Mark();
        a.Client.Send(new PlayerIndexMessage(Opcodes.TryVoteKick) { PlayerIndex = target });
        ok &= Scenarios.Expect(Told(a, "cannot start another"), "the same player has to wait before another vote");
        Start(b, target, "");
        ok &= Scenarios.Expect(Got(a, m => m is VoteKickMessage), "another player can start one");
        Vote(a, false);
        ok &= Scenarios.Expect(new[] { a, b }.All(x => Got(x, About(Opcodes.VoteKickFailed, target))) && game.Players.Count == 3, "without a majority it fails and the target stays");

        var answer = PartyVotes.KickAnswerTime;
        PartyVotes.KickAnswerTime = TimeSpan.FromSeconds(1);
        Mark();
        Start(c, b.Player.PlayerIndex, "");
        ok &= Scenarios.Expect(Got(a, m => m is VoteKickMessage) && Got(a, About(Opcodes.VoteKickFailed, b.Player.PlayerIndex)), "a vote nobody answers fails");
        PartyVotes.KickAnswerTime = answer;

        // Two players left: no vote kick, but the party leader's "Kick from Party" needs no vote.
        c.Leave();
        s.WaitUntil(() => game.Players.Count == 2, Wait);
        Mark();
        Start(b, a.Player.PlayerIndex, "");
        ok &= Scenarios.Expect(Told(b, "three players"), "two players cannot vote");
        Mark();
        var party = new DiIiS_NA.LoginServer.ChannelSystem.Channel(null);
        party.SetOwner(b.Bnet);
        party.Members[a.Bnet] = null;
        b.Bnet.PartyChannel = party;
        Start(b, a.Player.PlayerIndex, "");
        ok &= Scenarios.Expect(Got(a, m => m is QuitGameMessage { Reason: QuitGameMessage.RemovedFromGame }), "the party leader's kick removes the member without a vote");
        return ok;
    }
    /// <summary>
    /// A public game (#205): the 2.8.0 client takes its game session for public only if it created or found the game
    /// itself, or on OpenedGameToPublicMessage (388). Without it a member who followed the leader in never got
    /// Promote to Party Guide after being promoted.
    /// </summary>
    static bool PublicGame(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"pvp{Guid.NewGuid():N}"), act: 3000);
        var game = s.Game;
        var (a, b) = (s.Bots[0], s.Bots[1]);
        static bool Opened(Bot bot, GameMessage mark, bool leader) => bot.Client.MessagesAfter(mark)
            .Any(m => m is OpenGameToPublicMessage { Id: (int)Opcodes.OpenedGameToPublicMessage } p && p.Field1 == leader);
        var ok = true;

        s.Join(a, TimeSpan.FromSeconds(90)); // no battle.net game session: a private game, as far as it knows
        Thread.Sleep(300);
        ok &= Scenarios.Expect(!Opened(a, null, false), "a player who is not in a public battle.net game is not told it is public");

        var listed = (DiIiS_NA.LoginServer.GamesSystem.GameDescriptor)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(DiIiS_NA.LoginServer.GamesSystem.GameDescriptor));
        listed.DynamicId = (ulong)game.GameId;
        listed.Public = true;
        OfflineBattleClient.LogIn(b.Toon);
        b.Toon.GameAccount.EnterGameSession(listed);
        var markA = a.Client.MarkInbox();
        s.Join(b, TimeSpan.FromSeconds(90));
        ok &= Scenarios.Expect(s.WaitUntil(() => Opened(b, null, false), Wait) && !Opened(a, markA, false),
            "joining a public game tells the joining player's client the game is public (388), and nobody else");

        markA = a.Client.MarkInbox();
        var markB = b.Client.MarkInbox();
        a.Client.Send(new OpenGameToPublicMessage { Field0 = "", Field1 = true });
        ok &= Scenarios.Expect(s.WaitUntil(() => Opened(a, markA, true) && Opened(b, markB, false), Wait),
            "Make Game Public answers the player who asked and tells the others too");
        b.Toon.GameAccount.LeaveGameSession(listed.DynamicId);
        return ok;
    }
}
