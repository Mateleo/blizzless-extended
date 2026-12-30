namespace HeadlessPlay;

public static class Runner
{
    internal static TextWriter CampaignTrace { get; private set; }

    public static int Run(Options o)
    {
        foreach (var name in o.Scenarios)
            if (!Scenarios.All.ContainsKey(name)) { Console.Error.WriteLine($"unknown scenario '{name}'. Known: {string.Join(", ", Scenarios.Names)}"); return 2; }

        Log.Info($"booting server stack (db {o.Database}, game port {o.Port}, data {o.GameDataPath})");
        HostSetup.Boot(o);
        // The playthrough detectors watch every game while the event trace is on.
        DiIiS_NA.GameServer.GSSystem.GameSystem.PilotTrace.Enabled = o.Watch;
        if (o.CampaignTrace != null)
            CampaignTrace = TextWriter.Synchronized(new StreamWriter(o.CampaignTrace) { AutoFlush = true });
        var failed = new List<string>();
        int ran = 0;
        foreach (var name in o.Scenarios)
        {
            // Workers walk the same ordered list. Keep claims until the suite ends, even on a crash.
            if (o.ClaimDirectory != null)
            {
                var claim = Path.Combine(o.ClaimDirectory, name);
                try { File.Open(claim, FileMode.CreateNew, FileAccess.Write).Dispose(); }
                catch (IOException) when (File.Exists(claim)) { continue; }
            }
            ran++;
            Log.Info($"=== scenario {name} ===");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            bool ok;
            try { ok = Scenarios.All[name](o); }
            catch (Exception ex) { Log.Fail($"{name}: {ex}"); ok = false; }
            Log.Info($"scenario {name} {(ok ? "passed" : "failed")} in {timer.ElapsedMilliseconds} ms");
            if (!ok) failed.Add(name);
        }
        Log.Info(failed.Count == 0 ? $"ALL PASSED ({ran} scenarios). Server log: {o.LogFile}"
                                   : $"FAILED: {string.Join(", ", failed)}. Server log: {o.LogFile}");
        CampaignTrace?.Dispose();
        HostSetup.CleanupRuntimeConfig(o);
        Environment.Exit(failed.Count == 0 ? 0 : 1);
        return 0;
    }
}
