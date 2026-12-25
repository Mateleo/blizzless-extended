using System;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem;

public enum SeasonMapMode
{
    Disabled,
    MapOnly,
    OverlayConfig
}

public class SeasonEventFlags
{
    public bool DoubleTreasureGoblins { get; set; }
    public bool DoubleBountyBags { get; set; }
    public bool RoyalGrandeur { get; set; }
    public bool LegacyOfNightmares { get; set; }
    public bool TriunesWill { get; set; }
    public bool Pandemonium { get; set; }
    public bool KanaiPowers { get; set; }
    public bool TrialsOfTempests { get; set; }
    public bool ShadowClones { get; set; }
    public bool FourthKanaisCubeSlot { get; set; }
    public bool EtherealItems { get; set; }
    public bool SoulShards { get; set; }
    public bool SwarmRifts { get; set; }
    public bool SanctifiedItems { get; set; }
    public bool DarkAlchemy { get; set; }
    public bool NestingPortals { get; set; }

    public bool AnyActive =>
        DoubleTreasureGoblins || DoubleBountyBags || RoyalGrandeur || LegacyOfNightmares ||
        TriunesWill || Pandemonium || KanaiPowers || TrialsOfTempests ||
        ShadowClones || FourthKanaisCubeSlot || EtherealItems || SoulShards ||
        SwarmRifts || SanctifiedItems || DarkAlchemy || NestingPortals;

    public SeasonEventFlags Clone() => (SeasonEventFlags)MemberwiseClone();

    public void Overlay(SeasonEventFlags extra)
    {
        if (extra == null) return;
        DoubleTreasureGoblins |= extra.DoubleTreasureGoblins;
        DoubleBountyBags |= extra.DoubleBountyBags;
        RoyalGrandeur |= extra.RoyalGrandeur;
        LegacyOfNightmares |= extra.LegacyOfNightmares;
        TriunesWill |= extra.TriunesWill;
        Pandemonium |= extra.Pandemonium;
        KanaiPowers |= extra.KanaiPowers;
        TrialsOfTempests |= extra.TrialsOfTempests;
        ShadowClones |= extra.ShadowClones;
        FourthKanaisCubeSlot |= extra.FourthKanaisCubeSlot;
        EtherealItems |= extra.EtherealItems;
        SoulShards |= extra.SoulShards;
        SwarmRifts |= extra.SwarmRifts;
        SanctifiedItems |= extra.SanctifiedItems;
        DarkAlchemy |= extra.DarkAlchemy;
        NestingPortals |= extra.NestingPortals;
    }
}

public class SeasonConfig
{
    public bool Active { get; set; } = false;
    public int SeasonNumber { get; set; } = 0;
    public SeasonMapMode MapMode { get; set; } = SeasonMapMode.MapOnly;
    public SeasonEventFlags Events { get; set; } = new();
}

/// <summary>
/// Season theme mapping for Seasons 14-22 and 24-37 (matching Switch 2.7.6 season config).
/// </summary>
public static class SeasonThemes
{
    public static bool TryBuildSeasonEventMap(int season, out SeasonEventFlags flags)
    {
        flags = new SeasonEventFlags();
        switch (season)
        {
            case 14: flags.DoubleTreasureGoblins = true; return true;
            case 15: flags.DoubleBountyBags = true; return true;
            case 16: flags.RoyalGrandeur = true; return true;
            case 17: flags.LegacyOfNightmares = true; return true;
            case 18: flags.TriunesWill = true; return true;
            case 19: flags.Pandemonium = true; return true;
            case 20: flags.KanaiPowers = true; return true;
            case 21: flags.TrialsOfTempests = true; return true;
            case 22: flags.ShadowClones = true; flags.FourthKanaisCubeSlot = true; return true;
            case 24: flags.EtherealItems = true; return true;
            case 25: flags.SoulShards = true; return true;
            case 26: flags.SwarmRifts = true; return true;
            case 27: flags.SanctifiedItems = true; return true;
            case 28: flags.DarkAlchemy = true; return true;
            case 29: flags.NestingPortals = true; return true;
            case 30: flags.SoulShards = true; return true;
            case 31: flags.KanaiPowers = true; return true;
            case 32: flags.EtherealItems = true; return true;
            case 33: flags.ShadowClones = true; flags.FourthKanaisCubeSlot = true; return true;
            case 34: flags.SanctifiedItems = true; return true;
            case 35: flags.Pandemonium = true; return true;
            case 36: flags.SoulShards = true; return true;
            case 37: flags.KanaiPowers = true; return true;
            default: return false;
        }
    }

    public static SeasonEventFlags Current
    {
        get
        {
            var cfg = GameModsConfig.Instance?.Seasons;
            if (cfg == null || !cfg.Active)
                return new SeasonEventFlags();

            if (cfg.MapMode == SeasonMapMode.Disabled)
                return cfg.Events?.Clone() ?? new SeasonEventFlags();

            if (!TryBuildSeasonEventMap(cfg.SeasonNumber, out var mapped))
                return cfg.Events?.Clone() ?? new SeasonEventFlags();

            if (cfg.MapMode == SeasonMapMode.OverlayConfig)
                mapped.Overlay(cfg.Events);

            return mapped;
        }
    }

    /// <summary>
    /// Returns true if a season-theme-flagged item (ItemTable.Flags &amp; 0x4000000) may drop
    /// under the currently active season themes, using the exact PC 2.8.0 GameBalance names.
    /// </summary>
    public static bool AllowsSeasonThemeItem(string itemName)
    {
        if (string.IsNullOrEmpty(itemName))
            return false;

        var events = Current;
        if (!events.AnyActive)
            return false;

        var lower = itemName.ToLowerInvariant();
        if (events.EtherealItems && lower.StartsWith("p71_ethereal_", StringComparison.Ordinal) && !lower.Contains("promo", StringComparison.Ordinal))
            return true;
        if (events.SoulShards && (lower.StartsWith("p72_soulshard_", StringComparison.Ordinal) || lower == "p72_consumable_add_soul_shard_rank_1"))
            return true;
        if (events.SanctifiedItems && lower == "p74_consumable_sanctify_legendary_item")
            return true;

        return false;
    }

    /// <summary>
    /// Pushes active season-theme unlock flags to the player's replicated 2.8.0 GameAttributes.
    /// </summary>
    public static void ApplyPlayerAttributes(Player player)
    {
        if (player == null)
            return;

        var events = Current;
        player.Attributes[GameAttributes.KanaiPowersunlocked] = events.KanaiPowers;
        player.Attributes[GameAttributes.FourthKanaisCubeSlotunlocked] = events.FourthKanaisCubeSlot;
        player.Attributes[GameAttributes.Seasononlyitemsunlocked] =
            events.EtherealItems || events.SoulShards || events.SanctifiedItems;
        player.Attributes[GameAttributes.Soul_shards_unlocked] = events.SoulShards;
        player.Attributes[GameAttributes.Sanctified_items_unlocked] = events.SanctifiedItems;
        player.Attributes[GameAttributes.Dark_Alchemy_Powers_Unlocked] = events.DarkAlchemy ? 1 : 0;
        player.Attributes.BroadcastChangedIfRevealed();
    }
}
