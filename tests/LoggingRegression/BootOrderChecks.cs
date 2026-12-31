using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

// Boots the real server against a database that accepts the connection and never answers.
internal static class BootOrderChecks
{
    public static void Run()
    {
        var home = Directory.CreateTempSubdirectory("boot-order-");
        var database = new TcpListener(IPAddress.Loopback, 0);
        database.Start();
        try
        {
            var start = new ProcessStartInfo("dotnet", Path.Combine(AppContext.BaseDirectory, "Blizzless.dll"))
            {
                WorkingDirectory = home.FullName, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var (key, value) in new Dictionary<string, string>
            {
                ["XDG_DATA_HOME"] = home.FullName,
                ["DIIIS_DB_HOST"] = "127.0.0.1",
                ["DIIIS_DB_PORT"] = ((IPEndPoint)database.LocalEndpoint).Port.ToString(),
                ["DIIIS_STORAGE_GAMEDATAPATH"] = Path.Combine(home.FullName, "no-game-here"),
                ["DIIIS_LOGGING_ROOT"] = Path.Combine(home.FullName, "logs"),
                ["DIIIS_ANSILOG_ENABLED"] = "false",
                ["DIIIS_CONSOLELOG_ENABLED"] = "true",
            })
                start.Environment[key] = value;

            using var server = Process.Start(start)!;
            using var stuck = new Timer(_ => { try { server.Kill(); } catch (InvalidOperationException) { } }, null, TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
            var errors = server.StandardError.ReadToEndAsync();
            var log = new List<string>();
            var waiting = database.AcceptTcpClientAsync();

            string line;
            while ((line = server.StandardOutput.ReadLine()) != null)
            {
                log.Add(line);
                if (line.Contains("no-game-here") || line.Contains("Exception")) break;
            }
            string Log() => $"\n{string.Join("\n", log)}\n{(server.HasExited ? errors.Result : "")}";
            if (line == null || !line.Contains("no-game-here"))
                throw new InvalidOperationException("The game data was not looked at while the database was still busy." + Log());

            // Missing game data is reported at once; the boot itself ends with the database's own error, as it always did.
            if (!waiting.Wait(TimeSpan.FromSeconds(30)))
                throw new InvalidOperationException("The server never connected to the database." + Log());
            database.Stop();
            waiting.Result.Dispose();
            log.AddRange(server.StandardOutput.ReadToEnd().Split('\n'));
            server.WaitForExit();
            if (server.ExitCode == 0 || !log.Any(l => l.Contains("NpgsqlException")))
                throw new InvalidOperationException($"A failing database must stop the boot (exit code {server.ExitCode})." + Log());
            if (log.Any(l => l.Contains("server started")))
                throw new InvalidOperationException("A listener opened before the database and the game data were ready." + Log());
        }
        finally
        {
            database.Stop();
            home.Delete(true);
        }
        Console.WriteLine("PASS the server loads its game data while the database is still busy, and a failing database still stops the boot");
    }
}
