using System.Text.RegularExpressions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Toons;
using Npgsql;

namespace HeadlessPlay;

/// <summary>Boots the parts of Program.StartAsync a game needs: account DB, CASC data, game server listener.</summary>
public static class HostSetup
{
    public static FakeBattleBackend Backend;

    /// <summary>
    /// Copies the published server's config next to this executable (Blizzless reads config.ini and
    /// database.*.config from its own assembly directory), pointing the account DB at a throwaway
    /// database and the game server at a separate port so the live server keeps running.
    /// </summary>
    public static void WriteRuntimeConfig(Options o)
    {
        var dest = AppContext.BaseDirectory;
        var ini = File.ReadAllText(Path.Combine(o.PublishDir, "config.ini"));
        ini = SetIni(ini, "Game-Server", "Port", o.Port.ToString());
        ini = SetIni(ini, "Storage", "GameDataPath", o.GameDataPath);
        // The bot does its own logging; keep the server's console/packet loggers off.
        foreach (var section in new[] { "AnsiLog", "ConsoleLog", "PacketLog" })
            ini = SetIni(ini, section, "Enabled", "false");
        File.WriteAllText(Path.Combine(dest, "config.ini"), ini);

        var account = File.ReadAllText(Path.Combine(o.PublishDir, "database.Account.config"));
        account = Regex.Replace(account, @"Database=[^;]+", "Database=" + o.Database);
        File.WriteAllText(Path.Combine(dest, "database.Account.config"), account);
        File.Copy(Path.Combine(o.PublishDir, "database.Worlds.config"), Path.Combine(dest, "database.Worlds.config"), true);
        foreach (var extra in new[] { "config.mods.json" })
            if (File.Exists(Path.Combine(o.PublishDir, extra)))
                File.Copy(Path.Combine(o.PublishDir, extra), Path.Combine(dest, extra), true);
        // The depot files: the achievement table (without it GrantAchievement throws) and the files the
        // REST listener serves for content handles (#104).
        var depot = Path.Combine(o.PublishDir, "depot");
        if (Directory.Exists(depot))
        {
            Directory.CreateDirectory(Path.Combine(dest, "depot"));
            foreach (var file in Directory.GetFiles(depot))
                File.Copy(file, Path.Combine(dest, "depot", Path.GetFileName(file)), true);
        }
        var casc = Path.Combine(o.PublishDir, "libCascLib.so");
        if (File.Exists(casc)) File.Copy(casc, Path.Combine(dest, "libCascLib.so"), true);
    }

    static string SetIni(string ini, string section, string key, string value)
    {
        var header = $"[{section}]";
        var match = Regex.Match(ini, $@"(?m)^{Regex.Escape(header)}[ \t\r]*$");
        if (!match.Success) return ini.TrimEnd() + $"\n{header}\n{key} = {value}\n";
        var bodyStart = match.Index + match.Length;
        var next = ini.IndexOf("\n[", bodyStart, StringComparison.Ordinal);
        var body = next < 0 ? ini[bodyStart..] : ini[bodyStart..next];
        var re = new Regex($@"(?im)^[ \t]*{Regex.Escape(key)}[ \t]*=.*$");
        body = re.IsMatch(body) ? re.Replace(body, $"{key} = {value}", 1) : body.TrimEnd() + $"\n{key} = {value}\n";
        return ini[..bodyStart] + body + (next < 0 ? "" : ini[next..]);
    }

    /// <summary>Creates (or recreates with --fresh) the throwaway account database.</summary>
    public static void EnsureDatabase(Options o)
    {
        var config = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "database.Account.config"));
        var cs = Regex.Match(config, @"Server=[^<]+").Value.Trim();
        if (o.Database is "diiis" or "worlds") throw new InvalidOperationException("Refusing to use the live database.");
        var admin = Regex.Replace(cs, @"Database=[^;]+", "Database=postgres");
        using var conn = new NpgsqlConnection(admin);
        conn.Open();
        bool Exists()
        {
            using var q = new NpgsqlCommand("select 1 from pg_database where datname=@n", conn);
            q.Parameters.AddWithValue("n", o.Database);
            return q.ExecuteScalar() != null;
        }
        if (o.Fresh && Exists())
        {
            using var drop = new NpgsqlCommand($"DROP DATABASE \"{o.Database}\" WITH (FORCE)", conn);
            drop.ExecuteNonQuery();
        }
        if (!Exists())
        {
            using var create = new NpgsqlCommand($"CREATE DATABASE \"{o.Database}\"", conn);
            create.ExecuteNonQuery();
            Log.Info($"created database {o.Database}");
        }
    }

    public static void Boot(Options o)
    {
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        LogManager.Enabled = true;
        LogManager.AttachLogTarget(new BotLogTarget(o.LogFile, o.Verbose));

        EnsureDatabase(o);
        var stdout = Console.Out;
        Console.SetOut(TextWriter.Null); // SchemaUpdate echoes its DDL
        try { DiIiS_NA.Core.Storage.AccountDataBase.SessionProvider.RebuildSchema(); }
        finally { Console.SetOut(stdout); }
        AccountManager.PreLoadAccounts();
        GameAccountManager.PreLoadGameAccounts();
        ToonManager.PreLoadToons();
        DiIiS_NA.Program.Watchdog ??= new DiIiS_NA.LoginServer.Watchdog();
        DiIiS_NA.GameServer.AchievementSystem.AchievementManager.Initialize();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        if (!MPQStorage.Initialized) throw new InvalidOperationException("CASC game data did not load; check --game.");
        Log.Info($"game data loaded in {watch.Elapsed.TotalSeconds:0.0}s ({ItemGenerator.TotalItems} items)");

        // Program.StartGameServer minus GsBackend: that would register this game server with the
        // live battle server's backend, which could then send the real client here.
        if (Environment.GetEnvironmentVariable("HEADLESS_FIRST_CHANCE") == "1")
            AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
            {
                var st = new System.Diagnostics.StackTrace(1, true).ToString();
                if (st.Contains("DiIiS_NA")) Console.WriteLine($"    first-chance {e.Exception.GetType().Name}: {e.Exception.Message}\n{string.Join("\n", st.Split('\n').Take(8))}");
            };
        TaskScheduler.UnobservedTaskException += (_, e) => Console.WriteLine($"    server task fault: {e.Exception.Flatten().InnerException}");
        DiIiS_NA.Program.GameServer = new DiIiS_NA.GameServer.ClientSystem.GameServer();
        DiIiS_NA.Program.GameServerThread = new Thread(DiIiS_NA.Program.GameServer.Run) { Name = "GameServerThread", IsBackground = true };
        DiIiS_NA.Program.GameServerThread.Start();
        DiIiS_NA.GameServer.GSSystem.GeneratorsSystem.SpawnGenerator.RegenerateDensity();
        Backend = new FakeBattleBackend(o.Port + 1);
        for (var attempt = 0; ; attempt++)
        {
            // The Watson server starts accepting on a background task.
            try { DiIiS_NA.GameServer.ClientSystem.GameServer.GSBackend = new DiIiS_NA.GameServer.GSSystem.GameSystem.GsBackend("127.0.0.1", o.Port + 1); break; }
            catch (System.Net.Sockets.SocketException) when (attempt < 50) { Thread.Sleep(100); }
        }
        // GsBackend registers about 3 s after connecting.
        var registered = DateTime.UtcNow.AddSeconds(15);
        while (Backend.GameServerIpPort == null && DateTime.UtcNow < registered) Thread.Sleep(100);
        if (Backend.GameServerIpPort == null) throw new InvalidOperationException("game server never registered with the stub backend");
        // GameServer.Run binds on its own thread; wait until the port accepts.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            try { using var probe = new System.Net.Sockets.TcpClient("127.0.0.1", o.Port); return; }
            catch { Thread.Sleep(100); }
        }
        throw new InvalidOperationException($"game server did not listen on {o.Port}");
    }

    /// <summary>Returns bot N's toon, creating account botN@ and a level-1 hero on first use.
    /// Each bot has its own account, like separate players.</summary>
    public static Toon EnsureToon(Options o, int index, string cls = null, string accountPrefix = "bot", bool hardcore = false)
    {
        var email = $"{accountPrefix}{index}@";
        var account = AccountManager.GetAccountByEmail(email)
            ?? AccountManager.CreateAccount(email, "headless-bot1", $"bot{index}", Account.UserLevels.Owner);
        GameAccount gameAccount = null;
        try { gameAccount = account.GameAccount; } catch { }
        gameAccount ??= GameAccountManager.CreateGameAccount(account);
        var toonClass = Enum.Parse<ToonClass>(cls ?? o.ToonClass, true);
        var toon = ToonManager.GetToonsForGameAccount(gameAccount).FirstOrDefault(t => t.Class == toonClass && !t.Deleted && t.IsHardcore == hardcore);
        if (toon == null)
        {
            var name = $"Bot{index}{toonClass}{(hardcore ? "HC" : "")}";
            toon = ToonManager.CreateNewToon(name, ClassGbid(toonClass), ToonFlags.Male, 1, hardcore, gameAccount, 0);
            Log.Info($"created toon {name} id {toon.PersistentID}");
        }
        return toon;
    }

    public static List<Toon> EnsureToons(Options o, int count, string accountPrefix = "bot")
    {
        var classes = new[] { o.ToonClass, "Wizard", "Monk", "DemonHunter" };
        return Enumerable.Range(0, count).Select(i => EnsureToon(o, i, classes[i % classes.Length], accountPrefix)).ToList();
    }

    static int ClassGbid(ToonClass c) => c switch
    {
        ToonClass.Barbarian => 0x4FB91EE2,
        ToonClass.Crusader => unchecked((int)0xBE27DC19),
        ToonClass.DemonHunter => unchecked((int)0xC88B9649),
        ToonClass.Monk => 0x3DAC15,
        ToonClass.WitchDoctor => 0x343C22A,
        ToonClass.Wizard => 0x1D4681B1,
        ToonClass.Necromancer => unchecked((int)0x8D4D94ED),
        _ => throw new ArgumentException($"no GBID for {c}")
    };
}
