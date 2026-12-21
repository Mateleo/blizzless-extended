using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public enum RiftPhase
	{
		Idle,
		Opening,
		Active,
		GuardianSpawned,
		GuardianKilled,
		Closing
	}

	public readonly record struct RiftLifecycleSnapshot(
		RiftPhase Phase,
		bool IsGreater,
		bool IsChallenge,
		bool ProgressFull,
		int HeroCount);

	public sealed class RiftLifecycleStateMachine
	{
		private const string ModelName = "RiftLifecycle";
		public const int MaxHeroes = 4;

		private readonly string _instance;

		public RiftPhase Phase { get; private set; } = RiftPhase.Idle;
		public bool IsGreater { get; private set; }
		public bool IsChallenge { get; private set; }
		public bool ProgressFull { get; private set; }
		public int HeroCount { get; private set; }

		public RiftLifecycleStateMachine(string instance = "")
		{
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, Snapshot());
		}

		public RiftLifecycleSnapshot Snapshot() =>
			new(Phase, IsGreater, IsChallenge, ProgressFull, HeroCount);

		public bool BeginOpen(bool greater, bool challenge)
		{
			if (Phase != RiftPhase.Idle) return false;
			var before = Snapshot();
			Phase = RiftPhase.Opening;
			IsGreater = greater;
			IsChallenge = challenge;
			ProgressFull = false;
			HeroCount = 0;
			ServerTrace.Record(ModelName, _instance, nameof(BeginOpen), new { greater, challenge }, before, Snapshot());
			return true;
		}

		public bool FinishOpen(int heroCount)
		{
			if (Phase != RiftPhase.Opening || heroCount < 0 || heroCount > MaxHeroes) return false;
			var before = Snapshot();
			Phase = RiftPhase.Active;
			HeroCount = heroCount;
			ServerTrace.Record(ModelName, _instance, nameof(FinishOpen), new { }, before, Snapshot());
			return true;
		}

		public bool JoinGreater()
		{
			if (!IsGreater || Phase != RiftPhase.Active || ProgressFull || HeroCount >= MaxHeroes) return false;
			var before = Snapshot();
			HeroCount++;
			ServerTrace.Record(ModelName, _instance, nameof(JoinGreater), new { }, before, Snapshot());
			return true;
		}

		public bool MarkProgressFull()
		{
			if (Phase != RiftPhase.Active || ProgressFull) return false;
			var before = Snapshot();
			ProgressFull = true;
			ServerTrace.Record(ModelName, _instance, nameof(MarkProgressFull), new { }, before, Snapshot());
			return true;
		}

		public bool SummonGuardian()
		{
			if (Phase != RiftPhase.Active) return false;
			var before = Snapshot();
			ProgressFull = true;
			Phase = RiftPhase.GuardianSpawned;
			ServerTrace.Record(ModelName, _instance, nameof(SummonGuardian), new { }, before, Snapshot());
			return true;
		}

		public bool KillGuardian()
		{
			if (Phase != RiftPhase.GuardianSpawned) return false;
			var before = Snapshot();
			Phase = RiftPhase.GuardianKilled;
			ServerTrace.Record(ModelName, _instance, nameof(KillGuardian), new { }, before, Snapshot());
			return true;
		}

		public bool CanClose(int playerCount, bool inHub) =>
			IsGreater &&
			(Phase == RiftPhase.Active || Phase == RiftPhase.GuardianSpawned) &&
			!IsChallenge &&
			playerCount == 1 &&
			inHub;

		public bool BeginClose()
		{
			if (Phase != RiftPhase.Active && Phase != RiftPhase.GuardianSpawned && Phase != RiftPhase.GuardianKilled)
				return false;
			var before = Snapshot();
			Phase = RiftPhase.Closing;
			ServerTrace.Record(ModelName, _instance, nameof(BeginClose), new { }, before, Snapshot());
			return true;
		}

		public bool Abandon()
		{
			if (Phase == RiftPhase.Idle) return false;
			var before = Snapshot();
			ApplyReset();
			ServerTrace.Record(ModelName, _instance, nameof(Abandon), new { }, before, Snapshot());
			return true;
		}

		public void Reset()
		{
			if (Phase == RiftPhase.Idle && !IsGreater && !IsChallenge && !ProgressFull && HeroCount == 0)
				return;
			var before = Snapshot();
			ApplyReset();
			ServerTrace.Record(ModelName, _instance, nameof(Reset), new { }, before, Snapshot());
		}

		private void ApplyReset()
		{
			Phase = RiftPhase.Idle;
			IsGreater = false;
			IsChallenge = false;
			ProgressFull = false;
			HeroCount = 0;
		}
	}
}
