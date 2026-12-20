using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Dungeon;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// The way into a Set Dungeon (#185): its totem offers it to a player in the matching set, the rest of the party is
	/// asked, and those who accept go in together. One dungeon is open at a time in a game. The message flow was read
	/// from the 2.8.0.99920 client (docs/client-message-coverage.md, "Set Dungeons"). Runs under the game's update lock.
	/// </summary>
	public sealed class SetDungeonEntry
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		/// <summary>The client declines the invitation itself after 30 seconds; this only covers one that went quiet.</summary>
		public static TimeSpan AnswerTime = TimeSpan.FromSeconds(35);
		/// <summary>"Continue without ...?" has no countdown on the client: without an answer nobody goes.</summary>
		public static TimeSpan ContinueTime = TimeSpan.FromSeconds(60);

		private sealed class Vote
		{
			public Player Owner;
			public SetDungeonInfo Dungeon;
			public readonly HashSet<Player> Pending = new(), Accepted = new(), Declined = new();
			public bool SomeoneLeft, AskedToContinue;
			public IEnumerable<Player> Everyone => Accepted.Concat(Pending).Concat(Declined);
		}

		private readonly Game _game;
		private readonly Dictionary<Player, (SetDungeonInfo Dungeon, World World)> _offers = new();
		private Vote _vote;
		private bool _opening;

		/// <summary>The open dungeon, until everyone has left it.</summary>
		public SetDungeonRun Run { get; private set; }

		public SetDungeonEntry(Game game) => _game = game;

		/// <summary>A dungeon is open, opening or voted on.</summary>
		public bool InUse => Run != null || _vote != null || _opening;

		private bool Busy => InUse || _game.Modes.Busy;

		private static void Send(IEnumerable<Player> players, Func<GameMessage> message)
		{
			foreach (var player in players.ToArray()) player.InGameClient?.SendMessage(message());
		}

		/// <summary>One of the client's own Set Dungeon lines, in its language.</summary>
		internal static void Tell(Player player, string label, int? value = null) =>
			player.InGameClient?.SendMessage(new DisplayGameTextMessage(Opcodes.DisplayGameTextMessage) { Message = "MessagesSetDungeons:" + label, Param1 = value });

		private void After(TimeSpan delay, Action action) =>
			Task.Delay(delay).ContinueWith(_ => _game.EnqueueTickAction(() =>
			{
				lock (_game.UpdateLock) action();
			}));

		/// <summary>A player used a dungeon's totem: the client shows what awaits them, with an Accept button.</summary>
		public void Offer(Player player, SetDungeonInfo dungeon)
		{
			lock (_game.UpdateLock)
			{
				_offers.Remove(player);
				if (!SetDungeons.Wears(player, dungeon))
				{
					Tell(player, "Sets_Generic_NoAdmit");
					return;
				}
				if (Busy)
				{
					player.InGameClient.SendMessage(new SimpleMessage(Opcodes.SetDungeonCannotStartMessage));
					return;
				}
				_offers[player] = (dungeon, player.World);
				player.InGameClient.SendMessage(Dialog(Opcodes.SetDungeonStartMessage, player, dungeon));
			}
		}

		private static SetDungeonJoinMessage Dialog(Opcodes opcode, Player owner, SetDungeonInfo dungeon) =>
			new(opcode) { PlayerIndex = owner.PlayerIndex, LabelDescription = dungeon.Label, LabelTitle = dungeon.Label };

		/// <summary>The player at the totem accepts (469): alone they go in, in a party the others are invited.</summary>
		public void Accept(Player player)
		{
			lock (_game.UpdateLock)
			{
				if (!_offers.Remove(player, out var offer) || player.World != offer.World || player.Dead) return;
				if (!SetDungeons.Wears(player, offer.Dungeon))
				{
					Tell(player, "Sets_Generic_NoAdmit");
					return;
				}
				if (Busy)
				{
					player.InGameClient.SendMessage(new SimpleMessage(Opcodes.SetDungeonCannotStartMessage));
					return;
				}
				var vote = _vote = new Vote { Owner = player, Dungeon = offer.Dungeon };
				vote.Accepted.Add(player);
				vote.Pending.UnionWith(_game.Players.Values.Where(p => p != player && p.World != null));
				if (vote.Pending.Count == 0)
				{
					Start(vote);
					return;
				}
				Send(vote.Pending, () => Dialog(Opcodes.SetDungeonJoinMessage, player, offer.Dungeon));
				SendState(vote);
				After(AnswerTime, () =>
				{
					if (_vote != vote || vote.Pending.Count == 0) return;
					vote.Declined.UnionWith(vote.Pending);
					vote.Pending.Clear();
					Resolve(vote);
				});
			}
		}

		/// <summary>A party member accepts (313) or declines (312) the invitation.</summary>
		public void Answer(Player player, bool accept)
		{
			lock (_game.UpdateLock)
			{
				if (_vote is not { } vote || !vote.Pending.Remove(player)) return;
				(accept ? vote.Accepted : vote.Declined).Add(player);
				Resolve(vote);
			}
		}

		/// <summary>"Continue without ...?": yes (314) or no (315), from anyone who accepted.</summary>
		public void Continue(Player player, bool goOn)
		{
			lock (_game.UpdateLock)
			{
				if (_vote is not { AskedToContinue: true } vote || !vote.Accepted.Contains(player)) return;
				if (goOn) Start(vote);
				else Cancel(vote);
			}
		}

		private static int Mask(IEnumerable<Player> players) => players.Aggregate(0, (mask, p) => mask | 1 << p.PlayerIndex);

		// The marks beside the party portraits.
		private static void SendState(Vote vote) =>
			Send(vote.Everyone, () => new EncounterInviteStateMessage(Opcodes.SetDungegonEncounterInviteState)
			{
				AcceptedPlayers = (byte)Mask(vote.Accepted),
				PendingPlayers = (byte)Mask(vote.Pending),
				DeclinedPlayers = (byte)Mask(vote.Declined)
			});

		private void Resolve(Vote vote)
		{
			SendState(vote);
			if (vote.Pending.Count > 0 || vote.AskedToContinue) return;
			if (vote.Declined.Count == 0 && !vote.SomeoneLeft)
			{
				Start(vote);
				return;
			}
			// "{s1} has declined the Set Dungeon. Do you wish to continue?"; mask 0 reads "A player has disconnected".
			vote.AskedToContinue = true;
			var declined = Mask(vote.Declined);
			Send(vote.Accepted, () => new IntDataMessage(Opcodes.SetDungeonOneDeclinedMessage) { Field0 = declined });
			After(ContinueTime, () =>
			{
				if (_vote == vote) Cancel(vote);
			});
		}

		private void Cancel(Vote vote)
		{
			_vote = null;
			Send(vote.Everyone, () => new SimpleMessage(Opcodes.SetDungeonCanceledMessage));
			// The client's 308 handler only clears the invitation marks: "Continue without ...?" is the generic confirm
			// window, which stays up (and its OK then goes nowhere) when the vote times out or the owner leaves. The
			// rift cancel (325) handler closes that window whatever it shows, and nothing else of the rift's (#206).
			if (vote.AskedToContinue) Send(vote.Accepted, () => new SimpleMessage(Opcodes.RiftCanceledMessage));
		}

		/// <summary>Builds and fills the dungeon's world off the game tick, then takes everyone who accepted in.</summary>
		private void Start(Vote vote)
		{
			_vote = null;
			_opening = true;
			var sno = vote.Dungeon.World;
			if (_game.GetWorldIfLoaded(sno) is { } old) _game.RemoveWorld(old);
			_game.PrepareWorldAsync(sno).ContinueWith(task =>
			{
				SetDungeonRun run = null;
				try
				{
					if (task.Result is { } world) run = new SetDungeonRun(world, vote.Dungeon, vote.Owner);
				}
				catch (Exception e)
				{
					Logger.ErrorException(e, "Set Dungeon {0} could not be opened: ", vote.Dungeon.Key);
				}
				_game.EnqueueTickAction(() =>
				{
					lock (_game.UpdateLock)
					{
						_opening = false;
						var players = vote.Accepted.Where(p => !p.Dead && p.World != null && _game.Players.Values.Contains(p)).ToArray();
						if (run == null || !players.Contains(vote.Owner))
						{
							if (_game.GetWorldIfLoaded(sno) is { } unused) _game.RemoveWorld(unused);
							Cancel(vote);
							return;
						}
						Send(vote.Everyone, () => new SimpleMessage(Opcodes.SetDungeonStartedMessage));
						Run = run;
						run.Begin(players);
					}
				});
			}, TaskScheduler.Default);
		}

		/// <summary>Every tick of the game.</summary>
		public void Update()
		{
			if (Run is not { } run) return;
			run.Update();
			if (!run.Empty) return;
			Run = null;
			if (_game.GetWorldIfLoaded(run.Dungeon.World) == run.World) _game.RemoveWorld(run.World);
		}

		/// <summary>A player leaves the game: an open vote goes on without them, or ends if it was theirs.</summary>
		public void PlayerLeft(Player player)
		{
			lock (_game.UpdateLock)
			{
				_offers.Remove(player);
				if (_vote is { } vote)
				{
					if (vote.Owner == player)
					{
						vote.Accepted.Remove(player);
						Cancel(vote);
					}
					else if (vote.Pending.Remove(player) | vote.Accepted.Remove(player) | vote.Declined.Remove(player))
					{
						vote.SomeoneLeft = true;
						Resolve(vote);
					}
				}
				Run?.Leave(player);
			}
		}
	}
}
