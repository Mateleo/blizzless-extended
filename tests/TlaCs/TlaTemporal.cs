namespace TlaCs;

public enum TemporalKind
{
    /// <summary><c>[]P</c></summary>
    Always,

    /// <summary><c>&lt;&gt;P</c></summary>
    Eventually,

    /// <summary><c>P ~&gt; Q</c></summary>
    LeadsTo,

    /// <summary><c>[]&lt;&gt;P</c></summary>
    AlwaysEventually,
}

/// <summary>Temporal property descriptor returned by <see cref="TlaPropertyAttribute"/> members.</summary>
public sealed class TlaTemporal
{
    private TlaTemporal(TemporalKind kind, Func<object, bool> p, Func<object, bool>? q)
    {
        Kind = kind;
        P = p;
        Q = q;
    }

    public TemporalKind Kind { get; }

    /// <summary>The state predicate (the premise for LeadsTo).</summary>
    public Func<object, bool> P { get; }

    /// <summary>The goal predicate of LeadsTo; null otherwise.</summary>
    public Func<object, bool>? Q { get; }

    public static TlaTemporal Always<T>(Func<T, bool> p) => new(TemporalKind.Always, Wrap(p), null);

    public static TlaTemporal Eventually<T>(Func<T, bool> p) => new(TemporalKind.Eventually, Wrap(p), null);

    public static TlaTemporal AlwaysEventually<T>(Func<T, bool> p) => new(TemporalKind.AlwaysEventually, Wrap(p), null);

    public static TlaTemporal LeadsTo<T>(Func<T, bool> p, Func<T, bool> q) => new(TemporalKind.LeadsTo, Wrap(p), Wrap(q));

    private static Func<object, bool> Wrap<T>(Func<T, bool> f) => o => f((T)o);

    public string Describe() => Kind switch
    {
        TemporalKind.Always => "[]P",
        TemporalKind.Eventually => "<>P",
        TemporalKind.LeadsTo => "P ~> Q",
        TemporalKind.AlwaysEventually => "[]<>P",
        _ => Kind.ToString(),
    };
}
