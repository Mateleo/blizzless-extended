using TlaCs;

namespace FormalProofs.Models;

[TlaModel("QuestVisibilityAndLock")]
public sealed class QuestVisibilityAndLockModel
{
    [TlaState] public int ActiveEncounters;
    [TlaState] public int LockedActors;

    [TlaInit]
    public void Init()
    {
        ActiveEncounters = 0;
        LockedActors = 0;
    }

    [TlaAction]
    public bool BeginEncounter([TlaRange(1, 2)] int addActors)
    {
        Tla.Guard(ActiveEncounters < 2 && LockedActors + addActors <= 3);
        ActiveEncounters += 1;
        LockedActors += addActors;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool EndEncounter([TlaRange(1, 2)] int releaseActors)
    {
        Tla.Guard(ActiveEncounters > 0);
        if (ActiveEncounters == 1)
        {
            Tla.Guard(releaseActors == LockedActors);
            ActiveEncounters = 0;
            LockedActors = 0;
            return true;
        }
        Tla.Guard(LockedActors - releaseActors >= 1);
        ActiveEncounters -= 1;
        LockedActors -= releaseActors;
        return true;
    }

    [TlaInvariant]
    public bool EncountersBounded() => ActiveEncounters >= 0 && ActiveEncounters <= 2;

    [TlaInvariant]
    public bool NoLocksWhenNoEncounter() => ActiveEncounters > 0 || LockedActors == 0;

    [TlaInvariant]
    public bool ActiveEncounterLocksAtLeastOne() => ActiveEncounters == 0 || LockedActors >= ActiveEncounters;

    [TlaProperty]
    public static TlaTemporal FullEncountersAlwaysDrain =>
        TlaTemporal.LeadsTo<QuestVisibilityAndLockModel>(m => m.ActiveEncounters == 2, m => m.ActiveEncounters < 2);
}
