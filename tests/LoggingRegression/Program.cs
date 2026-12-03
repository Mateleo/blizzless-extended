using DiIiS_NA.Core.Logging;
using Spectre.Console;

using var writer = new StringWriter();
AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
{
    Ansi = AnsiSupport.No,
    Out = new AnsiConsoleOutput(writer),
    // Spectre detects CI hosts (GITHUB_ACTIONS and others) and turns colours back on; the checks compare plain text.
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
