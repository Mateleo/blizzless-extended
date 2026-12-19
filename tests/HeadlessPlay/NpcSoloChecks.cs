using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Trade;

namespace HeadlessPlay;

/// <summary>
/// The NPC menu, solo and portrait messages of the 2.8.0 client (#184, docs/client-message-coverage.md): clicking an NPC's
/// portrait to talk (164) or shop (165), travelling to another act (404), ending the game (403), summoning the vanity
/// pet (478), the solo soft pause (473), dismissing a helper (109) and dropping an item on a portrait (118).
/// </summary>
internal static class NpcSoloChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    public static bool Run(Options o) => Adventure(o) & ActTravel(o) & Party(o);

    static bool Adventure(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"nps{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var game = s.Game;
        var ok = true;

        // 164 / 165: a vendor's portrait talks (its menu) and sells (its shop window), only while the hero is near.
        var vendor = player.World.Actors.Values.OfType<Vendor>().FirstOrDefault(v => v is not Kadala && v is not HiddenVendor);
        if (!(ok &= Scenarios.Expect(vendor != null, "a vendor in New Tristram"))) return false;
        player.Teleport(new Vector3D(vendor.Position.X + 5f, vendor.Position.Y, vendor.Position.Z));
        s.WaitUntil(() => vendor.TryGetDynamicID(player, out _), Wait);
        vendor.TryGetDynamicID(player, out var vendorId);
        player.SelectedNPC = null;
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new ANNDataMessage(Opcodes.NPCTalkRequestMessage) { ActorID = vendorId });
        // as clicking the NPC: its menu, its only conversation, or a vendor's shop
        ok &= Scenarios.Expect(s.WaitUntil(() => player.SelectedNPC == vendor && bot.Client.MessagesAfter(mark).Any(m => m is NPCInteractOptionsMessage menu && menu.ActorID == vendorId || m is PlayConvLineMessage or OpenTradeWindowMessage), Wait),
            $"clicking the portrait of {vendor.Name} talks to it");
        player.SelectedNPC = null;
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new ANNDataMessage(Opcodes.NPCVendorRequestMessage) { ActorID = vendorId });
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m is OpenTradeWindowMessage) && player.SelectedNPC == vendor, Wait),
            "the menu's shop button opens the shop window and selects the vendor");
        player.SelectedNPC = null;
        player.Teleport(new Vector3D(vendor.Position.X + 200f, vendor.Position.Y, vendor.Position.Z));
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new ANNDataMessage(Opcodes.NPCVendorRequestMessage) { ActorID = vendorId });
        bot.Client.Send(new ANNDataMessage(Opcodes.NPCTalkRequestMessage) { ActorID = vendorId });
        Thread.Sleep(500);
        ok &= Scenarios.Expect(!bot.Client.MessagesAfter(mark).Any(m => m is OpenTradeWindowMessage || m is NPCInteractOptionsMessage or PlayConvLineMessage) && player.SelectedNPC == null,
            "a vendor 200 yards away neither talks nor sells");

        // 473: solo, a menu is open: the game stands still until it closes, and the client is told.
        var tick = game.TickCounter;
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new BoolDataMessage(Opcodes.RequestSoftPauseStateChangeMessage) { Field0 = true });
        ok &= Scenarios.Expect(s.WaitUntil(() => game.SoftPaused && bot.Client.MessagesAfter(mark).Any(m => m is BoolDataMessage { Id: (int)Opcodes.SoftPauseStateMessage, Field0: true }), Wait),
            "a solo soft pause stops the game and is confirmed to the client");
        Thread.Sleep(300);
        var held = game.TickCounter;
        var actions = 0;
        game.EnqueueTickAction(() => actions++);
        Thread.Sleep(600);
        ok &= Scenarios.Expect(actions == 0, $"nothing queued for the game tick runs while it is soft paused (ran {actions}, ticks {tick} -> {held})");
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new BoolDataMessage(Opcodes.RequestSoftPauseStateChangeMessage) { Field0 = false });
        ok &= Scenarios.Expect(s.WaitUntil(() => !game.SoftPaused && actions == 1 &&
                bot.Client.MessagesAfter(mark).Any(m => m is BoolDataMessage { Id: (int)Opcodes.SoftPauseStateMessage, Field0: false }), Wait),
            "closing the menu resumes the game and is confirmed to the client");

        // 478: the vanity pet comes back to the hero's side; an actor that is not the worn pet changes nothing.
        var gbid = ItemGenerator.Items.Keys.FirstOrDefault(g => Player.CosmeticSlot(g) == 3 && Player.CosmeticPetActor(g) != 0);
        ok &= Scenarios.Expect(gbid != 0, "a cosmetic pet");
        player.SetCosmetic(3, gbid);
        var petSno = (int)Player.CosmeticPetActor(gbid);
        IEnumerable<CosmeticPet> Pets() => player.Followers.Keys.Select(player.World.GetActorByGlobalId).OfType<CosmeticPet>();
        ok &= Scenarios.Expect(s.WaitUntil(() => Pets().Count() == 1, Wait), "wearing a pet summons it");
        var first = Pets().First();
        bot.Client.Send(new SNODataMessage(Opcodes.SummonVanityPet) { Field0 = petSno + 1 });
        Thread.Sleep(300);
        ok &= Scenarios.Expect(Pets().Count() == 1 && Pets().First() == first, "summoning an actor that is not the worn pet changes nothing");
        player.Teleport(new Vector3D(vendor.Position.X + 5f, vendor.Position.Y, vendor.Position.Z));
        bot.Client.Send(new SNODataMessage(Opcodes.SummonVanityPet) { Field0 = petSno });
        ok &= Scenarios.Expect(s.WaitUntil(() => Pets().Count() == 1 && Pets().First() != first, Wait), "summoning the worn pet brings a fresh one (one pet only)");
        player.SetCosmetic(3, -1);

        // 109: dismissing the follower (a hireling) sends it away; the cosmetic pet is not a helper to dismiss.
        var hireling = new Templar(player.World, ActorSno._hireling_templar, new TagMap());
        hireling.SetUpAttributes(player);
        hireling.GBHandle.Type = 4;
        hireling.GBHandle.GBID = StringHashHelper.HashItemName("Templar");
        hireling.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
        hireling.Attributes[GameAttributes.Pet_Type] = 1;
        hireling.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
        hireling.EnterWorld(player.Position);
        player.ActiveHireling = hireling;
        s.WaitUntil(() => hireling.TryGetDynamicID(player, out _), Wait);
        var helperId = hireling.DynamicID(player);
        ok &= Scenarios.Expect(player.ActiveHireling == hireling && helperId != 0, "a hireling follows the hero");
        bot.Client.Send(new HelperDetachMessage(Opcodes.HelperDetachMessage) { annHelper = helperId });
        ok &= Scenarios.Expect(s.WaitUntil(() => player.ActiveHireling == null, Wait), "dismissing the helper sends the hireling away");

        // 404: the Adventure Mode hub has no campaign acts to travel between.
        var actNow = game.CurrentAct;
        bot.Client.Send(new SNODataMessage(Opcodes.ActTransitionRequestMessagge) { Field0 = 100 });
        Thread.Sleep(500);
        ok &= Scenarios.Expect(game.CurrentAct == actNow, $"act travel is ignored in Adventure Mode (act {game.CurrentAct})");

        // 403: end game: this hero is told to leave.
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new SNODataMessage(Opcodes.GameEndRequestMessageg) { Field0 = 0 });
        return ok & Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m is QuitGameMessage { Reason: QuitGameMessage.LeftGame }), Wait),
            "the NPC menu's end game sends the hero back to the menus");
    }

    static bool ActTravel(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"npa{Guid.NewGuid():N}"), act: 0);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var game = s.Game;
        var ok = true;
        bot.Client.Send(new SNODataMessage(Opcodes.ActTransitionRequestMessagge) { Field0 = 77 });
        Thread.Sleep(500);
        ok &= Scenarios.Expect(game.CurrentAct == 0, $"travel to something that is no act is ignored (act {game.CurrentAct})");
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new SNODataMessage(Opcodes.ActTransitionRequestMessagge) { Field0 = 100 });
        ok &= Scenarios.Expect(s.WaitUntil(() => game.CurrentAct == 100 && bot.Client.MessagesAfter(mark).Any(m => m is ActTransitionMessage { Act: 100 }), Wait),
            $"the NPC menu travels to Act II (act {game.CurrentAct})");
        ok &= Scenarios.Expect(s.WaitUntil(() => bot.Player?.World?.SNO == game.StartingWorldSno && game.CurrentQuest == game.QuestsOrder[0], Wait),
            $"the hero lands in Act II's hub at its first quest (world {bot.Player?.World?.SNO}, quest {game.CurrentQuest})");
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new SNODataMessage(Opcodes.ActTransitionRequestMessagge) { Field0 = 100 });
        Thread.Sleep(500);
        return ok & Scenarios.Expect(!bot.Client.MessagesAfter(mark).Any(m => m is ActTransitionMessage), "travelling to the act the game is in does nothing");
    }

    static bool Party(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"npp{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (a, b) = (s.Bots[0], s.Bots[1]);
        var ok = true;

        // 473: with company in the game nothing pauses.
        var mark = a.Client.MarkInbox();
        a.Client.Send(new BoolDataMessage(Opcodes.RequestSoftPauseStateChangeMessage) { Field0 = true });
        ok &= Scenarios.Expect(s.WaitUntil(() => a.Client.MessagesAfter(mark).Any(m => m is BoolDataMessage { Id: (int)Opcodes.SoftPauseStateMessage, Field0: false }), Wait) && !s.Game.SoftPaused,
            "a party game does not soft pause (the answer is off)");

        // 118: an item dropped on a party member's portrait asks that hero to trade.
        s.WaitUntil(() => b.Player.TryGetDynamicID(a.Player, out _), Wait);
        b.Player.TryGetDynamicID(a.Player, out var bId);
        a.Player.Teleport(b.Player.Position);
        mark = b.Client.MarkInbox();
        a.Client.Send(new ANNDataMessage(Opcodes.TryPortraitDropMessage) { ActorID = bId });
        ok &= Scenarios.Expect(s.WaitUntil(() => b.Client.MessagesAfter(mark).Any(m => m is TradeMessage { MessageType: (int)PlayerTrade.Type.Request }) && a.Player.Trade != null, Wait),
            "dropping an item on a portrait sends that hero a trade request");
        a.Player.Trade?.Cancel(a.Player);
        return ok;
    }
}
