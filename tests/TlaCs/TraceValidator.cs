using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TlaCs;

public sealed class TraceOptions
{
    /// <summary>Only validate records of this model (records without "model" default to it).</summary>
    public string? Model { get; set; }

    /// <summary>Check that the first record of each (model, instance) starts in an Init state.</summary>
    public bool CheckInit { get; set; } = true;

    // Runtime instances can have dimensions outside the finite exploration bounds.
    public Func<object, bool>? AdditionalInitialState { get; set; }

    public Func<string?, object, object, JsonElement, bool>? RuntimeTransition { get; set; }

    /// <summary>Check that each record's "before" equals the previous "after" of the same (model, instance).</summary>
    public bool CheckContinuity { get; set; } = true;

    /// <summary>Stop reporting after this many divergences.</summary>
    public int MaxDivergences { get; set; } = 20;
}

public sealed class TraceDivergence(int line, string message)
{
    public int Line { get; } = line;

    public string Message { get; } = message;
}

public sealed class TraceResult
{
    public int Records { get; set; }

    public int Skipped { get; set; }

    public List<TraceDivergence> Divergences { get; } = [];

    public bool Passed => Divergences.Count == 0;

    public string Format(string source)
    {
        var sb = new StringBuilder();
        foreach (var d in Divergences)
        {
            sb.Append(source).Append(':').Append(d.Line).Append(": ").AppendLine(d.Message);
        }

        sb.Append(source).Append(": ").Append(Passed ? "PASS" : "FAIL").Append($" records={Records} skipped={Skipped} divergences={Divergences.Count}");
        return sb.ToString();
    }
}

/// <summary>
/// Replays JSONL runtime transitions against a model:
/// <c>{"model":"M","action":"A","args":{...},"before":{...},"after":{...}}</c>.
/// <c>"action":"Init"</c> (with only "after") asserts an initial state; <c>"action":"*"</c> or no
/// action accepts any action; an optional "instance" separates interleaved runtime objects.
/// </summary>
public static class TraceValidator
{
    private static readonly JsonSerializerOptions Json = new()
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new JsonStringEnumConverter() },
    };

    public static TraceResult ValidateFile(string path, TraceOptions? options = null) =>
        Validate(File.ReadLines(path), options);

    public static TraceResult Validate(IEnumerable<string> lines, TraceOptions? options = null)
    {
        options ??= new TraceOptions();
        var result = new TraceResult();
        var last = new Dictionary<string, CVal[]>(StringComparer.Ordinal);
        var initKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int lineNo = 0;
        foreach (var raw in lines)
        {
            lineNo++;
            if (result.Divergences.Count >= options.MaxDivergences)
            {
                break;
            }

            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('#'))
            {
                continue;
            }

            try
            {
                ValidateRecord(line, lineNo, options, result, last, initKeys);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or NotSupportedException or FormatException or ArgumentException)
            {
                result.Divergences.Add(new TraceDivergence(lineNo, "malformed record: " + ex.Message));
            }
        }

        return result;
    }

    private static void ValidateRecord(string line, int lineNo, TraceOptions options, TraceResult result,
        Dictionary<string, CVal[]> last, Dictionary<string, HashSet<string>> initKeys)
    {
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        string modelName = Str(root, "model") ?? options.Model ?? throw new InvalidOperationException("record has no \"model\" and no --model was given");
        if (options.Model is not null && modelName != options.Model)
        {
            result.Skipped++;
            return;
        }

        var model = ModelRegistry.Find(modelName);
        result.Records++;
        string instance = modelName + "#" + (root.TryGetProperty("instance", out var inst) ? inst.ToString() : "");
        string? actionName = Str(root, "action");
        var after = ReadState(model, root, "after") ?? throw new InvalidOperationException("record has no \"after\" state");
        var afterEnc = model.Encode(after);
        var afterKey = model.Key(afterEnc);
        void Fail(string msg) => result.Divergences.Add(new TraceDivergence(lineNo, msg));

        if (actionName is "Init" or "init")
        {
            var keys = InitKeys(model, initKeys);
            if (!keys.Contains(afterKey) && options.AdditionalInitialState?.Invoke(after) != true)
            {
                Fail($"{modelName}: 'after' is not an initial state: {model.Key(afterEnc)}{ClosestInit(model, afterEnc)}");
            }

            CheckInvariants(model, after, "after", Fail);
            last[instance] = afterEnc;
            return;
        }

        var before = ReadState(model, root, "before") ?? throw new InvalidOperationException("record has no \"before\" state");
        var beforeEnc = model.Encode(before);
        var beforeKey = model.Key(beforeEnc);
        if (last.TryGetValue(instance, out var prevAfter))
        {
            if (options.CheckContinuity && model.Key(prevAfter) != beforeKey)
            {
                Fail($"{modelName}: 'before' does not continue the previous record's 'after': {string.Join(" ", model.Diff(prevAfter, beforeEnc))}");
            }
        }
        else if (options.CheckInit && !InitKeys(model, initKeys).Contains(beforeKey) && options.AdditionalInitialState?.Invoke(before) != true)
        {
            Fail($"{modelName}: first record does not start in an initial state: {beforeKey}{ClosestInit(model, beforeEnc)}");
        }

        last[instance] = afterEnc;
        CheckInvariants(model, before, "before", Fail);
        CheckInvariants(model, after, "after", Fail);

        root.TryGetProperty("args", out var argsEl);
        // Runtime-only actions still require continuity and both invariant checks.
        if (options.RuntimeTransition?.Invoke(actionName, before, after, argsEl) == true) return;

        // Legal transition?
        var candidates = model.Actions.Where(a => actionName is null or "*" || a.Name == actionName).ToList();
        if (candidates.Count == 0)
        {
            Fail($"{modelName}: unknown action '{actionName}' (actions: {string.Join(", ", model.Actions.Select(a => a.Name))})");
            return;
        }

        bool legal = false;
        bool anyEnabled = false;
        (int Diffs, string Label, List<string> Diff)? closest = null;
        foreach (var action in candidates)
        {
            for (int i = 0; i < action.ArgCombos.Length && !legal; i++)
            {
                if (!ArgsMatch(action, i, argsEl))
                {
                    continue;
                }

                var outcome = model.TryAction(before, action, i, out var next, out var error);
                if (outcome == ActionOutcome.Error)
                {
                    Fail($"{modelName}: action {action.Format(i)} threw {error!.GetType().Name}: {error.Message}");
                    continue;
                }

                if (outcome == ActionOutcome.Disabled)
                {
                    continue;
                }

                anyEnabled = true;
                var nextEnc = model.Encode(next!);
                if (model.Key(nextEnc) == afterKey)
                {
                    legal = true;
                    break;
                }

                // Diff "expected (model) -> got (runtime)".
                var diff = new List<string>();
                for (int f = 0; f < model.State.Count; f++)
                {
                    if (nextEnc[f].CompareTo(afterEnc[f]) != 0)
                    {
                        diff.Add($"{model.State[f].Name}: expected {nextEnc[f].Text}, got {afterEnc[f].Text}");
                    }
                }

                if (closest is null || diff.Count < closest.Value.Diffs)
                {
                    closest = (diff.Count, action.Format(i), diff);
                }
            }

            if (legal)
            {
                break;
            }
        }

        if (legal)
        {
            if (beforeKey != afterKey)
            {
                foreach (var step in model.StepInvariants)
                {
                    if (!step.Predicate(before, after))
                    {
                        Fail($"{modelName}: step invariant {step.Name} is FALSE: {string.Join(" ", model.Diff(beforeEnc, afterEnc))}");
                    }
                }
            }

            return;
        }

        var what = actionName is null or "*" ? "any action" : $"action {actionName}" + (argsEl.ValueKind == JsonValueKind.Object ? argsEl.GetRawText() : "");
        var change = model.Diff(beforeEnc, afterEnc);
        var msg = new StringBuilder($"{modelName}: illegal transition under {what}: runtime changed {(change.Count == 0 ? "(nothing)" : string.Join(" ", change))}");
        if (!anyEnabled)
        {
            msg.Append("; no matching action is enabled in 'before'");
        }
        else if (closest is { } c)
        {
            msg.Append($"; closest model step {c.Label} differs at ").Append(string.Join("; ", c.Diff));
        }

        Fail(msg.ToString());
    }

    private static void CheckInvariants(ModelDefinition model, object state, string which, Action<string> fail)
    {
        foreach (var inv in model.Invariants)
        {
            bool ok;
            try
            {
                ok = inv.Predicate(state);
            }
            catch (Exception ex)
            {
                fail($"{model.Name}: invariant {inv.Name} threw on '{which}': {ex.Message}");
                continue;
            }

            if (!ok)
            {
                fail($"{model.Name}: invariant {inv.Name} is FALSE in '{which}': {model.Describe(state)}");
            }
        }
    }

    private static HashSet<string> InitKeys(ModelDefinition model, Dictionary<string, HashSet<string>> cache)
    {
        if (!cache.TryGetValue(model.Name, out var keys))
        {
            keys = [.. model.InitialStates().Select(model.Key)];
            cache[model.Name] = keys;
        }

        return keys;
    }

    private static string ClosestInit(ModelDefinition model, CVal[] actual)
    {
        List<string>? best = null;
        foreach (var init in model.InitialStates())
        {
            var d = model.Diff(model.Encode(init), actual);
            if (best is null || d.Count < best.Count)
            {
                best = d;
            }
        }

        return best is null ? "" : "; differs from closest initial state at " + string.Join(" ", best);
    }

    private static bool ArgsMatch(ActionDef action, int combo, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        var values = action.ArgCombos[combo];
        for (int p = 0; p < action.Parameters.Length; p++)
        {
            var param = action.Parameters[p];
            JsonElement el = default;
            bool found = false;
            foreach (var prop in args.EnumerateObject())
            {
                if (string.Equals(prop.Name, param.Name, StringComparison.OrdinalIgnoreCase))
                {
                    el = prop.Value;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                continue;
            }

            var given = el.Deserialize(param.ParameterType, Json);
            if (StateCodec.Encode(given).CompareTo(StateCodec.Encode(values[p])) != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static object? ReadState(ModelDefinition model, JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var state = model.CreateBlank();
        foreach (var member in model.State)
        {
            JsonElement el = default;
            bool found = false;
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, member.Name, StringComparison.OrdinalIgnoreCase))
                {
                    el = prop.Value;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                throw new InvalidOperationException($"'{name}' is missing state field '{member.Name}'");
            }

            member.Set(state, el.Deserialize(member.Type, Json));
        }

        var known = model.State.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = obj.EnumerateObject().Select(p => p.Name).Where(n => !known.Contains(n)).ToList();
        if (extra.Count > 0)
        {
            throw new InvalidOperationException($"'{name}' has unknown state field(s) {string.Join(", ", extra)}");
        }

        return state;
    }

    private static string? Str(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
