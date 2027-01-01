using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DiIiS_NA;
using DiIiS_NA.Core.Config;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer;

namespace DiIiS_NA.D3_GameServer;

public class RateConfig
{
    public float GetDamageByDifficulty(int diff)
    {
        diff = Math.Clamp(diff, 0, 19);
        return !DamageByDifficulty.ContainsKey(diff) ? 1f : DamageByDifficulty[diff];
    }
    public float GetHealthByDifficulty(int diff) =>
        HealthByDifficulty.TryGetValue(Math.Clamp(diff, 0, 19), out var multiplier) ? multiplier : 1f;
    public Dictionary<int, float> HealthByDifficulty { get; set; } = new()
    {
        [0] = 1.0f, [1] = 1.0f, [2] = 1.0f, [3] = 1.0f, [4] = 1.0f, [5] = 1.0f,
        [6] = 1.0f, [7] = 1.0f, [8] = 1.0f, [9] = 1.0f, [10] = 1.0f, [11] = 1.0f,
        [12] = 1.0f, [13] = 1.0f, [14] = 1.0f, [15] = 1.0f, [16] = 1.0f,
        [17] = 1.0f, [18] = 1.0f, [19] = 1.0f,
    };

    public Dictionary<int, float> DamageByDifficulty { get; set; } = new()
    {
        [0] = 1.0f, [1] = 1.0f, [2] = 1.0f, [3] = 1.0f, [4] = 1.0f, [5] = 1.0f,
        [6] = 1.0f, [7] = 1.0f, [8] = 1.0f, [9] = 1.0f, [10] = 1.0f, [11] = 1.0f,
        [12] = 1.0f, [13] = 1.0f, [14] = 1.0f, [15] = 1.0f, [16] = 1.0f,
        [17] = 1.0f, [18] = 1.0f, [19] = 1.0f,
    };
    public float Experience { get; set; } = 1;
    public float Gold { get; set; } = 1;
    public float Drop { get; set; } = 1;
    public float ChangeDrop { get; set; } = 1;
}

public class HealthConfig
{
    public float PotionRestorePercentage { get; set; } = 60f;
    public float PotionCooldown { get; set; } = 30f;
    public int ResurrectionCharges { get; set; } = 3;
}

public class HealthDamageMultiplier
{
    public float HealthMultiplier { get; set; } = 1;
    public float DamageMultiplier { get; set; } = 1;
}

public class MonsterConfig
{
    public float AttacksPerSecond { get; set; } = 1.2f;

    public float HealthMultiplier { get; set; } = 1;
    public float HealthBonusMultiplier { get; set; } = 1;
    public float DamageMultiplier { get; set; } = 1;

    public float LookupRange { get; set; } = 80f;

    public float HealthBonusMultiplierCap { get; set; } = 1.025f;
}

public class QuestConfig
{
    public bool AutoSave { get; set; } = false;
    public bool UnlockAllWaypoints { get; set; } = false;
}

public class PlayerMultiplierConfig
{
    public ParagonConfig<float> Strength { get; set; } = new(1f);
    public ParagonConfig<float> Dexterity { get; set; } = new(1f);
    public ParagonConfig<float> Intelligence { get; set; } = new(1f);
    public ParagonConfig<float> Vitality { get; set; } = new(1f);
}
public class PlayerConfig
{
    public PlayerMultiplierConfig Multipliers { get; set; } = new();
}

public class ItemsConfig
{
    public UnidentifiedDrop UnidentifiedDropChances { get; set; } = new();
    public bool FourthKanaiCubeSlot { get; set; } = false;
}

public class UnidentifiedDrop
{
    public float HighQuality { get; set; } = 100f;
    public float NormalQuality { get; set; } = 0f;
}

public class MinimapConfig
{
    public bool ForceVisibility { get; set; } = false;
}

public class NephalemRiftConfig
{
    public float ProgressMultiplier { get; set; } = 1f;
    public bool AutoFinish { get; set; } = false;
    public int AutoFinishThreshold { get; set; } = 2;
    public float OrbsChance { get; set; } = 0f;
}

public class AdventureModeConfig
{
    public bool Enabled { get; set; } = false;
}

public class GameModsConfig
{
    public RateConfig Rate { get; set; } = new();
    public HealthConfig Health { get; set; } = new();
    public MonsterConfig Monster { get; set; } = new();
    public HealthDamageMultiplier Boss { get; set; } = new();
    public QuestConfig Quest { get; set; } = new();
    public PlayerConfig Player { get; set; } = new();
    public ItemsConfig Items { get; set; } = new();
    public MinimapConfig Minimap { get; set; } = new();
    public NephalemRiftConfig NephalemRift { get; set; } = new();
    public AdventureModeConfig AdventureMode { get; set; } = new();

    private static readonly Logger Logger = LogManager.CreateLogger();

    public GameModsConfig() {}

    static GameModsConfig()
    {
        LoadSettings(ConfigPath, isInitialLoad: true);
        StartWatcher();
    }

    public static bool ReloadSettings() => LoadSettings(ConfigPath, isInitialLoad: false);

    private const string ConfigFileName = "config.mods.json";
    private const int ReloadDebounceMs = 250;
    private static readonly object InstanceCreationLock = new();
    private static volatile GameModsConfig _instance;
    private static FileSystemWatcher _watcher;
    private static Timer _debounceTimer;
    private static Timer _pollTimer;
    private static DateTime _lastWriteTimeUtc;

    public static GameModsConfig Instance => _instance;

    private static string ConfigPath => Path.Combine(ConfigurationManager.ConfigDirectory, ConfigFileName);

    public static bool TryReadConfig(string path, out GameModsConfig config, out string error)
    {
        config = null;
        error = null;
        try
        {
            string content;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                content = reader.ReadToEnd();
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                error = $"{ConfigFileName} is empty.";
                return false;
            }

            var parsed = JsonSerializer.Deserialize<GameModsConfig>(content, JsonExtensions.IndentedOptions);
            if (parsed == null)
            {
                error = "deserialized to null";
                return false;
            }

            if (HasNullSection(parsed))
            {
                error = $"{ConfigFileName} contains a null configuration section.";
                return false;
            }

            config = parsed;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool HasNullSection(GameModsConfig cfg) =>
        cfg.Rate == null || cfg.Rate.HealthByDifficulty == null || cfg.Rate.DamageByDifficulty == null
        || cfg.Health == null || cfg.Monster == null || cfg.Boss == null || cfg.Quest == null
        || cfg.Player == null || cfg.Player.Multipliers == null
        || cfg.Player.Multipliers.Strength == null || cfg.Player.Multipliers.Dexterity == null
        || cfg.Player.Multipliers.Intelligence == null || cfg.Player.Multipliers.Vitality == null
        || cfg.Items == null || cfg.Items.UnidentifiedDropChances == null
        || cfg.Minimap == null || cfg.NephalemRift == null || cfg.AdventureMode == null;

    private static bool LoadSettings(string path, bool isInitialLoad)
    {
        lock (InstanceCreationLock)
        {
            if (!File.Exists(path))
            {
                if (!isInitialLoad)
                {
                    Logger.Error($"{ConfigFileName} is missing; keeping previous settings.");
                    return false;
                }
                _instance = CreateDefaultFile(path);
                _lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
                return true;
            }

            // Taken before reading, and kept for a broken file too, so polling reports each edit once.
            _lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
            if (TryReadConfig(path, out var config, out var error))
            {
                _instance = config;
                Logger.Success(isInitialLoad
                    ? "Game mods loaded successfully!"
                    : $"Game mods hot-reloaded! (Exp={config.Rate.Experience}, Gold={config.Rate.Gold}, Drop={config.Rate.Drop})");
                return true;
            }

            if (isInitialLoad)
            {
                Logger.Fatal("An error occurred whilst loading $[white on red]$config.mods.json$[/]$ file. Please verify if the file is correct. Delete the file and try again.");
                Program.Shutdown(new JsonException(error));
            }
            else
            {
                Logger.Error($"Failed to reload {ConfigFileName}: {error}. Keeping previous settings.");
            }

            return false;
        }
    }

    private static void StartWatcher()
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(ConfigPath));
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            return;

        try
        {
            _debounceTimer = new Timer(_ =>
            {
                try { ReloadSettings(); }
                catch (Exception ex) { Logger.Error($"Failed to reload {ConfigFileName}: {ex.Message}"); }
            }, null, Timeout.Infinite, Timeout.Infinite);
            _watcher = new FileSystemWatcher(dir, ConfigFileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };

            FileSystemEventHandler onChange = (_, _) => _debounceTimer?.Change(ReloadDebounceMs, Timeout.Infinite);
            RenamedEventHandler onRename = (_, _) => _debounceTimer?.Change(ReloadDebounceMs, Timeout.Infinite);

            _watcher.Changed += onChange;
            _watcher.Created += onChange;
            _watcher.Renamed += onRename;
        }
        catch (Exception ex)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = null;
            Logger.Warn($"Could not start file watcher for {ConfigFileName}: {ex.Message}. Falling back to polling and !game reload-mods.");
        }

        // Polling fallback for Docker bind mounts / network filesystems where inotify events do not fire.
        _pollTimer = new Timer(_ =>
        {
            try
            {
                var path = ConfigPath;
                if (!File.Exists(path)) return;
                var writeTime = File.GetLastWriteTimeUtc(path);
                DateTime lastWrite;
                lock (InstanceCreationLock) lastWrite = _lastWriteTimeUtc;
                if (writeTime != lastWrite)
                    ReloadSettings();
            }
            catch { }
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        Logger.Info($"Watching {ConfigFileName} for live changes.");
    }

    private static GameModsConfig CreateDefaultFile(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var config = new GameModsConfig();
        File.WriteAllText(path, config.ToJson());
        Logger.Success("Game mods file created successfully!");
        return config;
    }
}

public static class JsonExtensions
{
    private const bool Indented = true;

    internal static readonly JsonSerializerOptions IndentedOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        IncludeFields = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string ToJson(this object obj, bool indented = Indented)
    {
        return JsonSerializer.Serialize(obj, indented ? IndentedOptions : CompactOptions);
    }

    public static bool TryFromJson<T>(this string obj, out T value)
        where T: class, new()
    {
        try
        {
            value = obj.FromJson<T>();
            return true;
        }
        catch (Exception)
        {
            value = default;
            return false;
        }
    }

    public static bool TryFromJson<T>(this string obj, out T value, out Exception exception)
        where T: class, new()
    {
        try
        {
            value = obj.FromJson<T>();
            exception = null;
            return true;
        }
        catch (Exception ex)
        {
            value = default;
            exception = ex;
            return false;
        }
    }

    public static T FromJson<T>(this string obj)
        where T: class, new()
    {
        return JsonSerializer.Deserialize<T>(obj, IndentedOptions) ?? new T();
    }
}
