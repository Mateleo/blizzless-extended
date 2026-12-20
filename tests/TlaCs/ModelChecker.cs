using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace TlaCs;

public sealed class CheckOptions
{
    /// <summary>Stop adding states past this many distinct states (the result is then incomplete).</summary>
    public int MaxStates { get; set; } = 2_000_000;

    /// <summary>Do not expand states at this BFS depth (the result is then incomplete if they have successors).</summary>
    public int MaxDepth { get; set; } = int.MaxValue;

    public bool CheckDeadlock { get; set; } = true;

    /// <summary>Check [TlaProperty] temporal properties (requires a complete state graph).</summary>
    public bool CheckLiveness { get; set; } = true;

    public int Workers { get; set; } = Environment.ProcessorCount;
}

public enum ViolationKind
{
    Invariant,
    StepInvariant,
    Deadlock,
    Liveness,
    Property,
    Error,
}

/// <summary>One step of a counterexample: the action taken to reach <see cref="State"/>.</summary>
public sealed class TraceStep(int index, string action, IReadOnlyList<KeyValuePair<string, string>> args, object state, CVal[] encoded)
{
    public int Index { get; } = index;

    /// <summary>"Init" for the first step.</summary>
    public string Action { get; } = action;

    public IReadOnlyList<KeyValuePair<string, string>> Args { get; } = args;

    public object State { get; } = state;

    public CVal[] Encoded { get; } = encoded;

    public string Label => Args.Count == 0 ? Action : Action + "(" + string.Join(", ", Args.Select(a => a.Key + "=" + a.Value)) + ")";
}

public sealed class Violation
{
    public required ViolationKind Kind { get; init; }

    /// <summary>Invariant/property name, or the action name for errors.</summary>
    public required string Name { get; init; }

    public required string Message { get; init; }

    public required IReadOnlyList<TraceStep> Trace { get; init; }

    /// <summary>For liveness: index of the step the lasso loops back to (null when it stutters forever).</summary>
    public int? LoopStart { get; init; }

    /// <summary>For liveness: the behavior stutters forever at the last step.</summary>
    public bool Stutters { get; init; }

    public static string KindName(ViolationKind kind) => kind switch
    {
        ViolationKind.Invariant => "invariant",
        ViolationKind.StepInvariant => "step-invariant",
        ViolationKind.Deadlock => "deadlock",
        ViolationKind.Liveness => "liveness",
        ViolationKind.Property => "property",
        _ => "error",
    };

    public string Format(ModelDefinition model)
    {
        var sb = new StringBuilder();
        sb.Append("violation: ").Append(KindName(Kind)).Append(' ').Append(Name).Append(" — ").AppendLine(Message);
        sb.Append("trace (").Append(Trace.Count - 1).AppendLine(Trace.Count == 2 ? " step):" : " steps):");
        CVal[]? prev = null;
        foreach (var step in Trace)
        {
            sb.Append("  ").Append(step.Index).Append(". ").Append(step.Label).Append(": ");
            if (prev is null)
            {
                sb.Append(model.Key(step.Encoded));
            }
            else
            {
                var diff = model.Diff(prev, step.Encoded);
                sb.Append(diff.Count == 0 ? "(no change)" : string.Join(" ", diff));
            }

            if (LoopStart == step.Index && !Stutters && Kind == ViolationKind.Liveness)
            {
                sb.Append("   <- loop start");
            }

            sb.AppendLine();
            prev = step.Encoded;
        }

        if (Kind == ViolationKind.Liveness)
        {
            sb.AppendLine(Stutters
                ? $"  -- then stutters forever at step {Trace[^1].Index} --"
                : $"  -- back to step {LoopStart} --");
        }

        return sb.ToString().TrimEnd();
    }
}

public sealed class CheckResult
{
    public required string Model { get; init; }

    public bool Passed => Violation is null;

    /// <summary>False when MaxStates/MaxDepth cut the exploration short.</summary>
    public bool Complete { get; init; }

    public long StatesExplored { get; init; }

    public long TransitionsExplored { get; init; }

    public int MaxDepthReached { get; init; }

    public long ElapsedMs { get; init; }

    public Violation? Violation { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Checked { get; init; } = [];

    public string Format(ModelDefinition model)
    {
        var sb = new StringBuilder();
        sb.Append(Model).Append(": ").Append(Passed ? (Complete ? "PASS" : "PASS (incomplete)") : "FAIL")
          .Append($" states={StatesExplored} transitions={TransitionsExplored} depth={MaxDepthReached} {ElapsedMs}ms");
        if (Checked.Count > 0)
        {
            sb.Append(" checked=[").Append(string.Join(", ", Checked)).Append(']');
        }

        foreach (var w in Warnings)
        {
            sb.AppendLine().Append("warning: ").Append(w);
        }

        if (Violation is not null)
        {
            sb.AppendLine().Append(Violation.Format(model));
        }

        return sb.ToString();
    }
}

/// <summary>Explored state graph (kept for liveness checking and trace reconstruction).</summary>
internal sealed class StateGraph
{
    public readonly List<object> States = [];
    public readonly List<CVal[]> Encoded = [];
    public readonly List<int> Parent = [];
    public readonly List<int> ParentAction = [];
    public readonly List<int> ParentArgs = [];
    public readonly List<int> Depth = [];
    public readonly List<Edge[]> Succ = [];
    public readonly Dictionary<string, int> Index = new(StringComparer.Ordinal);
    public int InitCount;

    public int Count => States.Count;

    public int Add(string key, object state, CVal[] encoded, int parent, int action, int args, int depth)
    {
        int id = States.Count;
        Index.Add(key, id);
        States.Add(state);
        Encoded.Add(encoded);
        Parent.Add(parent);
        ParentAction.Add(action);
        ParentArgs.Add(args);
        Depth.Add(depth);
        Succ.Add([]);
        return id;
    }
}

internal readonly record struct Edge(int Target, int Action, int Args);

/// <summary>
/// Parallel explicit-state model checker. Level-synchronous BFS: successor generation, canonical
/// keys and invariant checks run in parallel; the merge into the state table runs in frontier
/// order, so state ids, parents and counterexamples are deterministic and shortest.
/// </summary>
public static class ModelChecker
{
    public static CheckResult Check<T>(CheckOptions? options = null) => Check(ModelDefinition.For<T>(), options);

    public static CheckResult Check(Type modelType, CheckOptions? options = null) => Check(ModelDefinition.For(modelType), options);

    public static CheckResult Check(ModelDefinition model, CheckOptions? options = null)
    {
        options ??= new CheckOptions();
        var sw = Stopwatch.StartNew();
        var graph = new StateGraph();
        var warnings = new List<string>();
        var temporal = model.Properties.Where(p => p.Temporal.Kind != TemporalKind.Always).ToList();
        var always = model.Properties.Where(p => p.Temporal.Kind == TemporalKind.Always).ToList();
        bool keepEdges = options.CheckLiveness && temporal.Count > 0;
        bool complete = true;
        long transitions = 0;
        var checkedNames = model.Invariants.Select(i => i.Name)
            .Concat(model.StepInvariants.Select(s => s.Name))
            .Concat(model.Properties.Select(p => p.Name))
            .ToList();
        if (options.CheckDeadlock)
        {
            checkedNames.Add("deadlock");
        }

        CheckResult Done(Violation? violation, bool isComplete) => new()
        {
            Model = model.Name,
            Complete = isComplete,
            StatesExplored = graph.Count,
            TransitionsExplored = transitions,
            MaxDepthReached = graph.Count == 0 ? 0 : graph.Depth[^1],
            ElapsedMs = sw.ElapsedMilliseconds,
            Violation = violation,
            Warnings = warnings,
            Checked = checkedNames,
        };

        // Initial states.
        var frontier = new List<int>();
        foreach (var init in model.InitialStates())
        {
            var enc = model.Encode(init);
            var key = model.Key(enc);
            if (graph.Index.ContainsKey(key))
            {
                continue;
            }

            frontier.Add(graph.Add(key, init, enc, -1, -1, -1, 0));
        }

        graph.InitCount = graph.Count;
        if (graph.Count == 0)
        {
            warnings.Add("Init produced no states");
        }

        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, options.Workers) };
        while (frontier.Count > 0)
        {
            var results = new Expansion[frontier.Count];
            var current = frontier;
            Parallel.For(0, current.Count, parallel, i =>
            {
                int id = current[i];
                bool expand = graph.Depth[id] < options.MaxDepth;
                results[i] = Expand(model, graph.States[id], expand, options.CheckDeadlock, always);
            });

            // Violations at this level, in frontier order. State violations (trace length d) before
            // transition violations (length d + 1) keeps the counterexample shortest.
            for (int i = 0; i < current.Count; i++)
            {
                if (results[i].StateViolation is { } sv)
                {
                    var trace = BuildTrace(model, graph, current[i]);
                    return Done(new Violation { Kind = sv.Kind, Name = sv.Name, Message = sv.Message, Trace = trace }, false);
                }
            }

            for (int i = 0; i < current.Count; i++)
            {
                if (results[i].StepViolation is { } tv)
                {
                    var trace = BuildTrace(model, graph, current[i]).ToList();
                    var action = model.Actions[tv.Action];
                    if (tv.After is not null)
                    {
                        trace.Add(new TraceStep(trace.Count, action.Name, action.ArgPairs(tv.Args), tv.After, model.Encode(tv.After)));
                    }

                    return Done(new Violation { Kind = tv.Kind, Name = tv.Name, Message = tv.Message, Trace = trace }, false);
                }
            }

            var next = new List<int>();
            for (int i = 0; i < current.Count; i++)
            {
                int id = current[i];
                var exp = results[i];
                if (exp.Truncated)
                {
                    complete = false;
                }

                transitions += exp.Succs.Count;
                var edges = keepEdges ? new Edge[exp.Succs.Count] : null;
                for (int s = 0; s < exp.Succs.Count; s++)
                {
                    var succ = exp.Succs[s];
                    if (!graph.Index.TryGetValue(succ.Key, out int target))
                    {
                        if (graph.Count >= options.MaxStates)
                        {
                            complete = false;
                            target = -1;
                        }
                        else
                        {
                            target = graph.Add(succ.Key, succ.State, succ.Encoded, id, succ.Action, succ.Args, graph.Depth[id] + 1);
                            next.Add(target);
                        }
                    }

                    if (edges is not null)
                    {
                        edges[s] = new Edge(target, succ.Action, succ.Args);
                    }
                }

                if (edges is not null)
                {
                    graph.Succ[id] = edges;
                }
            }

            frontier = next;
        }

        if (!complete)
        {
            warnings.Add($"state space truncated (MaxStates={options.MaxStates}, MaxDepth={options.MaxDepth}); results cover only the explored prefix");
        }

        if (temporal.Count > 0)
        {
            if (!options.CheckLiveness)
            {
                warnings.Add("liveness checking disabled: " + string.Join(", ", temporal.Select(t => t.Name)) + " NOT checked");
            }
            else if (!complete)
            {
                warnings.Add("liveness NOT checked on a truncated state graph: " + string.Join(", ", temporal.Select(t => t.Name)));
            }
            else
            {
                var liveness = new LivenessChecker(model, graph, parallel);
                foreach (var prop in temporal)
                {
                    var v = liveness.Check(prop);
                    if (v is not null)
                    {
                        return Done(v, complete);
                    }
                }
            }
        }

        return Done(null, complete);
    }

    internal static List<TraceStep> BuildTrace(ModelDefinition model, StateGraph graph, int id)
    {
        var path = new List<int>();
        for (int cur = id; cur >= 0; cur = graph.Parent[cur])
        {
            path.Add(cur);
        }

        path.Reverse();
        return PathToSteps(model, graph, path, 0, null);
    }

    /// <summary>Turns a state path into steps; step 0 is labelled Init unless <paramref name="firstLabel"/> says otherwise.</summary>
    internal static List<TraceStep> PathToSteps(ModelDefinition model, StateGraph graph, List<int> path, int startIndex, Func<int, (string, IReadOnlyList<KeyValuePair<string, string>>)>? edgeLabel)
    {
        var steps = new List<TraceStep>(path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            int id = path[i];
            string action;
            IReadOnlyList<KeyValuePair<string, string>> args;
            if (i == 0 && startIndex == 0)
            {
                action = "Init";
                args = [];
            }
            else if (edgeLabel is not null)
            {
                (action, args) = edgeLabel(i);
            }
            else
            {
                var a = model.Actions[graph.ParentAction[id]];
                action = a.Name;
                args = a.ArgPairs(graph.ParentArgs[id]);
            }

            steps.Add(new TraceStep(startIndex + i, action, args, graph.States[id], graph.Encoded[id]));
        }

        return steps;
    }

    private sealed class Expansion
    {
        public readonly List<Successor> Succs = [];
        public (ViolationKind Kind, string Name, string Message)? StateViolation;
        public (ViolationKind Kind, string Name, string Message, int Action, int Args, object? After)? StepViolation;
        public bool Truncated;
    }

    private readonly record struct Successor(string Key, object State, CVal[] Encoded, int Action, int Args);

    private static Expansion Expand(ModelDefinition model, object state, bool generate, bool checkDeadlock, List<NamedProperty> always)
    {
        var exp = new Expansion();
        foreach (var inv in model.Invariants)
        {
            if (!SafeEval(inv.Predicate, state, out var err))
            {
                exp.StateViolation = err is null
                    ? (ViolationKind.Invariant, inv.Name, $"invariant {inv.Name} is FALSE in the last state")
                    : (ViolationKind.Error, inv.Name, $"invariant {inv.Name} threw {err.GetType().Name}: {err.Message}");
                return exp;
            }
        }

        foreach (var prop in always)
        {
            if (!SafeEval(prop.Temporal.P, state, out var err))
            {
                exp.StateViolation = err is null
                    ? (ViolationKind.Property, prop.Name, $"[]P property {prop.Name} is FALSE in the last state")
                    : (ViolationKind.Error, prop.Name, $"property {prop.Name} threw {err.GetType().Name}: {err.Message}");
                return exp;
            }
        }

        if (!generate)
        {
            exp.Truncated = model.Actions.Count > 0;
            return exp;
        }

        string? stateKey = null;
        foreach (var action in model.Actions)
        {
            for (int a = 0; a < action.ArgCombos.Length; a++)
            {
                var outcome = model.TryAction(state, action, a, out var next, out var error);
                if (outcome == ActionOutcome.Disabled)
                {
                    continue;
                }

                if (outcome == ActionOutcome.Error)
                {
                    exp.StepViolation = (ViolationKind.Error, action.Name,
                        $"action {action.Format(a)} threw {error!.GetType().Name}: {error.Message}", action.Index, a, null);
                    return exp;
                }

                var enc = model.Encode(next!);
                var key = model.Key(enc);
                exp.Succs.Add(new Successor(key, next!, enc, action.Index, a));
                stateKey ??= model.Key(state);
                if (key == stateKey)
                {
                    continue; // stuttering step: [][Step]_vars holds trivially
                }

                foreach (var step in model.StepInvariants)
                {
                    bool ok;
                    try
                    {
                        ok = step.Predicate(state, next!);
                    }
                    catch (Exception ex)
                    {
                        exp.StepViolation = (ViolationKind.Error, step.Name,
                            $"step invariant {step.Name} threw {ex.GetType().Name}: {ex.Message}", action.Index, a, next);
                        return exp;
                    }

                    if (!ok)
                    {
                        exp.StepViolation = (ViolationKind.StepInvariant, step.Name,
                            $"step invariant {step.Name} is FALSE for the last step", action.Index, a, next);
                        return exp;
                    }
                }
            }
        }

        if (checkDeadlock && exp.Succs.Count == 0)
        {
            exp.StateViolation = (ViolationKind.Deadlock, "deadlock", "no action is enabled in the last state");
        }

        return exp;
    }

    private static bool SafeEval(Func<object, bool> f, object state, out Exception? error)
    {
        error = null;
        try
        {
            return f(state);
        }
        catch (Exception ex)
        {
            error = ex;
            return false;
        }
    }
}

/// <summary>
/// Liveness under weak/strong fairness on the complete state graph. Every state may stutter
/// (TLA+ <c>[Next]_vars</c>), so each SCC — singletons included — is a candidate cycle. A
/// candidate is fair when every fairness unit is taken on an edge inside it, or (WF) disabled
/// at some state of it, or (SF) disabled at all its states. Components failing SF are refined by
/// removing the states where the unit is enabled and re-splitting into SCCs (Streett emptiness).
/// </summary>
internal sealed class LivenessChecker
{
    private readonly ModelDefinition model;
    private readonly StateGraph graph;
    private readonly ParallelOptions parallel;
    private readonly List<FairUnit> units = [];
    private readonly List<int>[] pred;
    private readonly int n;

    private readonly record struct FairUnit(int Action, int Args, FairnessKind Kind, string Label);

    public LivenessChecker(ModelDefinition model, StateGraph graph, ParallelOptions parallel)
    {
        this.model = model;
        this.graph = graph;
        this.parallel = parallel;
        n = graph.Count;
        foreach (var a in model.Actions.Where(a => a.Fairness is not null))
        {
            if (a.PerArgument)
            {
                for (int i = 0; i < a.ArgCombos.Length; i++)
                {
                    units.Add(new FairUnit(a.Index, i, a.Fairness!.Value, a.Format(i)));
                }
            }
            else
            {
                units.Add(new FairUnit(a.Index, -1, a.Fairness!.Value, a.Name));
            }
        }

        pred = new List<int>[n];
        for (int i = 0; i < n; i++)
        {
            pred[i] = [];
        }

        for (int s = 0; s < n; s++)
        {
            foreach (var e in graph.Succ[s])
            {
                if (e.Target >= 0 && e.Target != s)
                {
                    pred[e.Target].Add(s);
                }
            }
        }
    }

    private bool Satisfies(FairUnit u, int source, Edge e) =>
        e.Target != source && e.Action == u.Action && (u.Args < 0 || u.Args == e.Args);

    /// <summary>ENABLED &lt;&lt;A&gt;&gt;_vars: some edge of the unit leaves the state.</summary>
    private bool Enabled(FairUnit u, int s)
    {
        foreach (var e in graph.Succ[s])
        {
            if (Satisfies(u, s, e))
            {
                return true;
            }
        }

        return false;
    }

    private bool[] Eval(Func<object, bool> p)
    {
        var result = new bool[n];
        Parallel.For(0, n, parallel, i => result[i] = p(graph.States[i]));
        return result;
    }

    public Violation? Check(NamedProperty prop)
    {
        var t = prop.Temporal;
        bool[] goal;
        bool[] trigger;
        bool[] allowed;
        string description;
        switch (t.Kind)
        {
            case TemporalKind.Eventually:
                goal = Eval(t.P);
                trigger = new bool[n];
                for (int i = 0; i < graph.InitCount; i++)
                {
                    trigger[i] = true;
                }

                allowed = ForwardReach(trigger, s => !goal[s]);
                description = $"<>P property {prop.Name}: a fair behavior never reaches P";
                break;
            case TemporalKind.AlwaysEventually:
                goal = Eval(t.P);
                trigger = Enumerable.Repeat(true, n).ToArray();
                allowed = goal.Select(g => !g).ToArray();
                description = $"[]<>P property {prop.Name}: a fair behavior eventually avoids P forever";
                break;
            case TemporalKind.LeadsTo:
                trigger = Eval(t.P);
                goal = Eval(t.Q!);
                allowed = goal.Select(g => !g).ToArray();
                description = $"P ~> Q property {prop.Name}: P holds but a fair behavior never reaches Q afterwards";
                break;
            default:
                return null;
        }

        var fairComponents = FairComponents(allowed);
        if (fairComponents.Count == 0)
        {
            return null;
        }

        var compOf = new int[n];
        Array.Fill(compOf, -1);
        for (int c = 0; c < fairComponents.Count; c++)
        {
            foreach (var s in fairComponents[c])
            {
                compOf[s] = c;
            }
        }

        // States (in allowed) that can reach a fair component while staying in allowed.
        var canReach = new bool[n];
        var queue = new Queue<int>();
        for (int s = 0; s < n; s++)
        {
            if (compOf[s] >= 0)
            {
                canReach[s] = true;
                queue.Enqueue(s);
            }
        }

        while (queue.Count > 0)
        {
            int s = queue.Dequeue();
            foreach (var p in pred[s])
            {
                if (allowed[p] && !canReach[p])
                {
                    canReach[p] = true;
                    queue.Enqueue(p);
                }
            }
        }

        int best = -1;
        for (int s = 0; s < n; s++)
        {
            if (trigger[s] && allowed[s] && canReach[s] && (best < 0 || graph.Depth[s] < graph.Depth[best]))
            {
                best = s;
            }
        }

        if (best < 0)
        {
            return null;
        }

        // Stem: shortest path to the trigger (inside allowed for <>P, where the trigger is initial).
        var path = new List<int>();
        for (int cur = best; cur >= 0; cur = graph.Parent[cur])
        {
            path.Add(cur);
        }

        path.Reverse();
        var labels = new List<(string, IReadOnlyList<KeyValuePair<string, string>>)>();
        for (int i = 0; i < path.Count; i++)
        {
            labels.Add(i == 0 ? ("Init", []) : Label(graph.ParentAction[path[i]], graph.ParentArgs[path[i]]));
        }

        // Then to the nearest fair-component state, staying in allowed.
        var toComp = Bfs(best, s => allowed[s] && canReach[s], s => compOf[s] >= 0);
        AppendPath(path, labels, toComp);
        int entry = path[^1];
        var comp = fairComponents[compOf[entry]];
        var loop = BuildLoop(comp, entry);
        int loopStart = path.Count - 1;
        AppendPath(path, labels, loop);
        bool stutters = loop.Count == 0;

        var steps = new List<TraceStep>(path.Count);
        for (int i = 0; i < path.Count; i++)
        {
            steps.Add(new TraceStep(i, labels[i].Item1, labels[i].Item2, graph.States[path[i]], graph.Encoded[path[i]]));
        }

        var fairness = units.Count == 0 ? "no fairness constraints" : "fairness: " + string.Join(", ", units.Select(u => (u.Kind == FairnessKind.Weak ? "WF(" : "SF(") + u.Label + ")"));
        return new Violation
        {
            Kind = ViolationKind.Liveness,
            Name = prop.Name,
            Message = description + " (" + fairness + ")",
            Trace = steps,
            LoopStart = loopStart,
            Stutters = stutters,
        };
    }

    private (string, IReadOnlyList<KeyValuePair<string, string>>) Label(int action, int args)
    {
        var a = model.Actions[action];
        return (a.Name, a.ArgPairs(args));
    }

    private readonly record struct Hop(int State, (string, IReadOnlyList<KeyValuePair<string, string>>) Label);

    private static void AppendPath(List<int> path, List<(string, IReadOnlyList<KeyValuePair<string, string>>)> labels, List<Hop> hops)
    {
        foreach (var h in hops)
        {
            path.Add(h.State);
            labels.Add(h.Label);
        }
    }

    /// <summary>Shortest path of real (non-self-loop) edges from <paramref name="from"/> to a goal state; empty if from is a goal.</summary>
    private List<Hop> Bfs(int from, Func<int, bool> inside, Func<int, bool> isGoal)
    {
        if (isGoal(from))
        {
            return [];
        }

        var prev = new Dictionary<int, (int Prev, Edge Edge)> { [from] = (-1, default) };
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            int s = queue.Dequeue();
            foreach (var e in graph.Succ[s])
            {
                if (e.Target < 0 || e.Target == s || prev.ContainsKey(e.Target) || !inside(e.Target))
                {
                    continue;
                }

                prev[e.Target] = (s, e);
                if (isGoal(e.Target))
                {
                    var hops = new List<Hop>();
                    for (int cur = e.Target; cur != from; cur = prev[cur].Prev)
                    {
                        var edge = prev[cur].Edge;
                        hops.Add(new Hop(cur, Label(edge.Action, edge.Args)));
                    }

                    hops.Reverse();
                    return hops;
                }

                queue.Enqueue(e.Target);
            }
        }

        throw new InvalidOperationException("liveness: no path inside component (internal error)");
    }

    /// <summary>A cycle from entry back to entry inside the component that satisfies every fairness unit; empty = stutter at entry.</summary>
    private List<Hop> BuildLoop(HashSet<int> comp, int entry)
    {
        var hops = new List<Hop>();
        int cur = entry;
        foreach (var u in units)
        {
            if (AlreadySatisfied(u, entry, hops))
            {
                continue;
            }

            // Taken inside the component: route through one such edge.
            (int Src, Edge E)? taken = null;
            foreach (var s in comp)
            {
                foreach (var e in graph.Succ[s])
                {
                    if (comp.Contains(e.Target) && Satisfies(u, s, e))
                    {
                        taken = (s, e);
                        break;
                    }
                }

                if (taken is not null)
                {
                    break;
                }
            }

            if (taken is { } t)
            {
                int src = t.Src;
                hops.AddRange(Bfs(cur, comp.Contains, s => s == src));
                hops.Add(new Hop(t.E.Target, Label(t.E.Action, t.E.Args)));
                cur = t.E.Target;
            }
            else if (u.Kind == FairnessKind.Weak)
            {
                // Must visit a state where the unit is disabled.
                if (Enabled(u, cur))
                {
                    hops.AddRange(Bfs(cur, comp.Contains, s => !Enabled(u, s)));
                    if (hops.Count > 0)
                    {
                        cur = hops[^1].State;
                    }
                }
            }

            // SF not taken: disabled everywhere in a fair component, nothing to do.
        }

        if (cur != entry || hops.Count > 0)
        {
            hops.AddRange(Bfs(cur, comp.Contains, s => s == entry));
        }

        return hops;
    }

    /// <summary>True when the loop built so far already takes the unit or (WF) visits a state where it is disabled.</summary>
    private bool AlreadySatisfied(FairUnit u, int entry, List<Hop> hops)
    {
        int prev = entry;
        if (u.Kind == FairnessKind.Weak && !Enabled(u, entry))
        {
            return true;
        }

        foreach (var h in hops)
        {
            foreach (var e in graph.Succ[prev])
            {
                if (e.Target == h.State && Satisfies(u, prev, e) && model.Actions[e.Action].Format(e.Args) == FormatLabel(h.Label))
                {
                    return true;
                }
            }

            if (u.Kind == FairnessKind.Weak && !Enabled(u, h.State))
            {
                return true;
            }

            prev = h.State;
        }

        return false;
    }

    private static string FormatLabel((string Action, IReadOnlyList<KeyValuePair<string, string>> Args) label) =>
        label.Args.Count == 0 ? label.Action : label.Action + "(" + string.Join(", ", label.Args.Select(a => a.Key + "=" + a.Value)) + ")";

    /// <summary>Fair SCCs of the subgraph induced by <paramref name="allowed"/>.</summary>
    private List<HashSet<int>> FairComponents(bool[] allowed)
    {
        var result = new List<HashSet<int>>();
        var work = new Stack<HashSet<int>>();
        foreach (var scc in Tarjan(Enumerable.Range(0, n).Where(s => allowed[s]), s => allowed[s]))
        {
            work.Push(scc);
        }

        while (work.Count > 0)
        {
            var c = work.Pop();
            bool discard = false;
            var remove = new HashSet<int>();
            foreach (var u in units)
            {
                bool taken = false;
                bool enabledSome = false;
                bool enabledAll = true;
                foreach (var s in c)
                {
                    bool en = false;
                    foreach (var e in graph.Succ[s])
                    {
                        if (Satisfies(u, s, e))
                        {
                            en = true;
                            if (c.Contains(e.Target))
                            {
                                taken = true;
                            }
                        }
                    }

                    enabledSome |= en;
                    enabledAll &= en;
                }

                if (taken)
                {
                    continue;
                }

                if (u.Kind == FairnessKind.Weak && enabledAll)
                {
                    discard = true; // continuously enabled in every sub-cycle, never taken
                    break;
                }

                if (u.Kind == FairnessKind.Strong && enabledSome)
                {
                    foreach (var s in c)
                    {
                        if (Enabled(u, s))
                        {
                            remove.Add(s);
                        }
                    }
                }
            }

            if (discard)
            {
                continue;
            }

            if (remove.Count == 0)
            {
                result.Add(c);
                continue;
            }

            var rest = c.Where(s => !remove.Contains(s)).ToList();
            foreach (var scc in Tarjan(rest, s => c.Contains(s) && !remove.Contains(s)))
            {
                work.Push(scc);
            }
        }

        // Deterministic order: by smallest BFS depth / id inside.
        return [.. result.OrderBy(c => c.Min(s => (long)graph.Depth[s] * n + s))];
    }

    /// <summary>Iterative Tarjan SCC over the nodes with edges restricted to <paramref name="inside"/>.</summary>
    private List<HashSet<int>> Tarjan(IEnumerable<int> nodes, Func<int, bool> inside)
    {
        var index = new Dictionary<int, int>();
        var low = new Dictionary<int, int>();
        var onStack = new HashSet<int>();
        var stack = new Stack<int>();
        var result = new List<HashSet<int>>();
        int counter = 0;
        var call = new Stack<(int Node, int EdgeIdx)>();
        foreach (var root in nodes)
        {
            if (index.ContainsKey(root))
            {
                continue;
            }

            call.Push((root, 0));
            index[root] = low[root] = counter++;
            stack.Push(root);
            onStack.Add(root);
            while (call.Count > 0)
            {
                var (v, ei) = call.Pop();
                var edges = graph.Succ[v];
                bool descended = false;
                while (ei < edges.Length)
                {
                    int w = edges[ei].Target;
                    ei++;
                    if (w < 0 || !inside(w))
                    {
                        continue;
                    }

                    if (!index.ContainsKey(w))
                    {
                        call.Push((v, ei));
                        call.Push((w, 0));
                        index[w] = low[w] = counter++;
                        stack.Push(w);
                        onStack.Add(w);
                        descended = true;
                        break;
                    }

                    if (onStack.Contains(w))
                    {
                        low[v] = Math.Min(low[v], index[w]);
                    }
                }

                if (descended)
                {
                    continue;
                }

                if (low[v] == index[v])
                {
                    var scc = new HashSet<int>();
                    int w;
                    do
                    {
                        w = stack.Pop();
                        onStack.Remove(w);
                        scc.Add(w);
                    }
                    while (w != v);
                    result.Add(scc);
                }

                if (call.Count > 0)
                {
                    var parent = call.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[v]);
                }
            }
        }

        return result;
    }

    private bool[] ForwardReach(bool[] start, Func<int, bool> inside)
    {
        var seen = new bool[n];
        var queue = new Queue<int>();
        for (int s = 0; s < n; s++)
        {
            if (start[s] && inside(s))
            {
                seen[s] = true;
                queue.Enqueue(s);
            }
        }

        while (queue.Count > 0)
        {
            int s = queue.Dequeue();
            foreach (var e in graph.Succ[s])
            {
                if (e.Target >= 0 && !seen[e.Target] && inside(e.Target))
                {
                    seen[e.Target] = true;
                    queue.Enqueue(e.Target);
                }
            }
        }

        return seen;
    }
}
