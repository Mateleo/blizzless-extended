using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public sealed class OpenWorldModes
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public const int Bounty = 1, NephalemRift = 2, GameReset = 3;

		public static TimeSpan AnswerTime = TimeSpan.FromSeconds(60);
		private const int TicksPerSecond = 60;
		private const int OpenWorldQuest = 312429;

		private sealed class Change
		{
			public Player Starter;
			public int Mode, Act, Param, Tick;
			public readonly HashSet<Player> Pending = new();
		}

		private readonly Game _game;
		private Change _change;
		private bool _rebuilding;

		public OpenWorldModes(Game game) => _game = game;

		public int Mode => _change?.Mode ?? 0;
		public int Act => _change?.Act ?? -1;
		public int Param => _change?.Param ?? -1;
		public int? TransitionTick => _change?.Tick;

		public bool Busy => _change != null || _rebuilding;

		private static void Tell(Player player, string text) =>
			player.InGameClient?.SendMessage(new BroadcastTextMessage { Field0 = text });

		private string Refusal(Player player, int mode)
		{
			if (_game.CurrentAct != 3000 || _game.IsChallengeRift || _game.PvP || mode is < Bounty or > GameReset)
				return "The game can only be reset in Adventure Mode.";
			if (_game.Players.Count > 1 && _game.Votes.Guide != player) return "Only the party guide can reset the game.";
			if (Busy) return "The game is already being reset.";
			if (_game.NephalemGreater) return "Finish or close the Greater Rift before resetting the game.";
			if (_game.SetDungeon.InUse) return "Leave the Set Dungeon before resetting the game.";
			if (_game.RiftOpening || _game.Votes.RiftVoteOpen || _game.CurrentEncounter.Activated)
				return "The game cannot be reset while a rift or boss encounter is starting.";
			return null;
		}

		public string Offer(Player player, int mode)
		{
			lock (_game.UpdateLock)
			{
				if (Refusal(player, mode) is { } refusal) return refusal;
				player.InGameClient.SendMessage(new OpenWorldModeChangeMessage(Opcodes.OpenWorldModeChangeMessagePromt) { Mode = mode, Act = -1, Param = -1 });
				return null;
			}
		}

		public void Request(Player player, OpenWorldModeChangeMessage message)
		{
			lock (_game.UpdateLock)
			{
				if (Refusal(player, message.Mode) is { } refusal)
				{
					Logger.Debug("OpenWorldMode: {0} cannot start mode {1}: {2}", player.Toon?.Name, message.Mode, refusal);
					Tell(player, refusal);
					return;
				}
				var change = _change = new Change
				{
					Starter = player, Mode = message.Mode, Act = message.Act, Param = message.Param,
					Tick = _game.TickCounter + (int)(AnswerTime.TotalSeconds * TicksPerSecond)
				};
				Logger.Info("{0} starts open world mode {1}.", player.Toon?.Name, message.Mode);
				change.Pending.UnionWith(_game.Players.Values.Where(p => p != player));
				if (change.Pending.Count == 0)
				{
					Start(change);
					return;
				}
				foreach (var other in change.Pending)
				{
					other.SendSyncedData();
					other.InGameClient.SendMessage(new PlayerIndexMessage(Opcodes.OpenWorldModeChangeMessage) { PlayerIndex = player.PlayerIndex });
				}
				Task.Delay(AnswerTime).ContinueWith(_ => _game.EnqueueTickAction(() =>
				{
					lock (_game.UpdateLock)
						if (_change == change) Start(change);
				}));
			}
		}

		public void Accept(Player player)
		{
			lock (_game.UpdateLock)
				if (_change is { } change && change.Pending.Remove(player) && change.Pending.Count == 0) Start(change);
		}

		public void PlayerLeft(Player player)
		{
			lock (_game.UpdateLock)
			{
				if (_change is not { } change) return;
				if (change.Starter == player)
				{
					_change = null;
					foreach (var other in _game.Players.Values.Where(p => p != player))
					{
						other.SendSyncedData();
						Tell(other, "The game reset was cancelled: its starter left.");
					}
				}
				else if (change.Pending.Remove(player) && change.Pending.Count == 0) Start(change);
			}
		}

		private void Start(Change change)
		{
			_change = null;
			_rebuilding = true;
			Rifts.Abandon(_game);

			var town = _game.StartingWorld;
			foreach (var player in _game.Players.Values)
			{
				player.InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
				if (player.Dead) player.Revive(player.Position);
				if (player.World == town) player.Teleport(_game.StartPosition);
				else player.ChangeWorld(town, _game.StartPosition);
			}
			if (_game.GetHearthPortal() is HearthPortal hearth)
			{
				hearth.ReturnWorld = WorldSno.__NONE;
				hearth.SetVisible(false);
			}

			_game.CurrentSideQuest = _game.CurrentSideStep = -1;
			foreach (var world in _game.Worlds.Where(w => w != town && !w.HasPlayersIn)) _game.RemoveWorld(world);
			_game.OnLoadWorldActions.Clear();
			_game.OnLoadSceneActions.Clear();
			var quests = _game.QuestManager;
			quests.ClearQuests();
			quests.SetQuests();
			quests.SetBounties();
			_game.CurrentQuest = OpenWorldQuest;
			_game.CurrentStep = -1;

			Task.WhenAll(_game.PrepareWorldAsync(WorldSno.trout_town), _game.PrepareWorldAsync(WorldSno.a4dun_garden_of_hope_01))
				.ContinueWith(built => _game.EnqueueTickAction(() =>
				{
					_rebuilding = false;
					if (!built.IsCompletedSuccessfully) Logger.WarnException(built.Exception, "OpenWorldMode: town worlds");
					quests.Quests[OpenWorldQuest].Steps[-1].OnAdvance.Invoke();
					foreach (var player in _game.Players.Values)
					{
						player.InGameClient.SendMessage(new ActTransitionMessage { Act = 0, OnJoin = true });
						_game.ShowOpenWorld(player);
					}
					quests.Advance();
					foreach (var player in _game.Players.Values)
					{
						_game.ShowOpenWorldHud(player);
						player.SendSyncedData();
					}
					if (change.Mode == NephalemRift && _game.Players.Values.FirstOrDefault(p => p.World == town) is { } opener)
						opener.OpenNephalemRift();
				}));
		}
	}
}
