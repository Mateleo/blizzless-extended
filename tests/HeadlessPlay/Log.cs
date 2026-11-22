using DiIiS_NA.Core.Logging;

namespace HeadlessPlay;

public static class Log
{
    public static void Info(string m) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {m}");
    public static void Pass(string m) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] PASS {m}");
    public static void Fail(string m) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] FAIL {m}");
}

/// <summary>Server log: everything to a file, warnings and worse also to the console.</summary>
public sealed class BotLogTarget : LogTarget
{
    readonly StreamWriter _file;
    readonly bool _verbose;

    /// <summary>Errors and worse logged so far, so a scenario can assert the server stayed quiet.</summary>
    static readonly List<string> _errors = new();
    public static int ErrorCount { get { lock (_errors) return _errors.Count; } }
    public static string[] ErrorsSince(int index)
    {
        lock (_errors) return _errors.Skip(index).ToArray();
    }
    static void Record(Logger.Level level, string logger, string message, Exception exception = null)
    {
        if (level < Logger.Level.Error) return;
        lock (_errors) _errors.Add(exception == null ? $"{logger}: {message}" : $"{logger}: {message} {exception.GetType().Name}: {exception.Message}");
    }
    public BotLogTarget(string path, bool verbose)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _file = new StreamWriter(path, false) { AutoFlush = true };
        _verbose = verbose;
        MinimumLevel = Logger.Level.Debug;
        MaximumLevel = Logger.Level.Fatal;
    }
    public override void LogMessage(Logger.Level level, string logger, string message)
    {
        lock (_file) _file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] {logger}: {message}");
        Record(level, logger, message);
        if (_verbose || level >= Logger.Level.Warn) Console.WriteLine($"    server {level} {logger}: {message}");
    }
    public override void LogException(Logger.Level level, string logger, string message, Exception exception)
    {
        lock (_file) _file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] {logger}: {message} {exception}");
        Record(level, logger, message, exception);
        if (_verbose || level >= Logger.Level.Warn) Console.WriteLine($"    server {level} {logger}: {message} {exception.GetType().Name}: {exception.Message}");
    }
}
