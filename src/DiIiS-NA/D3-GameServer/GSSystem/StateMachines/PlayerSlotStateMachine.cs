using System;
using System.Collections.Generic;
using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public enum SlotState
	{
		Free,
		Joining,
		Active
	}

	public readonly record struct PlayerSlotSnapshot(SlotState[] Slots);

	public sealed class PlayerSlotStateMachine
	{
		private const string ModelName = "PlayerSlot";
		public const int MaxSlots = 4;

		private readonly object _lock = new();
		private readonly string _instance;
		private readonly SlotState[] _slots = new SlotState[MaxSlots];

		public PlayerSlotStateMachine(string instance = "")
		{
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, SnapshotUnsafe());
		}

		public bool HasFreeSlot
		{
			get
			{
				lock (_lock)
				{
					for (int i = 0; i < MaxSlots; i++)
						if (_slots[i] == SlotState.Free) return true;
					return false;
				}
			}
		}

		public int OccupiedCount
		{
			get
			{
				lock (_lock)
				{
					int count = 0;
					for (int i = 0; i < MaxSlots; i++)
						if (_slots[i] != SlotState.Free) count++;
					return count;
				}
			}
		}

		public SlotState StateOf(int slot)
		{
			lock (_lock)
				return slot >= 0 && slot < MaxSlots ? _slots[slot] : SlotState.Free;
		}

		public int ReserveSlot(IEnumerable<int> occupiedFallback = null)
		{
			lock (_lock)
			{
				if (occupiedFallback != null)
				{
					foreach (var idx in occupiedFallback)
						if (idx >= 0 && idx < MaxSlots && _slots[idx] == SlotState.Free)
							_slots[idx] = SlotState.Active;
				}
				for (int i = 0; i < MaxSlots; i++)
				{
					if (_slots[i] != SlotState.Free) continue;
					var before = SnapshotUnsafe();
					_slots[i] = SlotState.Joining;
					ServerTrace.Record(ModelName, _instance, "Reserve", new { slot = i }, before, SnapshotUnsafe());
					return i;
				}
				return -1;
			}
		}

		public bool CompleteJoin(int slot)
		{
			if (slot < 0 || slot >= MaxSlots) return false;
			lock (_lock)
			{
				if (_slots[slot] != SlotState.Joining) return false;
				var before = SnapshotUnsafe();
				_slots[slot] = SlotState.Active;
				ServerTrace.Record(ModelName, _instance, nameof(CompleteJoin), new { slot }, before, SnapshotUnsafe());
				return true;
			}
		}

		public bool CancelJoin(int slot)
		{
			if (slot < 0 || slot >= MaxSlots) return false;
			lock (_lock)
			{
				if (_slots[slot] != SlotState.Joining) return false;
				var before = SnapshotUnsafe();
				_slots[slot] = SlotState.Free;
				ServerTrace.Record(ModelName, _instance, nameof(CancelJoin), new { slot }, before, SnapshotUnsafe());
				return true;
			}
		}

		public bool Leave(int slot)
		{
			if (slot < 0 || slot >= MaxSlots) return false;
			lock (_lock)
			{
				if (_slots[slot] != SlotState.Active) return false;
				var before = SnapshotUnsafe();
				_slots[slot] = SlotState.Free;
				ServerTrace.Record(ModelName, _instance, nameof(Leave), new { slot }, before, SnapshotUnsafe());
				return true;
			}
		}

		public PlayerSlotSnapshot Snapshot()
		{
			lock (_lock)
				return SnapshotUnsafe();
		}

		private PlayerSlotSnapshot SnapshotUnsafe()
		{
			var copy = new SlotState[MaxSlots];
			Array.Copy(_slots, copy, MaxSlots);
			return new PlayerSlotSnapshot(copy);
		}
	}
}
