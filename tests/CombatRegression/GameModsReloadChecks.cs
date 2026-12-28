using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.GSSystem.GameSystem;

static class GameModsReloadChecks
{
    public static void Run(Action<string, Action> check)
    {
        check("GameModsConfig.TryReadConfig rejects empty and corrupt JSON and parses valid updates", () =>
        {
            var tempFile = Path.GetTempFileName();
            try
            {
                File.WriteAllText(tempFile, "   ");
                if (GameModsConfig.TryReadConfig(tempFile, out _, out var emptyErr) || string.IsNullOrEmpty(emptyErr))
                    throw new Exception("Empty config file should be rejected");

                File.WriteAllText(tempFile, "{ not valid json");
                if (GameModsConfig.TryReadConfig(tempFile, out _, out var parseErr) || string.IsNullOrEmpty(parseErr))
                    throw new Exception("Corrupt JSON should be rejected");

                File.WriteAllText(tempFile, "null");
                if (GameModsConfig.TryReadConfig(tempFile, out _, out var nullErr) || string.IsNullOrEmpty(nullErr))
                    throw new Exception("Literal null config should be rejected");

                File.WriteAllText(tempFile, """{"Rate":null}""");
                if (GameModsConfig.TryReadConfig(tempFile, out _, out var nullSectionErr) || string.IsNullOrEmpty(nullSectionErr))
                    throw new Exception("Null config section should be rejected");

                File.WriteAllText(tempFile, """{"Rate":{"Experience":5.0,"Gold":3.0,"Drop":2.0}}""");
                if (!GameModsConfig.TryReadConfig(tempFile, out var cfg, out var okErr) || cfg == null)
                    throw new Exception($"Valid config failed to parse: {okErr}");
                if (cfg.Rate.Experience != 5.0f || cfg.Rate.Gold != 3.0f || cfg.Rate.Drop != 2.0f)
                    throw new Exception($"Unexpected rates: Exp={cfg.Rate.Experience}, Gold={cfg.Rate.Gold}, Drop={cfg.Rate.Drop}");
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        });

        check("A broken config.mods.json is reported once and keeps the previous settings", () =>
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var instance = typeof(GameModsConfig).GetField("_instance", flags)!;
            var written = typeof(GameModsConfig).GetField("_lastWriteTimeUtc", flags)!;
            var load = typeof(GameModsConfig).GetMethod("LoadSettings", flags)!;
            var (previous, previousTime) = (instance.GetValue(null), written.GetValue(null));
            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, "{ broken");
                if ((bool)load.Invoke(null, new object[] { file, false })!) throw new Exception("Broken file was accepted");
                if (!ReferenceEquals(instance.GetValue(null), previous)) throw new Exception("Broken file replaced the settings");
                if ((DateTime)written.GetValue(null)! != File.GetLastWriteTimeUtc(file))
                    throw new Exception("The broken file would be read again on every poll");
            }
            finally
            {
                written.SetValue(null, previousTime);
                File.Delete(file);
            }
        });

        check("Monster health and damage follow live multipliers, and a missing difficulty counts as 1", () =>
        {
            var field = typeof(GameModsConfig).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            var prev = field.GetValue(null);
            try
            {
                var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
                game.HpModifier = 2f;
                game.DmgModifier = 3f;
                var cfg = new GameModsConfig();
                cfg.Monster.HealthMultiplier = 5f;
                cfg.Monster.DamageMultiplier = 7f;
                cfg.Rate.HealthByDifficulty.Clear();
                field.SetValue(null, cfg);
                if (game.HpModifier != 10f || game.DmgModifier != 21f)
                    throw new Exception($"Expected 10 and 21, got {game.HpModifier} and {game.DmgModifier}");
            }
            finally { field.SetValue(null, prev); }
        });

        check("Game.XpModifier and GoldModifier reflect live GameModsConfig rate updates", () =>
        {
            var field = typeof(GameModsConfig).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            var prev = field.GetValue(null);
            try
            {
                var cfgA = new GameModsConfig { Rate = new RateConfig { Experience = 2f, Gold = 4f } };
                var cfgB = new GameModsConfig { Rate = new RateConfig { Experience = 10f, Gold = 7f } };
                field.SetValue(null, cfgA);

                var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
                game.XpModifier = 3f;
                game.GoldModifier = 1.5f;
                if (game.XpModifier != 6f || game.GoldModifier != 6f)
                    throw new Exception($"Expected Xp=6, Gold=6; got Xp={game.XpModifier}, Gold={game.GoldModifier}");

                field.SetValue(null, cfgB);
                if (game.XpModifier != 30f || game.GoldModifier != 10.5f)
                    throw new Exception($"Expected live update Xp=30, Gold=10.5; got Xp={game.XpModifier}, Gold={game.GoldModifier}");
            }
            finally
            {
                field.SetValue(null, prev);
            }
        });
    }
}
