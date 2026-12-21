using FormalProofs;
using FormalProofs.Properties;
using TlaCs;

static string FindServerRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "tests", "FormalProofs", "Models")))
            return dir.FullName;
        dir = dir.Parent;
    }
    dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir != null)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "tests", "FormalProofs", "Models")))
            return dir.FullName;
        dir = dir.Parent;
    }
    throw new DirectoryNotFoundException("Could not locate server root containing tests/FormalProofs/Models");
}

if (args is ["--replay-live", var directory])
{
    ModelRegistry.RegisterAssembly(typeof(Program).Assembly);
    var paths = Directory.GetFiles(directory, "*.jsonl");
    if (paths.Length == 0) throw new InvalidOperationException("No server traces recorded");
    var passed = true;
    foreach (var path in paths)
    {
        var result = TraceValidator.ValidateFile(path, TraceReplayProofs.LiveOptions);
        Console.WriteLine(result.Format(path));
        passed &= result.Passed && result.Records > 0;
    }
    return passed ? 0 : 1;
}

if (args.Length > 0 && args[0] is "check" or "transpile" or "validate-trace" or "list-models" or "self-test")
    return TlaCli.Run(args, typeof(Program).Assembly);

var serverRoot = FindServerRoot();
var modelsDir = Path.Combine(serverRoot, "tests", "FormalProofs", "Models");
var specsDir = Path.Combine(serverRoot, "specs", "tla");

if (args.Length > 0 && args[0] == "--transpile")
{
    Directory.CreateDirectory(specsDir);
    return TlaCli.Run(new[] { "transpile", "--source", modelsDir, "--out", specsDir }, typeof(Program).Assembly);
}

ModelRegistry.RegisterAssembly(typeof(Program).Assembly);

string[] models = ["RiftLifecycle", "PartyVote", "PlayerSlot", "QuestVisibilityAndLock",
                   "ChanneledSkill", "ChannelMembership", "InventoryGrid"];

int failures = 0;
Console.WriteLine("== TLA+ Model Checking (TlaCs)");
foreach (var name in models)
{
    var model = ModelRegistry.Find(name);
    var res = ModelChecker.Check(model, new CheckOptions
    {
        CheckDeadlock = true,
        CheckLiveness = true
    });
    if (!res.Passed || res.Warnings.Count > 0)
    {
        Console.WriteLine(res.Format(model));
        failures++;
    }
    else
    {
        Console.WriteLine($"PASS TlaCs {name} (states={res.StatesExplored}, transitions={res.TransitionsExplored}, depth={res.MaxDepthReached}, {res.ElapsedMs}ms)");
    }
}

Console.WriteLine("== Verify specs/tla");
int specRc = TlaCli.Run(new[] { "transpile", "--source", modelsDir, "--out", specsDir, "--verify-spec" }, typeof(Program).Assembly);
if (specRc != 0)
    failures++;
else
    Console.WriteLine($"PASS specs/tla verified against Models/ ({models.Length} specs)");

Console.WriteLine("== Runtime Trace Replay Proofs");
TraceReplayProofs.Run();

Console.WriteLine("== CsCheck Property Proofs");
ScriptedAttributeProofs.Run();
GameBitBufferProofs.Run();
QuestRangeProofs.Run();
InventoryGridProofs.Run();
MonsterAffixProofs.Run();
CharacterSheetFormulaProofs.Run();
QuadTreeProofs.Run();
ZLibStreamProofs.Run();

if (failures > 0)
{
    Console.Error.WriteLine($"FormalProofs FAILED: {failures} failure(s)");
    return 1;
}

Console.WriteLine("FormalProofs ALL PASSED");
return 0;
