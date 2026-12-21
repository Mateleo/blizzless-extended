using TlaCs;

namespace FormalProofs.Models;

[TlaModel("InventoryGrid")]
public sealed class InventoryGridTlaModel
{
    [TlaState] public int Rows;
    [TlaState] public int Columns;
    [TlaState] public int ItemCount;
    [TlaState] public int OccupiedCells;

    [TlaInit]
    public void Init()
    {
        Rows = 3;
        Columns = 2;
        ItemCount = 0;
        OccupiedCells = 0;
    }

    [TlaAction]
    public bool Place([TlaDomain(1, 2)] int height)
    {
        Tla.Guard(OccupiedCells + height <= Rows * Columns);
        ItemCount += 1;
        OccupiedCells += height;
        return true;
    }

    [TlaAction]
    public bool Remove([TlaDomain(1, 2)] int height)
    {
        Tla.Guard(ItemCount > 0 && OccupiedCells >= height);
        Tla.Guard(ItemCount > 1 || OccupiedCells == height);
        Tla.Guard(OccupiedCells - height >= ItemCount - 1);
        Tla.Guard(OccupiedCells - height <= (ItemCount - 1) * 2);
        ItemCount -= 1;
        OccupiedCells -= height;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Clear()
    {
        Tla.Guard(ItemCount > 0 || OccupiedCells > 0);
        ItemCount = 0;
        OccupiedCells = 0;
        return true;
    }

    [TlaInvariant]
    public bool OccupancyBounded() => OccupiedCells >= 0 && OccupiedCells <= Rows * Columns;

    [TlaInvariant]
    public bool ItemCountConsistent() =>
        ItemCount >= 0 && ItemCount <= OccupiedCells && OccupiedCells <= ItemCount * 2;

    [TlaInvariant]
    public bool EmptyIsClean() => ItemCount > 0 || OccupiedCells == 0;

    [TlaProperty]
    public static TlaTemporal GridCanBeCleared =>
        TlaTemporal.LeadsTo<InventoryGridTlaModel>(m => m.ItemCount > 0, m => m.ItemCount == 0);
}
