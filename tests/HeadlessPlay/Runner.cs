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
        if (o.MovementAudit) MovementAudit.Install();
        if (o.CampaignTrace != null)
            CampaignTrace = TextWriter.Synchronized(new StreamWriter(o.CampaignTrace) { AutoFlush = true });
        var failed = new List<string>();
        foreach (var name in o.Scenarios)
        {
            Log.Info($"=== scenario {name} ===");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var moves = MovementAudit.Mark;
            bool ok;
            try { ok = Scenarios.All[name](o); }
            catch (Exception ex) { Log.Fail($"{name}: {ex}"); ok = false; }
            var wrong = MovementAudit.Since(moves);
            foreach (var violation in wrong) Log.Info($"MOVEMENT {violation}");
            if (wrong.Any(v => MovementAudit.Failing.Contains(v.Rule)))
            {
                Log.Fail($"{name}: {wrong.Count} movement violation(s): " +
                    string.Join(", ", wrong.GroupBy(v => v.Rule).Select(g => $"{g.Count()} {g.Key}")));
                ok = false;
            }
            Log.Info($"scenario {name} {(ok ? "passed" : "failed")} in {timer.ElapsedMilliseconds} ms");
            if (!ok) failed.Add(name);
        }
        Log.Info(failed.Count == 0 ? $"ALL PASSED ({o.Scenarios.Count} scenarios). Server log: {o.LogFile}"
                                   : $"FAILED: {string.Join(", ", failed)}. Server log: {o.LogFile}");
        CampaignTrace?.Dispose();
        HostSetup.CleanupRuntimeConfig(o);
        Environment.Exit(failed.Count == 0 ? 0 : 1);
        return 0;
    }
}
