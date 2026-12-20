using System.Reflection;

namespace TlaCs.SelfTest;

/// <summary>Not transpiled: exercises step-invariant violations and action errors.</summary>
[TlaModel("Wobble")]
public sealed class WobbleModel
{
    [TlaState] public int X;

    [TlaInit]
    public void Init() => X = 1;

    [TlaAction]
    public bool Inc()
    {
        if (X >= 2)
        {
            return false;
        }

        X++;
        return true;
    }

    [TlaAction]
    public bool Dec()
    {
        if (X <= 0)
        {
            return false;
        }

        X--;
        return true;
    }

    [TlaStepInvariant]
    public bool NeverDown(WobbleModel after) => after.X >= X;
}

internal static class SelfTests
{
    private static int failures;
    private static int passes;

    public static int Run(bool verbose)
    {
        failures = 0;
        passes = 0;
        var quiet = new CheckOptions { CheckDeadlock = false };

        // --- safety
        var counter = Run<CounterModel>(new CheckOptions { CheckDeadlock = false });
        Expect("counter passes without deadlock check", counter.Passed && counter.Complete && counter.StatesExplored == 4, counter, verbose);

        var dead = Run<CounterModel>(new CheckOptions());
        Expect("deadlock detected", dead.Violation?.Kind == ViolationKind.Deadlock, dead, verbose);
        Expect("deadlock counterexample is shortest (1 step: Add(n=3))",
            dead.Violation?.Trace.Count == 2 && dead.Violation.Trace[1].Label == "Add(n=3)", dead, verbose);

        var racy = Run<RacyMutexModel>(new CheckOptions { Workers = 4 });
        Expect("invariant violation detected", racy.Violation is { Kind: ViolationKind.Invariant, Name: "MutualExclusion" }, racy, verbose);
        Expect("invariant counterexample is shortest (4 steps)", racy.Violation?.Trace.Count == 5, racy, verbose);
        var racyAgain = Run<RacyMutexModel>(new CheckOptions { Workers = 1 });
        Expect("counterexample is deterministic across worker counts",
            racy.Violation is not null && racyAgain.Violation is not null &&
            racy.Violation.Format(ModelDefinition.For<RacyMutexModel>()) == racyAgain.Violation.Format(ModelDefinition.For<RacyMutexModel>()), racyAgain, false);
        var trace = racy.Violation?.Format(ModelDefinition.For<RacyMutexModel>()) ?? "";
        Expect("trace shows only changed fields", trace.Contains("Pc.A=\"Waiting\"", StringComparison.Ordinal) && !trace.Contains("1. Request(p=\"A\"): Pc=", StringComparison.Ordinal), racy, false);

        var wobble = Run<WobbleModel>(quiet);
        Expect("step invariant violation detected", wobble.Violation is { Kind: ViolationKind.StepInvariant, Name: "NeverDown" } && wobble.Violation.Trace.Count == 2, wobble, verbose);

        // --- liveness
        var progress = Run<ProgressModel>(quiet);
        Expect("<>P fails without fairness (stuttering)", progress.Violation is { Kind: ViolationKind.Liveness, Stutters: true }, progress, verbose);
        var progressFair = Run<ProgressFairModel>(quiet);
        Expect("<>P holds under WF", progressFair.Passed && progressFair.Complete, progressFair, verbose);

        var weak = Run<MutexWeakModel>(quiet);
        Expect("P ~> Q fails under WF (starvation lasso found by SCC)", weak.Violation is { Kind: ViolationKind.Liveness, Name: "NoStarvation", Stutters: false, LoopStart: not null }, weak, verbose);
        var strong = Run<MutexStrongModel>(quiet);
        Expect("P ~> Q, []<>P and []P hold under SF", strong.Passed && strong.Complete && strong.Checked.Contains("LockReleased"), strong, verbose);
        var noLive = Run<MutexWeakModel>(new CheckOptions { CheckDeadlock = false, CheckLiveness = false });
        Expect("disabled liveness is reported, not silent", noLive.Warnings.Any(w => w.Contains("NOT checked", StringComparison.Ordinal)), noLive, false);
        var truncated = Run<MutexStrongModel>(new CheckOptions { CheckDeadlock = false, MaxStates = 3 });
        Expect("truncated graph skips liveness with a warning", !truncated.Complete && truncated.Warnings.Any(w => w.Contains("liveness NOT checked", StringComparison.Ordinal)), truncated, false);

        // --- transpiler
        TranspilerTests(verbose);

        // --- trace validation
        TraceTests(verbose);

        Console.WriteLine($"self-test: {passes} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static CheckResult Run<T>(CheckOptions options) => ModelChecker.Check<T>(options);

    private static void Expect(string name, bool ok, CheckResult? result, bool show)
    {
        if (ok)
        {
            passes++;
            Console.WriteLine($"PASS {name}");
        }
        else
        {
            failures++;
            Console.WriteLine($"FAIL {name}");
        }

        if (result is not null && (show || !ok))
        {
            var model = ModelRegistry.Find(result.Model);
            Console.WriteLine(Indent(result.Format(model)));
        }
    }

    private static void Expect(string name, bool ok, string detail, bool show)
    {
        Expect(name, ok, (CheckResult?)null, false);
        if (detail.Length > 0 && (show || !ok))
        {
            Console.WriteLine(Indent(detail));
        }
    }

    private static string Indent(string s) => string.Join('\n', s.Split('\n').Select(l => "    " + l));

    public static string ModelSource()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TlaCs.SelfTest.SelfTestModels.cs")
            ?? throw new InvalidOperationException("embedded SelfTestModels.cs missing");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void TranspilerTests(bool verbose)
    {
        List<TlaModule> modules;
        try
        {
            modules = TlaTranspiler.Transpile([("SelfTestModels.cs", ModelSource())]);
        }
        catch (TranspileException ex)
        {
            Expect("transpile self-test models", false, ex.Message, true);
            return;
        }

        Expect("transpile self-test models (6 modules)", modules.Count == 6, string.Join(", ", modules.Select(m => m.Name)), false);
        var again = TlaTranspiler.Transpile([("SelfTestModels.cs", ModelSource())]);
        Expect("transpilation is deterministic", modules.Select(m => m.Tla + m.Cfg).SequenceEqual(again.Select(m => m.Tla + m.Cfg)), "", false);

        var byName = modules.ToDictionary(m => m.Name);
        var strong = byName.GetValueOrDefault("MutexStrong");
        Expect("MutexStrong: SF/WF fairness, ~>, []<>, invariants",
            strong is not null &&
            strong.Tla.Contains("(\\A p \\in {\"A\", \"B\"} : SF_vars(Enter(p)))", StringComparison.Ordinal) &&
            strong.Tla.Contains("(\\A p \\in {\"A\", \"B\"} : WF_vars(Exit(p)))", StringComparison.Ordinal) &&
            strong.Tla.Contains("NoStarvation == (Pc[\"A\"] = \"Waiting\") ~> (Pc[\"A\"] = \"Critical\")", StringComparison.Ordinal) &&
            strong.Tla.Contains("LockReleased == []<>(~Lock)", StringComparison.Ordinal) &&
            strong.Tla.Contains("Cardinality({k \\in DOMAIN Pc : Pc[k] = \"Critical\"}) =< 1", StringComparison.Ordinal) &&
            strong.Cfg.Contains("INVARIANT\n    MutualExclusion\n    LockHeld\n", StringComparison.Ordinal) &&
            strong.Cfg.Contains("PROPERTY\n    NoStarvation\n    LockReleased\n    NeverBothCritical\n", StringComparison.Ordinal),
            strong?.Tla ?? "missing", verbose);
        var counter = byName.GetValueOrDefault("Counter");
        Expect("Counter: guards, primed updates, ranges, step invariant",
            counter is not null &&
            counter.Tla.Contains("Limit == 3", StringComparison.Ordinal) &&
            counter.Tla.Contains("/\\ X < Limit", StringComparison.Ordinal) &&
            counter.Tla.Contains("/\\ X' = X + 1", StringComparison.Ordinal) &&
            counter.Tla.Contains("\\/ \\E n \\in 2..3 : Add(n)", StringComparison.Ordinal) &&
            counter.Tla.Contains("Monotonic == [][Monotonic_Step]_vars", StringComparison.Ordinal) &&
            counter.Tla.Contains("Monotonic_Step == X' > X", StringComparison.Ordinal),
            counter?.Tla ?? "missing", verbose);
        var progress = byName.GetValueOrDefault("ProgressFair");
        Expect("ProgressFair: WF and set update",
            progress is not null &&
            progress.Tla.Contains("Spec == Init /\\ [][Next]_vars\n        /\\ WF_vars(Finish)", StringComparison.Ordinal) &&
            progress.Tla.Contains("/\\ Log' = Log \\cup {1}", StringComparison.Ordinal) &&
            progress.Tla.Contains("Terminates == <>(Done)", StringComparison.Ordinal),
            progress?.Tla ?? "missing", verbose);

        var dir = Path.Combine(Path.GetTempPath(), "tlacs-selftest-" + Environment.ProcessId);
        try
        {
            TlaTranspiler.WriteOrVerify(modules, dir, verify: false);
            var clean = TlaTranspiler.WriteOrVerify(modules, dir, verify: true);
            File.AppendAllText(Path.Combine(dir, "Counter.tla"), "\\* tampered\n");
            var tampered = TlaTranspiler.WriteOrVerify(modules, dir, verify: true);
            Expect("--verify-spec accepts matching and rejects edited specs", clean.Count == 0 && tampered.Count == 1, string.Join("\n", tampered), false);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }

        try
        {
            TlaTranspiler.Transpile([("Bad.cs", "using TlaCs; [TlaModel(\"Bad\")] class Bad { [TlaState] int X; [TlaInit] void Init() { X = 0; } [TlaAction] void Loop() { while (X < 3) X++; } }")]);
            Expect("unsupported constructs are rejected with a location", false, "no error", true);
        }
        catch (TranspileException ex)
        {
            Expect("unsupported constructs are rejected with a location", ex.Message.StartsWith("Bad.cs:1:", StringComparison.Ordinal), ex.Message, false);
        }

        if (verbose && strong is not null)
        {
            Console.WriteLine(Indent(strong.Tla));
        }
    }

    private static void TraceTests(bool verbose)
    {
        const string idle = "{\"Pc\":{\"A\":\"Idle\",\"B\":\"Idle\"},\"Lock\":false}";
        const string waitA = "{\"Pc\":{\"A\":\"Waiting\",\"B\":\"Idle\"},\"Lock\":false}";
        const string critA = "{\"Pc\":{\"A\":\"Critical\",\"B\":\"Idle\"},\"Lock\":true}";
        const string critANoLock = "{\"Pc\":{\"A\":\"Critical\",\"B\":\"Idle\"},\"Lock\":false}";
        string[] good =
        [
            "{\"model\":\"MutexStrong\",\"action\":\"Init\",\"after\":" + idle + "}",
            "{\"model\":\"MutexStrong\",\"action\":\"Request\",\"args\":{\"p\":\"A\"},\"before\":" + idle + ",\"after\":" + waitA + "}",
            "{\"model\":\"MutexStrong\",\"action\":\"Enter\",\"args\":{\"p\":\"A\"},\"before\":" + waitA + ",\"after\":" + critA + "}",
            "{\"model\":\"MutexStrong\",\"action\":\"*\",\"before\":" + critA + ",\"after\":" + idle + "}",
            "{\"model\":\"Counter\",\"action\":\"Add\",\"args\":{\"n\":2},\"before\":{\"X\":0},\"after\":{\"X\":2}}",
        ];
        var ok = TraceValidator.Validate(good);
        Expect("valid JSONL trace accepted", ok.Passed && ok.Records == 5, ok.Format("good.jsonl"), verbose);

        string[] bad =
        [
            good[0],
            good[1],
            "{\"model\":\"MutexStrong\",\"action\":\"Enter\",\"args\":{\"p\":\"A\"},\"before\":" + waitA + ",\"after\":" + critANoLock + "}",
        ];
        var rejected = TraceValidator.Validate(bad);
        var first = rejected.Divergences.FirstOrDefault();
        Expect("illegal transition rejected with line number and diff",
            first is not null && first.Line == 3 && rejected.Divergences.Any(d => d.Message.Contains("Lock: expected TRUE, got FALSE", StringComparison.Ordinal)),
            rejected.Format("bad.jsonl"), verbose);

        string[] wrongArgs = ["{\"model\":\"Counter\",\"action\":\"Add\",\"args\":{\"n\":3},\"before\":{\"X\":0},\"after\":{\"X\":2}}"];
        var wa = TraceValidator.Validate(wrongArgs);
        Expect("transition with mismatched args rejected", !wa.Passed && wa.Divergences[0].Line == 1, wa.Format("args.jsonl"), false);

        string[] notInit = ["{\"model\":\"Counter\",\"action\":\"Inc\",\"before\":{\"X\":1},\"after\":{\"X\":2}}"];
        var ni = TraceValidator.Validate(notInit);
        Expect("trace not starting in Init rejected", !ni.Passed && ni.Divergences[0].Message.Contains("initial state", StringComparison.Ordinal), ni.Format("init.jsonl"), false);
    }
}
