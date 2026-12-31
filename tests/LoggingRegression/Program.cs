using DiIiS_NA.Core.Logging;
using Spectre.Console;

using var writer = new StringWriter();
AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
{
    Ansi = AnsiSupport.No,
    Out = new AnsiConsoleOutput(writer),
    Enrichment = new ProfileEnrichment { UseDefaultEnrichers = false }
});

var logger = new ConsoleTarget(Logger.Level.Trace, Logger.Level.Fatal, false, "HH:mm:ss");
const string malformed = "Actor asset not found in $[olive]Create()$[/]$";
logger.LogMessage(Logger.Level.Trace, "[ActorFactory]", malformed);
logger.LogMessage(Logger.Level.Warn, "Test", "Ordinary [brackets] and $[red]$styled words$[/]$");
logger.LogException(Logger.Level.Error, "Test", malformed, new InvalidOperationException("Details [literal]"));

var output = writer.ToString();
if (!output.Contains(malformed) ||
    !output.Contains("[ActorFactory]") ||
    !output.Contains("Ordinary [brackets] and styled words") ||
    !output.Contains("Details [literal]"))
{
    throw new InvalidOperationException("The logger dropped or misinterpreted message text.");
}

Console.WriteLine("PASS malformed markup falls back to literal text and valid markup still renders");

var root = Path.Combine(Path.GetTempPath(), $"logprune-{Environment.ProcessId}");
Directory.CreateDirectory(root);
for (var i = 1; i <= 25; i++)
    Directory.CreateDirectory(Path.Combine(root, $"2020-01-{i:00}_12-00"));
Directory.CreateDirectory(Path.Combine(root, "keepme"));
File.WriteAllText(Path.Combine(root, "headless.log"), "x");
Environment.SetEnvironmentVariable("DIIIS_LOGGING_ROOT", root);
Environment.SetEnvironmentVariable("DIIIS_LOGGING_KEEPSESSIONS", "5");
using (new FileTarget("packet.log", Logger.Level.Info, Logger.Level.Fatal, false, "HH:mm:ss")) { }
var left = Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
var expected = new[] { "2020-01-22_12-00", "2020-01-23_12-00", "2020-01-24_12-00", "2020-01-25_12-00", DateTime.Now.ToString("yyyy-MM-dd_HH-mm"), "keepme" };
Directory.Delete(root, true);
if (!left.SequenceEqual(expected) && !left.SequenceEqual(expected.Select(n => n == expected[4] ? DateTime.Now.AddMinutes(-1).ToString("yyyy-MM-dd_HH-mm") : n)))
    throw new InvalidOperationException($"Log pruning kept: {string.Join(", ", left)}");
Console.WriteLine("PASS old log session folders are pruned to KeepSessions, other entries untouched");

// The packet dump turns every game message into text before it is handled. A message class without a text form
// (AsText throws NotImplementedException) must still give a dump line, or GameClient drops the message unhandled.
var noText = new DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player.PlayerLoadoutSetSlotMessage();
var dump = noText.AsText();
if (!dump.Contains("PlayerLoadoutSetSlotMessage"))
    throw new InvalidOperationException($"Packet dump text: {dump}");
var withoutText = typeof(DiIiS_NA.GameServer.MessageSystem.GameMessage).Assembly.GetTypes()
    .Where(t => t.IsSubclassOf(typeof(DiIiS_NA.GameServer.MessageSystem.GameMessage)) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
    .Count(t =>
    {
        try { ((DiIiS_NA.GameServer.MessageSystem.GameMessage)Activator.CreateInstance(t)!).AsText(); return false; }
        catch (NotImplementedException) { return true; }
        catch { return false; }
    });
if (withoutText != 0)
    throw new InvalidOperationException($"{withoutText} message classes still throw NotImplementedException from AsText()");
Console.WriteLine("PASS game messages without a text form still give a packet dump line instead of throwing");

BootOrderChecks.Run();

// Game threads create loggers while the server is still starting.
Parallel.For(0, 20000, i =>
{
    if (LogManager.CreateLogger($"race{i % 5000}") == null) throw new InvalidOperationException("No logger was returned.");
});
Console.WriteLine("PASS loggers can be created from many threads at once");

// A redirected Linux console can report negative dimensions (TERM=linux).
using var capture = new LiveWriter();
AnsiConsole.Profile.Out = new RedirectedOutput(capture);
var live = new AnsiTarget(Logger.Level.Trace, Logger.Level.Fatal, false, "HH:mm:ss");
for (var i = 0; i < 98; i++)
    live.LogMessage(Logger.Level.Info, "Test", $"row {i}");
capture.Expect("row 97");
live.LogMessage(Logger.Level.Info, "Test", "fail-once");
capture.Expect("fail-once");
live.LogMessage(Logger.Level.Info, "Test", "recovered");
capture.Expect("recovered");
live.LogMessage(Logger.Level.Info, "Test", "final-marker");
AnsiTarget.StopIfRunning();
if (!capture.ToString().Contains("final-marker"))
    throw new InvalidOperationException("The live log lost its last row with an unknown terminal height.");
Console.WriteLine("PASS the full live log flushes its last row without a terminal");

sealed class RedirectedOutput(TextWriter writer) : IAnsiConsoleOutput
{
    public TextWriter Writer => writer;
    public bool IsTerminal => false;
    public int Width => -1;
    public int Height => -1;
    public void SetEncoding(System.Text.Encoding encoding) { }
}

sealed class LiveWriter : StringWriter
{
    private readonly System.Collections.Concurrent.BlockingCollection<string> _markers = new();
    private readonly Queue<string> _expected = new(["row 97", "fail-once", "recovered"]);

    public override void Write(string value)
    {
        base.Write(value);
        if (!_expected.TryPeek(out var marker) || !GetStringBuilder().ToString().Contains(marker)) return;
        _markers.Add(_expected.Dequeue());
        if (marker == "fail-once") throw new IOException("Simulated console write failure");
    }

    public void Expect(string marker)
    {
        if (!_markers.TryTake(out var actual, TimeSpan.FromSeconds(10)) || actual != marker)
            throw new InvalidOperationException($"Missing live row: {marker}");
    }
}
