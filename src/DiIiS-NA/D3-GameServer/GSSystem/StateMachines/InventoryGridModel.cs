using System;
using System.Collections.Generic;
using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public readonly record struct InventoryGridSnapshot(int Rows, int Columns, int ItemCount, int OccupiedCells);

	public sealed class InventoryGridModel
	{
		private const string ModelName = "InventoryGrid";

		private readonly string _instance;
		private uint[,] _cells;
		private int _occupiedCells;
		private readonly Dictionary<uint, (int Row, int Col, int Width, int Height)> _placements = new();

		public int Rows => _cells.GetLength(0);
		public int Columns => _cells.GetLength(1);
		public int ItemCount => _placements.Count;
		public int OccupiedCells => _occupiedCells;

		public InventoryGridModel(int rows, int columns, string instance = "")
		{
			_cells = new uint[Math.Max(0, rows), Math.Max(0, columns)];
			_instance = ServerTrace.Enabled && string.IsNullOrEmpty(instance) ? Guid.NewGuid().ToString("N") : instance ?? "";
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, Snapshot());
		}

		public InventoryGridSnapshot Snapshot() => new(Rows, Columns, _placements.Count, _occupiedCells);

		public bool InBounds(int row, int column, int width, int height) =>
			row >= 0 && column >= 0 && width > 0 && height > 0 &&
			row + height <= Rows && column + width <= Columns;

		public uint GetCell(int row, int column) =>
			row >= 0 && column >= 0 && row < Rows && column < Columns ? _cells[row, column] : 0;

		public bool FreeSpace(uint itemId, int row, int column, int width, int height)
		{
			if (!InBounds(row, column, width, height)) return false;
			for (int r = row; r < row + height; r++)
				for (int c = column; c < column + width; c++)
					if (_cells[r, c] != 0 && _cells[r, c] != itemId)
						return false;
			return true;
		}

		public int CountOverlapping(uint itemId, int row, int column, int width, int height)
		{
			if (!InBounds(row, column, width, height)) return int.MaxValue;
			var overlapping = new HashSet<uint>();
			for (int r = row; r < row + height; r++)
				for (int c = column; c < column + width; c++)
				{
					var cell = _cells[r, c];
					if (cell != 0 && cell != itemId)
						overlapping.Add(cell);
				}
			return overlapping.Count;
		}

		public bool TryPlace(uint itemId, int row, int column, int width, int height)
		{
			if (itemId == 0 || !InBounds(row, column, width, height)) return false;
			var before = Snapshot();
			if (_placements.ContainsKey(itemId))
				ClearItemCells(itemId);

			for (int r = row; r < row + height; r++)
				for (int c = column; c < column + width; c++)
				{
					var prev = _cells[r, c];
					if (prev != 0 && prev != itemId)
					{
						ClearItemCells(prev);
						_placements.Remove(prev);
					}
					if (_cells[r, c] == 0) _occupiedCells++;
					_cells[r, c] = itemId;
				}
			_placements[itemId] = (row, column, width, height);
			ServerTrace.Record(ModelName, _instance, "Place", new { itemId, row, column, width, height }, before, Snapshot());
			return true;
		}

		public bool Remove(uint itemId)
		{
			if (!_placements.ContainsKey(itemId))
			{
				bool found = ClearItemCells(itemId);
				return found;
			}
			var before = Snapshot();
			ClearItemCells(itemId);
			_placements.Remove(itemId);
			ServerTrace.Record(ModelName, _instance, "Remove", new { itemId }, before, Snapshot());
			return true;
		}

		public void Clear()
		{
			var before = Snapshot();
			_placements.Clear();
			_cells = new uint[Rows, Columns];
			_occupiedCells = 0;
			if (before.ItemCount > 0 || before.OccupiedCells > 0)
				ServerTrace.Record(ModelName, _instance, "Clear", new { }, before, Snapshot());
		}

		public void Resize(int rows, int columns)
		{
			var before = Snapshot();
			var next = new uint[Math.Max(0, rows), Math.Max(0, columns)];
			int copyRows = Math.Min(Rows, next.GetLength(0));
			int copyCols = Math.Min(Columns, next.GetLength(1));
			int occupied = 0;
			for (int r = 0; r < copyRows; r++)
				for (int c = 0; c < copyCols; c++)
				{
					next[r, c] = _cells[r, c];
					if (next[r, c] != 0) occupied++;
				}
			_cells = next;
			_occupiedCells = occupied;
			foreach (var kv in new List<KeyValuePair<uint, (int Row, int Col, int Width, int Height)>>(_placements))
			{
				if (!InBounds(kv.Value.Row, kv.Value.Col, kv.Value.Width, kv.Value.Height))
				{
					ClearItemCells(kv.Key);
					_placements.Remove(kv.Key);
				}
			}
			if (ServerTrace.Enabled)
				ServerTrace.Record(ModelName, _instance, "Resize", new { rows = Rows, columns = Columns }, before, Snapshot());
		}

		public (int Row, int Col)? FindSlot(uint itemId, int minRow, int maxRow, int width, int height)
		{
			int startRow = minRow == -1 ? 0 : Math.Max(0, Math.Min(minRow, Rows));
			int endRow = minRow == -1 ? Rows : Math.Max(startRow, Math.Min(maxRow, Rows));
			for (int r = startRow; r <= endRow - height; r++)
				for (int c = 0; c <= Columns - width; c++)
					if (FreeSpace(itemId, r, c, width, height))
						return (r, c);
			return null;
		}

		private bool ClearItemCells(uint itemId)
		{
			bool cleared = false;
			for (int r = 0; r < Rows; r++)
				for (int c = 0; c < Columns; c++)
					if (_cells[r, c] == itemId)
					{
						_cells[r, c] = 0;
						_occupiedCells--;
						cleared = true;
					}
			return cleared;
		}
	}
}
