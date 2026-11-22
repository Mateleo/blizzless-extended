namespace HeadlessPlay;

public static class Runner
{
    public static int Run(Options o)
    {
        foreach (var name in o.Scenarios)
            if (!Scenarios.All.ContainsKey(name)) { Console.Error.WriteLine($"unknown scenario '{name}'. Known: {string.Join(", ", Scenarios.Names)}"); return 2; }

        Log.Info($"booting server stack (db {o.Database}, game port {o.Port}, data {o.GameDataPath})");
        HostSetup.Boot(o);
        var failed = new List<string>();
        foreach (var name in o.Scenarios)
        {
            Log.Info($"=== scenario {name} ===");
            bool ok;
            try { ok = Scenarios.All[name](o); }
            catch (Exception ex) { Log.Fail($"{name}: {ex}"); ok = false; }
            if (!ok) failed.Add(name);
        }
        Log.Info(failed.Count == 0 ? $"ALL PASSED ({o.Scenarios.Count} scenarios). Server log: {o.LogFile}"
                                   : $"FAILED: {string.Join(", ", failed)}. Server log: {o.LogFile}");
        // Background game loops and sockets would keep the process alive.
        Environment.Exit(failed.Count == 0 ? 0 : 1);
        return 0;
    }
}
