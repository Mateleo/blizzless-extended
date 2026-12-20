using DiIiS_NA.GameServer.MessageSystem;
using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Act;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Team;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using System.Diagnostics;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.D3_GameServer.GSSystem.GameSystem;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using System.Runtime.CompilerServices;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public class Game : IMessageConsumer
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		/// <summary>
		/// The game id.
		/// </summary>
		public int GameId { get; private set; }

		/// <summary>
		/// Dictionary that maps gameclient's to players.
		/// </summary>
		public ConcurrentDictionary<GameClient, Player> Players { get; private set; }

		public Player FirstPlayer() => Players.Values.First();

		public ImmutableArray<Player> ConnectedPlayers => Players
			.Where(s => s.Value != null && s.Key.Connection.IsOpen() && !s.Key.IsLoggingOut)
			.Select(s => s.Value).ToImmutableArray();

		public bool QuestSetup = false;

		public int LoadedPlayers = 0;

		public int CurrentPvPRound = 0;

		public TickTimer PvPTimer;
		public TickTimer GlobalPvPTimer;
		public TickTimer QuestTimer;

		public WorldSno WorldOfPortalNephalem = WorldSno.__NONE;
		public WorldSno WorldOfPortalNephalemSec = WorldSno.__NONE;
		public int NephalemGreaterLevel = -1;
		public bool NephalemGreater = false;
		public static List<GameBalance.TieredLootRunLevelTable> GreaterRiftLevels =>
			((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][380479].Data).TieredLootRunLevelTables;
		public GameBalance.TieredLootRunLevelTable GreaterRiftRow => NephalemGreater ? GreaterRiftLevels[NephalemGreaterLevel] : null;
		public bool InGreaterRift(World world) => NephalemGreater && world.SNO == WorldOfPortalNephalem;
		public bool GreaterRiftTimed;
		public bool UrshiVisited;
		public long[] RiftHeroes = new long[PlayerSlots];
		public bool ActiveNephalemPortal = false;
		/// <summary>A rift was asked for at the obelisk and its floors are being built.</summary>
		public bool RiftOpening;
		/// <summary>The party's rift invitation, kick vote and guide.</summary>
		public PartyVotes Votes { get; }
		public SetDungeonEntry SetDungeon { get; }
		/// <summary>Adventure Mode's game reset (bounties, rift, world).</summary>
		public OpenWorldModes Modes { get; }
		public bool ActiveNephalemTimer = false;
		public float ActiveNephalemProgress = 0f;
		public bool ActiveNephalemKilledMobs = false;
		public bool ActiveNephalemKilledBoss = false;
		public SecondsTickTimer TiredRiftTimer;
		public int LastTieredRiftTimeout = 0;

		public TickTimer LockdownTimer;
		public Actor SideQuestGizmo = null;

		public int RedTeamWins = 0;
		public int BlueTeamWins = 0;

		/// <summary>
		/// DynamicId counter for objects.
		/// </summary>
		private uint _lastObjectId = 10001;

		/// <summary>
		/// Returns a new dynamicId for objects.
		/// </summary>
		private readonly object _obj = new();

		public uint NewActorGameId
		{
			get
			{
				lock (_obj)
				{
					_lastObjectId++;
					return _lastObjectId;
				}
			}
		}

		/// <summary>
		/// Dictionary that tracks world.
		/// NOTE: This tracks by WorldSNO rather than by DynamicID; this.Objects _does_ still contain the world since it is a DynamicObject
		/// </summary>
		private readonly ConcurrentDictionary<WorldSno, World> _worlds;
		private readonly ConcurrentDictionary<WorldSno, Task<World>> _pendingWorlds = new();
		private readonly ConcurrentQueue<Action> _tickActions = new();

		public void EnqueueTickAction(Action action)
		{
			if (action == null || !Working) return;
			_tickActions.Enqueue(action);
		}

		public List<World> Worlds => _worlds.Values.ToList();

		public Mode GameMode = Mode.Campaign;

		public enum Mode
		{
			Campaign = 0,
			Bounties = 1,
			/// <summary>The client's Challenge Rifts mode: its game create params carry game_type 6.</summary>
			ChallengeRift = 6
		}

		/// <summary>The week's challenge a Challenge Rift game plays (null in any other game).</summary>
		public ChallengeRiftWeek Challenge { get; private set; }
		public bool IsChallengeRift => GameMode == Mode.ChallengeRift && Challenge != null;
		/// <summary>The run started at the obelisk of a Challenge Rift game (null before the first).</summary>
		public ChallengeRun ChallengeRun;

		public struct BossEncounter
		{
			public int SnoId;
			public bool Activated;
			public int AcceptedPlayers;
			// Boss vote answers, one bit per PlayerIndex.
			public int AcceptedMask;
			public int DeclinedMask;
		};

		public readonly Dictionary<WorldSno, List<System.Action>> OnLoadWorldActions = new();
		public readonly Dictionary<int, List<System.Action>> OnLoadSceneActions = new();

		public BossEncounter CurrentEncounter = new() { SnoId = -1, Activated = false, AcceptedPlayers = 0 };

		/// <summary>
		/// Starting world's sno.
		/// </summary>
		public WorldSno StartingWorldSno { get; private set; }

		/// <summary>
		/// Starting world's monster level
		/// </summary>
		public int InitialMonsterLevel { get; set; }

		public int MonsterLevel { get; private set; }

		/// <summary>
		/// Is it a world without players?
		/// </summary>
		public bool Empty { get; private set; }

		/// <summary>
		/// Paused game state (for single-player only)
		/// </summary>
		public bool Paused { get; private set; }

		/// <summary>
		/// Starting world for the game.
		/// </summary>
		public World StartingWorld => GetWorld(StartingWorldSno);

		/// <summary>
		/// Player index counter.
		/// </summary>
		public int PlayerIndexCounter = -1;

		/// <summary>
		/// Diablo III has four player slots, and player indices travel on the wire in three bits.
		/// </summary>
		public const int PlayerSlots = 4;

		private readonly object _playerIndexLock = new object();

		// Reveal callbacks can broadcast to several players. Use one reentrant gate per game
		// so a broadcast never takes another player's reveal lock in a different order.
		internal readonly object RevealSync = new();

		/// <summary>
		/// The lowest player slot (0-3) that no player in the game uses, or -1 when all four are taken.
		/// Reusing a freed slot keeps a rejoining player's index valid for the client.
		/// </summary>
		public int TakeFreePlayerIndex()
		{
			lock (_playerIndexLock)
			{
				var used = new HashSet<int>(Players.Values.Where(p => p != null).Select(p => p.PlayerIndex));
				used.UnionWith(_joiningPlayerIndices);
				for (var index = 0; index < PlayerSlots; index++)
					if (!used.Contains(index))
					{
						// The player only reaches Players inside Enter's task: hold the slot until then so a
						// join arriving in between cannot take the same index.
						_joiningPlayerIndices.Add(index);
						return index;
					}
				return -1;
			}
		}

		/// <summary>Slots taken by players that are not in <see cref="Players"/> yet.</summary>
		private readonly HashSet<int> _joiningPlayerIndices = new HashSet<int>();

		/// <summary>Whether another player fits, counting players still joining.</summary>
		public bool HasFreePlayerSlot()
		{
			lock (_playerIndexLock)
				return Players.Count + _joiningPlayerIndices.Count < PlayerSlots;
		}

		/// <summary>Ends a slot reservation once the player is in Players, or when its join failed.</summary>
		private void ReleaseJoiningPlayerIndex(int index)
		{
			lock (_playerIndexLock)
				_joiningPlayerIndices.Remove(index);
		}

		public int PlayerGroupIndexCounter = 0;

		/// <summary>
		/// Current quest SNOid.
		/// </summary>
		public int CurrentQuest = -1;
		public int CurrentSideQuest = -1;

		public bool IsCurrentOpenWorld => CurrentQuest == 312429;
		
		/// <summary>
		/// Current quest step SNOid.
		/// </summary>
		public int DestinationEnterQuest = -1;

		public int DestinationEnterQuestStep = -1;

		/// <summary>
		/// Current act system id.
		/// </summary>
		public int CurrentAct = -1;

		public ActEnum CurrentActEnum => CurrentAct != -1 ? (ActEnum)CurrentAct : ActEnum.Act1;
		private int _difficulty = 0;

		/// <summary>
		/// Current difficulty system id.
		/// Min: 0, Max: 19
		/// </summary>
		public int Difficulty
		{
			get => _difficulty;
			set => _difficulty = Math.Clamp(value, 0, 19);
		}

		public float HpModifier { get; set; } = 1f;
		public float DmgModifier { get; set; } = 1f;
		public float XpModifier { get; set; } = 1f;
		public float GoldModifier { get; set; } = 1f;

		/// <summary>
		/// Hardcore mode flag.
		/// </summary>
		public bool IsHardcore = false;

		public bool IsSeasoned = false;

		public List<int> OpenedWaypoints = new();

		public readonly Dictionary<BountyData.ActT, int> BountiesCompleted = new()
		{
			{ BountyData.ActT.A1, 0 },
			{ BountyData.ActT.A2, 0 },
			{ BountyData.ActT.A3, 0 },
			{ BountyData.ActT.A4, 0 },
			{ BountyData.ActT.A5, 0 }
		};

		/// <summary>
		/// Current act SNO id.
		/// </summary>
		public int CurrentActSnoId =>
			CurrentActEnum switch
			{
				ActEnum.Act1 => 70015,
				ActEnum.Act2 => 70016,
				ActEnum.Act3 => 70017,
				ActEnum.Act4 => 70018,
				ActEnum.Act5 => 236915,
				ActEnum.OpenWorld => 70015,
				_ => throw new ArgumentOutOfRangeException()
			};

		/// <summary>
		/// Last completed quest SNOid.
		/// </summary>
		public int LastCompletedQuest = -1;

		/// <summary>
		/// Current quest step SNOid.
		/// </summary>
		public int CurrentStep = -1;

		public int CurrentSideStep = -1;

		/// <summary>
		/// Current quest order (for auto-advance).
		/// </summary>
		public int[] QuestsOrder;

		/// <summary>
		/// Current quest progress handler.
		/// </summary>
		public QuestRegistry QuestProgress;

		public QuestRegistry SideQuestProgress;

		/// <summary>
		/// World generator for this game
		/// </summary>
		public WorldGenerator WorldGenerator;

		/// <summary>
		/// Database connection for this game
		/// </summary>
		public GameDBSession GameDbSession;

		/// <summary>
		/// Update frequency for the game - 50 ms. Messages are flushed once per update, so this is also the
		/// added latency; it was 100 ms, which felt like ping lag even on a local server.
		/// </summary>
		public readonly long UpdateFrequency = 50;

		/// <summary>
		/// Incremented tick value on each Game.Update(). Keep TickRate * 1000 / UpdateFrequency at 60 ticks per second.
		/// </summary>
		public readonly int TickRate = 3;

		/// <summary>
		/// Tick counter.
		/// </summary>
		private int _tickCounter;

		/// <summary>
		/// Returns the latest tick count.
		/// </summary>
		public int TickCounter => _tickCounter;

		// /// <summary>
		// /// Stopwatch that measures time takent to get a full Game.Update(). 
		// /// </summary>
		//private readonly Stopwatch _tickWatch;

		/// <summary>
		/// DynamicId counter for scene.
		/// </summary>
		private uint _lastSceneId = 0x04000000;

		/// <summary>
		/// Returns a new dynamicId for scenes.
		/// </summary>
		public uint NewSceneId
		{
			get
			{
				lock (_obj)
				{
					_lastSceneId++;
					return _lastSceneId;
				}
			}
		}

		public int WaypointFlags
		{
			get
			{
				if (CurrentAct == 3000) return 0x0000ffff;
				int flags = 0;
				for (int i = 16; i >= 0; i--)
				{
					flags = flags << 1;
					if (OpenedWaypoints.Contains(i)) flags++;
				}

				return flags;
			}
		}

		public Vector3D StartPosition =>
			CurrentActEnum switch
			{
				ActEnum.Act1 => StartingWorld.GetStartingPointById(24).Position,
				ActEnum.Act2 => StartingWorld.GetStartingPointById(59).Position,
				ActEnum.Act3 => StartingWorld.GetStartingPointById(172).Position,
				ActEnum.Act4 => StartingWorld.GetStartingPointById(172).Position,
				ActEnum.Act5 => StartingWorld.GetStartingPointById(172).Position,
				ActEnum.OpenWorld => StartingWorld.GetStartingPointById(24).Position,
				_ => StartingWorld.StartingPoints.First().Position
			};

		/// <summary>
		/// DynamicId counter for worlds.
		/// </summary>
		private uint _lastWorldId = 0x07000000;

		public int WeatherSeed = DiIiS_NA.Core.Helpers.Math.FastRandom.Instance.Next();

		/// <summary>
		/// Returns a new dynamicId for worlds.
		/// </summary>
		public uint NewWorldId
		{
			get
			{
				lock (_obj)
				{
					return _lastWorldId++;
				}
			}
		}

		public QuestManager QuestManager { get; private set; }
		//public AI.Pather Pathfinder { get; private set; }

		public bool Working = true;

		public bool PvP = false;

		/// <summary>
		/// Creates a new game with given gameId.
		/// </summary>
		/// <param name="gameId"></param>
		public Game(int gameId, int initalLevel, bool endless = false)
		{
			GameId = gameId;
			Votes = new PartyVotes(this);
			SetDungeon = new SetDungeonEntry(this);
			Modes = new OpenWorldModes(this);
			_lastObjectId = (uint)gameId * 100000;
			Empty = true;
			Players = new ConcurrentDictionary<GameClient, Player>();
			_worlds = new ConcurrentDictionary<WorldSno, World>();
			StartingWorldSno =
				WorldSno.pvp_caout_arena_01; // FIXME: track the player's save point and toss this stuff. 
			InitialMonsterLevel = initalLevel;
			MonsterLevel = initalLevel;
			QuestManager = new QuestManager(this);
			CurrentAct = -1;
			QuestsOrder = null;
			CurrentQuest = -1;
			CurrentStep = -1;
			CurrentSideQuest = -1;
			CurrentSideStep = -1;
			QuestProgress = null;
			SideQuestProgress = new Events(this);

			var loopThread = new Thread(Update) { Name = "GameLoopThread", IsBackground = true };
			; // create the game update thread.
			loopThread.Start();

			WorldGenerator = new WorldGenerator(this);
			GameDbSession = new GameDBSession();
			LockdownTimer = TickTimer.WaitSeconds(this, 60f, new Action<int>((q) =>
			{
				if (Empty || Players.IsEmpty)
				{
					Logger.Warn("All players disconnected, closing game session.");
					Dispose();
					GameManager.Games.TryRemove(GameId, out _);
				}
			}));
		}

		/// <summary>
		/// Executes an action to all players in the game.
		/// </summary>
		/// <param name="action">Action to execute</param>
		public void BroadcastPlayers(Action<GameClient, Player> action, [CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var player in Players)
			{
				action(player.Key, player.Value);
			}
		}

		/// <summary>
		/// Executes an action to all players in the game where the predicate is true.
		/// </summary>
		/// <param name="predicate">Predicate to check</param>
		/// <param name="action">Action to execute</param>
		public void BroadcastPlayers(Func<GameClient, Player, bool> predicate, Action<GameClient, Player> action,
			[CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var player in Players.Where(s => predicate(s.Key, s.Value)))
			{
				action(player.Key, player.Value);
			}
		}

		/// <summary>
		/// Executes an action to all worlds in the game.
		/// </summary>
		/// <param name="action">Action to execute</param>
		public void BroadcastWorlds(Action<World> action, [CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var world in Worlds)
			{
				action(world);
			}
		}

		/// <summary>
		/// Executes an action to all worlds in the game.
		/// </summary>
		/// <param name="predicate">Predicate to check</param>
		/// <param name="action">Action to execute</param>
		public void BroadcastWorlds(Func<World, bool> predicate, Action<World> action,
			[CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var world in Worlds.Where(predicate))
			{
				action(world);
			}
		}

		#region update & tick managment

		private readonly object _updateLock = new();
		internal object UpdateLock => _updateLock;

		// Read and reset under UpdateLock. Unlike WorstTickMs this measures only tick actions and
		// world updates, excluding time waiting for a client or the test harness to release the lock.
		internal long WorstUpdateWorkMs { get; set; }

		public int MissedTicks = 0;
		public bool UpdateInProgress = false;

		/// <summary>
		/// The main game loop.
		/// </summary>
		public void Update()
		{
			var gameWatch = Stopwatch.StartNew();
			long nextMeterSnapshot = 0;
			var schedule = new GameUpdateSchedule(UpdateFrequency, TickRate);
			while (Working)
			{
				Stopwatch tickWatch = new Stopwatch();
				tickWatch.Restart();
				bool shouldClose = false;
				long lockAcquiredMs = 0, tickActionsMs = 0, worldsMs = 0;

				// Include time spent sleeping or descheduled, not just time spent updating worlds.
				Interlocked.Add(ref _tickCounter, schedule.Advance(gameWatch.ElapsedMilliseconds));

				// Lock Game instance to prevent incoming messages and disconnects from modifying state while updating
				// only update worlds with active players in it - so mob brain()'s in empty worlds doesn't get called and take actions for nothing. /raist.
				lock (_updateLock)
				{
					lockAcquiredMs = tickWatch.ElapsedMilliseconds;
					if (Players.Count == 0 && !Empty)
					{
						shouldClose = true;
					}
					else if (!Paused && !SoftPaused)
					{
						while (_tickActions.TryDequeue(out var tickAction))
						{
							if (!Working) break;
							try
							{
								tickAction();
							}
							catch (Exception e)
							{
								Logger.WarnException(e, "tick action exception: ");
							}
						}
						WorldGenerator?.PopulatePendingLayouts(TimeSpan.FromMilliseconds(8));
						tickActionsMs = tickWatch.ElapsedMilliseconds - lockAcquiredMs;

						foreach (var pair in _worlds.Where(pair => pair.Value.HasPlayersIn))
						{
							if (!Working) break;
							try
							{
								pair.Value.Update(_tickCounter);
							}
							catch (Exception e)
							{
								Logger.WarnException(e, "update worlds exception: ");
							}
						}
						worldsMs = tickWatch.ElapsedMilliseconds - lockAcquiredMs - tickActionsMs;
						WorstUpdateWorkMs = Math.Max(WorstUpdateWorkMs, tickActionsMs + worldsMs);

						PvPTimer?.Update(_tickCounter);
						GlobalPvPTimer?.Update(_tickCounter);
						LockdownTimer?.Update(_tickCounter);
						QuestTimer?.Update(_tickCounter);
						SetDungeon.Update();
					}
				}

				if (shouldClose)
				{
					Logger.Info("All players disconnected, game session $[underline red]$closed$[/]$");
					Dispose();
					return;
				}

				if (gameWatch.ElapsedMilliseconds >= nextMeterSnapshot)
				{
					nextMeterSnapshot = gameWatch.ElapsedMilliseconds + 250;
					lock (_updateLock)
						PowerSystem.CombatMeter.CapturePlayers(Players.Values, Paused);
				}

				// The lockdown timer can dispose an empty game during this update: that is teardown, not a slow tick.
				if (!Working) return;

				tickWatch.Stop();
				RecordUpdateTime(tickWatch.Elapsed.TotalMilliseconds);

				if (tickWatch.ElapsedMilliseconds > UpdateFrequency)
				{
					if (tickWatch.ElapsedMilliseconds >= UpdateFrequency * 2)
					{
						Logger.Error(
							$"took [{tickWatch.ElapsedMilliseconds}ms] more than Game.UpdateFrequency [{UpdateFrequency}ms] (lock:{lockAcquiredMs}ms actions:{tickActionsMs}ms worlds:{worldsMs}ms).");
					}
					else if (tickWatch.ElapsedMilliseconds >= UpdateFrequency * 1.5)
					{
						Logger.Warn(
							$"took [{tickWatch.ElapsedMilliseconds}ms] more than Game.UpdateFrequency [{UpdateFrequency}ms] (lock:{lockAcquiredMs}ms actions:{tickActionsMs}ms worlds:{worldsMs}ms).");
					}
					else
					{
						Logger.Trace(
							$"took [{tickWatch.ElapsedMilliseconds}ms] more than Game.UpdateFrequency [{UpdateFrequency}ms].");
					}
				}

				// An absolute deadline prevents small sleep overruns from accumulating into clock drift.
				Thread.Sleep(schedule.Delay(gameWatch.ElapsedMilliseconds));
			}
		}

		private const int UpdateStatsSeconds = 30;
		private readonly Stopwatch _updateStatsWatch = Stopwatch.StartNew();
		private double _updateTimeTotal, _updateTimeMax;
		private int _updateCount, _updatesOverBudget;
		private long _worstStallMicros;

		/// <summary>
		/// The longest the game loop was held up since the last <see cref="ResetWorstTick"/>: a game update, or a
		/// client message handled under the update lock (the loop waits for it).
		/// </summary>
		public double WorstTickMs => Interlocked.Read(ref _worstStallMicros) / 1000.0;

		public void ResetWorstTick() => Interlocked.Exchange(ref _worstStallMicros, 0);

		private void RecordStall(double milliseconds)
		{
			var micros = (long)(milliseconds * 1000);
			long current;
			while (micros > (current = Interlocked.Read(ref _worstStallMicros)) &&
			       Interlocked.CompareExchange(ref _worstStallMicros, micros, current) != current) { }
		}

		/// <summary>
		/// Logs how long game updates took every <see cref="UpdateStatsSeconds"/> seconds, to tell server lag apart from
		/// network or client lag.
		/// </summary>
		private void RecordUpdateTime(double milliseconds)
		{
			_updateCount++;
			_updateTimeTotal += milliseconds;
			_updateTimeMax = Math.Max(_updateTimeMax, milliseconds);
			RecordStall(milliseconds);
			if (milliseconds > UpdateFrequency) _updatesOverBudget++;
			if (_updateStatsWatch.Elapsed.TotalSeconds < UpdateStatsSeconds) return;

			Logger.Debug("Updates in the last {0}s: {1}, average {2:0.0} ms, slowest {3:0.0} ms, {4} over the {5} ms budget.",
				UpdateStatsSeconds, _updateCount, _updateTimeTotal / _updateCount, _updateTimeMax, _updatesOverBudget,
				UpdateFrequency);
			_updateCount = _updatesOverBudget = 0;
			_updateTimeTotal = _updateTimeMax = 0;
			_updateStatsWatch.Restart();
		}

		#endregion

		#region game-message handling & routing

		/// <summary>
		/// Routers incoming GameMessage to it's proper consumer.
		/// </summary>
		/// <param name="client"></param>
		/// <param name="message"></param>
		public void Route(GameClient client, GameMessage message)
		{
			// Wait for a running update rather than switching updates off: the client sends messages constantly
			// while moving and fighting, and every one that overlapped an update used to skip that whole update.
			lock (_updateLock)
			{
				var handled = Stopwatch.GetTimestamp();
				try
				{
					switch (message.Consumer)
					{
						case Consumers.Game:
							Consume(client, message);
							break;
						case Consumers.Inventory:
							client.Player.Inventory.Consume(client, message);
							break;
						case Consumers.Player:
							client.Player.Consume(client, message);
							break;

						case Consumers.Conversations:
							client.Player.Conversations.Consume(client, message);
							break;

						case Consumers.SelectedNPC:
							if (client.Player.SelectedNPC != null)
								client.Player.SelectedNPC.Consume(client, message);
							break;
					}
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "Unhandled exception caught:");
				}
				finally
				{
					RecordStall(Stopwatch.GetElapsedTime(handled).TotalMilliseconds);
				}
			}
		}

		public void Consume(GameClient client, GameMessage message)
		{
			lock (_updateLock)
			{
				switch (message)
				{
					case PauseGameMessage gameMessage:
						OnPause(client, gameMessage);
						break;
					case OpenGameToPublicMessage openGameToPublic:
						OnOpenGameToPublic(client, openGameToPublic);
						break;
					case RaiseGameDifficulty difficulty:
						RaiseDifficulty(client, difficulty);
						break;
					case LowGameDifficulty gameDifficulty:
						LowDifficulty(client, gameDifficulty);
						break;
					default:
						Logger.Warn("Game: no handler for {0} (opcode {1}).", message.GetType().Name, message.Id);
						break;
				}
			}
		}

		#endregion

		#region player-handling

		public void LowDifficulty(GameClient client, LowGameDifficulty message)
		{
			if (!NephalemGreater && Difficulty > 0) SetDifficulty(Difficulty - 1);
		}

		public void RaiseDifficulty(GameClient client, RaiseGameDifficulty message)
		{
			if (!NephalemGreater && Difficulty < 19 && (Difficulty < 9 || Players.Values.All(p => p.Level >= 70)))
				SetDifficulty(Difficulty + 1);
		}

		/// <summary>The game state a player is sent on joining.</summary>
		public GameSyncedData SyncedData() => new GameSyncedData
		{
			GameSyncedFlags = 6,
			Act = CurrentAct, //act id
			InitialMonsterLevel = InitialMonsterLevel, //InitialMonsterLevel
			RandomWeatherSeed = WeatherSeed, //RandomWeatherSeed
			OpenWorldMode = Modes.Mode, //OpenWorldMode
			OpenWorldModeAct = Modes.Act, //OpenWorldModeAct
			OpenWorldModeParam = Modes.Param, //OpenWorldModeParam
			OpenWorldTransitionTime = Modes.TransitionTick ?? 0, //OpenWorldTransitionTime
			OpenWorldDefaultAct = -1, //OpenWorldDefaultAct
			OpenWorldBonusAct = -1, //OpenWorldBonusAct
			RiftOpen = 0, //RiftOpen
			LootRunOpen = NephalemGreater ? NephalemGreaterLevel : GameMode == Mode.ChallengeRift ? 0 : -1, //LootRunOpen //0 - Великий Портал
			OpenLootRunLevel = 0, //OpenLootRunLevel
			LootRunBossDead = 0, //LootRunBossDead
			HunterPlayerIdx = 0, //HunterPlayerIdx
			LootRunBossActive = 0, //LootRunBossActive
			TieredLootRunFailed = 0, //TieredLootRunFailed
			LootRunChallengeCompleted = 0, //LootRunChallengeCompleted
			SetDungeonActive = -1, //SetDungeonActive
			Pregame = 0, //Pregame
			PregameEnd = 0, //PregameEnd
			RoundStart = 0, //RoundStart
			RoundEnd = 0, //RoundEnd
			PVPGameOver = 0x0, //PVPGameOver
			field_v273 = 0x0,
			TeamWins = new[] { 0x0, 0x0 }, //TeamWins
			TeamScore = new[] { 0x0, 0x0 }, //TeamScore
			PVPGameResult = new[] { -1, -1 }, //PVPGameResult
			PartyGuideHeroId = Votes.GuideHeroId,
			TiredRiftPaticipatingHeroID = new long[] { 0x0, 0x0, 0x0, 0x0 }, //TiredRiftPaticipatingHeroID
		};

		/// <summary>
		/// Allows a player to join the game.
		/// </summary>
		/// <param name="joinedPlayer">The new player.</param>
		public void Enter(Player joinedPlayer)
		{
			if (IsHardcore && !joinedPlayer.Toon.DbToon.isHardcore)
			{
				ReleaseJoiningPlayerIndex(joinedPlayer.PlayerIndex);
				return;
			}

			Task.Run(() =>
			{
				// Resume Game reads the hero's last played mode: record the mode of this game.
				var joinedToon = joinedPlayer.Toon;
				if (!PvP && CurrentAct >= 0 && joinedToon.SetLastPlayedMode(CurrentAct == 3000 ? 1u : 0u))
					GameDbSession.Enqueue(session =>
					{
						lock (joinedToon.DbToon) session.Update(joinedToon.DbToon);
					});

				lock (Players)
				{
					Players.TryAdd(joinedPlayer.InGameClient, joinedPlayer);
					Votes.PlayerJoined(joinedPlayer);
					ReleaseJoiningPlayerIndex(joinedPlayer.PlayerIndex);
					UpdatePartyScaling();

					// send all players in the game to new player that just joined (including him)
					foreach (var pair in Players)
					{
						if (pair.Value.PlayerGroupIndex == joinedPlayer.PlayerGroupIndex)
							SendNewPlayerMessage(joinedPlayer, pair.Value);
					}

					foreach (var pair in Players.Where(pair => pair.Value != joinedPlayer))
					{
						if (pair.Value.PlayerGroupIndex == joinedPlayer.PlayerGroupIndex)
							SendNewPlayerMessage(pair.Value, joinedPlayer);
					}

					joinedPlayer.LoadShownTutorials();
					QuestManager.UnlockArtisansForJoined(joinedPlayer);
					joinedPlayer.LoadCrafterData();
					joinedPlayer.LoadCurrencyData();
					//joinedPlayer.LoadMailData();
					joinedPlayer.LoadStashIconsData();

					if (!PvP)
					{
						joinedPlayer.InGameClient.TickingEnabled =
							true; // it seems bnet-servers only start ticking after player is completely in-game. /raist
						joinedPlayer.InGameClient.SendMessage(new GameSyncedDataMessage { SyncedData = SyncedData() });
						if ((CurrentStep == -1 || CurrentAct == 400) && (CurrentQuest == QuestsOrder[0]) &&
						    CurrentAct != 3000)
						{
							switch (CurrentAct)
							{
								case 0:
									joinedPlayer.EnterWorld(StartingWorld.GetStartingPointById(0).Position);
									break;
								case 100:
									joinedPlayer.EnterWorld(StartingWorld.GetStartingPointById(130).Position);
									break;
								case 200:
									joinedPlayer.ChangeWorld(GetWorld(WorldSno.a3dun_hub_adria_tower_intro),
										GetWorld(WorldSno.a3dun_hub_adria_tower_intro).GetStartingPointById(206)
											.Position);
									break;
								case 300:
									joinedPlayer.ChangeWorld(
										GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance),
										GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance).StartingPoints
											.First().Position);
									break;
								case 400 when CurrentStep != -1:
									// A Fall of Westmarch save past the intro resumes in the Survivors' Enclave, next to Tyrael (#73).
									var enclave = GetWorld(WorldSno.x1_westm_intro);
									joinedPlayer.ChangeWorld(enclave, enclave.GetStartingPointById(542).Position);
									break;
								case 400:
									joinedPlayer.ChangeWorld(GetWorld(WorldSno.x1_westmarch_overlook_d),
										GetWorld(WorldSno.x1_westmarch_overlook_d).StartingPoints.First().Position);
									break;
								default:
									break;
							}

							if (CurrentStep == -1)
								joinedPlayer.PlayCutscene(0);
						}
						else
						{
							joinedPlayer.EnterWorld(StartPosition);
						}
					}
					else
					{
						joinedPlayer.EnterWorld(StartingWorld.GetStartingPointById(288 + joinedPlayer.PlayerIndex)
							.Position);
					}

					Empty = false;
					joinedPlayer.SendLastWaypointLevelArea();
					joinedPlayer.Armory.SendAll(); // the armory's tabs and saved loadouts
					// The hero state went out before the backpack was revealed, so its potion button had no item ANN; the
					// client then lit Equip on a loadout that matches the hero (its potion is that item). Send it again.
					joinedPlayer.UpdateHeroState();
					// The cosmetics the hero can wear: in a game the client lists Appearance from this, not from bnet.
					joinedPlayer.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CosmeticItemsBlobMessage)
						{ Data = LoginServer.ServicesSystem.Services.GameUtilitiesService.CosmeticCollection().ToByteArray() });
					// Portrait frame and pet, on the game tick: it walks the hero's followers while the tick summons them
					// (a Necromancer's skeletons), which threw the hero out of the game now and then.
					EnqueueTickAction(joinedPlayer.ApplyCosmetics);
					EnqueueTickAction(joinedPlayer.DeliverMailedItems); // a Challenge Rift cache earned by this hero

					if (!ActiveNephalemPortal)
					{
						foreach (var portal in StartingWorld.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal,
						             ActorSno._x1_openworld_tiered_rifts_portal,
						             ActorSno._x1_openworld_tiered_rifts_challenge_portal))
							portal.Destroy();
					}

					ClientSystem.GameServer.GSBackend.PlayerJoined(GameId);
					// A party member who followed the leader into a public game has a battle.net game session the client
					// built as private; only this message makes it public, and with it the guide's Promote to Party
					// Guide entry and Make Game Public greyed out (#205).
					if (BattleNetGame(joinedPlayer) is { Public: true } publicGame) TellGameIsPublic(joinedPlayer, publicGame);


					//joinedPlayer.InGameClient.SendTick();
					/*
					if (this.Players.Count < 2)
					{
						int? hirelingId = joinedPlayer.Toon.DBToon.ActiveHireling;
						if (hirelingId != null)
						{
							Hireling hireling = null;
							switch (hirelingId)
							{
								case 1:
									hireling = new Templar(joinedPlayer.World, 52693, new TagMap());
									hireling.GBHandle.GBID = StringHashHelper.HashItemName("Templar");
									break;
								case 2:
									hireling = new Scoundrel(joinedPlayer.World, 52694, new TagMap());
									hireling.GBHandle.GBID = StringHashHelper.HashItemName("Scoundrel");
									break;
								case 3:
									hireling = new Enchantress(joinedPlayer.World, 4482, new TagMap());
									hireling.GBHandle.GBID = StringHashHelper.HashItemName("Enchantress");
									break;
								default:
									hireling = new Templar(joinedPlayer.World, 52693, new TagMap());
									hireling.GBHandle.GBID = StringHashHelper.HashItemName("Templar");
									break;
							}
							hireling.SetUpAttributes(joinedPlayer);
							hireling.GBHandle.Type = 4;

							hireling.Attributes[GameAttribute.Pet_Creator] = joinedPlayer.PlayerIndex + 1;
							hireling.Attributes[GameAttribute.Pet_Type] = 0;
							hireling.Attributes[GameAttribute.Pet_Owner] = joinedPlayer.PlayerIndex + 1;
							hireling.Attributes[GameAttribute.Untargetable] = false;
							hireling.Attributes[GameAttribute.NPC_Is_Escorting] = true;

							hireling.RotationW = joinedPlayer.RotationW;
							hireling.RotationAxis = joinedPlayer.RotationAxis;
							if (hireling.Brain == null)
								hireling.Brain = new AISystem.Brains.HirelingBrain(hireling, joinedPlayer);
							hireling.Brain.DeActivate();
							hireling.EnterWorld(joinedPlayer.Position);
							hireling.Brain = new HirelingBrain(hireling, joinedPlayer);
							(hireling.Brain as HirelingBrain).Activate();
							joinedPlayer.ActiveHireling = hireling;
						}
					}
					else
					/**/
					{
						foreach (var plr in Players.Values)
							if (plr.ActiveHireling != null)
							{
								plr.ActiveHireling.Dismiss();
								plr.ActiveHireling = null;
							}
					}
					/**/

					// Also at The Fallen Star step -1 (Overlook Road start): the client reports campaign rich presence only
					// while its quest list holds an open campaign quest, so without this it stays "In Menus" (#124).
					if (!PvP)
					{
						joinedPlayer.InGameClient.SendMessage(new QuestUpdateMessage()
						{
							snoQuest = CurrentQuest,
							snoLevelArea = -1,
							StepID = CurrentStep,
							DisplayButton = true,
							Failed = false
						});
					}


					if (joinedPlayer.PlayerIndex == 0)
						joinedPlayer.InGameClient.SendMessage(
							new MessageSystem.Message.Definitions.Misc.HandicapMessage(Opcodes.HandicapMessage)
							{
								Difficulty = (uint)Difficulty
							});



					UpdateLevel();
					joinedPlayer.NotifyMaintenance();

					if (CurrentAct == 3000 && !joinedPlayer.InGameClient.OpenWorldDefined)
					{
						joinedPlayer.InGameClient.OpenWorldDefined = true;
						ShowOpenWorld(joinedPlayer);

						// Only the first player starts the open-world quest. Advancing it for every joiner cycled it round
						// (2 -> 1 -> -1 -> 2), so the third player re-ran its start: the crypt portals were drawn again
						// and the bosses spawned twice (#205).
						CurrentQuest = 0x0004C46D;
						if (CurrentStep == -1) QuestManager.Advance();

						ShowOpenWorldHud(joinedPlayer);
					}
				}

				// The adventure client sets its rich presence from this trickle, after it knows the mode. Movement sends
				// it too, but a player who joins and stands still would stay "In Menus" for their friends (#169).
				joinedPlayer.SendOwnTrickle();
			}).ContinueWith(join => OnEnterFailed(joinedPlayer, join), TaskContinuationOptions.OnlyOnFaulted);
		}

		/// <summary>Tells a player Adventure Mode starts (over), with the game's bounties.</summary>
		public void ShowOpenWorld(Player player)
		{
			player.InGameClient.SendMessage(new ActTransitionMessage
			{
				Act = 3000,
				OnJoin = true
			});

			foreach (var bounty in QuestManager.Bounties)
			{
				player.InGameClient.SendMessage(new QuestUpdateMessage()
				{
					snoQuest = bounty.BountySNOid,
					snoLevelArea = bounty.LevelArea,
					StepID = -1,
					DisplayButton = true,
					Failed = false
				});
			}
		}

		/// <summary>The empty rift tracker, save point and act quests that go with Adventure Mode.</summary>
		public void ShowOpenWorldHud(Player player)
		{
			player.InGameClient.SendMessage(new IntDataMessage(Opcodes.DungeonFinderSeedMessage)
			{
				Field0 = 0x3E0FC64C
			});

			player.InGameClient.SendMessage(
				new IntDataMessage(Opcodes.DungeonFinderParticipatingPlayerCount)
				{
					Field0 = 0
				});

			player.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage)
			{
				Field0 = 0
			});

			player.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent)
			{
				Field0 = 0
			});

			player.InGameClient.SendMessage(
				new MessageSystem.Message.Definitions.Misc.SavePointInfoMessage()
				{
					snoLevelArea = player.CurrentScene.Specification.SNOLevelAreas[0], //102362,
				});

			player.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = 0x0005727C,
				snoLevelArea = -1,
				StepID = -1,
				DisplayButton = true,
				Failed = false
			});
			player.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = 0x00057282,
				snoLevelArea = -1,
				StepID = -1,
				DisplayButton = true,
				Failed = false
			});
			player.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = 0x00057284,
				snoLevelArea = -1,
				StepID = -1,
				DisplayButton = true,
				Failed = false
			});
			player.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = 0x00057287,
				snoLevelArea = -1,
				StepID = -1,
				DisplayButton = true,
				Failed = false
			});
			player.InGameClient.SendMessage(new QuestUpdateMessage
			{
				snoQuest = 0x00057289,
				snoLevelArea = -1,
				StepID = -1,
				DisplayButton = true,
				Failed = false
			});
		}

		/// <summary>
		/// A join that throws used to vanish into the unobserved task: the player stayed in Players, Empty
		/// stayed true, the client sat on the loading screen and the lockdown timer closed the game 60 s
		/// later, with nothing in the log. Say why and drop the half-joined player and its client.
		/// </summary>
		private void OnEnterFailed(Player joinedPlayer, Task join)
		{
			ReleaseJoiningPlayerIndex(joinedPlayer.PlayerIndex);
			Logger.ErrorException(join.Exception, "Enter(): {0} could not join game {1}; disconnecting the client",
				joinedPlayer.Toon.Name, GameId);
			GameManager.RemovePlayerFromGame(joinedPlayer.InGameClient);
			if (joinedPlayer.InGameClient.Connection is ClientSystem.Base.Connection connection)
				connection.Close();
			else
				joinedPlayer.InGameClient.Connection.Disconnect();
		}

		/// <summary>
		/// Rescales the monsters of every loaded world after the party changed size, so health and damage
		/// follow the players that are in the game right now.
		/// </summary>
		public void UpdatePartyScaling()
		{
			var count = Players.Count;
			foreach (var world in _worlds.Values)
			foreach (var monster in world.Monsters)
				monster.UpdatePartyScaling(count);
		}

		public void UpdateLevel()
		{
			if (Players.Count < 1)
				return;
			MonsterLevel = Players.Values.Select(p => p.Level).Max();
			foreach (var wld in _worlds)
			foreach (var monster in wld.Value.Monsters)
				monster.UpdateStats();
		}


		public void EnablePerfTest(int charId)
		{

		}

		private readonly int[] _questsOrderA1 =
			{ 87700, 72095, 72221, 72061, 117779, 72738, 73236, 72546, 72801, 136656 };

		private readonly int[] _questsOrderA2 =
			{ 80322, 93396, 74128, 57331, 78264, 78266, 57335, 57337, 121792, 57339 };

		private readonly int[] _questsOrderA3 = { 93595, 93684, 93697, 203595, 101756, 101750, 101758 };

		private readonly int[] _questsOrderA4 = { 112498, 113910, 114795, 114901 };

		private readonly int[] _questsOrderA5 = { 251355, 284683, 285098, 257120, 263851, 273790, 269552, 273408 };

		private readonly int[] _questsOrderOpenWorld = { 312429 };

		/// <summary>The act (0, 100, 200, 300 or 400) a campaign main quest belongs to; null for any other quest.</summary>
		public int? ActOfCampaignQuest(int questSno) =>
			_questsOrderA1.Contains(questSno) ? 0 :
			_questsOrderA2.Contains(questSno) ? 100 :
			_questsOrderA3.Contains(questSno) ? 200 :
			_questsOrderA4.Contains(questSno) ? 300 :
			_questsOrderA5.Contains(questSno) ? 400 : null;


		public void SetQuestProgress(int currQuest, int step)
		{

			if (PvP) return;
			if (!QuestSetup)
			{
				QuestManager.SetQuests();
				DestinationEnterQuest = currQuest;
				DestinationEnterQuestStep = step;

				Logger.Trace("SetQuestProgress: quest {0}, step {1}", currQuest, step);
				CurrentQuest = QuestsOrder[0];
				CurrentStep = -1;

				if (CurrentAct is 3000)
				{
					QuestManager.Quests[CurrentQuest].Steps[-1].OnAdvance.Invoke();
					return;
				}

				if (!(currQuest == QuestsOrder[0] && step == -1))
				{
					if (currQuest == -1 && step == -1)
					{
						currQuest = CurrentQuest;
						QuestManager.Quests[currQuest].Steps[-1].OnAdvance.Invoke();
						return;
					}

					QuestManager.AdvanceTo(currQuest, step);
					return;
				}

				if (CurrentQuest == QuestsOrder[0] && CurrentStep == -1)
					QuestManager.Quests[CurrentQuest].Steps[-1].OnAdvance.Invoke();
			}

		}

		public void SetGameMode(Mode mode)
		{
			GameMode = mode;

			switch (GameMode)
			{
				case Mode.ChallengeRift:
					// The client creates the game with the hero's saved act (3000 for a hero last in Adventure Mode).
					// A Challenge Rift has no act: entered as act 3000 the hero looked for an Adventure Mode start
					// point the Challenge Hub lacks and was thrown out, and the bounties would have been set up.
					SetAct(0);
					QuestsOrder = new[] { -1 };
					StartingWorldSno = WorldSno.weekly_challenge_hub;
					QuestProgress = new QuestRegistry(this);
					Challenge = ChallengeRiftWeek.Current;
					// the week's hero is level 70 whoever comes in
					InitialMonsterLevel = MonsterLevel = 70;
					break;
			}
		}

		public void SetAct(int act)
		{
			if (PvP)
			{
				CurrentAct = 0;
				QuestsOrder = _questsOrderA1;
				QuestProgress = new QuestRegistry(this);
				StartingWorldSno = WorldSno.pvp_caout_arena_01;
				return;
			}

			if (CurrentAct != act)
			{
				CurrentAct = act;

				switch (act)
				{
					case 0:
						QuestsOrder = _questsOrderA1;
						StartingWorldSno = WorldSno.trout_town;
						QuestProgress = new ActI(this);
						break;
					case 100:
						QuestsOrder = _questsOrderA2;
						StartingWorldSno = WorldSno.caout_refugeecamp;
						QuestProgress = new ActII(this);
						break;
					case 200:
						QuestsOrder = _questsOrderA3;
						StartingWorldSno = WorldSno.a3dun_hub_keep;
						QuestProgress = new ActIII(this);
						break;
					case 300:
						QuestsOrder = _questsOrderA4;
						StartingWorldSno = WorldSno.a4dun_heaven_hub_keep;
						QuestProgress = new ActIV(this);
						break;
					case 400:
						QuestsOrder = _questsOrderA5;
						StartingWorldSno = WorldSno.x1_westmarch_hub;
						QuestProgress = new ActV(this);
						break;
					case 3000:
						QuestsOrder = _questsOrderOpenWorld;
						StartingWorldSno = WorldSno.x1_tristram_adventure_mode_hub;
						QuestProgress = new OpenWorld(this);
						QuestManager.SetBounties();
						break;
					default:
						QuestsOrder = _questsOrderA1;
						StartingWorldSno = WorldSno.trout_town;
						QuestProgress = new QuestRegistry(this);
						break;
				}
			}
		}

		public void ChangeAct(int act)
		{
			foreach (var plr in Players.Values)
				plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
			SetAct(act);
			CurrentQuest = QuestsOrder[0];
			CurrentStep = -1;
			QuestManager.ReloadQuests();
			if (act < 3000) QuestManager.SaveQuestProgress(false); // the new act is saved now: a disconnect before its first step left heroes at the old act's finished last quest, with nothing left to do
			OpenedWaypoints = new List<int>() { };
			foreach (var plr in Players)
			{
				plr.Key.SendMessage(new ActTransitionMessage
				{
					Act = act,
					OnJoin = true, //with cutscenes
				});

				plr.Value.UpdateHeroState();
				if (act == 3000)
				{
					plr.Key.SendMessage(new IntDataMessage(Opcodes.DungeonFinderSeedMessage)
					{
						Field0 = 0x3E0FC64C
					});

					plr.Key.SendMessage(new IntDataMessage(Opcodes.DungeonFinderParticipatingPlayerCount)
					{
						Field0 = 0
					});

					plr.Key.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage)
					{
						Field0 = 0
					});

					plr.Key.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent)
					{
						Field0 = 0
					});
				}

				plr.Key.SendMessage(new GameSyncedDataMessage
				{
					SyncedData = new GameSyncedData
					{
						GameSyncedFlags = IsSeasoned ? IsHardcore ? 6 : 4 : IsHardcore == true ? 4 : 6,
						Act = Math.Min(CurrentAct, 3000), //act id
						InitialMonsterLevel = InitialMonsterLevel, //InitialMonsterLevel
						RandomWeatherSeed = WeatherSeed, //RandomWeatherSeed
						OpenWorldMode = Modes.Mode, //OpenWorldMode
						OpenWorldModeAct = -1, //OpenWorldModeAct
						OpenWorldModeParam = -1, //OpenWorldModeParam
						OpenWorldTransitionTime = Modes.TransitionTick ?? 0, //OpenWorldTransitionTime
						OpenWorldDefaultAct = -1, //OpenWorldDefaultAct
						OpenWorldBonusAct = -1, //OpenWorldBonusAct
						RiftOpen = 0, //RiftOpen
						LootRunOpen = NephalemGreater ? NephalemGreaterLevel : GameMode == Mode.ChallengeRift ? 0 : -1, //LootRunOpen //0 - Великий Портал
						OpenLootRunLevel = 0, //OpenLootRunLevel
						LootRunBossDead = 0, //LootRunBossDead
						HunterPlayerIdx = 0, //HunterPlayerIdx
						LootRunBossActive = 0, //LootRunBossActive
						TieredLootRunFailed = 0, //TieredLootRunFailed
						LootRunChallengeCompleted = 0, //LootRunChallengeCompleted
						SetDungeonActive = -1, //SetDungeonActive
						Pregame = 0, //Pregame
						PregameEnd = 0, //PregameEnd
						RoundStart = 0, //RoundStart
						RoundEnd = 0, //RoundEnd
						PVPGameOver = 0x0, //PVPGameOver
						field_v273 = 0x0,
						TeamWins = new[] { 0x0, 0x0 }, //TeamWins
						TeamScore = new[] { 0x0, 0x0 }, //TeamScore
						PVPGameResult = new[] { -1, -1 }, //PVPGameResult
						PartyGuideHeroId = Votes.GuideHeroId,
						TiredRiftPaticipatingHeroID = new long[] { 0x0, 0x0, 0x0, 0x0 }, //TiredRiftPaticipatingHeroID
					}
				});
				switch (act)
				{
					case 0:
						plr.Value.ChangeWorld(StartingWorld, StartingWorld.GetStartingPointById(0).Position);
						break;
					case 100:
						plr.Value.ChangeWorld(StartingWorld, StartingWorld.GetStartingPointById(130).Position);
						break;
					case 200:
						plr.Value.ChangeWorld(GetWorld(WorldSno.a3dun_hub_adria_tower_intro),
							GetWorld(WorldSno.a3dun_hub_adria_tower_intro).GetStartingPointById(206).Position);
						break;
					case 300:
						plr.Value.ChangeWorld(GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance),
							GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance).StartingPoints.First()
								.Position);
						break;
					case 400:
						plr.Value.ChangeWorld(GetWorld(WorldSno.x1_westmarch_overlook_d),
							GetWorld(WorldSno.x1_westmarch_overlook_d).StartingPoints.First().Position);
						break;
					default:
						break;
				}

				plr.Value.Armory.SendAll();

				plr.Key.SendMessage(new RevealTeamMessage() { Team = 0, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 1, TeamFlags = 0, TeamColoring = 2 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 2, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 3, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 4, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 5, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 6, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 7, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 8, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 9, TeamFlags = 0, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 10, TeamFlags = 2, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 11, TeamFlags = 2, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 12, TeamFlags = 2, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 13, TeamFlags = 2, TeamColoring = -1 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 14, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 15, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 16, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 17, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 18, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 19, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 20, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 21, TeamFlags = 0, TeamColoring = 0 });
				plr.Key.SendMessage(new RevealTeamMessage() { Team = 22, TeamFlags = 0, TeamColoring = 0 });

				plr.Value.PlayCutscene(0);
			}

			try
			{
				QuestManager.Quests[QuestsOrder[0]].Steps[-1].OnAdvance.Invoke();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "onAdvance():");
			}
		}

		public void UpdateLevel(int level)
		{
			MonsterLevel = level;
			foreach (var wld in _worlds)
			foreach (var monster in wld.Value.Monsters)
				monster.UpdateStats();
		}

		public void SetDifficulty(int diff)
		{
			Difficulty = Math.Clamp(diff, 0, 19);
			var levels = (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][256027].Data;
			// Row zero is unused. Normal has zeroes for its two baseline multipliers.
			var row = levels.HandicapLevelTables[Difficulty + 1];
			var mods = GameModsConfig.Instance;
			HpModifier = (Difficulty == 0 && row.HPMod == 0 ? 1f : row.HPMod)
				* mods.Rate.HealthByDifficulty[Difficulty] * mods.Monster.HealthMultiplier;
			DmgModifier = (Difficulty == 0 && row.DmgMod == 0 ? 1f : row.DmgMod)
				* mods.Rate.GetDamageByDifficulty(Difficulty) * mods.Monster.DamageMultiplier;
			XpModifier = (1f + row.XPMod) * mods.Rate.Experience;
			GoldModifier = (1f + row.GoldMod) * mods.Rate.Gold;
			Logger.Info($"$[italic]$Updated Game #$[underline]${GameId}$[/]$ difficulty to {Difficulty}.$[/]$");

			foreach (var wld in _worlds)
			foreach (var monster in wld.Value.Monsters)
				monster.UpdateStats();
			foreach (var plr in Players.Values)
				plr.InGameClient.SendMessage(
					new MessageSystem.Message.Definitions.Misc.HandicapMessage(Opcodes.HandicapMessage)
						{ Difficulty = (uint)Difficulty });
		}

		public void UnlockTeleport(int waypointId)
		{
			OpenedWaypoints.Add(waypointId);
		}

		public Actor GetHearthPortal()
		{
			return StartingWorld.Actors.Values.Where(x => x.SNO == ActorSno._hearthportal).First();
		}

		/// <summary>
		/// The player picked Esc -> Make Game Public. The battle server owns the game descriptor and its
		/// public flag, which is what matchmaking filters on, so report it over the same link that already
		/// carries the player count, then confirm to the client.
		/// </summary>
		private void OnOpenGameToPublic(GameClient client, OpenGameToPublicMessage message)
		{
			Logger.Info("Game #{0} opened to public by {1}.", GameId, client.Player.Toon.Name);
			ClientSystem.GameServer.GSBackend.SetGamePublic(GameId);
			client.SendMessage(new OpenGameToPublicMessage(Opcodes.OpenedGameToPublicMessage)
			{
				Field0 = message.Field0,
				Field1 = message.Field1
			});
			// The others' clients keep a private game session otherwise (#205).
			foreach (var player in Players.Values.Where(p => p.InGameClient != client))
				player.InGameClient.SendMessage(new OpenGameToPublicMessage(Opcodes.OpenedGameToPublicMessage) { Field0 = message.Field0 ?? "" });
		}

		/// <summary>The battle.net game a player was sent into, if it is this one.</summary>
		private LoginServer.GamesSystem.GameDescriptor BattleNetGame(Player player) =>
			player.InGameClient.BnetClient?.Account?.GameAccount?.CurrentGameSession is { } game && game.DynamicId == (ulong)GameId ? game : null;

		/// <summary>
		/// OpenedGameToPublicMessage (388): the 2.8.0 client marks its game session public ("GameSession promoted to
		/// public"), which it otherwise does only for a game it created or found itself. Field0 is the game's name, Field1
		/// asks a party leader's client to update the party's game settings, which a joining player has no need of.
		/// </summary>
		private static void TellGameIsPublic(Player player, LoginServer.GamesSystem.GameDescriptor game)
		{
			var name = game.GameCreateParams is { HasName: true } p ? p.Name : "";
			if (name.Length > 15) name = name[..15]; // the client's char[16]
			player.InGameClient.SendMessage(new OpenGameToPublicMessage(Opcodes.OpenedGameToPublicMessage) { Field0 = name });
		}

		private void OnPause(GameClient client, PauseGameMessage message)
		{
			if (Players.Count == 1)
			{
				Logger.Trace("Game state is paused: {0}", message.Field0);
				Players.First().Value.Attributes[GameAttributes.Disabled] = message.Field0;
				Players.First().Value.Attributes[GameAttributes.Immobolize] = message.Field0;
				//this.Players.First().Value.Attributes[GameAttribute.Stunned] = message.Field0;
				Players.First().Value.Attributes.BroadcastChangedIfRevealed();
				//this.Players.First().Key.TickingEnabled = !message.Field0;
				Paused = message.Field0;
				Players.First().Key.SendMessage(new FreezeGameMessage
				{
					Field0 = message.Field0
				});
			}
		}

		/// <summary>
		/// Solo soft pause (opcode 473): a menu is open, so the game stands still until it closes, and the client is told
		/// the state it asked for with a SoftPauseStateMessage (#184). In a party nothing pauses and the answer is off.
		/// </summary>
		public void SoftPause(Player player, bool paused)
		{
			paused &= Players.Count == 1;
			if (paused != _softPaused) Logger.Trace("Soft pause: {0}", paused);
			_softPaused = paused;
			player.InGameClient?.SendMessage(new BoolDataMessage(Opcodes.SoftPauseStateMessage) { Field0 = paused });
		}

		private bool _softPaused;

		/// <summary>The lone player has a menu open: the game tick stops until it closes (a second player joining ends it).</summary>
		public bool SoftPaused => _softPaused && Players.Count == 1;

		/// <summary>
		/// Sends NewPlayerMessage to players when a new player joins the game. 
		/// </summary>
		/// <param name="target">Target player to send the message.</param>
		/// <param name="joinedPlayer">The new joined player.</param>
		private void SendNewPlayerMessage(Player target, Player joinedPlayer)
		{
			target.InGameClient.SendMessage(new NewPlayerMessage
			{
				PlayerIndex = joinedPlayer.PlayerIndex,
				NewToonId = (long)joinedPlayer.Toon.D3EntityId.IdLow,
				GameAccountId = new GameAccountHandle()
					{ ID = (uint)joinedPlayer.Toon.GameAccount.BnetEntityId.Low, Program = 0x00004433, Region = 1 },
				ToonName = joinedPlayer.Toon.Name,
				Team = 0x00000002,
				Class = joinedPlayer.ClassSno,
				snoActorPortrait = -1,
				Level = joinedPlayer.Toon.Level,
				AltLevel = (ushort)joinedPlayer.Toon.ParagonLevel,
				HighestHeroSoloRiftLevel = joinedPlayer.Toon.DbToon.HighestSoloRift,
				StateData = joinedPlayer.GetStateData(),
				JustJoined = false,
				Field9 = 0x77EA0000,
				ActorID = joinedPlayer.DynamicID(target),
			});

			if (PvP)
				target.InGameClient.SendMessage(new RevealTeamMessage
				{
					Team = joinedPlayer.PlayerIndex + 2,
					TeamFlags = 0,
					TeamColoring = 0
				});

			target.InGameClient.SendMessage(joinedPlayer
				.GetPlayerBanner()); // send player banner proto - D3.GameMessage.PlayerBanner
		}

		public void BroadcastMessage(string message)
		{
			lock (Players)
			{
				foreach (var plr in Players.Keys)
					plr.SendMessage(new BroadcastTextMessage() { Field0 = message });
			}
		}

		public void StartPvPRound()
		{
			CurrentPvPRound++;

			var winner = Players.Values.FirstOrDefault(p => !p.Dead);
			if (winner != null && CurrentPvPRound > 1)
			{
				BroadcastMessage("Round is over! Winner: " + winner.Toon.Name);
				if (winner.Attributes[GameAttributes.TeamID] == 2)
					RedTeamWins++;
				else
					BlueTeamWins++;
			}

			if (CurrentPvPRound > 5 || Math.Abs(RedTeamWins - BlueTeamWins) > (5 - CurrentPvPRound))
			{
				BroadcastMessage("Battle is over!");
				try
				{
					var totalWinner = Players.Values.FirstOrDefault(p =>
						p.Attributes[GameAttributes.TeamID] == (RedTeamWins > BlueTeamWins ? 2 : 3));
					BroadcastMessage("Winner: " + totalWinner.Toon.Name);
				}
				catch
				{
					Logger.Warn("Exception on FindWinner()");
				}

				//foreach (var player in this.Players.Values)
				//player.World.BuffManager.AddBuff(player, player, new Mooege.Core.GS.Powers.Implementations.PVPRoundEndBuff(TickTimer.WaitSeconds(this, 1200.0f)));
				foreach (var plr in Players.Keys)
					plr.SendMessage(new DataIDDataMessage(Opcodes.PVPArenaWin)
						{ Field0 = (RedTeamWins == BlueTeamWins ? 0 : (RedTeamWins < BlueTeamWins ? 2 : 3)) });
				return;
			}

			if (CurrentPvPRound == 1)
			{
				GlobalPvPTimer = TickTimer.WaitSeconds(this, 600f, new Action<int>((z) =>
				{
					BroadcastMessage("Time is up, battle is over!");
					if (RedTeamWins == BlueTeamWins)
					{
						BroadcastMessage("Draw!");

					}
					else
					{
						var totalWinner = Players.Values.FirstOrDefault(p =>
							p.Attributes[GameAttributes.TeamID] == (RedTeamWins > BlueTeamWins ? 2 : 3));
						BroadcastMessage("Winner: " + totalWinner.Toon.Name);
					}

					//foreach (var player in this.Players.Values)
					//player.World.BuffManager.AddBuff(player, player, new Mooege.Core.GS.Powers.Implementations.PVPRoundEndBuff(TickTimer.WaitSeconds(this, 1200.0f)));
					foreach (var plr in Players.Keys)
						plr.SendMessage(new DataIDDataMessage(Opcodes.PVPArenaWin)
						{
							Field0 = (RedTeamWins == BlueTeamWins ? 0 : (RedTeamWins < BlueTeamWins ? 2 : 3))
						});
				}));
			}


			PvPTimer = TickTimer.WaitSeconds(this, 3f, new Action<int>((x) =>
			{
				foreach (var player in Players.Values)
				{
					player.Revive(player.CheckPointPosition);
					player.GeneratePrimaryResource(player.Attributes[GameAttributes.Resource_Max_Total,
						player.Attributes[GameAttributes.Resource_Type_Primary]]);
					player.World.BuffManager.AddBuff(player, player,
						new PowerSystem.Implementations.PVPSkirmishBuff(TickTimer.WaitSeconds(this, 15.0f)));
				}

				BroadcastMessage("Round " + CurrentPvPRound + ". Battle will commence in 15 seconds!");
				BroadcastMessage("Score: " + RedTeamWins + ":" + BlueTeamWins);
				PvPTimer = TickTimer.WaitSeconds(this, 15f, new Action<int>((y) =>
				{
					BroadcastMessage("Fight!");
					foreach (var player in Players.Keys)
					{
						//player.SendMessage(new FightAnnounceMessage());
					}
				}));
			}));
		}

		/// <summary>
		/// Disposes all memory before destroying game. 
		/// </summary>
		public void Dispose()
		{
			lock (_updateLock)
			{
				if (!Working) return;
				Working = false;
				if (Players.Count > 0)
					foreach (var plr in Players.Keys)
						plr.Connection.Disconnect();
				_worlds.Clear();
			}
			Thread.Sleep(1000);
			GameDbSession.SessionDispose();
			GameManager.Games.TryRemove(GameId, out _);
		}

		public void TeleportToBossEncounter(int snoId, IEnumerable<Player> entering = null)
		{
			ResetBossVote();
			foreach (var player in Players.Values)
			{
				player.ClearDoorAnimations();
			}

			Paused = true;

			/*foreach (var player in this.Players.Values)
			{
				player.InGameClient.SendMessage(new ACDTranslateSyncMessage()
				{
					ActorId = player.DynamicID(player),
					Position = player.Position
				});
				/*player.InGameClient.SendMessage(new FreezeGameMessage
				{
					Field0 = true
				});
			}*/

			var encAsset =
				(DiIiS_NA.Core.MPQ.FileFormats.BossEncounter)MPQStorage.Data.Assets[SNOGroup.BossEncounter][snoId].Data;
			World encWorld = GetWorld((WorldSno)encAsset.Worlds[0]);
			Logger.Debug("TeleportToBossEncounter, worldId: {0}", encAsset.Worlds[0]);
			Vector3D startPoint = null;
			switch (snoId)
			{
				case 168925: //CainIntro
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 159592: //Leoric
					startPoint = encWorld.GetStartingPointById(23).Position;
					break;
				case 181436: //SpiderQueen
					startPoint = encWorld.GetStartingPointById(30).Position;
					break;
				case 159591: //Cain Death
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 158915: //Butcher
					startPoint = encWorld.GetStartingPointById(191).Position;
					break;
				case 195234: //Maghda
					startPoint = encWorld.StartingPoints.First().Position;
					break;
				case 226716: //SiegeBreaker
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 188021: //Cydaea
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 182960: //Iskatu
					startPoint = encWorld.GetStartingPointById(287).Position;
					break;
				case 220541: //Imperius_Spire
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 161280: //Diablo
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				default:
					startPoint = encWorld.StartingPoints.First().Position;
					break;
			}

			var proximity = new RectangleF(startPoint.X - 1f, startPoint.Y - 1f, 2f, 2f);
			var scenes = encWorld.QuadTree.Query<Scene>(proximity);
			if (scenes.Count == 0) return; // cork (is it real?)

			var scene = scenes[0]; // Parent scene /fasbat

			if (scenes.Count == 2) // What if it's a subscene?
			{
				if (scenes[1].ParentChunkID != 0xFFFFFFFF)
					scene = scenes[1];
			}

			var levelArea = scene.Specification.SNOLevelAreas[0];

			foreach (var player in entering ?? Players.Values.ToList())
			{
				if (player.World == encWorld)
					player.Teleport(startPoint);
				else
					player.ChangeWorld(encWorld, startPoint);
			}


			Paused = false;


			//handling quest triggers
			if (QuestProgress.QuestTriggers.TryGetValue(levelArea, out var trigger)) //EnterLevelArea
			{
				if (trigger.TriggerType == QuestStepObjectiveType.EnterLevelArea)
				{
					try
					{
						trigger.QuestEvent.Execute(encWorld); // launch a questEvent
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			//Execution of the script of the cutscene
			if (GameMode == Mode.Campaign)
				switch (snoId)
				{
					case 168925: //CainIntro
						//if (this.CurrentAct == 0)
						Task.Delay(1000).ContinueWith(delegate
						{
							foreach (var plr in Players.Values)
								plr.InGameClient.SendMessage(
									new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage()
										{ Activate = true });

							Task.Delay(1000).ContinueWith(delegate
							{
								foreach (var plr in Players.Values)
									plr.InGameClient.SendMessage(
										new MessageSystem.Message.Definitions.Camera.CameraFocusMessage()
										{
											ActorID = (int)encWorld
												.GetActorBySNO(
													ActorSno._test_cainintro_greybox_bridge_trout_tempworking)
												.DynamicID(plr),
											Duration = 1f, Snap = false
										});

								Actor cainRun = null;
								Actor cainQuest = null;
								//Убираем лишнего каина.
								foreach (var cain in encWorld.GetActorsBySNO(ActorSno._cain_intro))
									if (cain.Position.Y > 140)
									{
										cain.SetVisible(false);
										foreach (var plr in Players.Values) cain.Unreveal(plr);
										cainQuest = cain;
									}
									else
									{
										cain.SetVisible(true);
										foreach (var plr in Players.Values) cain.Reveal(plr);
										cainRun = cain;
									}


								//Скелеты
								var skeletons = encWorld.GetActorsBySNO(ActorSno._skeleton_cain);
								//Камни
								//var Rocks = encWorld.GetActorsBySNO(176);
								//Берем позицию для леорика, а самого на мороз
								Vector3D fakeLeoricPosition = new Vector3D(0f, 0f, 0f);
								foreach (var fake in encWorld.GetActorsBySNO(ActorSno._skeletonking_ghost))
								{
									fakeLeoricPosition = fake.Position;
									fake.Destroy();
								}

								//Берем каина
								var firstPoint = new Vector3D(120.92718f, 121.26151f, 0.099973306f);
								var secondPoint = new Vector3D(120.73298f, 160.61829f, 0.31863004f);
								var sketonPosition = new Vector3D(120.11514f, 140.77332f, 0.31863004f);

								var firstfacingAngle =
									ActorSystem.Movement.MovementHelpers.GetFacingAngle(cainRun, firstPoint);
								var secondfacingAngle =
									ActorSystem.Movement.MovementHelpers.GetFacingAngle(firstPoint, secondPoint);
								var thirdfacingAngle =
									ActorSystem.Movement.MovementHelpers.GetFacingAngle(secondPoint,
										fakeLeoricPosition);
								//Подготовления завершены - НАЧИНАЕМ ТЕАТР=)
								Task.Delay(3000).ContinueWith(delegate
								{
									cainRun.Move(firstPoint, firstfacingAngle);
									foreach (var plr in Players.Values)
										plr.Conversations
											.StartConversation(
												80920); //Запуск диалога - 80920 //Фраза Каина, бежит первым до начала мостика, оглядывается. //"Cain_Run_CainIntro", 81080 - Анимация 
									Task.Delay(5000).ContinueWith(delegate
									{
										foreach (var skeleton in skeletons)
										{
											skeleton.Move(sketonPosition,
												ActorSystem.Movement.MovementHelpers.GetFacingAngle(skeleton,
													sketonPosition));
										}

										cainRun.Move(secondPoint, secondfacingAngle);

										Task.Delay(7000).ContinueWith(delegate
										{
											//foreach (var rock in Rocks)
											//{
											//{[1013103213, {[Actor] [Type: Gizmo] SNOId:78439 GlobalId: 1013103213 Position: x:119.54008 y:140.65799 z:-4.535186 Name: Test_CainIntro_greybox_bridge_trOut_TempWorking}]}
											//Обрушиваем мостик //EffectGroup "CainIntro_shake", 81546
											var bridge = encWorld.GetActorBySNO(ActorSno
												._test_cainintro_greybox_bridge_trout_tempworking);
											bridge.PlayAnimation(5,
												(AnimationSno)bridge.AnimationSet.TagMapAnimDefault[
													AnimationSetKeys.DeathDefault]);
											//}
											foreach (var skeleton in skeletons)
											{
												//Убиваем скелетов
												skeleton.Destroy();
											}
										});
										Task.Delay(5000).ContinueWith(delegate
										{
											cainRun.Move(secondPoint, thirdfacingAngle);

											//(Должен быть диалог Король скилет.)
											var leoric = encWorld.SpawnMonster(ActorSno._skeletonking_ghost,
												fakeLeoricPosition);
											leoric.PlayActionAnimation(AnimationSno.skeletonking_ghost_spawn);
											Task.Delay(1000).ContinueWith(delegate
											{
												foreach (var plr in Players.Values)
													plr.Conversations.StartConversation(17692); //Фраза Леорика
												Task.Delay(14000).ContinueWith(delegate
												{
													//Leoric.PlayActionAnimation(9854); //Леорик призывает скелетов

													leoric.PlayActionAnimation(AnimationSno
														.skeletonking_ghost_despawn); //Себаса
													Task.Delay(1000).ContinueWith(delegate
													{
														// This asset does not always supply the monster that step 15 listens for.
														if (CurrentQuest == 72095 && CurrentStep == 15 &&
														    Players.Values.Any(player => player.World == encWorld) &&
														    !encWorld.GetActorsBySNO(ActorSno._skeleton_a_cain_unique).Any(actor => !actor.Dead))
														{
															var skeleton = encWorld.SpawnMonster(ActorSno._skeleton_a_cain_unique,
																new Vector3D(99.131f, 211.501f, 0.1f));
															if (skeleton != null)
																skeleton.Attributes[GameAttributes.Quest_Monster] = true;
														}

														foreach (var plr in Players.Values)
														{
															plr.InGameClient.SendMessage(
																new BoolDataMessage(Opcodes
																		.CameraTriggerFadeToBlackMessage)
																	{ Field0 = true });
															plr.InGameClient.SendMessage(
																new SimpleMessage(Opcodes
																	.CameraSriptedSequenceStopMessage) { });
														}

														cainQuest.SetVisible(true);
														cainRun.SetVisible(false);

														foreach (var fake in encWorld.GetActorsBySNO(
															         ActorSno._skeletonking_ghost))
														{
															fakeLeoricPosition = fake.Position;
															fake.Destroy();
														}
													});
												});
											});
										});
									});
								});
							});
						});

						break;
					case 159592: //Leoric

						break;
					case 158915: //ButcherLair
						//if (this.CurrentAct == 0)

						var butcher = encWorld.GetActorBySNO(ActorSno._butcher);
						if (butcher != null)
							(butcher as Monster).Brain.DeActivate();
						else
						{
							butcher = encWorld.SpawnMonster(ActorSno._butcher,
								new Vector3D { X = 93.022f, Y = 89.86f, Z = 0.1f });
							(butcher as Monster).Brain.DeActivate();
						}

						Task.Delay(1000).ContinueWith(delegate
						{
							//Butcher - 3526
							foreach (var plr in Players.Values)
								plr.InGameClient.SendMessage(
									new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage()
										{ Activate = true });

							Task.Delay(1000).ContinueWith(delegate
							{
								if (butcher != null)
									(butcher as Monster).Brain.DeActivate();
								foreach (var plr in Players.Values)
									plr.InGameClient.SendMessage(
										new MessageSystem.Message.Definitions.Camera.CameraFocusMessage()
											{ ActorID = (int)butcher.DynamicID(plr), Duration = 1f, Snap = false });


								foreach (var plr in Players.Values)
									plr.Conversations.StartConversation(211980); //ФРЭШ МИТ
								//	StartConversation(ButcherLair, 211980);
								Task.Delay(3000).ContinueWith(delegate
								{
									foreach (var plr in Players.Values)
									{
										plr.InGameClient.SendMessage(
											new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage)
												{ Field0 = true });
										plr.InGameClient.SendMessage(
											new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage) { });

									}

									Task.Delay(1500).ContinueWith(delegate { (butcher as Monster).Brain.Activate(); });
								});
							});
						});

						break;
				}

			foreach (var bounty in QuestManager.Bounties)
				bounty.CheckLevelArea(levelArea);

			CurrentEncounter.AcceptedPlayers = 0;
			CurrentEncounter.Activated = false;
		}

		// Boss vote: the player who used the portal is asked to start the fight (BossStartEncounterMessage, answered with
		// BossStartAccept/DeclinedMessage), the others to join it (BossJoinEncounterMessage).
		public void OfferBossEncounter(int sno, Player starter)
		{
			CurrentEncounter.Activated = true;
			CurrentEncounter.SnoId = sno;
			ResetBossVote();
			foreach (var plr in Players.Values)
				plr.InGameClient.SendMessage(new BossEncounterMessage(plr == starter ? Opcodes.BossStartEncounterMessage : Opcodes.BossJoinEncounterMessage)
				{
					PlayerIndex = plr.PlayerIndex,
					snoEncounter = sno
				});
		}

		// Once every player has answered, the party enters if nobody declined.
		// The client sends its decline (BossStart/JoinDeclinedMessage) whenever its vote window closes, right after an accept too, so it
		// counts as a decline only from a player who has not accepted.
		// If some declined, those who accepted get "Continue without <player>?" (BossEncounterOneDeclinedMessage,
		// a mask of the decliners) and answer Continue (enter without them) or Cancel (the vote closes for everyone).
		public void AcceptBossEncounter(Player player)
		{
			CurrentEncounter.AcceptedMask |= 1 << player.PlayerIndex;
			CurrentEncounter.DeclinedMask &= ~(1 << player.PlayerIndex);
			CurrentEncounter.AcceptedPlayers = System.Numerics.BitOperations.PopCount((uint)CurrentEncounter.AcceptedMask);
			ResolveBossVote();
		}

		public void DeclineBossEncounter(Player player)
		{
			if ((CurrentEncounter.AcceptedMask & (1 << player.PlayerIndex)) != 0) return;
			CurrentEncounter.DeclinedMask |= 1 << player.PlayerIndex;
			ResolveBossVote();
		}

		private void ResolveBossVote()
		{
			int accepted = CurrentEncounter.AcceptedMask, declined = CurrentEncounter.DeclinedMask;
			if (Players.Values.Any(p => ((accepted | declined) & (1 << p.PlayerIndex)) == 0)) return; // still voting
			if (declined == 0)
				TeleportToBossEncounter(CurrentEncounter.SnoId);
			else if (accepted == 0)
				CancelBossEncounter();
			else
				foreach (var plr in Players.Values.Where(p => (accepted & (1 << p.PlayerIndex)) != 0))
					plr.InGameClient.SendMessage(new IntDataMessage(Opcodes.BossEncounterOneDeclinedMessage) { Field0 = declined });
		}

		public void ContinueBossEncounter()
		{
			if (!CurrentEncounter.Activated || CurrentEncounter.AcceptedMask == 0) return;
			int accepted = CurrentEncounter.AcceptedMask;
			TeleportToBossEncounter(CurrentEncounter.SnoId, Players.Values.Where(p => (accepted & (1 << p.PlayerIndex)) != 0).ToList());
		}

		public void CancelBossEncounter()
		{
			foreach (var plr in Players.Values)
				plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.BossEncounterCanceledMessagge));
			ResetBossVote();
			CurrentEncounter.Activated = false;
		}

		public void ResetBossVote()
		{
			CurrentEncounter.AcceptedPlayers = 0;
			CurrentEncounter.AcceptedMask = 0;
			CurrentEncounter.DeclinedMask = 0;
		}

		public void AddOnLoadWorldAction(WorldSno worldSno, Action action)
		{
			Logger.Trace("AddOnLoadWorldAction: {0}", worldSno);
			if (Players.Values.Any(p => p.World?.SNO == worldSno))
			{
				// A failing action must not abort the rest of the caller (usually a quest step's OnAdvance).
				try { action.Invoke(); }
				catch (Exception ex) { Logger.WarnException(ex, $"OnLoadWorldAction for {worldSno}"); }
			}
			else
			{
				if (!OnLoadWorldActions.ContainsKey(worldSno))
					OnLoadWorldActions.Add(worldSno, new List<Action>());

				OnLoadWorldActions[worldSno].Add(action);
			}
		}

		public void AddOnLoadSceneAction(int sceneSno, Action action)
		{
			Logger.Trace("AddOnLoadSceneAction: {0}", sceneSno);
			if (!OnLoadSceneActions.ContainsKey(sceneSno))
				OnLoadSceneActions.Add(sceneSno, new List<Action>());

			OnLoadSceneActions[sceneSno].Add(action);
		}

		#endregion

		#region world collection

		public void AddWorld(World world)
		{
			if (world.SNO == WorldSno.__NONE || WorldExists(world.SNO))
				Logger.Error(String.Format(
					"World has an invalid SNO or was already being tracked (ID = {0}, SNO = {1})", world.GlobalID,
					world.SNO));
			else
				_worlds.TryAdd(world.SNO, world);
		}

		public void RemoveWorld(World world)
		{
			World removed;
			if (world.SNO == WorldSno.__NONE || !WorldExists(world.SNO))
				Logger.Error(String.Format("World has an invalid SNO or was not being tracked (ID = {0}, SNO = {1})",
					world.GlobalID, world.SNO));
			else
				_worlds.TryRemove(world.SNO, out removed);
		}

		private WorldSno NormalizeWorldSno(WorldSno worldSno) =>
			CurrentAct != 3000 && worldSno == WorldSno.x1_tristram_adventure_mode_hub //fix for a1 Tristram
				? WorldSno.trout_town
				: worldSno;

		/// <summary>
		/// Generates <paramref name="worldSno"/> on a background task if it is not loaded yet. Concurrent requests
		/// share one task, and the world is only registered (visible to the game loop, portals and players) once it
		/// is complete.
		/// </summary>
		public Task<World> PrepareWorldAsync(WorldSno worldSno) => PrepareWorldAsync(worldSno, null);

		/// <summary>
		/// As <see cref="PrepareWorldAsync(WorldSno)"/>; with a seed, a world that is not loaded yet is generated in a
		/// <see cref="RandomHelper.Seeded"/> scope, so the same seed builds the same layout, monsters and elites.
		/// </summary>
		public Task<World> PrepareWorldAsync(WorldSno worldSno, int? seed)
		{
			if (worldSno == WorldSno.__NONE || !Working)
				return Task.FromResult<World>(null);

			worldSno = NormalizeWorldSno(worldSno);
			if (_worlds.TryGetValue(worldSno, out var existing))
				return Task.FromResult(existing);
			// Generation asking for a world (its own or another one) carries on in the same thread.
			if (_generatingThread)
				return Task.FromResult(GenerateWorld(worldSno));

			lock (_pendingWorlds)
			{
				if (_worlds.TryGetValue(worldSno, out existing))
					return Task.FromResult(existing);
				if (_pendingWorlds.TryGetValue(worldSno, out var inFlight))
					return inFlight;

				Task<World> task = null;
				task = Task.Run(() =>
				{
					try
					{
						using (seed is { } s ? DiIiS_NA.Core.Helpers.Math.RandomHelper.Seeded(s) : null)
							return GenerateWorld(worldSno);
					}
					finally
					{
						lock (_pendingWorlds)
							_pendingWorlds.TryRemove(new KeyValuePair<WorldSno, Task<World>>(worldSno, task));
					}
				});
				_pendingWorlds[worldSno] = task;
				return task;
			}
		}

		private readonly object _generationLock = new();
		private readonly ConcurrentDictionary<WorldSno, World> _buildingWorlds = new();
		[ThreadStatic] private static bool _generatingThread;

		/// <summary>
		/// Called by the <see cref="World"/> constructor during generation: the world is reachable from the
		/// generating thread (a scene or actor asking for it) before it is registered.
		/// </summary>
		internal void TrackBuildingWorld(World world) => _buildingWorlds[world.SNO] = world;

		/// <summary>
		/// Builds and registers a world. One world of a game is generated at a time: the generator and the world
		/// assets it fills in are shared.
		/// </summary>
		private World GenerateWorld(WorldSno worldSno)
		{
			if (_generatingThread && _buildingWorlds.TryGetValue(worldSno, out var building))
				return building;
			lock (_generationLock)
			{
				if (_worlds.TryGetValue(worldSno, out var existing))
					return existing;
				if (!Working) return null;
				var outer = _generatingThread;
				_generatingThread = true;
				World world;
				try
				{
					world = WorldGenerator.Generate(worldSno);
				}
				catch (Exception e)
				{
					Logger.WarnException(e, $"Generating world {worldSno} failed: ");
					world = null;
				}
				finally
				{
					_generatingThread = outer;
					_buildingWorlds.TryRemove(worldSno, out _);
				}
				if (world == null)
				{
					Logger.Warn("Failed to generate world with sno: {0}", worldSno);
					return null;
				}
				if (Working)
					AddWorld(world);
				return world;
			}
		}

		/// <summary>
		/// Runs <paramref name="onReady"/> with the requested world on the game loop (under the update lock). A loaded
		/// world runs it at once; a new one is generated in the background and <paramref name="onReady"/> runs on a
		/// later tick (with null if the generation failed), so the game tick never stalls on level generation.
		/// </summary>
		public void RunWithWorld(WorldSno worldSno, Action<World> onReady)
		{
			if (onReady == null || !Working) return;
			if (worldSno == WorldSno.__NONE)
			{
				onReady(null);
				return;
			}

			var normalized = NormalizeWorldSno(worldSno);
			if (_worlds.TryGetValue(normalized, out var existing))
			{
				onReady(existing);
				return;
			}

			PrepareWorldAsync(normalized).ContinueWith(t =>
				EnqueueTickAction(() => onReady(t.IsCompletedSuccessfully ? t.Result : null)), TaskScheduler.Default);
		}

		/// <summary>
		/// The world, generated on the calling thread if it is not loaded (prefer <see cref="RunWithWorld"/> on the
		/// game loop: generation takes 100 ms or more).
		/// </summary>
		public World GetWorld(WorldSno worldSno)
		{
			if (worldSno == WorldSno.__NONE)
				return null;

			worldSno = NormalizeWorldSno(worldSno);
			if (_worlds.TryGetValue(worldSno, out var world))
				return world;
			if (!_generatingThread && _pendingWorlds.TryGetValue(worldSno, out var inFlight))
				return inFlight.GetAwaiter().GetResult();
			return GenerateWorld(worldSno);
		}

		/// <summary>The world if it is loaded in this game, without generating it.</summary>
		public World GetWorldIfLoaded(WorldSno worldSno) => _worlds.TryGetValue(worldSno, out var world) ? world : null;

		/// <summary>A portal's destination as the client is told it: a rift floor is its X1_LR_Level_NN world.</summary>
		public MessageSystem.Message.Fields.ResolvedPortalDestination ClientDestination(MessageSystem.Message.Fields.ResolvedPortalDestination destination) =>
			GetWorldIfLoaded((WorldSno)destination.WorldSNO) is { } world && world.ClientSNO != world.SNO
				? new MessageSystem.Message.Fields.ResolvedPortalDestination
				{
					WorldSNO = (int)world.ClientSNO,
					DestLevelAreaSNO = destination.DestLevelAreaSNO,
					StartingPointActorTag = destination.StartingPointActorTag
				}
				: destination;

		public bool WorldExists(WorldSno worldSno)
		{
			return _worlds.ContainsKey(worldSno);
		}

		public bool WorldCleared(WorldSno worldSno)
		{
			return _worlds[worldSno].Actors.Values.OfType<Monster>().Count(m => m.OriginalLevelArea != -1 && !m.Dead) <
			       5;
		}

		/// <summary>
		/// Returns the act data entry of the waypoint with the given map id, or null.
		/// </summary>
		public WaypointInfo GetWayPointInfoById(int id)
		{
			Logger.MethodTrace($"id {id}");
			bool isOpenWorld = CurrentAct == 3000;
			ImmutableArray<WaypointInfo> actData;
			if (isOpenWorld)
				actData = ((Act)MPQStorage.Data.Assets[SNOGroup.Act][70015].Data).WayPointInfo
					.Union(((Act)MPQStorage.Data.Assets[SNOGroup.Act][70016].Data).WayPointInfo)
					.Union(((Act)MPQStorage.Data.Assets[SNOGroup.Act][70017].Data).WayPointInfo)
					.Union(((Act)MPQStorage.Data.Assets[SNOGroup.Act][70018].Data).WayPointInfo)
					.Union(((Act)MPQStorage.Data.Assets[SNOGroup.Act][236915].Data).WayPointInfo)
					.Where(w => w.SNOWorld != -1).ToImmutableArray();
			else
			{
				actData = ((Act)MPQStorage.Data.Assets[SNOGroup.Act][CurrentActSnoId].Data).WayPointInfo
					.ToImmutableArray();

			}

			var wayPointInfo = actData.Where(w => w.Flags == 3 || (isOpenWorld ? (w.Flags == 2) : (w.Flags == 1)))
				.ToList();
			return id >= 0 && id < wayPointInfo.Count ? wayPointInfo[id] : null;
		}

		#endregion

	}
}
