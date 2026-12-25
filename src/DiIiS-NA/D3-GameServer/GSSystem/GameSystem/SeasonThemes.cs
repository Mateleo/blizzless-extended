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
    public bool KanaiPowers { get; set; }
    public bool FourthKanaisCubeSlot { get; set; }
    public bool EtherealItems { get; set; }
    public bool SoulShards { get; set; }
    public bool SanctifiedItems { get; set; }
    public bool DarkAlchemy { get; set; }

    public bool AnyActive =>
        KanaiPowers || FourthKanaisCubeSlot || EtherealItems || SoulShards || SanctifiedItems || DarkAlchemy;

    public SeasonEventFlags Clone() => (SeasonEventFlags)MemberwiseClone();

    public void Overlay(SeasonEventFlags extra)
    {
        if (extra == null) return;
        KanaiPowers |= extra.KanaiPowers;
        FourthKanaisCubeSlot |= extra.FourthKanaisCubeSlot;
        EtherealItems |= extra.EtherealItems;
        SoulShards |= extra.SoulShards;
        SanctifiedItems |= extra.SanctifiedItems;
        DarkAlchemy |= extra.DarkAlchemy;
    }
}

public class SeasonConfig
{
    public bool Active { get; set; } = false;
    public int SeasonNumber { get; set; } = 0;
    public SeasonMapMode MapMode { get; set; } = SeasonMapMode.MapOnly;
    public SeasonEventFlags Events { get; set; } = new();
}

public static class SeasonThemes
{
    public static bool TryBuildSeasonEventMap(int season, out SeasonEventFlags flags)
    {
        flags = new SeasonEventFlags();
        switch (season)
        {
            // These themes are known but have no server rules yet.
            case 14 or 15 or 16 or 17 or 18 or 19 or 21 or 26 or 29 or 35: return true;
            case 20: flags.KanaiPowers = true; return true;
            case 22: flags.FourthKanaisCubeSlot = true; return true;
            case 24: flags.EtherealItems = true; return true;
            case 25: flags.SoulShards = true; return true;
            case 27: flags.SanctifiedItems = true; return true;
            case 28: flags.DarkAlchemy = true; return true;
            case 30: flags.SoulShards = true; return true;
            case 31: flags.KanaiPowers = true; return true;
            case 32: flags.EtherealItems = true; return true;
            case 33: flags.FourthKanaisCubeSlot = true; return true;
            case 34: flags.SanctifiedItems = true; return true;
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
