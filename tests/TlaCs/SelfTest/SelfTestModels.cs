// Built-in models for `TlaCs self-test`. This file is compiled AND embedded as a resource, so the
// self-test model-checks and transpiles exactly the same source.
namespace TlaCs.SelfTest;

public enum Proc
{
    A,
    B,
}

public enum Phase
{
    Idle,
    Waiting,
    Critical,
}

/// <summary>Counts to Limit and then deadlocks (no action enabled).</summary>
[TlaModel("Counter")]
public sealed class CounterModel
{
    public const int Limit = 3;

    [TlaState] public int X;

    [TlaInit]
    public void Init()
    {
        X = 0;
    }

    [TlaAction]
    public bool Inc()
    {
        if (X >= Limit)
        {
            return false;
        }

        X = X + 1;
        return true;
    }

    [TlaAction]
    public bool Add([TlaRange(2, 3)] int n)
    {
        Tla.Guard(X + n <= Limit);
        X += n;
        return true;
    }

    [TlaInvariant]
    public bool InRange() => X >= 0 && X <= Limit;

    [TlaStepInvariant]
    public static bool Monotonic(CounterModel before, CounterModel after) => after.X > before.X;
}

/// <summary>Broken mutex: Enter ignores the lock, so both processes reach Critical.</summary>
[TlaModel("RacyMutex")]
public sealed class RacyMutexModel
{
    [TlaState] public Dictionary<Proc, Phase> Pc = [];

    [TlaInit]
    public void Init()
    {
        Pc = new Dictionary<Proc, Phase> { [Proc.A] = Phase.Idle, [Proc.B] = Phase.Idle };
    }

    [TlaAction]
    public bool Request(Proc p)
    {
        if (Pc[p] != Phase.Idle)
        {
            return false;
        }

        Pc[p] = Phase.Waiting;
        return true;
    }

    [TlaAction]
    public bool Enter(Proc p)
    {
        if (Pc[p] != Phase.Waiting)
        {
            return false;
        }

        Pc[p] = Phase.Critical;
        return true;
    }

    [TlaAction]
    public bool Exit(Proc p)
    {
        Tla.Guard(Pc[p] == Phase.Critical);
        Pc[p] = Phase.Idle;
        return true;
    }

    [TlaInvariant]
    public bool MutualExclusion() => Pc.Values.Count(v => v == Phase.Critical) <= 1;
}

/// <summary>
/// Lock-based mutex with only weak fairness on Enter: process B can grab the lock forever while
/// A waits (A's Enter is enabled only intermittently), so A can starve.
/// </summary>
[TlaModel("MutexWeak")]
public sealed class MutexWeakModel
{
    [TlaState] public Dictionary<Proc, Phase> Pc = [];
    [TlaState] public bool Lock;

    [TlaInit]
    public void Init()
    {
        Pc = new Dictionary<Proc, Phase> { [Proc.A] = Phase.Idle, [Proc.B] = Phase.Idle };
        Lock = false;
    }

    [TlaAction]
    public bool Request(Proc p)
    {
        if (Pc[p] != Phase.Idle)
        {
            return false;
        }

        Pc[p] = Phase.Waiting;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak, PerArgument = true)]
    public bool Enter(Proc p)
    {
        if (Pc[p] != Phase.Waiting || Lock)
        {
            return false;
        }

        Pc[p] = Phase.Critical;
        Lock = true;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak, PerArgument = true)]
    public bool Exit(Proc p)
    {
        Tla.Guard(Pc[p] == Phase.Critical);
        Pc[p] = Phase.Idle;
        Lock = false;
        return true;
    }

    [TlaInvariant]
    public bool MutualExclusion() => Pc.Values.Count(v => v == Phase.Critical) <= 1;

    [TlaInvariant]
    public bool LockHeld() => Lock == Pc.Values.Any(v => v == Phase.Critical);

    [TlaProperty]
    public static TlaTemporal NoStarvation => TlaTemporal.LeadsTo<MutexWeakModel>(m => m.Pc[Proc.A] == Phase.Waiting, m => m.Pc[Proc.A] == Phase.Critical);
}

/// <summary>Same mutex with strong fairness on Enter: A cannot starve.</summary>
[TlaModel("MutexStrong")]
public sealed class MutexStrongModel
{
    [TlaState] public Dictionary<Proc, Phase> Pc = [];
    [TlaState] public bool Lock;

    [TlaInit]
    public void Init()
    {
        Pc = new Dictionary<Proc, Phase> { [Proc.A] = Phase.Idle, [Proc.B] = Phase.Idle };
        Lock = false;
    }

    [TlaAction]
    public bool Request(Proc p)
    {
        if (Pc[p] != Phase.Idle)
        {
            return false;
        }

        Pc[p] = Phase.Waiting;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Strong, PerArgument = true)]
    public bool Enter(Proc p)
    {
        if (Pc[p] != Phase.Waiting || Lock)
        {
            return false;
        }

        Pc[p] = Phase.Critical;
        Lock = true;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak, PerArgument = true)]
    public bool Exit(Proc p)
    {
        Tla.Guard(Pc[p] == Phase.Critical);
        Pc[p] = Phase.Idle;
        Lock = false;
        return true;
    }

    [TlaInvariant]
    public bool MutualExclusion() => Pc.Values.Count(v => v == Phase.Critical) <= 1;

    [TlaInvariant]
    public bool LockHeld() => Lock == Pc.Values.Any(v => v == Phase.Critical);

    [TlaProperty]
    public static TlaTemporal NoStarvation => TlaTemporal.LeadsTo<MutexStrongModel>(m => m.Pc[Proc.A] == Phase.Waiting, m => m.Pc[Proc.A] == Phase.Critical);

    [TlaProperty]
    public static TlaTemporal LockReleased => TlaTemporal.AlwaysEventually<MutexStrongModel>(m => !m.Lock);

    [TlaProperty]
    public static TlaTemporal NeverBothCritical => TlaTemporal.Always<MutexStrongModel>(m => !(m.Pc[Proc.A] == Phase.Critical && m.Pc[Proc.B] == Phase.Critical));
}

/// <summary>Finish is never forced: without fairness the behavior may stutter in the initial state forever.</summary>
[TlaModel("Progress")]
public sealed class ProgressModel
{
    [TlaState] public bool Done;
    [TlaState] public HashSet<int> Log = [];

    [TlaInit]
    public void Init()
    {
        Done = false;
        Log = [];
    }

    [TlaAction]
    public bool Finish()
    {
        if (Done)
        {
            return false;
        }

        Done = true;
        Log.Add(1);
        return true;
    }

    [TlaProperty]
    public static TlaTemporal Terminates => TlaTemporal.Eventually<ProgressModel>(m => m.Done);
}

/// <summary>Same as Progress with WF on Finish: termination is guaranteed.</summary>
[TlaModel("ProgressFair")]
public sealed class ProgressFairModel
{
    [TlaState] public bool Done;
    [TlaState] public HashSet<int> Log = [];

    [TlaInit]
    public void Init()
    {
        Done = false;
        Log = [];
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Finish()
    {
        if (Done)
        {
            return false;
        }

        Done = true;
        Log.Add(1);
        return true;
    }

    [TlaProperty]
    public static TlaTemporal Terminates => TlaTemporal.Eventually<ProgressFairModel>(m => m.Done);
}
