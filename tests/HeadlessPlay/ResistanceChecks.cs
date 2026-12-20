using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

/// <summary>
/// The elemental resistances a client is told (#203). They add Intelligence and all-resistance to each element; a change
/// of either did not reach the elements, so a hero joined a game without them until the next gear change.
/// </summary>
internal static class ResistanceChecks
{
    const float AllResist = 120f, Intelligence = 500f;
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    static readonly int[] Elements = DamageType.AllTypes.Select(t => t.AttributeKey).ToArray();

    public static bool Run(Options o)
    {
        var toon = HostSetup.EnsureToon(o, 0, "Wizard", $"res{Guid.NewGuid():N}");
        using (var s = new Session(o, new[] { toon }, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            EndgameChecks.LevelTo(player, 70);
            Item helm = null;
            for (var n = 0; n < 2000 && helm == null; n++)
            {
                var item = ItemGenerator.GenerateRandomEquip(player, player.Level, 1, 1, ownerClass: player.Toon.Class, canBeUnidentified: false);
                if (item != null && player.Inventory.CheckItemSlots(item, (int)EquipmentSlotId.Helm) && item.Attributes[GameAttributes.Requirement, 67] <= player.Level)
                    helm = item;
            }
            if (!Scenarios.Expect(helm != null, "a helm for the hero")) return false;
            helm.Attributes[GameAttributes.Resistance_All] = AllResist;
            helm.Attributes[GameAttributes.Intelligence_Item] = Intelligence;
            player.Inventory.PickUp(helm);
            if (!Scenarios.Expect(s.WaitUntil(() => helm.TryGetDynamicID(player, out _), Wait) && Move(s, helm, EquipmentSlotId.Helm),
                    $"the hero wears {helm.ItemDefinition.Name} with +{AllResist} all resistance and +{Intelligence} Intelligence")) return false;
        }

        using var next = new Session(o, new[] { toon }, act: 3000);
        next.JoinAll(TimeSpan.FromSeconds(90));
        var hero = next.Bot0.Player;
        var worn = hero.Inventory.GetEquippedItems().SingleOrDefault(i => i.Attributes[GameAttributes.Resistance_All] == AllResist);
        if (!Scenarios.Expect(worn != null && hero.Attributes[GameAttributes.Intelligence_Total] >= Intelligence, "the helm is still worn in the next game")) return false;

        var ok = Told(next, "on join");
        var joined = Shown(next);
        ok &= Scenarios.Expect(Elements.All(e => joined.GetValueOrDefault(e) >= AllResist + Intelligence * 0.1f), "they include Intelligence and all-resistance");
        ok &= Scenarios.Expect(Move(next, worn, EquipmentSlotId.Inventory), "the helm comes off") && Told(next, "without the helm");
        var bare = Shown(next);
        ok &= Scenarios.Expect(Elements.All(e => bare.GetValueOrDefault(e) <= joined.GetValueOrDefault(e) - AllResist), "they drop at once");
        ok &= Scenarios.Expect(Move(next, worn, EquipmentSlotId.Helm), "the helm goes back on") && Told(next, "with the helm on again");
        var again = Shown(next);
        ok &= Scenarios.Expect(Elements.All(e => Same(again.GetValueOrDefault(e), joined.GetValueOrDefault(e))), "the same as on join");

        // As buffs do, with no change to the elements themselves.
        lock (RiftPartyChecks.UpdateLock.GetValue(next.Game)!)
        {
            hero.Attributes[GameAttributes.Resistance_Percent_All] += 0.2f;
            hero.Attributes.BroadcastChangedIfRevealed();
        }
        return ok & Told(next, "under a +20% all-resistance buff");
    }

    static bool Same(float a, float b) => Math.Abs(a - b) < 0.1f;

    /// <summary>The client's number for every element is the server's, the one hits are reduced by.</summary>
    static bool Told(Session s, string when)
    {
        var a = s.Bot0.Player.Attributes;
        var same = s.WaitUntil(() => Shown(s) is var shown && Elements.All(e => shown.TryGetValue(e, out var v) && Same(v, a[GameAttributes.Resistance_Total, e])), Wait);
        var told = Shown(s);
        return Scenarios.Expect(same, $"resistances {when}: client {string.Join(" ", Elements.Select(e => told.TryGetValue(e, out var v) ? $"{v:0.#}" : "-"))}" +
            $", server {string.Join(" ", Elements.Select(e => $"{a[GameAttributes.Resistance_Total, e]:0.#}"))}");
    }

    /// <summary>The last Resistance_Total the client was sent for its own hero, by element.</summary>
    static Dictionary<int, float> Shown(Session s)
    {
        var id = s.Bot0.Player.DynamicID(s.Bot0.Player);
        var shown = new Dictionary<int, float>();
        foreach (var message in s.Bot0.Client.Inbox)
        {
            var values = message switch
            {
                AttributeSetValueMessage one when one.ActorID == id => new[] { one.Attribute },
                AttributesSetValuesMessage many when many.ActorID == id => many.atKeyVals,
                _ => Array.Empty<NetAttributeKeyValue>(),
            };
            foreach (var value in values)
                if (value.Attribute == GameAttributes.Resistance_Total && value.KeyParam is { } element) shown[element] = value.Float;
        }
        return shown;
    }

    static bool Move(Session s, Item item, EquipmentSlotId slot)
    {
        var player = s.Bot0.Player;
        s.Bot0.Client.Send(new InventoryRequestMoveMessage
        {
            Id = (int)Opcodes.InventoryRequestMoveMessage,
            ItemID = item.DynamicID(player),
            Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 },
        });
        return s.WaitUntil(() => player.Inventory.GetEquippedItems().Contains(item) == (slot != EquipmentSlotId.Inventory), Wait);
    }
}
