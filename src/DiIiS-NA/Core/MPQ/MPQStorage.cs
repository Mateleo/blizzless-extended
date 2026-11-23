using DiIiS_NA.Core.Helpers.IO;
using DiIiS_NA.Core.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


namespace DiIiS_NA.Core.MPQ
{
    public static class MPQStorage
    {
        //private static readonly Logger Logger = LogManager.CreateLogger();
        private static readonly Logger Logger = LogManager.CreateLogger("DataBaseSystem");
        public static Data Data { get; private set; }
        public static bool Initialized { get; private set; }

        static MPQStorage()
        {
            Initialized = false;

            Data = OpenInstalledGame();
            if (Data == null || !Data.Loaded)
                return;

            Logger.Info("Game data source: {0}", Data.Source);
            Data.Init();
            Initialized = true;
        }

        /// <summary>
        /// The installed game's data, so the server matches the player's client. Storage.GameDataPath picks the
        /// Diablo III folder; empty finds the installed game (Windows only).
        /// </summary>
        private static Data OpenInstalledGame()
        {
            var setting = Storage.Config.Instance.GameDataPath;
            var gameDirectory = CascStorage.FindGameDirectory(setting);
            if (gameDirectory == null)
            {
                Logger.Fatal(string.IsNullOrWhiteSpace(setting)
                    ? "No installed Diablo III found. Set GameDataPath under [Storage] in config.ini to your Diablo III folder."
                    : $"GameDataPath {setting} does not exist. Point it at your Diablo III folder (the one with .build.info).");
                return null;
            }

            try
            {
                Logger.Info("Opening game data from {0}...", gameDirectory);
                return new Data(CascStorage.Open(gameDirectory));
            }
            catch (Exception e) when (e is IOException or DllNotFoundException or BadImageFormatException)
            {
                Logger.FatalException(e, "Could not read the game data in {0}.", gameDirectory);
                return null;
            }
        }
    }
}
