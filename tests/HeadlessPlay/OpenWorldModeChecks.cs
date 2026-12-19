using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

/// <summary>
/// The Adventure Mode requests of #187: Orek's "Close Greater Rift" (332), "Enter Boss Room" on the rift HUD (486) and
/// the game reset window (offer 488, accept 489, the others' countdown 490 and their accept 491).
/// </summary>
internal static class OpenWorldModeChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(10), Built = TimeSpan.FromSeconds(60);
    const WorldSno Hub = WorldSno.x1_tristram_adventure_mode_hub;

    public static bool Run(Options o) => Solo(o) & Party(o);

    static bool Solo(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"owm{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (game, bot, player) = (s.Game, s.Bot0, s.Bot0.Player);
        var gate = RiftPartyChecks.UpdateLock.GetValue(game)!;
        var ok = true;
        EndgameChecks.LevelTo(player, 70);
        void Open(int tier) => bot.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = tier });
        Actor Portal(ActorSno sno) => game.GetWorld(Hub).GetActorsBySNO(sno).FirstOrDefault(p => p.Visible);
        Monster Guardian() => new[] { game.WorldOfPortalNephalem, game.WorldOfPortalNephalemSec }.Where(w => w != WorldSno.__NONE)
            .Select(game.GetWorldIfLoaded).Where(w => w != null).SelectMany(w => w.Monsters)
            .FirstOrDefault(m => !m.Dead && m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
        // Orek's menu as the client gets it: does it list "Close Greater Rift" (type 11)?
        bool CloseOffered()
        {
            var mark = bot.Client.MarkInbox();
            lock (gate) game.GetWorld(Hub).GetActorBySNO(ActorSno._x1_lr_nephalem).OnTargeted(player, new TargetMessage());
            return s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>().Any(m =>
                m.tNPCInteraction.Any(i => i?.Type == NPCInteractionType.CloseGreaterRift)), TimeSpan.FromSeconds(2));
        }

        // The client reads the window's mode and countdown at fixed places of the synced data: +16 and +28, after a 5-bit flag.
        var wire = new GameBitBuffer(1024);
        new GameSyncedData { OpenWorldMode = 3, OpenWorldTransitionTime = 777, LootRunOpen = 12, TeamWins = new int[2], TeamScore = new int[2],
            PVPGameResult = new int[2], TiredRiftPaticipatingHeroID = new long[4] }.Encode(wire);
        wire.Position = 5;
        var ints = Enumerable.Range(0, 12).Select(_ => wire.ReadInt(32)).ToArray();
        ok &= Scenarios.Expect(ints[3] == 3 && ints[6] == 777 && ints[11] == 12, "201: mode, countdown and Greater Rift level where the 2.8.0 client reads them");

        // 332
        ok &= Scenarios.Expect(!CloseOffered(), "332: no Greater Rift, no 'Close Greater Rift' in Orek's menu");
        bot.Toon.GameAccount.BigPortalKey = 2;
        Open(0);
        if (!Scenarios.Expect(s.WaitUntil(() => Portal(ActorSno._x1_openworld_tiered_rifts_portal) != null, Built), "332: the Greater Rift is open")) return false;
        ok &= Scenarios.Expect(CloseOffered(), "332: Orek offers to close the Greater Rift");
        var closed = bot.Client.MarkInbox();
        bot.Client.Send(new SimpleMessage(Opcodes.CloseGreaterRiftMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => !game.ActiveNephalemPortal && !game.NephalemGreater && Portal(ActorSno._x1_openworld_tiered_rifts_portal) == null, Wait),
            "332: closing it ends the rift and its portal");
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(closed).OfType<GameSyncedDataMessage>().Any(m => m.SyncedData.LootRunOpen == -1), Wait) &&
            !player.Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] && player.Attributes[GameAttributes.Banner_Usable],
            "332: the client hears that no Greater Rift is open");
        ok &= Scenarios.Expect(!CloseOffered(), "332: the menu entry is gone again");
        Open(0);
        ok &= Scenarios.Expect(s.WaitUntil(() => Portal(ActorSno._x1_openworld_tiered_rifts_portal) != null, Built), "332: the obelisk opens the next Greater Rift");
        bot.Client.Send(new SimpleMessage(Opcodes.CloseGreaterRiftMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => !game.ActiveNephalemPortal, Wait), "332: closed again");

        // 486
        Open(-1);
        if (!RiftPartyChecks.Enter(s, bot, ActorSno._x1_openworld_lootrunportal, "486")) return false;
        bot.Client.Send(new SimpleMessage(Opcodes.DungeonFinderBossStart));
        ok &= Scenarios.Expect(!s.WaitUntil(() => Guardian() != null || game.ActiveNephalemKilledMobs, TimeSpan.FromSeconds(1)), "486: no guardian before the progress bar is full");
        lock (gate) game.ActiveNephalemProgress = 651;
        bot.Client.Send(new SimpleMessage(Opcodes.DungeonFinderBossStart));
        Monster guardian = null;
        if (!Scenarios.Expect(s.WaitUntil(() => (guardian = Guardian()) != null, Wait), "486: with a full bar the guardian comes")) return false;
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(guardian.Position, player.Position) < 60f && game.ActiveNephalemKilledMobs, "486: beside the player, and once");
        lock (gate)
        {
            guardian.Attributes[GameAttributes.God] = true;
            player.Attributes[GameAttributes.God] = true;
            player.ChangeWorld(game.GetWorld(Hub), game.StartPosition);
        }
        s.WaitUntil(() => player.World.SNO == Hub && !player.BetweenWorlds, Wait);
        bot.Client.Send(new SimpleMessage(Opcodes.DungeonFinderBossStart));
        ok &= Scenarios.Expect(s.WaitUntil(() => player.World == guardian.World && !player.BetweenWorlds, Wait) &&
            MovementHelpers.GetDistance(guardian.Position, player.Position) < 60f && guardian.World.Monsters.Count(m => !m.Dead && m.Attributes[GameAttributes.Is_Loot_Run_Boss]) == 1,
            "486: from town it takes the player to the same guardian");

        // 488 and 489, from the rift
        var fields = game.GetWorld(WorldSno.trout_town);
        var bounties = game.QuestManager.Bounties.ToArray();
        var errors = BotLogTarget.ErrorCount;
        var mark = bot.Client.MarkInbox();
        ok &= Scenarios.Expect(game.Modes.Offer(player, OpenWorldModes.GameReset) == null && s.WaitUntil(() => bot.Client.MessagesAfter(mark)
            .OfType<OpenWorldModeChangeMessage>().Any(m => m.Id == (int)Opcodes.OpenWorldModeChangeMessagePromt && m.Mode == OpenWorldModes.GameReset), Wait),
            "488: the player gets the Game Reset window");
        ok &= Scenarios.Expect(game.ActiveNephalemPortal && player.World.SNO != Hub, "488: the offer alone resets nothing");
        bot.Client.Send(new OpenWorldModeChangeMessage(Opcodes.OpenWorldModeChangeMessageRequest) { Mode = OpenWorldModes.GameReset, Act = -1, Param = -1 });
        ok &= Scenarios.Expect(s.WaitUntil(() => player.World?.SNO == Hub && !player.BetweenWorlds && !game.ActiveNephalemPortal, Wait), "489: accepting takes the player to town and ends the rift");
        ok &= Scenarios.Expect(s.WaitUntil(() => game.CurrentStep == 2 && game.GetWorldIfLoaded(WorldSno.trout_town) is { } again && again != fields, Built),
            "489: the world is a new one");
        ok &= Scenarios.Expect(game.QuestManager.Bounties.Count == bounties.Length && !game.QuestManager.Bounties.Intersect(bounties).Any(), "489: with new bounties");
        // The client keeps its old bounties unless the act changes.
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<ActTransitionMessage>().Select(m => m.Act).SequenceEqual(new[] { 0, 3000 }) &&
            game.QuestManager.Bounties.All(b => bot.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>().Any(m => m.snoQuest == b.BountySNOid)), Wait),
            "489: the client hears of both");
        lock (gate) player.ChangeWorld(game.GetWorld(WorldSno.trout_town), game.GetWorld(WorldSno.trout_town).Monsters.First().Position);
        ok &= Scenarios.Expect(s.WaitUntil(() => player.World.SNO != Hub && !player.BetweenWorlds && player.World.Monsters.Any(), Built), $"489: the new world is playable ({player.World.SNO})");
        var bad = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
        ok &= Scenarios.Expect(bad.Length == 0, $"489: no errors ({string.Join(" | ", bad.Take(3))})");
        return ok;
    }

    static bool Party(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 3, $"owp{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var (guide, second, third) = (s.Bots[0], s.Bots[1], s.Bots[2]);
        var ok = true;
        var marks = new Dictionary<Bot, GameMessage>();
        void Ask(Bot bot, int mode)
        {
            foreach (var b in s.Bots) marks[b] = b.Client.MarkInbox();
            bot.Client.Send(new OpenWorldModeChangeMessage(Opcodes.OpenWorldModeChangeMessageRequest) { Mode = mode, Act = -1, Param = -1 });
        }
        // The window's text and countdown come from the synced data, so that has to arrive before it.
        bool Asked(Bot bot, int mode) => s.WaitUntil(() =>
        {
            var after = bot.Client.MessagesAfter(marks[bot]).ToList();
            var window = after.FindIndex(m => m is PlayerIndexMessage { Id: (int)Opcodes.OpenWorldModeChangeMessage } i && i.PlayerIndex == guide.Player.PlayerIndex);
            return window >= 0 && after.Take(window).OfType<GameSyncedDataMessage>().LastOrDefault() is { } state && state.SyncedData.OpenWorldMode == mode &&
                Math.Abs(state.SyncedData.OpenWorldTransitionTime - game.TickCounter - 60 * OpenWorldModes.AnswerTime.TotalSeconds) < 300;
        }, Wait);
        bool Reset(Bot bot) => s.WaitUntil(() => bot.Client.MessagesAfter(marks[bot]).OfType<ActTransitionMessage>().Any(), Built);

        Ask(second, OpenWorldModes.GameReset);
        ok &= Scenarios.Expect(!s.WaitUntil(() => game.Modes.TransitionTick != null, TimeSpan.FromSeconds(1)), "489: only the party guide can reset the game");
        Ask(guide, OpenWorldModes.GameReset);
        ok &= Scenarios.Expect(Asked(second, OpenWorldModes.GameReset) & Asked(third, OpenWorldModes.GameReset), "490: the others see who started it, and a countdown");
        second.Client.Send(new SimpleMessage(Opcodes.OpenWorldModeChangeAcceptMessage));
        Thread.Sleep(500);
        guide.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1 });
        Thread.Sleep(500);
        ok &= Scenarios.Expect(!game.RiftOpening && !game.ActiveNephalemPortal, "490: no rift opens while a reset is pending");
        ok &= Scenarios.Expect(game.Modes.TransitionTick != null, "491: one of two accepts: still waiting for the other");
        third.Client.Send(new SimpleMessage(Opcodes.OpenWorldModeChangeAcceptMessage));
        ok &= Scenarios.Expect(s.Bots.All(Reset) && game.Modes.TransitionTick == null, "491: everyone accepted: the game resets at once");

        // Nobody answers: the countdown does it. This mode opens a Nephalem Rift as well.
        OpenWorldModes.AnswerTime = TimeSpan.FromSeconds(3);
        try
        {
            s.WaitUntil(() => game.CurrentStep == 2, Built);
            Ask(guide, OpenWorldModes.NephalemRift);
            ok &= Scenarios.Expect(s.Bots.All(Reset), "490: without an answer the reset comes when the countdown ends");
            ok &= Scenarios.Expect(s.WaitUntil(() => game.GetWorld(Hub).GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).Any(p => p.Visible), Built),
                "489: the Nephalem Rift mode opens a rift");

            OpenWorldModes.AnswerTime = TimeSpan.FromSeconds(30);
            Ask(guide, OpenWorldModes.Bounty);
            ok &= Scenarios.Expect(Asked(second, OpenWorldModes.Bounty), "490: bounty mode");
            guide.Client.Dispose();
            ok &= Scenarios.Expect(s.WaitUntil(() => game.Players.Count == 2 && game.Modes.TransitionTick == null, Built), "490: the guide leaves: no reset");
        }
        finally { OpenWorldModes.AnswerTime = TimeSpan.FromSeconds(60); }
        return ok;
    }
}
