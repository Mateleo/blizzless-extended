using TlaCs;

namespace FormalProofs.Models;

public enum SlotState
{
    Free,
    Joining,
    Active
}

[TlaModel("PlayerSlot")]
public sealed class PlayerSlotModel
{
    [TlaState] public SlotState[] Slots = [];

    [TlaInit]
    public void Init()
    {
        Slots = new SlotState[] { SlotState.Free, SlotState.Free, SlotState.Free, SlotState.Free };
    }

    [TlaAction]
    public bool Reserve([TlaRange(0, 3)] int slot)
    {
        Tla.Guard(Slots[slot] == SlotState.Free);
        Tla.Guard(slot == 0 || Slots[0] != SlotState.Free);
        Tla.Guard(slot <= 1 || Slots[1] != SlotState.Free);
        Tla.Guard(slot <= 2 || Slots[2] != SlotState.Free);
        Slots[slot] = SlotState.Joining;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak, PerArgument = true)]
    public bool CompleteJoin([TlaRange(0, 3)] int slot)
    {
        Tla.Guard(Slots[slot] == SlotState.Joining);
        Slots[slot] = SlotState.Active;
        return true;
    }

    [TlaAction]
    public bool CancelJoin([TlaRange(0, 3)] int slot)
    {
        Tla.Guard(Slots[slot] == SlotState.Joining);
        Slots[slot] = SlotState.Free;
        return true;
    }

    [TlaAction]
    public bool Leave([TlaRange(0, 3)] int slot)
    {
        Tla.Guard(Slots[slot] == SlotState.Active);
        Slots[slot] = SlotState.Free;
        return true;
    }

    [TlaInvariant]
    public bool AlwaysFourSlots() => Slots.Length == 4;

    [TlaInvariant]
    public bool OccupiedBounded() => Slots.Count(s => s != SlotState.Free) <= 4;

    [TlaProperty]
    public static TlaTemporal SlotZeroJoiningResolves =>
        TlaTemporal.LeadsTo<PlayerSlotModel>(m => m.Slots[0] == SlotState.Joining, m => m.Slots[0] != SlotState.Joining);
}
