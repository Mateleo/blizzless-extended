using System.Collections.Generic;
using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public readonly record struct QuestLockSnapshot(int ActiveEncounters, int LockedActors);

	public sealed class EncounterNpcLock
	{
		private const string ModelName = "QuestVisibilityAndLock";

		private readonly object _sync = new();
		private readonly string _instance;
		private readonly Dictionary<string, HashSet<int>> _locksByEncounter = new();

		public EncounterNpcLock(string instance = "")
		{
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, SnapshotUnsafe());
		}

		public int ActiveEncounters
		{
			get { lock (_sync) return _locksByEncounter.Count; }
		}

		public bool IsEncounterActive(string encounterId)
		{
			if (string.IsNullOrEmpty(encounterId)) return false;
			lock (_sync) return _locksByEncounter.ContainsKey(encounterId);
		}

		public bool BeginEncounter(string encounterId, IEnumerable<int> actorSnos)
		{
			if (string.IsNullOrEmpty(encounterId) || actorSnos == null) return false;
			lock (_sync)
			{
				if (_locksByEncounter.ContainsKey(encounterId)) return false;
				var set = new HashSet<int>(actorSnos);
				if (set.Count == 0) return false;
				var before = SnapshotUnsafe();
				_locksByEncounter[encounterId] = set;
				ServerTrace.Record(ModelName, _instance, "BeginEncounter", new { encounterId }, before, SnapshotUnsafe());
				return true;
			}
		}

		public bool EndEncounter(string encounterId)
		{
			if (string.IsNullOrEmpty(encounterId)) return false;
			lock (_sync)
			{
				if (!_locksByEncounter.ContainsKey(encounterId)) return false;
				var before = SnapshotUnsafe();
				_locksByEncounter.Remove(encounterId);
				ServerTrace.Record(ModelName, _instance, "EndEncounter", new { encounterId }, before, SnapshotUnsafe());
				return true;
			}
		}

		public bool IsLocked(int actorSno)
		{
			lock (_sync)
			{
				foreach (var set in _locksByEncounter.Values)
					if (set.Contains(actorSno)) return true;
				return false;
			}
		}

		public QuestLockSnapshot Snapshot()
		{
			lock (_sync) return SnapshotUnsafe();
		}

		private QuestLockSnapshot SnapshotUnsafe()
		{
			var union = new HashSet<int>();
			foreach (var set in _locksByEncounter.Values)
				union.UnionWith(set);
			return new QuestLockSnapshot(_locksByEncounter.Count, union.Count);
		}
	}

	public static class QuestVisibilityEvaluator
	{
		public static bool IsVisible(
			bool hasWorld,
			bool hidden,
			bool? scriptVisibility,
			bool hasQuestRange,
			bool inQuestRange,
			bool adventurePersistent)
		{
			if (!hasWorld || hidden) return false;
			if (scriptVisibility is { } scripted) return scripted;
			if (hasQuestRange) return inQuestRange || adventurePersistent;
			return true;
		}
	}
}
