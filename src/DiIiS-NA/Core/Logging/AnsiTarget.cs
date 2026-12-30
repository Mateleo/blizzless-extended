using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spectre.Console;

namespace DiIiS_NA.Core.Logging;

public class AnsiTarget : LogTarget
{
    private readonly Table _table;
    private static CancellationTokenSource CancellationTokenSource { get; } = new CancellationTokenSource();
    private static Task _display = Task.CompletedTask;
    private readonly bool _interactive;
    private bool _dirty;

    public AnsiTarget(Logger.Level minLevel, Logger.Level maxLevel, bool includeTimeStamps, string timeStampFormat)
    {
        MinimumLevel = minLevel;
        MaximumLevel = maxLevel;
        IncludeTimeStamps = includeTimeStamps;
        TimeStampFormat = timeStampFormat;

        _table = new Table().Expand().ShowFooters().ShowHeaders().Border(TableBorder.Rounded);

        if (IncludeTimeStamps)
            _table.AddColumn(new TableColumn("Time").Centered());
        _table
            .AddColumn(new TableColumn("Level").RightAligned())
            .AddColumn(new TableColumn("Message").Centered())
            .AddColumn(new TableColumn("Logger").LeftAligned())
            .AddColumn(new TableColumn("Error").RightAligned());

        var display = AnsiConsole.Live(_table);
        // A redirected shell may report -1 for height (TERM=dumb) or both dimensions (TERM=linux).
        var profile = AnsiConsole.Profile;
        _interactive = profile.Out.IsTerminal && profile.Width > 0 && profile.Height > 0 &&
            !string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase);
        if (profile.Width <= 0)
            profile.Width = 80;
        if (profile.Height <= 0)
            display.Overflow(VerticalOverflow.Visible);

        _display = display.StartAsync(async ctx =>
        {
            var size = (profile.Width, profile.Height);
            while (!CancellationTokenSource.IsCancellationRequested)
            {
                try
                {
                    var current = (profile.Width, profile.Height);
                    // Spectre enumerates the rows during refresh. Exclude concurrent AddRow calls (#89).
                    lock (_table)
                    {
                        if (_dirty || size != current)
                        {
                            _dirty = false;
                            size = current;
                            ctx.Refresh();
                        }
                    }
                }
                catch (Exception)
                {
                    // Retry on the next row or resize, never spin on a broken output.
                }
                await Task.Delay(_interactive ? 500 : 1000);
            }
        });
    }

    public static void StopIfRunning(bool clear = false)
    {
        CancellationTokenSource.Cancel();
        // Spectre renders the final table when the live callback returns.
        try { _display.GetAwaiter().GetResult(); }
        catch (Exception) { }
        if (clear)
        {
            AnsiConsole.Clear();
            AnsiConsole.Cursor.SetPosition(0, 0);
        }
    }

    public static string Beautify(string text)
    {
        const string blizz = "dodgerblue1";
        const string less = "deepskyblue2";
        const string diablo = "red3_1";
        const string d3 = "red";
        const string sql = "underline dodgerblue1";
        const string notNull = "green";
        const string @null = "underline red";
        const string unkNull = "underline yellow";
        return text
            .Replace("Blizzless", $"[{blizz}]Blizz[/][{less}]less[/]", StringComparison.CurrentCultureIgnoreCase)
            .Replace("Diablo III", $"[{diablo}]Diablo[/] [{d3}]III[/]", StringComparison.CurrentCultureIgnoreCase)
            .Replace(@"D3\.", $"[{diablo}]D[/][{d3}]3[/]", StringComparison.CurrentCultureIgnoreCase)

            .Replace("SQL", $"[{sql}]SQL[/]")

            .Replace("null", $"[{unkNull}]null[/]", StringComparison.CurrentCultureIgnoreCase)
            .Replace($"not [{unkNull}]null[/]", $"[{notNull}]is not null[/]", StringComparison.CurrentCultureIgnoreCase)
            .Replace($"is [{unkNull}]null[/]", $"[{@null}]is null[/]", StringComparison.CurrentCultureIgnoreCase);
    }

    private static Dictionary<string, string> _replacements = new ()
    {
        ["["] = "[[",
        ["]"] = "]]",
        ["$[[/]]$"] = "[/]",
        ["$[["] = "[",
        ["]]$"] = "]"
    };

    public static string Cleanup(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        return Beautify(_replacements.Aggregate(input, (current, replacement) => current.Replace(replacement.Key, replacement.Value)));
    }
    public override void LogMessage(Logger.Level level, string logger, string message)
    {
        if (!CancellationTokenSource.IsCancellationRequested)
            AddRow(level, logger, message, "");
    }

    public override void LogException(Logger.Level level, string logger, string message, Exception exception)
    {
        if (!CancellationTokenSource.IsCancellationRequested)
            AddRow(level, logger, message, $"{exception.GetType().Name}\n{exception.Message}");
    }

    private void AddRow(Logger.Level level, string logger, string message, string error)
    {
        Style style = GetStyleByLevel(level);
        var colTimestamp = new Text(DateTime.Now.ToString(TimeStampFormat), style).Centered();
        var colLevel = new Text(level.ToString(), style).RightJustified();
        var colMessage = Align.Center(RenderMessage(message, style));
        var colLogger = new Text(logger, style).LeftJustified();
        var colError = new Text(error, new Style(foreground: Color.Red3_1)).RightJustified();

        lock (_table)
        {
            // Captured output appends every frame. Keep the original startup window there,
            // then let Spectre flush the latest rows at shutdown.
            _dirty |= _interactive || _table.Rows.Count < MaxRows;
            if (IncludeTimeStamps) _table.AddRow(colTimestamp, colLevel, colMessage, colLogger, colError);
            else _table.AddRow(colLevel, colMessage, colLogger, colError);
            while (_table.Rows.Count > MaxRows)
                _table.Rows.RemoveAt(0);
        }
    }

    internal static Spectre.Console.Rendering.IRenderable RenderMessage(string message, Style? style = null)
    {
        try
        {
            return new Markup(Cleanup(message), style);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException)
        {
            return new Text(message ?? "", style);
        }
    }

    private const int MaxRows = 100;

    private static Style GetStyleByLevel(Logger.Level level)
    {
        return level switch
        {
            Logger.Level.RenameAccountLog => new Style(Color.Gold1),
            Logger.Level.ChatMessage => new Style(Color.Plum2),
            Logger.Level.Debug => new Style(Color.Grey62),
            Logger.Level.MethodTrace => new Style(Color.Grey74, decoration: Decoration.Dim | Decoration.Italic),
            Logger.Level.Trace => new Style(Color.Grey82),
            Logger.Level.Info => new Style(Color.SteelBlue),
            Logger.Level.Success => new Style(Color.DarkOliveGreen3_2),
            Logger.Level.Warn => new Style(Color.DarkOrange),
            Logger.Level.Error => new Style(Color.IndianRed1),
            Logger.Level.Fatal => new Style(Color.Red3_1),
            Logger.Level.QuestInfo => new Style(Color.Plum2),
            Logger.Level.QuestStep => new Style(Color.Plum3, decoration: Decoration.Dim),
            Logger.Level.PacketDump => new Style(Color.Maroon),
            _ => new Style(Color.White)
        };
    }
}

public static class AnsiTargetExtensions
{
    public static string SafeAnsi(this string text)
    {
        return text.Replace("$[", "").Replace("]$", "").Replace("[", "[[").Replace("]", "]]");
    }

    public static string StyleAnsi(this object obj, string style) =>
        $"$[{style}]$" + obj.ToString().EscapeMarkup() + "$[/]$";
}
