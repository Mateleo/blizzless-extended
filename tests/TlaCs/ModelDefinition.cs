using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace TlaCs;

/// <summary>One <see cref="TlaStateAttribute"/> member.</summary>
public sealed class StateMember
{
    private readonly Func<object, object?> getter;
    private readonly Action<object, object?> setter;

    internal StateMember(string name, Type type, Func<object, object?> getter, Action<object, object?> setter)
    {
        Name = name;
        Type = type;
        this.getter = getter;
        this.setter = setter;
    }

    public string Name { get; }

    public Type Type { get; }

    public object? Get(object model) => getter(model);

    public void Set(object model, object? value) => setter(model, value);
}

/// <summary>An action or init method with its finite argument tuples.</summary>
public sealed class ActionDef
{
    internal ActionDef(string name, int index, MethodInfo method, object?[][] argCombos, FairnessKind? fairness, bool perArgument)
    {
        Name = name;
        Index = index;
        Method = method;
        Parameters = method.GetParameters();
        ArgCombos = argCombos;
        Fairness = fairness;
        PerArgument = perArgument;
    }

    public string Name { get; }

    public int Index { get; }

    public MethodInfo Method { get; }

    public ParameterInfo[] Parameters { get; }

    public object?[][] ArgCombos { get; }

    public FairnessKind? Fairness { get; }

    public bool PerArgument { get; }

    public IReadOnlyList<KeyValuePair<string, string>> ArgPairs(int argIndex)
    {
        var args = ArgCombos[argIndex];
        var list = new List<KeyValuePair<string, string>>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            list.Add(new(Parameters[i].Name ?? $"arg{i}", StateCodec.Encode(args[i]).Text));
        }

        return list;
    }

    public string Format(int argIndex)
    {
        if (Parameters.Length == 0)
        {
            return Name;
        }

        return Name + "(" + string.Join(", ", ArgPairs(argIndex).Select(p => p.Key + "=" + p.Value)) + ")";
    }
}

public enum ActionOutcome
{
    Disabled,
    Enabled,
    Error,
}

public sealed class NamedPredicate(string name, Func<object, bool> predicate)
{
    public string Name { get; } = name;

    public Func<object, bool> Predicate { get; } = predicate;
}

public sealed class NamedStepPredicate(string name, Func<object, object, bool> predicate)
{
    public string Name { get; } = name;

    public Func<object, object, bool> Predicate { get; } = predicate;
}

public sealed class NamedProperty(string name, TlaTemporal temporal)
{
    public string Name { get; } = name;

    public TlaTemporal Temporal { get; } = temporal;
}

/// <summary>Reflection view of a <see cref="TlaModelAttribute"/> type, shared by the checker and the trace validator.</summary>
public sealed class ModelDefinition
{
    private static readonly ConcurrentDictionary<Type, ModelDefinition> Cache = new();
    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private ModelDefinition(Type type)
    {
        Type = type;
        Name = type.GetCustomAttribute<TlaModelAttribute>()?.Name ?? type.Name;
        State = DiscoverState(type);
        if (State.Count == 0)
        {
            throw new InvalidOperationException($"Model {Name} has no [TlaState] members.");
        }

        var methods = type.GetMethods(AllMembers).OrderBy(m => m.MetadataToken).ToArray();
        Inits = [.. methods.Where(m => m.IsDefined(typeof(TlaInitAttribute))).Select((m, i) => MakeAction(m, i))];
        if (Inits.Count == 0)
        {
            throw new InvalidOperationException($"Model {Name} has no [TlaInit] method.");
        }

        Actions = [.. methods.Where(m => m.IsDefined(typeof(TlaActionAttribute))).Select((m, i) => MakeAction(m, i))];
        Invariants = DiscoverInvariants(type);
        StepInvariants = [.. methods.Where(m => m.IsDefined(typeof(TlaStepInvariantAttribute))).Select(MakeStepInvariant)];
        Properties = DiscoverProperties(type);
    }

    public string Name { get; }

    public Type Type { get; }

    public IReadOnlyList<StateMember> State { get; }

    public IReadOnlyList<ActionDef> Inits { get; }

    public IReadOnlyList<ActionDef> Actions { get; }

    public IReadOnlyList<NamedPredicate> Invariants { get; }

    public IReadOnlyList<NamedStepPredicate> StepInvariants { get; }

    public IReadOnlyList<NamedProperty> Properties { get; }

    public static ModelDefinition For(Type type) => Cache.GetOrAdd(type, static t => new ModelDefinition(t));

    public static ModelDefinition For<T>() => For(typeof(T));

    /// <summary>A freshly constructed model (field initializers run, state not yet initialized).</summary>
    public object CreateBlank() => Activator.CreateInstance(Type, nonPublic: true)
        ?? throw new InvalidOperationException($"Cannot construct {Type}.");

    public object Clone(object state)
    {
        var copy = DeepCloner.ShallowCopy(state);
        foreach (var m in State)
        {
            m.Set(copy, DeepCloner.Clone(m.Get(state)));
        }

        return copy;
    }

    public CVal[] Encode(object state)
    {
        var vals = new CVal[State.Count];
        for (int i = 0; i < vals.Length; i++)
        {
            vals[i] = StateCodec.Encode(State[i].Get(state));
        }

        return vals;
    }

    /// <summary>Canonical key: equal for structurally equal states.</summary>
    public string Key(object state) => Key(Encode(state));

    public string Key(CVal[] encoded)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < encoded.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(State[i].Name).Append('=').Append(encoded[i].Text);
        }

        return sb.ToString();
    }

    public string Describe(object state) => Key(state);

    /// <summary>Compact "field=value" list of what changed between two states.</summary>
    public List<string> Diff(object before, object after) => Diff(Encode(before), Encode(after));

    public List<string> Diff(CVal[] before, CVal[] after)
    {
        var output = new List<string>();
        for (int i = 0; i < State.Count; i++)
        {
            CVal.Diff(State[i].Name, before[i], after[i], output);
        }

        return output;
    }

    public IEnumerable<object> InitialStates()
    {
        foreach (var init in Inits)
        {
            for (int a = 0; a < init.ArgCombos.Length; a++)
            {
                var args = init.ArgCombos[a];
                if (init.Method.IsStatic)
                {
                    var result = Invoke(init.Method, null, args);
                    if (result is IEnumerable many && result.GetType() != Type)
                    {
                        foreach (var s in many)
                        {
                            if (s is not null)
                            {
                                yield return s;
                            }
                        }
                    }
                    else if (result is not null && Type.IsInstanceOfType(result))
                    {
                        yield return result;
                    }

                    continue;
                }

                var blank = CreateBlank();
                object? ret;
                try
                {
                    ret = Invoke(init.Method, blank, args);
                }
                catch (TlaGuardException)
                {
                    continue;
                }

                if (ret is false)
                {
                    continue;
                }

                yield return blank;
            }
        }
    }

    /// <summary>Runs an action on a copy of <paramref name="state"/>.</summary>
    public ActionOutcome TryAction(object state, ActionDef action, int argIndex, out object? next, out Exception? error)
    {
        var copy = Clone(state);
        next = null;
        error = null;
        try
        {
            var ret = Invoke(action.Method, action.Method.IsStatic ? null : copy, action.ArgCombos[argIndex]);
            if (ret is false)
            {
                return ActionOutcome.Disabled;
            }
        }
        catch (TlaGuardException)
        {
            return ActionOutcome.Disabled;
        }
        catch (Exception ex)
        {
            error = ex;
            return ActionOutcome.Error;
        }

        next = copy;
        return ActionOutcome.Enabled;
    }

    private static object? Invoke(MethodInfo method, object? target, object?[] args) =>
        method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, args.Length == 0 ? null : (object?[])args.Clone(), CultureInfo.InvariantCulture);

    private static List<StateMember> DiscoverState(Type type)
    {
        var members = new List<StateMember>();
        foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (f.IsDefined(typeof(TlaStateAttribute)))
            {
                members.Add(new StateMember(f.Name, f.FieldType, f.GetValue, f.SetValue));
            }
        }

        foreach (var p in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!p.IsDefined(typeof(TlaStateAttribute)))
            {
                continue;
            }

            var setMethod = p.GetSetMethod(true);
            Action<object, object?> set;
            if (setMethod is not null)
            {
                set = (o, v) => p.SetValue(o, v);
            }
            else
            {
                var backing = type.GetField($"<{p.Name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new InvalidOperationException($"[TlaState] property {type.Name}.{p.Name} needs a setter or must be an auto-property.");
                set = backing.SetValue;
            }

            members.Add(new StateMember(p.Name, p.PropertyType, p.GetValue, set));
        }

        members.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return members;
    }

    private ActionDef MakeAction(MethodInfo m, int index)
    {
        var parameters = m.GetParameters();
        var domains = parameters.Select(p => DomainOf(m, p)).ToArray();
        var combos = new List<object?[]>();
        Cartesian(domains, 0, new object?[parameters.Length], combos);
        var fair = m.GetCustomAttribute<TlaFairAttribute>();
        return new ActionDef(m.Name, index, m, [.. combos], fair?.Kind, fair?.PerArgument ?? false);
    }

    private static void Cartesian(object?[][] domains, int i, object?[] current, List<object?[]> output)
    {
        if (i == domains.Length)
        {
            output.Add((object?[])current.Clone());
            return;
        }

        foreach (var v in domains[i])
        {
            current[i] = v;
            Cartesian(domains, i + 1, current, output);
        }
    }

    private object?[] DomainOf(MethodInfo m, ParameterInfo p)
    {
        var t = p.ParameterType;
        IEnumerable<object?> raw;
        if (p.GetCustomAttribute<TlaDomainAttribute>() is { } dom)
        {
            raw = dom.Values;
        }
        else if (p.GetCustomAttribute<TlaRangeAttribute>() is { } range)
        {
            var list = new List<object?>();
            for (long v = range.Min; v <= range.Max; v++)
            {
                list.Add(v);
            }

            raw = list;
        }
        else if (p.GetCustomAttribute<TlaDomainFromAttribute>() is { } from)
        {
            raw = ReadStaticEnumerable(from.Member);
        }
        else if (t == typeof(bool))
        {
            raw = [false, true];
        }
        else if (t.IsEnum)
        {
            raw = Enum.GetValues(t).Cast<object?>();
        }
        else
        {
            throw new InvalidOperationException($"{Name}.{m.Name}: parameter '{p.Name}' needs [TlaDomain], [TlaRange] or [TlaDomainFrom].");
        }

        return [.. raw.Select(v => ConvertTo(v, t))];
    }

    private IEnumerable<object?> ReadStaticEnumerable(string member)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
        object? value = Type.GetField(member, flags)?.GetValue(null)
            ?? Type.GetProperty(member, flags)?.GetValue(null)
            ?? Type.GetMethod(member, flags, Type.EmptyTypes)?.Invoke(null, null);
        if (value is not IEnumerable e)
        {
            throw new InvalidOperationException($"{Name}: [TlaDomainFrom(\"{member}\")] must name a static IEnumerable member.");
        }

        return e.Cast<object?>();
    }

    internal static object? ConvertTo(object? v, Type t)
    {
        if (v is null || t.IsInstanceOfType(v))
        {
            return v;
        }

        var target = Nullable.GetUnderlyingType(t) ?? t;
        if (target.IsEnum)
        {
            return v is string s ? Enum.Parse(target, s) : Enum.ToObject(target, v);
        }

        return Convert.ChangeType(v, target, CultureInfo.InvariantCulture);
    }

    private List<NamedPredicate> DiscoverInvariants(Type type)
    {
        var list = new List<(int Token, NamedPredicate Pred)>();
        foreach (var m in type.GetMethods(AllMembers).Where(m => m.IsDefined(typeof(TlaInvariantAttribute))))
        {
            if (m.ReturnType != typeof(bool))
            {
                throw new InvalidOperationException($"{Name}.{m.Name}: invariants must return bool.");
            }

            var ps = m.GetParameters();
            Func<object, bool> f = (m.IsStatic, ps.Length) switch
            {
                (false, 0) => o => (bool)Invoke(m, o, [])!,
                (true, 1) => o => (bool)Invoke(m, null, [o])!,
                _ => throw new InvalidOperationException($"{Name}.{m.Name}: invariant must be an instance method without parameters or a static method taking the model."),
            };
            list.Add((m.MetadataToken, new NamedPredicate(m.Name, f)));
        }

        foreach (var p in type.GetProperties(AllMembers).Where(p => p.IsDefined(typeof(TlaInvariantAttribute))))
        {
            if (p.PropertyType != typeof(bool))
            {
                throw new InvalidOperationException($"{Name}.{p.Name}: invariants must be bool.");
            }

            var getter = p.GetGetMethod(true)!;
            list.Add((getter.MetadataToken, new NamedPredicate(p.Name, o => (bool)Invoke(getter, getter.IsStatic ? null : o, [])!)));
        }

        return [.. list.OrderBy(x => x.Token).Select(x => x.Pred)];
    }

    private NamedStepPredicate MakeStepInvariant(MethodInfo m)
    {
        var ps = m.GetParameters();
        if (m.ReturnType != typeof(bool))
        {
            throw new InvalidOperationException($"{Name}.{m.Name}: step invariants must return bool.");
        }

        Func<object, object, bool> f = (m.IsStatic, ps.Length) switch
        {
            (true, 2) => (b, a) => (bool)Invoke(m, null, [b, a])!,
            (false, 1) => (b, a) => (bool)Invoke(m, b, [a])!,
            _ => throw new InvalidOperationException($"{Name}.{m.Name}: step invariant must be static bool (M before, M after) or instance bool (M after)."),
        };
        return new NamedStepPredicate(m.Name, f);
    }

    private List<NamedProperty> DiscoverProperties(Type type)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var list = new List<(int Token, NamedProperty Prop)>();
        foreach (var member in type.GetMembers(flags).Where(m => m.IsDefined(typeof(TlaPropertyAttribute))))
        {
            object? value = member switch
            {
                PropertyInfo p => p.GetValue(null),
                FieldInfo f => f.GetValue(null),
                MethodInfo mi when mi.GetParameters().Length == 0 => Invoke(mi, null, []),
                _ => null,
            };
            if (value is not TlaTemporal t)
            {
                throw new InvalidOperationException($"{Name}.{member.Name}: [TlaProperty] must be a static member returning TlaTemporal.");
            }

            list.Add((member.MetadataToken, new NamedProperty(member.Name, t)));
        }

        return [.. list.OrderBy(x => x.Token).Select(x => x.Prop)];
    }
}

/// <summary>Finds [TlaModel] types by name in loaded (or explicitly given) assemblies.</summary>
public static class ModelRegistry
{
    private static readonly ConcurrentDictionary<string, Type> Registered = new(StringComparer.Ordinal);

    public static void Register(Type type)
    {
        var name = type.GetCustomAttribute<TlaModelAttribute>()?.Name ?? type.Name;
        Registered[name] = type;
    }

    public static void RegisterAssembly(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = [.. ex.Types.Where(t => t is not null).Cast<Type>()];
        }

        foreach (var t in types)
        {
            if (t.IsDefined(typeof(TlaModelAttribute), false))
            {
                Register(t);
            }
        }
    }

    public static IReadOnlyCollection<string> Names
    {
        get
        {
            ScanLoaded();
            return [.. Registered.Keys.OrderBy(k => k, StringComparer.Ordinal)];
        }
    }

    public static ModelDefinition Find(string name)
    {
        if (!Registered.ContainsKey(name))
        {
            ScanLoaded();
        }

        return Registered.TryGetValue(name, out var t)
            ? ModelDefinition.For(t)
            : throw new KeyNotFoundException($"No [TlaModel(\"{name}\")] found. Known: {string.Join(", ", Names)}");
    }

    private static void ScanLoaded()
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!asm.IsDynamic && asm.GetReferencedAssemblies().Any(r => r.Name == typeof(ModelRegistry).Assembly.GetName().Name)
                || asm == typeof(ModelRegistry).Assembly)
            {
                RegisterAssembly(asm);
            }
        }
    }
}
