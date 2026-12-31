using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.GameServer.CommandManager;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.LoginServer;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.GuildSystem;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.REST;
using DiIiS_NA.REST.Manager;
using Npgsql;
using System;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Permissions;
using System.Threading;
using System.Threading.Tasks;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.D3_GameServer;
using Spectre.Console;
using Environment = System.Environment;
using FluentNHibernate.Utils;

namespace DiIiS_NA
{
    public enum TypeBuildEnum
    {
        Alpha,
        Beta,
        Test,
        Release
    }
    class Program
    {
        private static readonly Logger Logger = LogManager.CreateLogger("Blizzless");
        public static readonly DateTime StartupTime = DateTime.Now;
        public static BattleBackend BattleBackend { get; set; }
        public bool GameServersAvailable = true;

        public const int MAX_LEVEL = 70;

        public static GameServer.ClientSystem.GameServer GameServer;
        public static Watchdog Watchdog;

        public static Thread GameServerThread;
        public static Thread WatchdogThread;

        public static string LoginServerIp = LoginServerConfig.Instance.BindIP;
        public static string GameServerIp = DiIiS_NA.GameServer.GameServerConfig.Instance.BindIP;
        public static string RestServerIp = RestConfig.Instance.IP;
        public static string PublicGameServerIp = DiIiS_NA.GameServer.NATConfig.Instance.PublicIP;

        public const int BUILD = 30;
        public const int STAGE = 3;
        public static TypeBuildEnum TypeBuild => TypeBuildEnum.Beta;
        private static bool _diabloCoreEnabled = DiIiS_NA.GameServer.GameServerConfig.Instance.CoreActive;

        private static readonly CancellationTokenSource CancellationTokenSource = new();
        public static readonly CancellationToken Token = CancellationTokenSource.Token;
        public static void Cancel() => CancellationTokenSource.Cancel();
        public static void CancelAfter(TimeSpan span) => CancellationTokenSource.CancelAfter(span);
        public static bool IsCancellationRequested() => CancellationTokenSource.IsCancellationRequested;

        public void MergeCancellationWith(params CancellationToken[] tokens) =>
            CancellationTokenSource.CreateLinkedTokenSource(tokens);
		private static void WriteBanner()
		{
			void RightTextRule(string text, string ruleStyle) => AnsiConsole.Write(new Rule(text).RuleStyle(ruleStyle));
			string Url(string url) => $"[link={url}]{url}[/]";
			RightTextRule("[dodgerblue1]Blizzless[/] [deepskyblue2]Extended[/] [white]2.0[/]", "steelblue1");
			RightTextRule($"Diablo III [red]RoS 2.8.0.99920[/] - {Url("https://github.com/Mateleo/blizzless-extended")}", "red");
			AnsiConsole.MarkupLine("");
		}

        static async Task StartAsync(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += UnhandledExceptionHandler;
            SaveOnExit();

            DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            if (OperatingSystem.IsWindows())
                timeBeginPeriod(1);

            string name = $"Blizzless: Build {BUILD}, Stage: {STAGE} - {TypeBuild}";
            SetTitle(name);
            if (LogConfig.Instance.Targets.Any(x => x.MaximizeWhenEnabled && x.Enabled))
                Maximize();
            WriteBanner();
            InitLoggers();
#if DEBUG
            _diabloCoreEnabled = true;
            Logger.Info("Forcing Diablo III Core to be $[green]$enabled$[/]$ on debug mode.");
#else
            if (!_diabloCoreEnabled)
                Logger.Warn("Diablo III Core is $[red]$disabled$[/]$.");
#endif
            LocalCertificate.EnsureExists();

            // The game data and the database do not depend on each other and each take a core for seconds: load them side
            // by side. Log first: without a configured log target the first message creates one, which two threads must not do.
            Logger.Info("Loading Diablo III - Core...");
            var gameData = _diabloCoreEnabled ? Task.Run(LoadGameData) : null;

            var mod = GameModsConfig.Instance;
#pragma warning disable CS4014
            Task.Run(async () =>
#pragma warning restore CS4014
            {
                while (true)
                {
                    try
                    {
                        var uptime = (DateTime.Now - StartupTime);
                        var totalMemory =
                            (double)((double)Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024 / 1024);
                        using var proc = Process.GetCurrentProcess();
                        var cpuTime = proc.TotalProcessorTime;
                        var text =
                            $"{name} | " +
                            $"{PlayerManager.OnlinePlayers.Count} onlines in {PlayerManager.OnlinePlayers.Count(s => s.InGameClient?.Player?.World != null)} worlds | " +
                            $"Memory: {totalMemory:0.000} GB | " +
                            $"CPU Time: {cpuTime.ToSmallText()} | " +
                            $"Uptime: {uptime.ToSmallText()}";

                        if (IsCancellationRequested())
                            text = "SHUTTING DOWN: " + text;
                        if (SetTitle(text))
                            await Task.Delay(1000);
                        else
                        {
                            Logger.Info(text);
                            await Task.Delay(TimeSpan.FromMinutes(1));
                        }
                    }
                    catch (Exception)
                    {
                        await Task.Delay(TimeSpan.FromMinutes(5));
                    }
                }
            });
            AchievementManager.Initialize();
            Core.Storage.AccountDataBase.SessionProvider.RebuildSchema();

            string GeneratePassword(int size) =>
                new(Enumerable.Repeat("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", size)
                    .Select(s => s[new Random().Next(s.Length)]).ToArray());

            void LogAccountCreated(string username, string password)
                => Logger.Success(
                    $"Created account: $[springgreen4]${username}$[/]$ with password: $[springgreen4]${password}$[/]$");
            var hasAccounts = DBSessions.SessionAny<DBAccount>();
#if DEBUG
            if (!hasAccounts)
            {
                var password1 = GeneratePassword(6);
                var password2 = GeneratePassword(6);
                var password3 = GeneratePassword(6);
                var password4 = GeneratePassword(6);
                Logger.Info($"Initializing account database...");
                var account = AccountManager.CreateAccount("owner@", password1, "owner", Account.UserLevels.Owner);
                var gameAccount = GameAccountManager.CreateGameAccount(account);
                LogAccountCreated("owner@", password1);
                var account1 = AccountManager.CreateAccount("gm@", password2, "gm", Account.UserLevels.GM);
                var gameAccount1 = GameAccountManager.CreateGameAccount(account1);
                LogAccountCreated("gm@", password2);
                var account2 = AccountManager.CreateAccount("tester@", password3, "tester", Account.UserLevels.Tester);
                var gameAccount2 = GameAccountManager.CreateGameAccount(account2);
                LogAccountCreated("tester@", password3);
                var account3 = AccountManager.CreateAccount("user@", password4, "test3", Account.UserLevels.User);
                var gameAccount3 = GameAccountManager.CreateGameAccount(account3);
                LogAccountCreated("user@", password4);
                hasAccounts = DBSessions.SessionAny<DBAccount>();
            }
#else
            if (!hasAccounts)
            {
                var password = GeneratePassword(6);
                var account =
                    AccountManager.CreateAccount("iwannatry@", password, "iwannatry", Account.UserLevels.User);
                var gameAccount = GameAccountManager.CreateGameAccount(account);
                LogAccountCreated("iwannatry@", password);
                hasAccounts = DBSessions.SessionAny<DBAccount>();
            }
#endif

            if (hasAccounts)
            {
                Logger.Success("Database connection has been $[underline bold italic]$successfully established$[/]$.");
            }

            StartWatchdog();

            AccountManager.PreLoadAccounts();
            GameAccountManager.PreLoadGameAccounts();
            ToonManager.PreLoadToons();
            GuildManager.PreLoadGuilds();

            if (gameData != null)
            {
                WarmUpWorldQueries();
                Logger.Info("Loaded - {0} items.", gameData.GetAwaiter().GetResult());
                Logger.Info("Diablo III Core - Loaded");
            }
            else
            {
                Logger.Fatal("Diablo III Core - Disabled");
            }

            var restSocketServer = new SocketManager<RestSession>();
            if (!restSocketServer.StartNetwork(RestServerIp, RestConfig.Instance.Port))
                throw new Exception($"Failed to start REST server on {RestServerIp}:{RestConfig.Instance.Port} - please check your configuration and if the port is in use.");

            Logger.Success(
                $"$[darkgreen]$REST$[/]$ server started - {RestConfig.Instance.IP}:{RestConfig.Instance.Port}");

            var loginConfig = LoginServerConfig.Instance;
            await using var bnetServer = new BNetServer(loginConfig.BindIP, loginConfig.Port);
            bnetServer.Start();
            Logger.Success(
                $"Blizzless server $[underline]$started$[/]$ - $[lightseagreen]${loginConfig.BindIP}:{loginConfig.Port}$[/]$");
            BattleBackend = new BattleBackend();

            if (_diabloCoreEnabled)
                StartGameServer();
            else Logger.Fatal("Game server is disabled in the configs.");

            try
            {
                DiIiS_NA.GameServer.GSSystem.PowerSystem.CombatMeter.Start();

                Logger.Info("$[bold deeppink4]$Gracefully$[/]$ shutdown with $[red3_1]$CTRL+C$[/]$ or $[deeppink4]$!q[uit]$[/]$.");
                Logger.Info("{0}", IsCancellationRequested());
                while (!IsCancellationRequested())
                {
                    var line = Console.ReadLine();
                    if (line == null)
                    {
                        // No console (Docker without -i, a service, nohup): ReadLine returns null at once,
                        // so looping on it would spin a core at 100%. Wait for CTRL+C / SIGTERM instead.
                        while (!IsCancellationRequested()) await Task.Delay(500);
                        break;
                    }
                    if (line == "!q" || line == "!quit" || line == "!exit")
                    {
                        Logger.Info("Break !quit");
                        break;
                    }

                    if (line == "!cls" || line == "!clear" || line == "cls" || line == "clear")
                    {
                        AnsiConsole.Clear();
                        AnsiConsole.Cursor.SetPosition(0, 0);
                        continue;
                    }

                    if (line.StartsWith("!sno", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsTargetEnabled("ansi"))
                            Console.Clear();

                        MPQStorage.Data.SnoBreakdown(
                            line.Equals("!sno 1", StringComparison.OrdinalIgnoreCase) ||
                            line.Equals("!sno true", StringComparison.OrdinalIgnoreCase)
                        );
                        continue;
                    }

                    CommandManager.Parse(line);
                }

                if (PlayerManager.OnlinePlayers.Count > 0)
                {
                    Logger.Success("Gracefully shutting down...");
                    Logger.Info(
                        $"Server is shutting down in 1 minute, $[blue]${PlayerManager.OnlinePlayers.Count} players$[/]$ are still online.");
                    PlayerManager.SendWhisper("Server is shutting down in 1 minute.");

                    await Task.Delay(TimeSpan.FromMinutes(1));
                }

                Shutdown();
            }
            catch (Exception e)
            {
                Logger.Info(e.ToString());
                Shutdown(e);
            }
            finally
            {
                Logger.Trace("Shutdown in progress !");
            }
        }

        private static PosixSignalRegistration[] _exitSignals;

        // The queued writes go to the database before the process ends. .NET 10 ends it on a signal without ProcessExit.
        private static void SaveOnExit()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                GameManager.StopForGood();
                if (!DbWriteQueue.TryFlush(TimeSpan.FromSeconds(20)))
                    Logger.Error("The database did not answer: {0} queued write(s) are lost.", DbWriteQueue.Depth);
            };
            _exitSignals = new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGHUP }
                .Select(signal => PosixSignalRegistration.Create(signal, context =>
                {
                    context.Cancel = true;
                    Environment.Exit(128 + (signal == PosixSignal.SIGTERM ? 15 : signal == PosixSignal.SIGINT ? 2 : 1));
                })).ToArray();
        }

        private static bool _shuttingDown = false;
        public static void Shutdown(Exception exception = null)

        {
            Logger.Trace("Shutdown here");
            Logger.Trace("Stack trace at shutdown: " + Environment.StackTrace);
            if (_shuttingDown) return;
            _shuttingDown = true;
            if (!IsCancellationRequested())
                Cancel();

            AnsiTarget.StopIfRunning(IsTargetEnabled("ansi"));
            if (exception != null)
            {
                AnsiConsole.WriteLine("An unhandled exception occurred at initialization. Please report this to the developers.");
                AnsiConsole.WriteException(exception);
            }

            Environment.Exit(exception is null ? 0 : -1);
        }

        static async Task Main(string[] args)
        {
            args ??= Array.Empty<string>();

            try
            {
                await StartAsync(args);
            }
            catch (Exception ex)
            {
                Shutdown(ex);
            }
        }

        [SecurityCritical]
        private static void UnhandledExceptionHandler(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception;

            if (e.IsTerminating)
            {
                Shutdown(ex);
            }
            else
                Logger.ErrorException(ex, "A root error of the server was detected but was handled.");
        }

        static int TargetsEnabled(string target) => LogConfig.Instance.Targets.Count(t => t.Target.ToLower() == target && t.Enabled);
        public static bool IsTargetEnabled(string target) => TargetsEnabled(target) > 0;
        private static void InitLoggers()
        {
            LogManager.Enabled = true;

            if (TargetsEnabled("ansi") > 1 || (IsTargetEnabled("console") && IsTargetEnabled("ansi")))
            {
                AnsiConsole.MarkupLine("[underline red on white]Fatal:[/] [red]It is impossible to have both ANSI and Console targets activated concurrently.[/]");
                Shutdown();
            }
            foreach (var targetConfig in LogConfig.Instance.Targets)
            {
                if (!targetConfig.Enabled)
                    continue;

                LogTarget target = targetConfig.Target.ToLower() switch
                {
                    "ansi" => new AnsiTarget(targetConfig.MinimumLevel, targetConfig.MaximumLevel,
                        targetConfig.IncludeTimeStamps, targetConfig.TimeStampFormat),
                    "console" => new ConsoleTarget(targetConfig.MinimumLevel, targetConfig.MaximumLevel,
                        targetConfig.IncludeTimeStamps, targetConfig.TimeStampFormat),
                    "file" => new FileTarget(targetConfig.FileName, targetConfig.MinimumLevel,
                        targetConfig.MaximumLevel, targetConfig.IncludeTimeStamps, targetConfig.TimeStampFormat,
                        targetConfig.ResetOnStartup),
                    _ => null
                };

                if (target != null)
                    LogManager.AttachLogTarget(target);
            }
        }
        private static int LoadGameData() =>
            MPQStorage.Initialized ? ItemGenerator.TotalItems : throw new Exception("MPQ archives not found...");

        private static void WarmUpWorldQueries()
        {
            try
            {
                var worldSno = 0;
                var container = DBSessions.WorldSession.Query<Core.Storage.WorldSceneBase.Entities.DRLG_Container>()
                    .Where(dbt => dbt.WorldSNO == worldSno).ToList();
                var containerId = 0;
                var tiles = DBSessions.WorldSession.Query<Core.Storage.WorldSceneBase.Entities.DRLG_Tile>()
                    .Where(dbt => dbt.Head_Container == containerId).ToList();
            }
            catch (Exception e)
            {
                Logger.WarnException(e, "World database warm-up failed (the first random dungeon will load slower):");
            }
        }

        public static void StartWatchdog()
        {
            Watchdog = new Watchdog();
            WatchdogThread = new Thread(Watchdog.Run) { Name = "Watchdog", IsBackground = true };
            WatchdogThread.Start();
        }
        public static void StartGameServer()
        {
            if (GameServer != null) return;

            GameServer = new DiIiS_NA.GameServer.ClientSystem.GameServer();
            GameServerThread = new Thread(GameServer.Run) { Name = "GameServerThread", IsBackground = true };
            GameServerThread.Start();
            if (Core.Discord.Config.Instance.Enabled)
            {
                Logger.Info("Starting Discord bot handler..");
                GameServer.DiscordBot = new Core.Discord.Bot();
                GameServer.DiscordBot.MainAsync().GetAwaiter().GetResult();
            }
            else
            {
                Logger.Trace("Discord bot Disabled..");
            }
            DiIiS_NA.GameServer.GSSystem.GeneratorsSystem.SpawnGenerator.RegenerateDensity();
            var gsBackend = new GsBackend(BattleBackend);
            DiIiS_NA.GameServer.ClientSystem.GameServer.GSBackend = gsBackend;
            BattleBackend.GameServerBackend = gsBackend;
        }

        static bool SetTitle(string text)
        {
            try
            {
                Console.Title = text;
                return true;
            }
            catch (PlatformNotSupportedException)
            {
                return false;
            }
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern IntPtr GetConsoleWindow();

        [DllImport("winmm.dll", ExactSpelling = true)]
        static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]

        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        const int HIDE = 0;
        const int MAXIMIZE = 3;
        const int MINIMIZE = 6;
        const int RESTORE = 9;
        private static void Maximize()
        {
            try
            {
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    ShowWindow(GetConsoleWindow(), MAXIMIZE);
                }
            }
            catch{  }
        }
    }
}
