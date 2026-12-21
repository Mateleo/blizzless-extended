using TlaCs;

namespace FormalProofs.Models;

public enum RiftPhase
{
    Idle,
    Opening,
    Active,
    GuardianSpawned,
    GuardianKilled,
    Closing
}

[TlaModel("RiftLifecycle")]
public sealed class RiftLifecycleModel
{
    [TlaState] public RiftPhase Phase;
    [TlaState] public bool IsGreater;
    [TlaState] public bool IsChallenge;
    [TlaState] public bool ProgressFull;
    [TlaState] public int HeroCount;

    [TlaInit]
    public void Init()
    {
        Phase = RiftPhase.Idle;
        IsGreater = false;
        IsChallenge = false;
        ProgressFull = false;
        HeroCount = 0;
    }

    [TlaAction]
    public bool BeginOpen(bool greater, bool challenge)
    {
        Tla.Guard(Phase == RiftPhase.Idle);
        Phase = RiftPhase.Opening;
        IsGreater = greater;
        IsChallenge = challenge;
        ProgressFull = false;
        HeroCount = 0;
        return true;
    }

    [TlaAction]
    public bool FinishOpen()
    {
        Tla.Guard(Phase == RiftPhase.Opening);
        Phase = RiftPhase.Active;
        HeroCount = 0;
        return true;
    }

    [TlaAction]
    public bool JoinGreater()
    {
        Tla.Guard(IsGreater && Phase == RiftPhase.Active && !ProgressFull && HeroCount < 4);
        HeroCount += 1;
        return true;
    }

    [TlaAction]
    public bool MarkProgressFull()
    {
        Tla.Guard(Phase == RiftPhase.Active && !ProgressFull);
        ProgressFull = true;
        return true;
    }

    [TlaAction]
    public bool SummonGuardian()
    {
        Tla.Guard(Phase == RiftPhase.Active);
        ProgressFull = true;
        Phase = RiftPhase.GuardianSpawned;
        return true;
    }

    [TlaAction]
    public bool KillGuardian()
    {
        Tla.Guard(Phase == RiftPhase.GuardianSpawned);
        Phase = RiftPhase.GuardianKilled;
        return true;
    }

    [TlaAction]
    public bool BeginClose()
    {
        Tla.Guard(Phase == RiftPhase.Active || Phase == RiftPhase.GuardianSpawned || Phase == RiftPhase.GuardianKilled);
        Phase = RiftPhase.Closing;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Abandon()
    {
        Tla.Guard(Phase != RiftPhase.Idle);
        Phase = RiftPhase.Idle;
        IsGreater = false;
        IsChallenge = false;
        ProgressFull = false;
        HeroCount = 0;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Reset()
    {
        Tla.Guard(Phase != RiftPhase.Idle || IsGreater || IsChallenge || ProgressFull || HeroCount != 0);
        Phase = RiftPhase.Idle;
        IsGreater = false;
        IsChallenge = false;
        ProgressFull = false;
        HeroCount = 0;
        return true;
    }

    [TlaInvariant]
    public bool HeroCountBounded() => HeroCount >= 0 && HeroCount <= 4;

    [TlaInvariant]
    public bool IdleIsClean() =>
        Phase != RiftPhase.Idle || (!IsGreater && !IsChallenge && !ProgressFull && HeroCount == 0);

    [TlaInvariant]
    public bool GuardianImpliesProgressFull() =>
        (Phase != RiftPhase.GuardianSpawned && Phase != RiftPhase.GuardianKilled) || ProgressFull;

    [TlaInvariant]
    public bool HeroesOnlyInGreater() => HeroCount == 0 || IsGreater;

    [TlaStepInvariant]
    public static bool HeroCountDoesNotShrinkWhileActive(RiftLifecycleModel before, RiftLifecycleModel after) =>
        after.Phase == RiftPhase.Idle || after.HeroCount >= before.HeroCount;

    [TlaProperty]
    public static TlaTemporal AlwaysReturnsToIdle =>
        TlaTemporal.LeadsTo<RiftLifecycleModel>(m => m.Phase != RiftPhase.Idle, m => m.Phase == RiftPhase.Idle);
}
