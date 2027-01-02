namespace HeadlessPlay;

public sealed class Options
{
    public string PublishDir = "";
    public string ConfigDir = "";
    public bool OwnsConfigDir;
    public string GameDataPath = "";
    public string Database = "diiis_headless";
    public int Port = 21345;
    public bool Fresh;
    public bool LoginOnly => Scenarios is ["login"];
    public string ToonClass = "Barbarian";
    public bool Female;
    public int Act;
    public int Difficulty;
    public List<string> Scenarios = new();
    public string LogFile = "";
    public string CampaignTrace;
    public bool Verbose;
    public bool Watch = true;
    public bool MovementAudit = true;
    public int Bots = 2;
    public string ActOneReport;
    public int ActOneQuest = 87700;
    public int ActOneStep = -1;
    public bool ActOneFreshHeroes;
    public int AutoplayBots = 1;
    public bool AutoplayAssist = true;
    public bool AutoplayFast;
    public bool AutoplayGear;
    public string AutoplayReport;
    public int AutoplayUntil;
    public int AutoplayStallSeconds = 150;
    public int AutoplayMinutes = 120;
    public int AutoplayQuest = -1;
    public int AutoplayStep = -1;
    public int AutoplayLevel = 1;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--publish": o.PublishDir = Next(); break;
                case "--config-dir": o.ConfigDir = Next(); break;
                case "--game": o.GameDataPath = Next(); break;
                case "--db": o.Database = Next(); break;
                case "--port": o.Port = int.Parse(Next()); break;
                case "--fresh": o.Fresh = true; break;
                case "--class": o.ToonClass = Next(); break;
                case "--female": o.Female = true; break;
                case "--act": o.Act = int.Parse(Next()); break;
                case "--difficulty": o.Difficulty = int.Parse(Next()); break;
                case "--log": o.LogFile = Next(); break;
                case "--campaign-trace": o.CampaignTrace = Path.GetFullPath(Next()); break;
                case "--bots": o.Bots = int.Parse(Next()); break;
                case "--act1-report": o.ActOneReport = Path.GetFullPath(Next()); break;
                case "--act1-quest": o.ActOneQuest = int.Parse(Next()); break;
                case "--act1-step": o.ActOneStep = int.Parse(Next()); break;
                case "--act1-fresh-heroes": o.ActOneFreshHeroes = true; break;
                case "--autoplay-bots": o.AutoplayBots = int.Parse(Next()); break;
                case "--autoplay-no-assist": o.AutoplayAssist = false; break;
                case "--autoplay-fast": o.AutoplayFast = true; break;
                case "--autoplay-gear": o.AutoplayGear = true; break;
                case "--autoplay-report": o.AutoplayReport = Path.GetFullPath(Next()); break;
                case "--autoplay-until": o.AutoplayUntil = int.Parse(Next()); break;
                case "--autoplay-stall": o.AutoplayStallSeconds = int.Parse(Next()); break;
                case "--autoplay-minutes": o.AutoplayMinutes = int.Parse(Next()); break;
                case "--autoplay-quest": o.AutoplayQuest = int.Parse(Next()); break;
                case "--autoplay-step": o.AutoplayStep = int.Parse(Next()); break;
                case "--autoplay-level": o.AutoplayLevel = int.Parse(Next()); break;
                case "-v": case "--verbose": o.Verbose = true; break;
                case "--no-watch": o.Watch = false; break;
                case "--no-movement-audit": o.MovementAudit = false; break;
                case "-h": case "--help": Usage(); return null;
                default:
                    if (args[i].StartsWith('-')) { Console.Error.WriteLine($"unknown option {args[i]}"); Usage(); return null; }
                    o.Scenarios.Add(args[i]);
                    break;
            }
        }
        if (o.PublishDir == "" || (!o.LoginOnly && o.GameDataPath == "")) { Usage(); return null; }
        if (!ActOne.SupportsCheckpoint(o.ActOneQuest, o.ActOneStep))
        {
            Console.Error.WriteLine($"Unsupported Act I checkpoint {o.ActOneQuest}/{o.ActOneStep}");
            return null;
        }
        o.PublishDir = Path.GetFullPath(o.PublishDir);
        if (o.ConfigDir == "")
        {
            o.ConfigDir = Path.Combine(Path.GetTempPath(), $"d3-headless-{Environment.ProcessId}-{Guid.NewGuid():N}");
            o.OwnsConfigDir = true;
        }
        else
            o.ConfigDir = Path.GetFullPath(o.ConfigDir);
        if (o.GameDataPath != "") o.GameDataPath = Path.GetFullPath(o.GameDataPath);
        if (o.Scenarios.Count == 0) o.Scenarios.Add("smoke");
        if (o.LogFile == "") o.LogFile = Path.Combine(o.PublishDir, "logs", "headless.log");
        return o;
    }

    static void Usage() => Console.Error.WriteLine(
        "usage: HeadlessPlay --publish <server/publish> login (no game data needed)\n" +
        "       HeadlessPlay --publish <server/publish> --game <game dir> [--config-dir <dir>] [--db diiis_headless] [--port 21345]\n" +
        "                    [--fresh] [--class Barbarian] [--female] [--act 0|100|200|300|400] [--difficulty 0] [--bots 2] [--campaign-trace <file.jsonl>] [--no-watch] [--no-movement-audit] [-v]\n" +
        "                    [--act1-quest <SNO>] [--act1-step <ID>] [--act1-report <file>] [--act1-fresh-heroes]\n" +
        "                    [--autoplay-bots 1] [--autoplay-until <quest SNO>] [--autoplay-report <file>] [--autoplay-stall 150]\n" +
        "                    [--autoplay-minutes 120] [--autoplay-quest <SNO> --autoplay-step <ID>] [--autoplay-no-assist] [--autoplay-gear] [--autoplay-fast] [scenario ...]   scenarios: " + string.Join(", ", HeadlessPlay.Scenarios.Names));
}
