using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public enum ChannelPhase
	{
		Closed,
		Open
	}

	public readonly record struct ChanneledSkillSnapshot(
		ChannelPhase Phase,
		int ActivePowerSno,
		bool BeamActive,
		bool BeamRevealed);

	public sealed class ChanneledSkillStateMachine
	{
		private const string ModelName = "ChanneledSkill";

		private readonly string _instance;

		public ChannelPhase Phase { get; private set; } = ChannelPhase.Closed;
		public int ActivePowerSno { get; private set; }
		public bool BeamActive { get; private set; }
		public bool BeamRevealed { get; private set; }
		public int OpenCount { get; private set; }
		public int CloseCount { get; private set; }

		public ChanneledSkillStateMachine(string instance = "")
		{
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, Snapshot());
		}

		public ChanneledSkillSnapshot Snapshot() =>
			new(Phase, ActivePowerSno, BeamActive, BeamRevealed);

		public bool Open(int powerSno)
		{
			if (Phase != ChannelPhase.Closed || powerSno <= 0) return false;
			var before = Snapshot();
			Phase = ChannelPhase.Open;
			ActivePowerSno = powerSno;
			BeamActive = false;
			BeamRevealed = false;
			OpenCount++;
			ServerTrace.Record(ModelName, _instance, nameof(Open), new { powerSno }, before, Snapshot());
			return true;
		}

		public bool RevealBeam()
		{
			if (Phase != ChannelPhase.Open || BeamRevealed) return false;
			var before = Snapshot();
			BeamRevealed = true;
			BeamActive = true;
			ServerTrace.Record(ModelName, _instance, nameof(RevealBeam), new { }, before, Snapshot());
			return true;
		}

		public bool Update()
		{
			if (Phase != ChannelPhase.Open) return false;
			var before = Snapshot();
			ServerTrace.Record(ModelName, _instance, nameof(Update), new { }, before, Snapshot());
			return true;
		}

		public bool Cancel() => CloseWith("Cancel");

		public bool Interrupt() => CloseWith("Interrupt");

		public bool SwitchSkill(int newPowerSno)
		{
			if (Phase != ChannelPhase.Open || newPowerSno <= 0 || newPowerSno == ActivePowerSno)
				return false;
			var before = Snapshot();
			CloseCount++;
			OpenCount++;
			ActivePowerSno = newPowerSno;
			BeamActive = false;
			BeamRevealed = false;
			ServerTrace.Record(ModelName, _instance, nameof(SwitchSkill), new { newPowerSno }, before, Snapshot());
			return true;
		}

		private bool CloseWith(string action)
		{
			if (Phase != ChannelPhase.Open) return false;
			var before = Snapshot();
			Phase = ChannelPhase.Closed;
			ActivePowerSno = 0;
			BeamActive = false;
			BeamRevealed = false;
			CloseCount++;
			ServerTrace.Record(ModelName, _instance, action, new { }, before, Snapshot());
			return true;
		}
	}
}
