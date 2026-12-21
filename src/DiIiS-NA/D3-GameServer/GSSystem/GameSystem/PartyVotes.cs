using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public sealed class PartyVotes
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public static TimeSpan RiftAnswerTime = TimeSpan.FromSeconds(35);
		public static TimeSpan RiftContinueTime = TimeSpan.FromSeconds(60);
		public static TimeSpan KickAnswerTime = TimeSpan.FromSeconds(30);
		private const int KickCooldownTicks = 2 * 60 * 60;
		private const int KickVoteMinPlayers = 3;

		private sealed class RiftVote
		{
			public Player Leader;
			public World Town;
			public int Tier;
			public readonly HashSet<Player> Pending = new(), Accepted = new(), Declined = new(), Empowering = new();
			public bool SomeoneLeft, AskedToContinue;
			public IEnumerable<Player> Everyone => Accepted.Concat(Pending).Concat(Declined);
		}

		private sealed class KickVote
		{
			public Player Target, Starter;
			public readonly HashSet<Player> Pending = new(), Yes = new(), No = new();
			public IEnumerable<Player> Voters => Yes.Concat(No).Concat(Pending);
		}

		private readonly Game _game;
		private readonly StateMachines.PartyVoteStateMachine _state = new();
		private RiftVote _rift;
		private KickVote _kick;
		private readonly Dictionary<Player, Portal> _riftPayments = new();
		private readonly Dictionary<Player, int> _lastKickVote = new();

		public PartyVotes(Game game) => _game = game;

		private static int Mask(IEnumerable<Player> players) => players.Aggregate(0, (mask, p) => mask | 1 << p.PlayerIndex);

		private static void Send(IEnumerable<Player> players, Func<GameMessage> message)
		{
			foreach (var player in players.ToArray())
				player.InGameClient?.SendMessage(message());
		}

		private static void Tell(Player player, string text) =>
			player.InGameClient?.SendMessage(new BroadcastTextMessage { Field0 = text });

		private void After(TimeSpan delay, Action action) =>
			Task.Delay(delay).ContinueWith(_ => _game.EnqueueTickAction(() =>
			{
				lock (_game.UpdateLock) action();
			}));

		#region Greater Rift

		public bool RiftVoteOpen => _rift != null;

		public void AskRift(Player leader, World town, int tier, bool empowered)
		{
			lock (_game.UpdateLock)
			{
				var vote = _rift = new RiftVote { Leader = leader, Town = town, Tier = tier };
				vote.Accepted.Add(leader);
				if (empowered) vote.Empowering.Add(leader);
				foreach (var player in _game.Players.Values.Where(p => p != leader)) vote.Pending.Add(player);
				var outcome = _state.StartRiftVote(leader.PlayerIndex, vote.Pending.Select(p => p.PlayerIndex));
				Send(vote.Pending, () => new RiftJoinMessage
				{
					PlayerIndex = leader.PlayerIndex,
					RiftTier = tier,
					RiftStartServerTime = _game.TickCounter
				});
				SendRiftState(vote);
				if (outcome == StateMachines.RiftVoteOutcome.Start)
				{
					StartRift(vote);
					return;
				}
				After(RiftAnswerTime, () =>
				{
					if (_rift != vote || vote.Pending.Count == 0) return;
					vote.Declined.UnionWith(vote.Pending);
					vote.Pending.Clear();
					ApplyRiftOutcome(vote, _state.TimeoutRift());
				});
			}
		}

		public void AcceptRift(Player player, bool empowered)
		{
			lock (_game.UpdateLock)
			{
				if (_rift is not { } vote || !vote.Pending.Remove(player)) return;
				vote.Accepted.Add(player);
				SetEmpowered(vote, player, empowered);
				ApplyRiftOutcome(vote, _state.AcceptRift(player.PlayerIndex));
			}
		}

		public void DeclineRift(Player player)
		{
			lock (_game.UpdateLock)
			{
				if (_rift is not { } vote || !vote.Pending.Remove(player)) return;
				vote.Declined.Add(player);
				ApplyRiftOutcome(vote, _state.DeclineRift(player.PlayerIndex));
			}
		}

		public void CloseRiftWindow(Player player)
		{
			lock (_game.UpdateLock)
				if (_rift is { } vote && vote.Leader == player && _state.CancelRiftWindow(player.PlayerIndex) == StateMachines.RiftVoteOutcome.Cancel)
					CancelRift(vote);
		}

		public void ContinueRift(Player player, bool empowered)
		{
			lock (_game.UpdateLock)
			{
				if (_rift is not { AskedToContinue: true } vote || !vote.Accepted.Contains(player)) return;
				SetEmpowered(vote, player, empowered);
				if (_state.ContinueRift(player.PlayerIndex) == StateMachines.RiftVoteOutcome.Start)
					StartRift(vote);
			}
		}

		public void CancelRift(Player player)
		{
			lock (_game.UpdateLock)
				if (_rift is { AskedToContinue: true } vote && vote.Accepted.Contains(player) &&
					_state.CancelRiftContinue(player.PlayerIndex) == StateMachines.RiftVoteOutcome.Cancel)
					CancelRift(vote);
		}

		private static void SetEmpowered(RiftVote vote, Player player, bool empowered)
		{
			if (empowered) vote.Empowering.Add(player);
			else vote.Empowering.Remove(player);
		}

		private static void SendRiftState(RiftVote vote) =>
			Send(vote.Everyone, () => new EncounterInviteStateMessage(Opcodes.RiftInviteStateMessage)
			{
				AcceptedPlayers = (byte)Mask(vote.Accepted),
				PendingPlayers = (byte)Mask(vote.Pending),
				DeclinedPlayers = (byte)Mask(vote.Declined)
			});

		private void ApplyRiftOutcome(RiftVote vote, StateMachines.RiftVoteOutcome outcome)
		{
			SendRiftState(vote);
			if (outcome == StateMachines.RiftVoteOutcome.Start)
			{
				StartRift(vote);
				return;
			}
			if (outcome == StateMachines.RiftVoteOutcome.Cancel)
			{
				CancelRift(vote);
				return;
			}
			if (outcome != StateMachines.RiftVoteOutcome.AskContinue) return;
			vote.AskedToContinue = true;
			var declined = Mask(vote.Declined);
			Send(vote.Accepted, () => new IntDataMessage(Opcodes.RiftOneDeclinedMessage) { Field0 = declined });
			After(RiftContinueTime, () =>
			{
				if (_rift == vote && _state.TimeoutRift() == StateMachines.RiftVoteOutcome.Cancel)
					CancelRift(vote);
			});
		}

		private void StartRift(RiftVote vote)
		{
			_rift = null;
			_state.ClearRift();
			vote.Leader.OpenGreaterRift(vote.Town, vote.Tier, vote.Accepted.ToArray(), vote.Empowering, vote.Everyone.ToArray());
		}

		private void CancelRift(RiftVote vote)
		{
			_rift = null;
			_state.ClearRift();
			Send(vote.Everyone, () => new SimpleMessage(Opcodes.RiftCanceledMessage));
		}

		public bool AskRiftPayment(Player player, Portal portal, int teleportTo = -1)
		{
			lock (_game.UpdateLock)
			{
				if (!_game.NephalemGreater || _game.IsChallengeRift || _game.RiftHeroes.Contains((long)player.Toon.PersistentID)) return false;
				if (RiftEntryRefusal(player) is { } refusal)
				{
					Tell(player, refusal);
					return true;
				}
				_riftPayments[player] = portal;
				player.InGameClient.SendMessage(new PlayerIndexMessage(Opcodes.RiftPaymentWarningMessage) { PlayerIndex = teleportTo });
				return true;
			}
		}

		private string RiftEntryRefusal(Player player)
		{
			if (!_game.ActiveNephalemPortal || _game.ActiveNephalemKilledMobs || _game.ActiveNephalemKilledBoss)
				return "This Greater Rift can no longer be joined.";
			if (player.Level < Program.MAX_LEVEL) return "You must be level 70 to enter a Greater Rift.";
			return player.Toon.GameAccount.BigPortalKey <= 0 ? "You need a Greater Rift Keystone." : null;
		}

		public void PayRift(Player player, bool throughPortal)
		{
			lock (_game.UpdateLock)
			{
				if (!_riftPayments.Remove(player, out var portal) || throughPortal != (portal != null)) return;
				if (!_game.NephalemGreater || _game.IsChallengeRift || _game.RiftHeroes.Contains((long)player.Toon.PersistentID)) return;
				if (RiftEntryRefusal(player) is { } refusal)
				{
					Tell(player, refusal);
					return;
				}
				player.JoinGreaterRift();
				player.ShowGreaterRift(_game.RiftHeroes.Count(id => id != 0));
				if (portal == null) player.RiftTeleportPaid = true;
				else if (portal.World == player.World) portal.OnTargeted(player, null);
			}
		}

		#endregion

		#region Vote kick

		public void TryKick(Player starter, int targetIndex)
		{
			lock (_game.UpdateLock)
			{
				var target = _game.Players.Values.FirstOrDefault(p => p.PlayerIndex == targetIndex);
				if (KickRefusal(starter, target) is { } refusal) Tell(starter, refusal);
				else starter.InGameClient.SendMessage(new PlayerIndexMessage(Opcodes.CanVoteKick) { PlayerIndex = targetIndex });
			}
		}

		private string KickRefusal(Player starter, Player target)
		{
			if (target == null || target == starter) return "That player cannot be kicked.";
			if (_game.Players.Count < KickVoteMinPlayers) return "A vote kick needs at least three players.";
			if (_kick != null) return "A vote kick is already in progress.";
			return _lastKickVote.TryGetValue(starter, out var tick) && _game.TickCounter - tick < KickCooldownTicks
				? "You cannot start another vote kick yet."
				: null;
		}

		public void StartKick(Player starter, int targetIndex, string reason)
		{
			lock (_game.UpdateLock)
			{
				var target = _game.Players.Values.FirstOrDefault(p => p.PlayerIndex == targetIndex);
				if (target != null && target != starter && LeadsPartyOf(starter, target))
				{
					if (_kick?.Target == target) EndKick(_kick, true);
					else Kick(target, _game.Players.Values.Where(p => p != target));
					return;
				}
				if (KickRefusal(starter, target) is { } refusal)
				{
					Tell(starter, refusal);
					return;
				}
				var vote = _kick = new KickVote { Target = target, Starter = starter };
				vote.Yes.Add(starter);
				foreach (var player in _game.Players.Values.Where(p => p != starter && p != target)) vote.Pending.Add(player);
				var kickOutcome = _state.StartKickVote(starter.PlayerIndex, target.PlayerIndex, _game.Players.Values.Select(p => p.PlayerIndex), _game.Players.Count);
				_lastKickVote[starter] = _game.TickCounter;
				SendKickTimer(starter, 0);
				Logger.Info("{0} starts a vote to kick {1}.", starter.Toon?.Name, target.Toon?.Name);
				Send(vote.Pending, () => new VoteKickMessage(Opcodes.ServerVoteKickVote)
				{
					PlayerIndexToKick = target.PlayerIndex,
					PlayerIndexInitiating = starter.PlayerIndex,
					Message = reason ?? ""
				});
				After(KickAnswerTime, () =>
				{
					if (_kick == vote && _state.TimeoutKick() == StateMachines.KickVoteOutcome.Failed)
						EndKick(vote, false);
				});
				ApplyKickOutcome(vote, kickOutcome);
			}
		}

		public void VoteKick(Player player, bool yes)
		{
			lock (_game.UpdateLock)
			{
				if (_kick is not { } vote || !vote.Pending.Remove(player)) return;
				(yes ? vote.Yes : vote.No).Add(player);
				ApplyKickOutcome(vote, _state.CastKickVote(player.PlayerIndex, yes));
			}
		}

		private void ApplyKickOutcome(KickVote vote, StateMachines.KickVoteOutcome outcome)
		{
			if (outcome == StateMachines.KickVoteOutcome.Passed) EndKick(vote, true);
			else if (outcome == StateMachines.KickVoteOutcome.Failed) EndKick(vote, false);
		}

		private void EndKick(KickVote vote, bool passed)
		{
			_kick = null;
			_state.ClearKick();
			if (passed)
			{
				SendKickTimer(vote.Starter, _game.TickCounter);
				Kick(vote.Target, vote.Voters);
			}
			else
				Send(vote.Voters, () => new PlayerIndexMessage(Opcodes.VoteKickFailed) { PlayerIndex = vote.Target.PlayerIndex });
		}

		private void SendKickTimer(Player starter, int lastSuccess)
		{
			if (!_lastKickVote.TryGetValue(starter, out var lastAttempt)) return;
			starter.InGameClient?.SendMessage(new PlayerKickTimerMessage { LastKickAttempt = lastAttempt, LastSuccessfulKick = lastSuccess });
		}

		private void Kick(Player target, IEnumerable<Player> tell)
		{
			Logger.Info("{0} is kicked from the game.", target.Toon?.Name);
			Send(tell, () => new PlayerIndexMessage(Opcodes.VoteKickPassed) { PlayerIndex = target.PlayerIndex });
			if (target.InGameClient is not { } client) return;
			client.SendMessage(new QuitGameMessage { Reason = QuitGameMessage.RemovedFromGame });
			After(TimeSpan.FromSeconds(5), () =>
			{
				if (_game.Players.ContainsKey(client)) client.Connection.Disconnect();
			});
		}

		private static bool LeadsPartyOf(Player starter, Player target)
		{
			var leader = starter.InGameClient?.BnetClient;
			var member = target.InGameClient?.BnetClient;
			return leader?.PartyChannel is { IsChatChannel: false } party && member != null && party.Owner == leader && party.HasUser(member);
		}

		#endregion

		#region Party guide

		public Player Guide => _guide;
		private Player _guide;

		public long GuideHeroId => (long)(Guide?.Toon.D3EntityId.IdLow ?? 0);

		public void PlayerJoined(Player player) => System.Threading.Interlocked.CompareExchange(ref _guide, player, null);

		public void PromoteGuide(Player player, uint actorId)
		{
			lock (_game.UpdateLock)
			{
				var target = _game.Players.Values.FirstOrDefault(p => p.TryGetDynamicID(player, out var id) && id == actorId);
				if (player != Guide || target == null || target == player)
				{
					Logger.Warn("PromoteGuide: {0} cannot promote actor {1}.", player.Toon?.Name, actorId);
					return;
				}
				SetGuide(target);
			}
		}

		private void SetGuide(Player guide)
		{
			_guide = guide;
			Logger.Info("{0} is the party guide.", guide.Toon?.Name);
			foreach (var player in _game.Players.Values) player.SendSyncedData();
		}

		#endregion

		public void PlayerLeft(Player player)
		{
			lock (_game.UpdateLock)
			{
				_riftPayments.Remove(player);
				_lastKickVote.Remove(player);
				var (riftOutcome, kickOutcome) = _state.PlayerLeft(player.PlayerIndex);
				if (_rift is { } rift)
				{
					if (rift.Leader == player)
					{
						rift.Accepted.Remove(player);
						CancelRift(rift);
					}
					else if (rift.Pending.Remove(player) | rift.Accepted.Remove(player) | rift.Declined.Remove(player))
					{
						rift.SomeoneLeft = true;
						ApplyRiftOutcome(rift, riftOutcome);
					}
				}
				if (_kick is { } kick)
				{
					if (kick.Target == player) EndKick(kick, false);
					else if (kick.Pending.Remove(player) | kick.Yes.Remove(player) | kick.No.Remove(player)) ApplyKickOutcome(kick, kickOutcome);
				}
				if (Guide == player)
				{
					_guide = null;
					if (_game.Players.Values.Where(p => p != player).MinBy(p => p.PlayerIndex) is { } next) SetGuide(next);
				}
			}
		}
	}
}
