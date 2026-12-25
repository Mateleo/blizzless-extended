using System;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.CommandManager;

[CommandGroup("drop", "Drops RNG items for testing.\nUsage: !drop [leg|ancient|primal|rare|magic|gold|shard|ember|ethereal|crucible|ramaladni] [1-20]", Account.UserLevels.Owner, inGameOnly: true)]
public class DropCommand : CommandGroup
{
    private static readonly Logger Logger = LogManager.CreateLogger(nameof(DropCommand));
    public static int ParseCount(string[] @params, int index)
    {
        if (@params == null || @params.Length <= index || !int.TryParse(@params[index], out var amount))
            return 1;
        return Math.Clamp(amount, 1, 20);
    }

    private static string DropWithRank(BattleClient invokerClient, int quality, int? ancientRank, int amount, string label)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";

        var prevForced = AffixGenerator.ForcedAncientRank;
        if (ancientRank is { } rank)
            AffixGenerator.ForcedAncientRank = rank;
        try
        {
            for (var i = 0; i < amount; i++)
                player.World.SpawnRandomEquip(player, player, quality, forceLevel: Math.Max(player.Level, 1),
                    toonClass: player.Toon.Class, canBeUnidentified: false);
        }
        finally
        {
            AffixGenerator.ForcedAncientRank = prevForced;
        }

        return $"Dropped {amount} random {label}.";
    }

    [DefaultCommand(inGameOnly: true)]
    public string Drop(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";

        if (@params != null && @params.Length > 0 && !int.TryParse(@params[0], out _))
        {
            var kind = @params[0].ToLowerInvariant();
            var count = ParseCount(@params, 1);
            return kind switch
            {
                "leg" or "legendary" => DropWithRank(invokerClient, 9, null, count, "legendary/set item(s)"),
                "ancient" => DropWithRank(invokerClient, 9, 1, count, "Ancient item(s)"),
                "primal" => DropWithRank(invokerClient, 9, 2, count, "Primal Ancient item(s)"),
                "rare" => DropWithRank(invokerClient, 6, null, count, "rare item(s)"),
                "magic" => DropWithRank(invokerClient, 3, null, count, "magic item(s)"),
                "gold" => DropGold(player, count),
                "shard" or "soulshard" => DropSoulShard(player, count),
                "ember" or "embers" or "hellforge" => DropNamed(player, "P72_Consumable_Add_Soul_Shard_Rank_1", count, "Hellforge Ember(s)"),
                "ethereal" or "eth" => DropEthereals(player, count),
                "crucible" or "crucibles" => DropNamed(player, "P74_Consumable_Sanctify_Legendary_Item", count, "Angelic Crucible(s)"),
                "ramaladni" or "ramaldi" or "gift" => DropNamed(player, "Consumable_Add_Sockets_1", count, "Ramaladni's Gift(s)"),
                _ => "Unknown type. Use: !drop [leg|ancient|primal|rare|magic|gold|shard|ember|ethereal|crucible|ramaladni] [1-20]"
            };
        }

        var amount = ParseCount(@params, 0);
        return DropWithRank(invokerClient, 9, null, amount, "legendary/set item(s)");
    }

    [Command("leg", "Drop random legendary/set item(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropLeg(string[] @params, BattleClient invokerClient) =>
        DropWithRank(invokerClient, 9, null, ParseCount(@params, 0), "legendary/set item(s)");

    [Command("ancient", "Drop guaranteed Ancient item(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropAncient(string[] @params, BattleClient invokerClient) =>
        DropWithRank(invokerClient, 9, 1, ParseCount(@params, 0), "Ancient item(s)");

    [Command("primal", "Drop guaranteed Primal Ancient item(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropPrimal(string[] @params, BattleClient invokerClient) =>
        DropWithRank(invokerClient, 9, 2, ParseCount(@params, 0), "Primal Ancient item(s)");

    [Command("rare", "Drop random rare item(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropRare(string[] @params, BattleClient invokerClient) =>
        DropWithRank(invokerClient, 6, null, ParseCount(@params, 0), "rare item(s)");

    [Command("magic", "Drop random magic item(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropMagic(string[] @params, BattleClient invokerClient) =>
        DropWithRank(invokerClient, 3, null, ParseCount(@params, 0), "magic item(s)");

    [Command("gold", "Drop gold pile(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropGoldCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropGold(player, ParseCount(@params, 0));
    }

    [Command("shard", "Drop random Soul Shard(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropShardCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropSoulShard(player, ParseCount(@params, 0));
    }

    [Command("crucible", "Drop Angelic Crucible(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropCrucibleCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropNamed(player, "P74_Consumable_Sanctify_Legendary_Item", ParseCount(@params, 0), "Angelic Crucible(s)");
    }

    [Command("ramaladni", "Drop Ramaladni's Gift(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropRamaladniCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropNamed(player, "Consumable_Add_Sockets_1", ParseCount(@params, 0), "Ramaladni's Gift(s)");
    }

    [Command("ramaldi", "Alias for !drop ramaladni.", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropRamaldiCmd(string[] @params, BattleClient invokerClient) =>
        DropRamaladniCmd(@params, invokerClient);

    [Command("gift", "Alias for !drop ramaladni.", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropGiftCmd(string[] @params, BattleClient invokerClient) =>
        DropRamaladniCmd(@params, invokerClient);

    [Command("ember", "Drop Hellforge Ember(s).", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropEmberCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropNamed(player, "P72_Consumable_Add_Soul_Shard_Rank_1", ParseCount(@params, 0), "Hellforge Ember(s)");
    }

    [Command("ethereal", "Drop random Ethereal weapon(s) for your class.", Account.UserLevels.Owner, inGameOnly: true)]
    public string DropEtherealCmd(string[] @params, BattleClient invokerClient)
    {
        if (invokerClient?.InGameClient?.Player is not { } player)
            return "You can only invoke from the client.";
        return DropEthereals(player, ParseCount(@params, 0));
    }

    private static string DropEthereals(GSSystem.PlayerSystem.Player player, int count)
    {
        var classIndex = player.Toon.Class switch
        {
            LoginServer.Toons.ToonClass.DemonHunter => 1,
            LoginServer.Toons.ToonClass.Barbarian => 2,
            LoginServer.Toons.ToonClass.Wizard => 3,
            LoginServer.Toons.ToonClass.WitchDoctor => 4,
            LoginServer.Toons.ToonClass.Monk => 5,
            LoginServer.Toons.ToonClass.Crusader => 6,
            LoginServer.Toons.ToonClass.Necromancer => 7,
            _ => -1
        };
        var matches = ItemGenerator.Items.Values
            .Where(d => d.Name.StartsWith("P71_Ethereal_", StringComparison.OrdinalIgnoreCase)
                        && !d.Name.Contains("Promo", StringComparison.OrdinalIgnoreCase)
                        && (classIndex < 0 || (d.Massive0 != null && d.Massive0.Length > classIndex && d.Massive0[classIndex] != 0)))
            .ToList();
        if (matches.Count == 0)
            return "No Ethereal weapons found in loaded game data.";

        int level = Math.Max(player.Level, 1);
        var rng = new Random();
        int dropped = 0;
        for (var i = 0; i < count; i++)
        {
            var def = matches[rng.Next(matches.Count)];
            var oldLevel = def.ItemLevel;
            var oldReq = def.RequiredLevel;
            var oldCraftReq = def.CrafterRequiredLevel;
            var oldMaxAffix = (int[])def.MaxAffixLevel.Clone();
            def.ItemLevel = level;
            def.RequiredLevel = level;
            def.CrafterRequiredLevel = level;
            for (int k = 0; k < 6; k++) def.MaxAffixLevel[k] = level;

            Item item;
            try
            {
                item = ItemGenerator.CreateItemForClass(player, def, player.Toon.Class, forceQuality: 9, canBeUnidentified: false);
            }
            finally
            {
                def.ItemLevel = oldLevel;
                def.RequiredLevel = oldReq;
                def.CrafterRequiredLevel = oldCraftReq;
                Array.Copy(oldMaxAffix, def.MaxAffixLevel, 6);
            }
            if (item == null) continue;
            player.GroundItems[item.GlobalID] = item;
            player.World.DropItem(player, null, item);
            dropped++;
        }
        return $"Dropped {dropped} level-{level} Ethereal weapon(s) for {player.Toon.Class}.";
    }

    private static string DropNamedMatching(GSSystem.PlayerSystem.Player player, string substring, int count, string label)
    {
        var matches = ItemGenerator.Items.Values
            .Where(d => d.Name.Contains(substring, StringComparison.OrdinalIgnoreCase))
            .Select(d => d.Name)
            .ToList();
        if (matches.Count == 0)
            return $"No items matching '{substring}' found in loaded game data.";

        var rng = new Random();
        int dropped = 0;
        for (var i = 0; i < count; i++)
        {
            var item = ItemGenerator.Cook(player, matches[rng.Next(matches.Count)]);
            if (item == null) continue;
            player.GroundItems[item.GlobalID] = item;
            player.World.DropItem(player, null, item);
            dropped++;
        }
        return $"Dropped {dropped} random {label}.";
    }

    private static string DropSoulShard(GSSystem.PlayerSystem.Player player, int count)
    {
        var shards = ItemGenerator.Items.Values
            .Where(d => d.Name.Contains("P72_SoulShard", StringComparison.OrdinalIgnoreCase) && !d.Name.Contains("Ember", StringComparison.OrdinalIgnoreCase))
            .Select(d => d.Name)
            .ToList();
        if (shards.Count == 0)
            return "No Soul Shard definitions found in loaded game data.";

        var rng = new Random();
        int dropped = 0;
        for (var i = 0; i < count; i++)
        {
            var item = ItemGenerator.Cook(player, shards[rng.Next(shards.Count)]);
            if (item == null) continue;
            player.GroundItems[item.GlobalID] = item;
            player.World.DropItem(player, null, item);
            dropped++;
        }
        return $"Dropped {dropped} random Soul Shard(s).";
    }

    private static string DropNamed(GSSystem.PlayerSystem.Player player, string name, int count, string label)
    {
        var hash = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName(name);
        if (!ItemGenerator.Items.ContainsKey(hash))
        {
            Logger.Warn("DropNamed: '{0}' (hash {1}) not found in ItemGenerator.Items.", name, hash);
            return $"Item '{name}' (hash {hash}) not found in loaded game data.";
        }

        int dropped = 0;
        try
        {
            for (var i = 0; i < count; i++)
            {
                var item = ItemGenerator.Cook(player, name);
                if (item == null) continue;
                player.GroundItems[item.GlobalID] = item;
                player.World.DropItem(player, null, item);
                Logger.Info("DropNamed: dropped {0} (gbid={1}, sno={2}, quality={3}).", name, item.GBHandle.GBID, (int)item.SNO, item.Quality);
                dropped++;
            }
        }
        catch (Exception ex)
        {
            var root = ex.GetBaseException();
            var where = root.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
            Logger.ErrorException(root, $"DropNamed failed for '{name}' (hash {hash})");
            return $"Failed to drop '{name}': {root.GetType().Name}: {root.Message} [{where}]";
        }
        return dropped > 0 ? $"Dropped {dropped} {label}." : $"Item '{name}' could not be created.";
    }

    private static string DropGold(GSSystem.PlayerSystem.Player player, int count)
    {
        for (var i = 0; i < count; i++)
            player.World.SpawnGold(player, player, 10000);
        return $"Dropped {count} gold pile(s).";
    }
}
