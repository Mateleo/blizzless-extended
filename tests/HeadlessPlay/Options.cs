namespace HeadlessPlay;

public sealed class Options
{
    public string PublishDir = "";
    public string GameDataPath = "";
    public string Database = "diiis_headless";
    public int Port = 21345;
    public bool Fresh;
    public string ToonClass = "Barbarian";
    public int Act;
    public int Difficulty;
    public List<string> Scenarios = new();
    public string LogFile = "";
    public bool Verbose;
    public int Bots = 2;
    public string ActOneReport;
    public int ActOneStep = -1;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--publish": o.PublishDir = Next(); break;
                case "--game": o.GameDataPath = Next(); break;
                case "--db": o.Database = Next(); break;
                case "--port": o.Port = int.Parse(Next()); break;
                case "--fresh": o.Fresh = true; break;
                case "--class": o.ToonClass = Next(); break;
                case "--act": o.Act = int.Parse(Next()); break;
                case "--difficulty": o.Difficulty = int.Parse(Next()); break;
                case "--log": o.LogFile = Next(); break;
                case "--bots": o.Bots = int.Parse(Next()); break;
                case "--act1-report": o.ActOneReport = Path.GetFullPath(Next()); break;
                case "--act1-step": o.ActOneStep = int.Parse(Next()); break;
                case "-v": case "--verbose": o.Verbose = true; break;
                case "-h": case "--help": Usage(); return null;
                default:
                    if (args[i].StartsWith('-')) { Console.Error.WriteLine($"unknown option {args[i]}"); Usage(); return null; }
                    o.Scenarios.Add(args[i]);
                    break;
            }
        }
        if (o.PublishDir == "" || o.GameDataPath == "") { Usage(); return null; }
        if (o.ActOneStep is not (-1 or 66 or 42 or 75 or 46 or 50 or 60 or 27 or 55)) { Console.Error.WriteLine("--act1-step must be -1, 66, 42, 75, 46, 50, 60, 27 or 55"); return null; }
        o.PublishDir = Path.GetFullPath(o.PublishDir);
        o.GameDataPath = Path.GetFullPath(o.GameDataPath);
        if (o.Scenarios.Count == 0) o.Scenarios.Add("smoke");
        if (o.LogFile == "") o.LogFile = Path.Combine(o.PublishDir, "logs", "headless.log");
        return o;
    }

    static void Usage() => Console.Error.WriteLine(
        "usage: HeadlessPlay --publish <server/publish> --game <game dir> [--db diiis_headless] [--port 21345]\n" +
        "                    [--fresh] [--class Barbarian] [--act 0|100|200|300|400] [--difficulty 0] [--bots 2] [-v]\n" +
        "                    [--act1-step -1|66|42|75|46|50|60|27|55] [--act1-report <file>] [scenario ...]   scenarios: " + string.Join(", ", HeadlessPlay.Scenarios.Names));
}
