namespace TlaCs;

/// <summary>Marks a class or struct as a TLA+ model. The name becomes the TLA+ module name.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class TlaModelAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>A state variable. Fields and properties are ordered by name in the canonical state.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class TlaStateAttribute : Attribute;

/// <summary>
/// An initial-state method. Instance methods mutate a freshly constructed model (return void, or
/// bool where false means "no initial state for these arguments"); parameters take domains like
/// actions and produce one initial state per argument combination. Static methods may return the
/// model type or an IEnumerable of it.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TlaInitAttribute : Attribute;

/// <summary>
/// An action. Instance method mutating the model; return false (or call <see cref="Tla.Guard"/>)
/// when disabled. Parameters are quantified over their domains (see <see cref="TlaDomainAttribute"/>,
/// <see cref="TlaRangeAttribute"/>, <see cref="TlaDomainFromAttribute"/>; bool and enum parameters
/// default to all their values).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TlaActionAttribute : Attribute;

/// <summary>Explicit finite domain of an action/init parameter.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class TlaDomainAttribute(params object[] values) : Attribute
{
    public object[] Values { get; } = values;
}

/// <summary>Inclusive integer range domain of an action/init parameter.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class TlaRangeAttribute(long min, long max) : Attribute
{
    public long Min { get; } = min;
    public long Max { get; } = max;
}

/// <summary>Domain taken from a static member (field, property or parameterless method) returning an IEnumerable.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class TlaDomainFromAttribute(string member) : Attribute
{
    public string Member { get; } = member;
}

/// <summary>A state invariant: <c>[]Inv</c>. Instance bool method/property, or static bool method taking the model.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
public sealed class TlaInvariantAttribute : Attribute;

/// <summary>
/// An action invariant <c>[][Step]_vars</c>: static <c>bool (M before, M after)</c> or instance
/// <c>bool (M after)</c> where <c>this</c> is the before state. Stuttering steps are not checked.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TlaStepInvariantAttribute : Attribute;

public enum FairnessKind
{
    Weak,
    Strong,
}

/// <summary>
/// Fairness of an action: WF_vars(A) or SF_vars(A). With <see cref="PerArgument"/> the condition
/// holds for every argument tuple separately (<c>\A p \in D : WF_vars(A(p))</c>) instead of for
/// the action as a whole (<c>WF_vars(\E p \in D : A(p))</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TlaFairAttribute(FairnessKind kind = FairnessKind.Weak) : Attribute
{
    public FairnessKind Kind { get; } = kind;
    public bool PerArgument { get; set; }
}

/// <summary>A temporal property: a static property, field or parameterless method returning <see cref="TlaTemporal"/>.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class TlaPropertyAttribute : Attribute;

/// <summary>Helpers usable inside model code (and understood by the transpiler).</summary>
public static class Tla
{
    /// <summary>Disables the current action when <paramref name="condition"/> is false.</summary>
    public static void Guard(bool condition)
    {
        if (!condition)
        {
            throw new TlaGuardException();
        }
    }

    public static bool Implies(bool premise, bool conclusion) => !premise || conclusion;
}

/// <summary>Thrown by <see cref="Tla.Guard"/>; the checker treats it as "action not enabled".</summary>
public sealed class TlaGuardException : Exception
{
    public TlaGuardException()
        : base("Tla.Guard condition is false")
    {
    }
}
