using System.Globalization;
using System.Reflection;

namespace TlaCs;

public static class Program
{
    public static int Main(string[] args) => TlaCli.Run(args);
}

/// <summary>
/// Command-line front end. Other test projects can call <see cref="Run"/> from their own Main,
/// passing their assembly so its [TlaModel] types are found by name.
/// </summary>
public static class TlaCli
{
    private const string Usage = """
        usage: TlaCs <command> [options]
          self-test [--verbose]
              built-in models: safety, deadlock, shortest traces, WF/SF liveness, transpiler, trace validation
          check --model <name> [--assembly <dll>]... [--workers N] [--max-states N] [--max-depth N]
                [--no-deadlock] [--no-liveness]
          transpile --source <file|dir> [--source ...] --out <dir> [--verify-spec]
          validate-trace --trace <file.jsonl> [--model <name>] [--assembly <dll>]... [--no-init] [--no-continuity]
          list-models [--assembly <dll>]...
        exit codes: 0 ok, 1 violation/divergence/mismatch, 2 usage or setup error, 3 incomplete check
        """;

    public static int Run(string[] args, params Assembly[] modelAssemblies)
    {
        foreach (var asm in modelAssemblies.Append(typeof(TlaCli).Assembly))
        {
            ModelRegistry.RegisterAssembly(asm);
        }

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            var opts = Options.Parse(args.Skip(1));
            foreach (var path in opts.All("assembly"))
            {
                ModelRegistry.RegisterAssembly(Assembly.LoadFrom(Path.GetFullPath(path)));
            }

            return args[0] switch
            {
                "self-test" => SelfTest.SelfTests.Run(opts.Flag("verbose")),
                "check" => Check(opts),
                "transpile" => Transpile(opts),
                "validate-trace" => ValidateTrace(opts),
                "list-models" => ListModels(),
                _ => UsageError($"unknown command '{args[0]}'"),
            };
        }
        catch (UsageException ex)
        {
            return UsageError(ex.Message);
        }
        catch (TranspileException ex)
        {
            Console.Error.WriteLine("transpile error: " + ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FileNotFoundException or DirectoryNotFoundException)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            return 2;
        }
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine("error: " + message);
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static int ListModels()
    {
        foreach (var name in ModelRegistry.Names)
        {
            Console.WriteLine(name);
        }

        return 0;
    }

    private static int Check(Options opts)
    {
        var model = ModelRegistry.Find(opts.Required("model"));
        var options = new CheckOptions
        {
            CheckDeadlock = !opts.Flag("no-deadlock"),
            CheckLiveness = !opts.Flag("no-liveness"),
        };
        if (opts.Single("workers") is { } w)
        {
            options.Workers = ParseInt(w, "workers");
        }

        if (opts.Single("max-states") is { } ms)
        {
            options.MaxStates = ParseInt(ms, "max-states");
        }

        if (opts.Single("max-depth") is { } md)
        {
            options.MaxDepth = ParseInt(md, "max-depth");
        }

        var result = ModelChecker.Check(model, options);
        Console.WriteLine(result.Format(model));
        if (!result.Passed)
        {
            return 1;
        }

        return result.Complete ? 0 : 3;
    }

    private static int Transpile(Options opts)
    {
        var sources = opts.All("source");
        if (sources.Count == 0)
        {
            throw new UsageException("--source is required");
        }

        var outDir = opts.Required("out");
        bool verify = opts.Flag("verify-spec");
        var modules = TlaTranspiler.TranspileFiles(sources);
        if (modules.Count == 0)
        {
            Console.Error.WriteLine("error: no [TlaModel] classes found in " + string.Join(", ", sources));
            return 1;
        }

        var problems = TlaTranspiler.WriteOrVerify(modules, outDir, verify);
        foreach (var p in problems)
        {
            Console.Error.WriteLine(p);
        }

        foreach (var m in modules)
        {
            Console.WriteLine($"{(verify ? "verified" : "wrote")} {Path.Combine(outDir, m.Name)}.tla/.cfg");
        }

        return problems.Count == 0 ? 0 : 1;
    }

    private static int ValidateTrace(Options opts)
    {
        var path = opts.Required("trace");
        var result = TraceValidator.ValidateFile(path, new TraceOptions
        {
            Model = opts.Single("model"),
            CheckInit = !opts.Flag("no-init"),
            CheckContinuity = !opts.Flag("no-continuity"),
        });
        var text = result.Format(path);
        if (result.Passed)
        {
            Console.WriteLine(text);
            return 0;
        }

        Console.Error.WriteLine(text);
        return 1;
    }

    private static int ParseInt(string s, string name) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : throw new UsageException($"--{name} must be a positive integer");

    private sealed class UsageException(string message) : Exception(message);

    private sealed class Options
    {
        private static readonly HashSet<string> Flags = ["verbose", "no-deadlock", "no-liveness", "verify-spec", "no-init", "no-continuity"];
        private readonly Dictionary<string, List<string>> values = new(StringComparer.Ordinal);

        public static Options Parse(IEnumerable<string> args)
        {
            var o = new Options();
            using var e = args.GetEnumerator();
            while (e.MoveNext())
            {
                var a = e.Current;
                if (!a.StartsWith("--", StringComparison.Ordinal))
                {
                    throw new UsageException($"unexpected argument '{a}'");
                }

                var key = a[2..];
                string value;
                int eq = key.IndexOf('=', StringComparison.Ordinal);
                if (eq >= 0)
                {
                    value = key[(eq + 1)..];
                    key = key[..eq];
                }
                else if (Flags.Contains(key))
                {
                    value = "true";
                }
                else if (e.MoveNext())
                {
                    value = e.Current;
                }
                else
                {
                    throw new UsageException($"--{key} needs a value");
                }

                if (!o.values.TryGetValue(key, out var list))
                {
                    o.values[key] = list = [];
                }

                list.Add(value);
            }

            return o;
        }

        public List<string> All(string key) => values.TryGetValue(key, out var l) ? l : [];

        public string? Single(string key) => values.TryGetValue(key, out var l) ? l[^1] : null;

        public string Required(string key) => Single(key) ?? throw new UsageException($"--{key} is required");

        public bool Flag(string key) => Single(key) is "true";
    }
}
