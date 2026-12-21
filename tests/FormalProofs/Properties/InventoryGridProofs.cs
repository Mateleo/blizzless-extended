using CsCheck;
using DiIiS_NA.GameServer.GSSystem.StateMachines;

namespace FormalProofs.Properties;

public static class InventoryGridProofs
{
    public static void Run()
    {
        var opGen = Gen.Select(
            Gen.Int[0, 2],       // 0=place, 1=remove, 2=resize
            Gen.UInt[1, 16],     // itemId
            Gen.Int[-1, 6],      // row
            Gen.Int[-1, 10],     // col
            Gen.Int[1, 2],       // width
            Gen.Int[1, 2]);      // height

        opGen.Array[1, 40].Sample(ops =>
        {
            var grid = new InventoryGridModel(6, 10);
            foreach (var (op, id, row, col, w, h) in ops)
            {
                if (op == 0)
                {
                    bool inBounds = row >= 0 && col >= 0 && row + h <= grid.Rows && col + w <= grid.Columns;
                    bool free = grid.FreeSpace(id, row, col, w, h);
                    if (!inBounds && free)
                        throw new InvalidOperationException($"FreeSpace allowed out-of-bounds ({row},{col}) {w}x{h} in {grid.Rows}x{grid.Columns}");
                    bool placed = grid.TryPlace(id, row, col, w, h);
                    if (placed != inBounds)
                        throw new InvalidOperationException($"TryPlace={placed} but inBounds={inBounds} for ({row},{col}) {w}x{h}");
                }
                else if (op == 1)
                {
                    grid.Remove(id);
                }
                else
                {
                    grid.Resize(Math.Max(1, Math.Abs(row) + 2), Math.Max(1, Math.Abs(col) + 2));
                }

                int actualOccupied = 0;
                for (int r = 0; r < grid.Rows; r++)
                    for (int c = 0; c < grid.Columns; c++)
                        if (grid.GetCell(r, c) != 0)
                            actualOccupied++;
                if (actualOccupied != grid.OccupiedCells)
                    throw new InvalidOperationException($"OccupiedCells mismatch: tracked={grid.OccupiedCells}, actual={actualOccupied}");
                if (grid.OccupiedCells > grid.Rows * grid.Columns)
                    throw new InvalidOperationException("OccupiedCells exceeded capacity");
                if (grid.ItemCount == 0 && grid.OccupiedCells != 0)
                    throw new InvalidOperationException("Empty grid still has occupied cells");
            }
        }, iter: 200);

        // Explicit regression proof for the old InventoryGrid.cs:211/229 size.Width row-bounds bug.
        var g = new InventoryGridModel(6, 10);
        if (g.TryPlace(1, 5, 0, 1, 2) || g.FreeSpace(1, 5, 0, 1, 2))
            throw new InvalidOperationException("1x2 item must not fit on bottom row (row=5 in 6-row grid)");
        if (!g.TryPlace(1, 4, 9, 1, 2))
            throw new InvalidOperationException("1x2 item must fit at (row=4, col=9) in 6x10 grid");

        Console.WriteLine("PASS CsCheck InventoryGridModel (200 sequences + bottom-row 1x2 regression)");
    }
}
