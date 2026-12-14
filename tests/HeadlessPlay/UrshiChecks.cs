using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

internal static class UrshiChecks
{
    internal static bool Upgrade(Session s, Bot bot, Item gem, bool success)
    {
        var p = bot.Player;
        if (!s.WaitUntil(() => gem.TryGetDynamicID(p, out _), TimeSpan.FromSeconds(4))) return Scenarios.Expect(false, "gem revealed");
        var id = gem.DynamicID(p);
        var before = gem.Attributes[GameAttributes.Jewel_Rank];
        var used = p.Attributes[GameAttributes.Jewel_Upgrades_Used];
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new JewelUpgradeMessage { ActorID = id });
        var result = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<JewelUpgradeResultsMessage>()
            .Any(m => m.ActorID == id && m.Field1 == (success ? 1 : 0)), TimeSpan.FromSeconds(4));
        var rank = gem.Attributes[GameAttributes.Jewel_Rank];
        // The client shows the gem's rank from the attribute, not from the result message.
        var shown = !success || s.WaitUntil(() => bot.Client.MessagesAfter(mark).SelectMany(m => m switch
            {
                AttributeSetValueMessage one when one.ActorID == id => new[] { one.Attribute },
                AttributesSetValuesMessage many when many.ActorID == id => many.atKeyVals,
                _ => Array.Empty<NetAttributeKeyValue>(),
            }).Any(kv => kv.Attribute == GameAttributes.Jewel_Rank && kv.Int == rank), TimeSpan.FromSeconds(2));
        return Scenarios.Expect(result && shown && rank == before + (success ? 1 : 0) && p.Attributes[GameAttributes.Jewel_Upgrades_Used] == used + 1,
            $"bot{bot.Index} upgrade {(success ? "success" : "failure")} response, rank {before} -> {rank} (client told: {shown}), attempt {used + 1}");
    }

    public static bool Run(Options o)
    {
        int[] odds = { 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 4, 8, 15, 30, 60, 60, 60, 60, 60, 60, 60, 70, 80, 90, 100, 100 };
        var ok = Scenarios.Expect(Enumerable.Range(-16, odds.Length).Select(gap => Player.JewelUpgradeChance(50 + gap, 50)).SequenceEqual(odds),
            "gem odds from 16 ranks above the rift through 11 below");
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"urshi{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var p = bot.Player;
        var gem = ItemGenerator.Cook(p, "Unique_Gem_023_x1");
        p.Inventory.PickUp(gem);
        ok &= Scenarios.Expect(gem.Attributes[GameAttributes.Jewel_Rank] == 0 && gem.ItemDefinition.JewelMaxRank == 99,
            "Legacy of Dreams begins at zero and caps at 99");
        s.Game.NephalemGreaterLevel = 9;
        p.Attributes[GameAttributes.Jewel_Upgrades_Max] = 2;
        ok &= Upgrade(s, bot, gem, true);
        gem.Attributes[GameAttributes.Jewel_Rank] = 99;
        var capped = bot.Client.MarkInbox();
        bot.Client.Send(new JewelUpgradeMessage { ActorID = gem.DynamicID(p) });
        ok &= Scenarios.Expect(!s.WaitUntil(() => bot.Client.MessagesAfter(capped).OfType<JewelUpgradeResultsMessage>().Any(),
            TimeSpan.FromMilliseconds(500)) && p.Attributes[GameAttributes.Jewel_Upgrades_Used] == 1, "max rank refuses an attempt without spending it");
        gem.Attributes[GameAttributes.Jewel_Rank] = 26;
        ok &= Upgrade(s, bot, gem, false);
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new JewelUpgradeMessage { ActorID = gem.DynamicID(p) });
        var extra = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<JewelUpgradeResultsMessage>().Any(), TimeSpan.FromMilliseconds(500));
        return ok & Scenarios.Expect(!extra && p.Attributes[GameAttributes.Jewel_Upgrades_Used] == 2, "exhausted attempts refused");
    }
}
