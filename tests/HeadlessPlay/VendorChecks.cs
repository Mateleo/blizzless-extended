using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Trade;

namespace HeadlessPlay;

/// <summary>
/// Gold a vendor and a repair take match what the 2.8.0 client shows: an item sells for 4% of its value (75% of that
/// when inferior, 125% when superior), buying it back costs the same,
/// repairs cost (1 - durability) x value x 2% below item level 50, and the single-item repair slot works.
/// </summary>
internal static class VendorChecks
{
    static Item Weapon(Player player)
    {
        for (var n = 0; n < 500; n++)
        {
            var item = ItemGenerator.GenerateRandomEquip(player, 40, 3, 6, ownerClass: player.Toon.Class, canBeUnidentified: false);
            if (item != null && Item.IsWeapon(item.ItemType) && !Item.Is2H(item.ItemType) && item.Attributes[GameAttributes.Durability_Max] > 0 &&
                item.Attributes[GameAttributes.Sockets] == 0 && item.ItemDefinition.SellOverrideCost <= 0 &&
                item.ItemDefinition.ItemLevel < 50 && item.GetPrice() >= 1000)
                return item;
        }
        return null;
    }

    static uint Reveal(Session s, Player player, Item item)
    {
        s.WaitUntil(() => item.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
        item.TryGetDynamicID(player, out var id);
        return id;
    }

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"vnd{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var inv = player.Inventory;
        inv.AddGoldAmount(1_000_000);

        var vendor = player.World.Actors.Values.OfType<Vendor>().FirstOrDefault();
        if (!Scenarios.Expect(vendor != null, "a vendor in New Tristram")) return false;
        player.SelectedNPC = vendor;

        var item = Weapon(player);
        if (!Scenarios.Expect(item != null, "a one-handed weapon")) return false;
        int price = item.GetPrice(), sell = item.SellValue(), quality = item.Attributes[GameAttributes.Item_Quality_Level];
        float factor = quality switch { 0 => 0.75f, 2 => 1.25f, _ => 1f }; // inferior, superior
        int expectedSell = Math.Max(1, (int)Math.Floor((int)Math.Floor(price * 0.04f + 0.5f) * factor + 0.5f));
        var ok = Scenarios.Expect(sell == expectedSell, $"a quality {quality} item worth {price} sells for {expectedSell} ({sell})");

        inv.PickUp(item);
        var id = Reveal(s, player, item);
        var gold = inv.GetGoldAmount();
        bot.Client.Send(new RequestSellItemMessage(id));
        ok &= Scenarios.Expect(s.WaitUntil(() => inv.GetGoldAmount() == gold + sell, TimeSpan.FromSeconds(5)),
            $"selling pays {sell} (gold {gold} -> {inv.GetGoldAmount()})");
        ok &= Scenarios.Expect(s.WaitUntil(() => inv.GetBuybackItems().Contains(item), TimeSpan.FromSeconds(5)), "the sold item is in the buyback tab");

        gold = inv.GetGoldAmount();
        id = Reveal(s, player, item);
        bot.Client.Send(new RequestBuyItemMessage(id));
        ok &= Scenarios.Expect(s.WaitUntil(() => inv.GetBackPackItems().Contains(item), TimeSpan.FromSeconds(5)) && inv.GetGoldAmount() == gold - sell,
            $"buying it back costs the {sell} it sold for (gold {gold} -> {inv.GetGoldAmount()})");

        // half durability, item level below 50: (1 - 0.5) x value x 0.02, rounded
        int max = item.Attributes[GameAttributes.Durability_Max];
        item.Attributes[GameAttributes.Durability_Cur] = max / 2 / 10 * 10;
        float fraction = (float)(max / 2 / 10) / (max / 10);
        int expected = Math.Max(1, (int)((1f - fraction) * item.BuyValue() * 0.02f + 0.5f));
        ok &= Scenarios.Expect(item.RepairCost(0) == expected, $"repair cost {item.RepairCost(0)}, expected {expected} (value {item.BuyValue()}, durability {fraction:0.00})");

        gold = inv.GetGoldAmount();
        id = Reveal(s, player, item);
        bot.Client.Send(new ANNDataMessage(Opcodes.RepairMessage) { ActorID = id });
        ok &= Scenarios.Expect(s.WaitUntil(() => item.Attributes[GameAttributes.Durability_Cur] == max, TimeSpan.FromSeconds(5)) && inv.GetGoldAmount() == gold - expected,
            $"the repair slot repairs the item for {expected} (gold {gold} -> {inv.GetGoldAmount()}, durability {item.Attributes[GameAttributes.Durability_Cur]}/{max})");

        item.Attributes[GameAttributes.Durability_Cur] = max / 2 / 10 * 10;
        gold = inv.GetGoldAmount();
        bot.Client.Send(new SimpleMessage(Opcodes.RepairAllMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => item.Attributes[GameAttributes.Durability_Cur] == max, TimeSpan.FromSeconds(5)) && inv.GetGoldAmount() == gold - expected,
            $"Repair All charges {expected} for it (gold {gold} -> {inv.GetGoldAmount()})");
        return ok;
    }

    /// <summary>
    /// Boss vote: a decline offers the players who accepted "Continue without ..."; Continue takes only them in,
    /// a vote everyone declines closes, and one everyone accepts takes everyone in.
    /// </summary>
    public static bool BossVote(Options o)
    {
        const int leoric = 159592;
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"bvt{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var (yes, no) = (s.Bots[0], s.Bots[1]);
        var start = no.Player.World;

        void Offer()
        {
            lock (RiftPartyChecks.UpdateLock.GetValue(game)!) game.OfferBossEncounter(leoric, yes.Player);
        }

        Offer();
        bool Asked(Bot bot, Opcodes how) => s.WaitUntil(() => bot.Client.Inbox.Any(m => m.Id == (int)how), TimeSpan.FromSeconds(5));
        var asked = Scenarios.Expect(Asked(yes, Opcodes.BossStartEncounterMessage) && Asked(no, Opcodes.BossJoinEncounterMessage),
            "the player at the portal is asked to start the fight, the other to join it");
        var mark = yes.Client.MarkInbox();
        yes.Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossStartAcceptMessage });
        yes.Client.Send(new SimpleMessage(Opcodes.BossStartDeclinedMessage)); // the client sends this after an accept too
        no.Client.Send(new SimpleMessage(Opcodes.BossJoinDeclinedMessage));
        var mask = 1 << no.Player.PlayerIndex;
        var ok = Scenarios.Expect(s.WaitUntil(() => yes.Client.MessagesAfter(mark).OfType<IntDataMessage>()
                .Any(m => m.Id == (int)Opcodes.BossEncounterOneDeclinedMessage && m.Field0 == mask), TimeSpan.FromSeconds(5)),
            $"the accepting player is asked to continue without the other (mask {mask})");
        yes.Client.Send(new SimpleMessage(Opcodes.BossVoteContinueMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => yes.Player.World?.SNO == WorldSno.a1trdun_king_level08, TimeSpan.FromSeconds(15)),
            $"Continue takes the accepting player to Leoric's crypt ({yes.Player.World?.SNO})");
        ok &= Scenarios.Expect(no.Player.World == start, $"the declining player stays ({no.Player.World?.SNO})");

        // Decline in the start window (299) is an answer too, not a wait for the 60 s to run out.
        Offer();
        mark = no.Client.MarkInbox();
        no.Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossJoinAcceptMessage });
        yes.Client.Send(new SimpleMessage(Opcodes.BossStartDeclinedMessage));
        ok &= asked & Scenarios.Expect(s.WaitUntil(() => no.Client.MessagesAfter(mark).OfType<IntDataMessage>()
                .Any(m => m.Id == (int)Opcodes.BossEncounterOneDeclinedMessage && m.Field0 == 1 << yes.Player.PlayerIndex), TimeSpan.FromSeconds(5)),
            "the starter's decline asks the other player to continue without them");
        no.Client.Send(new SimpleMessage(Opcodes.BossVoteCancelMessagge));
        ok &= Scenarios.Expect(s.WaitUntil(() => !game.CurrentEncounter.Activated, TimeSpan.FromSeconds(5)), "Cancel closes the vote");

        Offer();
        var marks = s.Bots.Select(b => b.Client.MarkInbox()).ToList();
        foreach (var bot in s.Bots) bot.Client.Send(new SimpleMessage(Opcodes.BossJoinDeclinedMessage));
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Bots.Select((b, i) => b.Client.MessagesAfter(marks[i])
                .Any(m => m.Id == (int)Opcodes.BossEncounterCanceledMessagge)).All(x => x), TimeSpan.FromSeconds(5)),
            "a vote everyone declines is cancelled for everyone");

        // As the real client does: accept, then the window-closed message. Everyone accepting takes everyone in.
        Offer();
        foreach (var bot in s.Bots)
        {
            bot.Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossJoinAcceptMessage });
            bot.Client.Send(new SimpleMessage(Opcodes.BossJoinDeclinedMessage));
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => no.Player.World?.SNO == WorldSno.a1trdun_king_level08, TimeSpan.FromSeconds(15)),
            $"when everyone accepts, everyone enters ({no.Player.World?.SNO})");
        return ok;
    }
}
