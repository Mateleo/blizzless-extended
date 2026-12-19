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
	/// <summary>
	/// Adventure Mode's game reset, as the 2.8.0.99920 client's "openworldmode" window runs it. The server offers a mode
	/// (488); the player's Accept asks for it (489). Everyone else then sees who started it, with an Accept button and a
	/// countdown to <see cref="Change.Tick"/> in the synced game data (490); they cannot refuse, only agree sooner
	/// (491). When all have agreed or the countdown ends, everybody is back in town and the world, its bosses, the
	/// bounties and any open rift start over. Cancel only closes the window and sends nothing.
	/// Everything runs under the game's update lock.
	/// </summary>
	public sealed class OpenWorldModes
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		/// <summary>The client's mode numbers (strings X1_OpenWorld). All of them reset the game; a rift mode also opens one.</summary>
		public const int Bounty = 1, NephalemRift = 2, GameReset = 3;

		/// <summary>The window counts down whole minutes and closes itself at the end.</summary>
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

		/// <summary>What the synced game data says: the mode about to start, and when. Without one the client wants 0.</summary>
		public int Mode => _change?.Mode ?? 0;
		public int Act => _change?.Act ?? -1;
		public int Param => _change?.Param ?? -1;
		public int? TransitionTick => _change?.Tick;

		/// <summary>A reset is about to come or rebuilding the world: no rift or Set Dungeon starts meanwhile.</summary>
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

		/// <summary>
		/// Shows a player the window that asks for a mode. The client has no button for it (it never sends 492, the
		/// request for it), so this comes from the !openworld chat command.
		/// </summary>
		public string Offer(Player player, int mode)
		{
			lock (_game.UpdateLock)
			{
				if (Refusal(player, mode) is { } refusal) return refusal;
				player.InGameClient.SendMessage(new OpenWorldModeChangeMessage(Opcodes.OpenWorldModeChangeMessagePromt) { Mode = mode, Act = -1, Param = -1 });
				return null;
			}
		}

		/// <summary>The player accepted the offered mode.</summary>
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
					other.SendSyncedData(); // the window reads the mode and the countdown from it
					other.InGameClient.SendMessage(new PlayerIndexMessage(Opcodes.OpenWorldModeChangeMessage) { PlayerIndex = player.PlayerIndex });
				}
				Task.Delay(AnswerTime).ContinueWith(_ => _game.EnqueueTickAction(() =>
				{
					lock (_game.UpdateLock)
						if (_change == change) Start(change);
				}));
			}
		}

		/// <summary>One of the others agreed to start now.</summary>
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
				// With its starter the reset goes too; the synced data without a mode closes nobody's window, so say so.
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

			// The quest's first step works on these two worlds; they are generated off the game tick.
			Task.WhenAll(_game.PrepareWorldAsync(WorldSno.trout_town), _game.PrepareWorldAsync(WorldSno.a4dun_garden_of_hope_01))
				.ContinueWith(built => _game.EnqueueTickAction(() =>
				{
					_rebuilding = false;
					if (!built.IsCompletedSuccessfully) Logger.WarnException(built.Exception, "OpenWorldMode: town worlds");
					quests.Quests[OpenWorldQuest].Steps[-1].OnAdvance.Invoke();
					foreach (var player in _game.Players.Values)
					{
						// The client only drops its quests, the old bounties, when the act changes.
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
