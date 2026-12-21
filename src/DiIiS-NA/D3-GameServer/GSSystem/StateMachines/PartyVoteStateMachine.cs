using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.GameServer.GSSystem.StateMachines
{
	public enum RiftVotePhase
	{
		Idle,
		Voting,
		AskedToContinue
	}

	public enum KickVotePhase
	{
		Idle,
		Voting
	}

	public enum RiftVoteOutcome
	{
		None,
		Updated,
		Start,
		AskContinue,
		Cancel
	}

	public enum KickVoteOutcome
	{
		None,
		Updated,
		Passed,
		Failed
	}

	public readonly record struct PartyVoteSnapshot(
		RiftVotePhase RiftPhase,
		int RiftPending,
		int RiftAccepted,
		int RiftDeclined,
		KickVotePhase KickPhase,
		int KickPending,
		int KickYes,
		int KickNo);

	public sealed class PartyVoteStateMachine
	{
		private const string ModelName = "PartyVote";
		public const int KickMinPlayers = 3;

		private readonly string _instance;

		public RiftVotePhase RiftPhase { get; private set; } = RiftVotePhase.Idle;
		public int RiftLeader { get; private set; } = -1;
		public HashSet<int> RiftPending { get; } = new();
		public HashSet<int> RiftAccepted { get; } = new();
		public HashSet<int> RiftDeclined { get; } = new();
		public bool RiftSomeoneLeft { get; private set; }

		public KickVotePhase KickPhase { get; private set; } = KickVotePhase.Idle;
		public int KickStarter { get; private set; } = -1;
		public int KickTarget { get; private set; } = -1;
		public HashSet<int> KickPending { get; } = new();
		public HashSet<int> KickYes { get; } = new();
		public HashSet<int> KickNo { get; } = new();

		public PartyVoteStateMachine(string instance = "")
		{
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, Snapshot());
		}

		public PartyVoteSnapshot Snapshot() => new(
			RiftPhase,
			RiftPending.Count,
			RiftAccepted.Count,
			RiftDeclined.Count,
			KickPhase,
			KickPending.Count,
			KickYes.Count,
			KickNo.Count);

		public RiftVoteOutcome StartRiftVote(int leader, IEnumerable<int> others)
		{
			var before = Snapshot();
			ClearRift();
			RiftPhase = RiftVotePhase.Voting;
			RiftLeader = leader;
			RiftAccepted.Add(leader);
			foreach (var other in others)
				if (other != leader)
					RiftPending.Add(other);

			var outcome = ResolveRift();
			Record("StartRiftVote", before);
			return outcome;
		}

		public RiftVoteOutcome AcceptRift(int player)
		{
			if (RiftPhase != RiftVotePhase.Voting || !RiftPending.Contains(player)) return RiftVoteOutcome.None;
			var before = Snapshot();
			RiftPending.Remove(player);
			RiftAccepted.Add(player);
			var outcome = ResolveRift();
			Record("AcceptRift", before);
			return outcome;
		}

		public RiftVoteOutcome DeclineRift(int player)
		{
			if (RiftPhase != RiftVotePhase.Voting || !RiftPending.Contains(player)) return RiftVoteOutcome.None;
			var before = Snapshot();
			RiftPending.Remove(player);
			RiftDeclined.Add(player);
			var outcome = ResolveRift();
			Record("DeclineRift", before);
			return outcome;
		}

		public RiftVoteOutcome ContinueRift(int player)
		{
			if (RiftPhase != RiftVotePhase.AskedToContinue || !RiftAccepted.Contains(player)) return RiftVoteOutcome.None;
			var before = Snapshot();
			ClearRift();
			Record("ContinueRift", before);
			return RiftVoteOutcome.Start;
		}

		public RiftVoteOutcome CancelRiftWindow(int player)
		{
			if (RiftPhase == RiftVotePhase.Idle || player != RiftLeader) return RiftVoteOutcome.None;
			var before = Snapshot();
			ClearRift();
			Record("CancelRift", before);
			return RiftVoteOutcome.Cancel;
		}

		public RiftVoteOutcome CancelRiftContinue(int player)
		{
			if (RiftPhase != RiftVotePhase.AskedToContinue || !RiftAccepted.Contains(player)) return RiftVoteOutcome.None;
			var before = Snapshot();
			ClearRift();
			Record("CancelRift", before);
			return RiftVoteOutcome.Cancel;
		}

		public RiftVoteOutcome TimeoutRift()
		{
			if (RiftPhase == RiftVotePhase.Idle) return RiftVoteOutcome.None;
			var before = Snapshot();
			RiftVoteOutcome outcome;
			if (RiftPhase == RiftVotePhase.Voting)
			{
				RiftDeclined.UnionWith(RiftPending);
				RiftPending.Clear();
				outcome = ResolveRift();
			}
			else
			{
				ClearRift();
				outcome = RiftVoteOutcome.Cancel;
			}
			Record("TimeoutRift", before);
			return outcome;
		}

		public KickVoteOutcome StartKickVote(int starter, int target, IEnumerable<int> voters, int totalPlayers)
		{
			if (KickPhase != KickVotePhase.Idle || starter == target || totalPlayers < KickMinPlayers)
				return KickVoteOutcome.None;
			var before = Snapshot();
			ClearKick();
			KickPhase = KickVotePhase.Voting;
			KickStarter = starter;
			KickTarget = target;
			KickYes.Add(starter);
			foreach (var p in voters)
				if (p != starter && p != target)
					KickPending.Add(p);

			var outcome = ResolveKick();
			Record("StartKickVote", before);
			return outcome;
		}

		public KickVoteOutcome CastKickVote(int player, bool yes)
		{
			if (KickPhase != KickVotePhase.Voting || !KickPending.Contains(player)) return KickVoteOutcome.None;
			var before = Snapshot();
			KickPending.Remove(player);
			(yes ? KickYes : KickNo).Add(player);
			var outcome = ResolveKick();
			Record("CastKickVote", before);
			return outcome;
		}

		public KickVoteOutcome TimeoutKick()
		{
			if (KickPhase != KickVotePhase.Voting) return KickVoteOutcome.None;
			var before = Snapshot();
			ClearKick();
			Record("TimeoutKick", before);
			return KickVoteOutcome.Failed;
		}

		public (RiftVoteOutcome Rift, KickVoteOutcome Kick) PlayerLeft(int player)
		{
			var riftOutcome = RiftVoteOutcome.None;
			var kickOutcome = KickVoteOutcome.None;
			var changed = false;
			var before = Snapshot();

			if (RiftPhase != RiftVotePhase.Idle)
			{
				if (RiftLeader == player)
				{
					RiftAccepted.Remove(player);
					ClearRift();
					riftOutcome = RiftVoteOutcome.Cancel;
					changed = true;
				}
				else if (RiftPending.Remove(player) | RiftAccepted.Remove(player) | RiftDeclined.Remove(player))
				{
					RiftSomeoneLeft = true;
					riftOutcome = ResolveRift();
					changed = true;
				}
			}

			if (KickPhase != KickVotePhase.Idle)
			{
				if (KickTarget == player)
				{
					ClearKick();
					kickOutcome = KickVoteOutcome.Failed;
					changed = true;
				}
				else if (KickPending.Remove(player) | KickYes.Remove(player) | KickNo.Remove(player))
				{
					kickOutcome = ResolveKick();
					changed = true;
				}
			}

			if (changed) Record("PlayerLeft", before);
			return (riftOutcome, kickOutcome);
		}

		public void ClearRift()
		{
			RiftPhase = RiftVotePhase.Idle;
			RiftLeader = -1;
			RiftPending.Clear();
			RiftAccepted.Clear();
			RiftDeclined.Clear();
			RiftSomeoneLeft = false;
		}

		public void ClearKick()
		{
			KickPhase = KickVotePhase.Idle;
			KickStarter = -1;
			KickTarget = -1;
			KickPending.Clear();
			KickYes.Clear();
			KickNo.Clear();
		}

		private RiftVoteOutcome ResolveRift()
		{
			if (RiftPending.Count > 0 || RiftPhase == RiftVotePhase.AskedToContinue)
				return RiftVoteOutcome.Updated;
			if (RiftDeclined.Count == 0 && !RiftSomeoneLeft)
			{
				ClearRift();
				return RiftVoteOutcome.Start;
			}
			RiftPhase = RiftVotePhase.AskedToContinue;
			return RiftVoteOutcome.AskContinue;
		}

		private KickVoteOutcome ResolveKick()
		{
			int voters = KickYes.Count + KickNo.Count + KickPending.Count;
			if (voters == 0)
			{
				ClearKick();
				return KickVoteOutcome.Failed;
			}
			if (KickYes.Count * 2 > voters)
			{
				ClearKick();
				return KickVoteOutcome.Passed;
			}
			if ((KickYes.Count + KickPending.Count) * 2 <= voters)
			{
				ClearKick();
				return KickVoteOutcome.Failed;
			}
			return KickVoteOutcome.Updated;
		}

		private void Record(string action, PartyVoteSnapshot before) =>
			ServerTrace.Record(ModelName, _instance, action, new { }, before, Snapshot());
	}
}
