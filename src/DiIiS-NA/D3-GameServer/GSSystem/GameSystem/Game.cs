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
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.StateMachines;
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

		public int GameId { get; private set; }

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
		public bool RiftOpening;
		public PartyVotes Votes { get; }
		public SetDungeonEntry SetDungeon { get; }
		public OpenWorldModes Modes { get; }
		public bool ActiveNephalemTimer = false;
		public float ActiveNephalemProgress = 0f;
		public bool ActiveNephalemKilledMobs = false;
		public bool ActiveNephalemKilledBoss = false;
		internal readonly RiftLifecycleStateMachine RiftState = new();
		internal readonly PlayerSlotStateMachine PlayerSlotState = new();
		public SecondsTickTimer TiredRiftTimer;
		public int LastTieredRiftTimeout = 0;

		public TickTimer LockdownTimer;
		public Actor SideQuestGizmo = null;

		public int RedTeamWins = 0;
		public int BlueTeamWins = 0;

		private uint _lastObjectId = 10001;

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
			ChallengeRift = 6
		}

		public ChallengeRiftWeek Challenge { get; private set; }
		public bool IsChallengeRift => GameMode == Mode.ChallengeRift && Challenge != null;
		public ChallengeRun ChallengeRun;

		public struct BossEncounter
		{
			public int SnoId;
			public bool Activated;
			public int AcceptedPlayers;
			public int AcceptedMask;
			public int DeclinedMask;
		};

		public readonly Dictionary<WorldSno, List<System.Action>> OnLoadWorldActions = new();
		public readonly Dictionary<int, List<System.Action>> OnLoadSceneActions = new();

		public BossEncounter CurrentEncounter = new() { SnoId = -1, Activated = false, AcceptedPlayers = 0 };

		public WorldSno StartingWorldSno { get; private set; }

		public int InitialMonsterLevel { get; set; }

		public int MonsterLevel { get; private set; }

		public bool Empty { get; private set; }

		// Like SoftPaused: it only holds while one hero is alone in the game.
		public bool Paused { get => _paused && Players.Count == 1; private set => _paused = value; }
		private bool _paused;

		public World StartingWorld => GetWorld(StartingWorldSno);

		public int PlayerIndexCounter = -1;

		public const int PlayerSlots = 4;

		private readonly object _playerIndexLock = new object();

		// Reveal callbacks can broadcast to several players. Use one reentrant gate per game
		// so a broadcast never takes another player's reveal lock in a different order.
		internal readonly object RevealSync = new();

		public int TakeFreePlayerIndex()
		{
			lock (_playerIndexLock)
				return PlayerSlotState.ReserveSlot(Players.Values.Where(p => p != null).Select(p => p.PlayerIndex));
		}

		public bool HasFreePlayerSlot()
		{
			lock (_playerIndexLock)
				return PlayerSlotState.HasFreeSlot;
		}

		private void ReleaseJoiningPlayerIndex(int index)
		{
			lock (_playerIndexLock)
				PlayerSlotState.CancelJoin(index);
		}

		internal void CompletePlayerJoin(int index)
		{
			lock (_playerIndexLock)
				PlayerSlotState.CompleteJoin(index);
		}

		internal void ReleaseActivePlayerIndex(int index)
		{
			lock (_playerIndexLock)
				PlayerSlotState.Leave(index);
		}

		private readonly object _joinLock = new object();
		private int _joining;
		private bool _closing, _lockdownOver;

		// The game stays open, even without players, until EndJoin. False when it is already closing.
		internal bool BeginJoin()
		{
			lock (_joinLock)
			{
				if (_closing || !Working) return false;
				_joining++;
				return true;
			}
		}

		internal void EndJoin()
		{
			lock (_joinLock) _joining--;
		}

		private bool TryStartClosing()
		{
			lock (_joinLock)
			{
				if (_joining > 0 || !Players.IsEmpty || (Empty && !_lockdownOver)) return false;
				return _closing = true;
			}
		}

		// The player who paused is gone, and the one who joins does not know of the pause.
		internal void ResumeIfDeserted()
		{
			lock (UpdateLock)
				if (Players.IsEmpty) Paused = _softPaused = false;
		}

		public int PlayerGroupIndexCounter = 0;

		public int CurrentQuest = -1;
		public int CurrentSideQuest = -1;

		public bool IsCurrentOpenWorld => CurrentQuest == 312429;

		public int DestinationEnterQuest = -1;

		public int DestinationEnterQuestStep = -1;

		public int CurrentAct = -1;

		public ActEnum CurrentActEnum => CurrentAct != -1 ? (ActEnum)CurrentAct : ActEnum.Act1;
		private int _difficulty = 0;

		public int Difficulty
		{
			get => _difficulty;
			set => _difficulty = Math.Clamp(value, 0, 19);
		}

		private float _baseHpModifier = 1f;
		private float _baseDmgModifier = 1f;
		private GameModsConfig _appliedMods;
		public float HpModifier
		{
			get
			{
				var mods = GameModsConfig.Instance;
				return _baseHpModifier * mods.Rate.GetHealthByDifficulty(Difficulty) * mods.Monster.HealthMultiplier;
			}
			set => _baseHpModifier = value;
		}
		public float DmgModifier
		{
			get
			{
				var mods = GameModsConfig.Instance;
				return _baseDmgModifier * mods.Rate.GetDamageByDifficulty(Difficulty) * mods.Monster.DamageMultiplier;
			}
			set => _baseDmgModifier = value;
		}

		public float MonsterHealthModifier(World world) =>
			InGreaterRift(world) ? GreaterRiftRow.HPMod * GameModsConfig.Instance.Monster.HealthMultiplier : HpModifier;
		public float MonsterDamageModifier(World world) =>
			InGreaterRift(world) ? GreaterRiftRow.DmgMod * GameModsConfig.Instance.Monster.DamageMultiplier : DmgModifier;
		private float _baseXpModifier = 1f;
		private float _baseGoldModifier = 1f;
		public float XpModifier
		{
			get => _baseXpModifier * GameModsConfig.Instance.Rate.Experience;
			set => _baseXpModifier = value;
		}
		public float GoldModifier
		{
			get => _baseGoldModifier * GameModsConfig.Instance.Rate.Gold;
			set => _baseGoldModifier = value;
		}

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

		public int LastCompletedQuest = -1;

		public int CurrentStep = -1;

		public int CurrentSideStep = -1;

		private readonly System.Collections.Concurrent.ConcurrentDictionary<(ulong HeroKey, int Conversation), bool> _playedHeroCallouts = new();

		public bool TryMarkHeroCallout(ulong heroKey, int snoConversation) =>
			_playedHeroCallouts.TryAdd((heroKey, snoConversation), true);

		public int[] QuestsOrder;

		public QuestRegistry QuestProgress;

		public QuestRegistry SideQuestProgress;

		public StoryLines StoryLines { get; }

		public WorldGenerator WorldGenerator;

		public GameDBSession GameDbSession;

		public readonly long UpdateFrequency = 50;

		public readonly int TickRate = 3;

		private int _tickCounter;

		public int TickCounter => _tickCounter;

		private int _previousTick;

		// True in the one update that reaches or passes a multiple of the period. A late update adds several steps at once, so
		// the clock doesn't stop on every multiple.
		public bool Every(int ticks) => _tickCounter / ticks != _previousTick / ticks;

		private uint _lastSceneId = 0x04000000;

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

		private uint _lastWorldId = 0x07000000;

		public int WeatherSeed = DiIiS_NA.Core.Helpers.Math.FastRandom.Instance.Next();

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

		public bool Working = true;

		public bool PvP = false;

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
				WorldSno.pvp_caout_arena_01;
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
			StoryLines = new StoryLines(this);

			var loopThread = new Thread(Update) { Name = "GameLoopThread", IsBackground = true };
			;
			loopThread.Start();

			WorldGenerator = new WorldGenerator(this);
			GameDbSession = new GameDBSession();
			LockdownTimer = TickTimer.WaitSeconds(this, 60f, new Action<int>((q) =>
			{
				_lockdownOver = true;
				if (TryStartClosing())
				{
					Logger.Warn("All players disconnected, closing game session.");
					Dispose();
					GameManager.Games.TryRemove(GameId, out _);
				}
			}));
		}

		public void BroadcastPlayers(Action<GameClient, Player> action, [CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var player in Players)
			{
				action(player.Key, player.Value);
			}
		}

		public void BroadcastPlayers(Func<GameClient, Player, bool> predicate, Action<GameClient, Player> action,
			[CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var player in Players.Where(s => predicate(s.Key, s.Value)))
			{
				action(player.Key, player.Value);
			}
		}

		public void BroadcastWorlds(Action<World> action, [CallerMemberName] string methodName = "")
		{
			Logger.MethodTrace("Broadcasting to players", methodName);
			foreach (var world in Worlds)
			{
				action(world);
			}
		}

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

		internal long WorstUpdateWorkMs { get; set; }

		public int MissedTicks = 0;
		public bool UpdateInProgress = false;

		public void Update()
		{
			var gameWatch = Stopwatch.StartNew();
			long nextMeterSnapshot = 0;
			var schedule = new GameUpdateSchedule(UpdateFrequency, TickRate);
			var tickWatch = new Stopwatch();
			while (Working)
			{
				tickWatch.Restart();
				bool shouldClose = false;
				long lockAcquiredMs = 0, tickActionsMs = 0, worldsMs = 0;

				var ticks = schedule.Advance(gameWatch.ElapsedMilliseconds);

				lock (_updateLock)
				{
					// A paused client stops its own clock too, and would jump ahead on the ticks it missed.
					if (!Paused && !SoftPaused)
					{
						_previousTick = _tickCounter;
						Interlocked.Add(ref _tickCounter, ticks);
					}
					lockAcquiredMs = tickWatch.ElapsedMilliseconds;
					if (TryStartClosing())
					{
						shouldClose = true;
					}
					else if (Players.IsEmpty && !Empty)
					{
						// Someone is still joining: nothing moves until they are in.
					}
					else if (!Paused && !SoftPaused)
					{
						ApplyReloadedMods();
						foreach (var pair in _worlds)
							if (pair.Value.HasPlayersIn) pair.Value.CatchUpWalkers();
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

						foreach (var pair in _worlds)
						{
							if (!Working) break;
							if (!pair.Value.HasPlayersIn) continue;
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
						UpdateScenes();
						StoryLines.Update();
						SideQuestProgress.Update();
						SetDungeon.Update();
						PlaythroughWatch.Tick(this);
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

				Thread.Sleep(schedule.Delay(gameWatch.ElapsedMilliseconds));
			}
		}

		private readonly List<SceneScript> _scenes = new();

		public SceneScript Play(SceneScript scene)
		{
			scene.Start(TickCounter);
			_scenes.Add(scene);
			return scene;
		}

		public bool HasActiveScene(World world)
		{
			lock (UpdateLock) return _scenes.Exists(scene => !scene.Finished && scene.World == world);
		}

		public bool HasActiveCinematic(World world)
		{
			if (world == null || UpdateLock == null || _scenes == null) return false;
			lock (UpdateLock) return _scenes.Exists(scene => scene.IsCinematic && !scene.Finished && scene.World == world);
		}

		public int? LastCinematicSkipTick { get; private set; }

		public bool SkipCinematic(World world)
		{
			var cinematic = _scenes.Find(scene => scene.IsCinematic && !scene.Finished && scene.World == world);
			if (cinematic != null) LastCinematicSkipTick = TickCounter;
			cinematic?.Finish();
			return cinematic != null;
		}

		private void UpdateScenes()
		{
			foreach (var scene in _scenes.ToArray())
				scene.Update(_tickCounter);
			_scenes.RemoveAll(scene => scene.Finished);
		}

		private const int UpdateStatsSeconds = 30;
		private readonly Stopwatch _updateStatsWatch = Stopwatch.StartNew();
		private double _updateTimeTotal, _updateTimeMax;
		private int _updateCount, _updatesOverBudget;
		private long _worstStallMicros;

		public double WorstTickMs => Interlocked.Read(ref _worstStallMicros) / 1000.0;

		public void ResetWorstTick() => Interlocked.Exchange(ref _worstStallMicros, 0);

		private void RecordStall(double milliseconds)
		{
			var micros = (long)(milliseconds * 1000);
			long current;
			while (micros > (current = Interlocked.Read(ref _worstStallMicros)) &&
			       Interlocked.CompareExchange(ref _worstStallMicros, micros, current) != current) { }
		}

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

		public void Route(GameClient client, GameMessage message)
		{
			double elapsedMs;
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
					elapsedMs = Stopwatch.GetElapsedTime(handled).TotalMilliseconds;
					RecordStall(elapsedMs);
				}
			}
			if (elapsedMs > UpdateFrequency)
				Logger.Debug("Game {0}: {1} held the update lock for {2:0.0} ms", GameId, message?.GetType().Name, elapsedMs);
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

		public GameSyncedData SyncedData() => new GameSyncedData
		{
			GameSyncedFlags = 6,
			Act = CurrentAct,
			InitialMonsterLevel = InitialMonsterLevel,
			RandomWeatherSeed = WeatherSeed,
			OpenWorldMode = Modes.Mode,
			OpenWorldModeAct = Modes.Act,
			OpenWorldModeParam = Modes.Param,
			OpenWorldTransitionTime = Modes.TransitionTick ?? 0,
			OpenWorldDefaultAct = -1,
			OpenWorldBonusAct = -1,
			RiftOpen = 0,
			LootRunOpen = NephalemGreater ? NephalemGreaterLevel : GameMode == Mode.ChallengeRift ? 0 : -1,
			OpenLootRunLevel = 0,
			LootRunBossDead = 0,
			HunterPlayerIdx = 0,
			LootRunBossActive = 0,
			TieredLootRunFailed = 0,
			LootRunChallengeCompleted = 0,
			SetDungeonActive = -1,
			Pregame = 0,
			PregameEnd = 0,
			RoundStart = 0,
			RoundEnd = 0,
			PVPGameOver = 0x0,
			field_v273 = 0x0,
			TeamWins = new[] { 0x0, 0x0 },
			TeamScore = new[] { 0x0, 0x0 },
			PVPGameResult = new[] { -1, -1 },
			PartyGuideHeroId = Votes.GuideHeroId,
			TiredRiftPaticipatingHeroID = new long[] { 0x0, 0x0, 0x0, 0x0 },
		};

		public void Enter(Player joinedPlayer)
		{
			if (IsHardcore && !joinedPlayer.Toon.DbToon.isHardcore)
			{
				ReleaseJoiningPlayerIndex(joinedPlayer.PlayerIndex);
				return;
			}

			var held = BeginJoin();
			Task.Run(() =>
			{
				var joinedToon = joinedPlayer.Toon;
				if (!PvP && CurrentAct >= 0 && joinedToon.SetLastPlayedMode(CurrentAct == 3000 ? 1u : 0u))
					GameDbSession.SessionUpdate(joinedToon.DbToon);

				var joinsOthers = !Players.IsEmpty;
				lock (Players)
				{
					// The connection was lost before there was a player to remove. Nobody would remove this one later.
					if (!joinedPlayer.InGameClient.Connection.IsOpen())
					{
						ReleaseJoiningPlayerIndex(joinedPlayer.PlayerIndex);
						return;
					}

					Players.TryAdd(joinedPlayer.InGameClient, joinedPlayer);
					Votes.PlayerJoined(joinedPlayer);
					CompletePlayerJoin(joinedPlayer.PlayerIndex);
					UpdatePartyScaling();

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
					joinedPlayer.LoadStashIconsData();

					if (!PvP)
					{
						joinedPlayer.InGameClient.TickingEnabled =
							true;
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

					// Enter runs off the game thread. A tick during StartConversation can finish a line before it starts.
					if (Empty && QuestProgress is { Opening: > 0 } progress)
					{
						var opening = progress.Opening;
						EnqueueTickAction(() =>
						{
							if (QuestProgress == progress && progress.Opening == opening && Players.ContainsKey(joinedPlayer.InGameClient))
								QuestManager.PlayOpening(joinedPlayer);
						});
					}
					Empty = false;
					joinedPlayer.SendLastWaypointLevelArea();
					joinedPlayer.Armory.SendAll();
					joinedPlayer.UpdateHeroState();
					joinedPlayer.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CosmeticItemsBlobMessage)
						{ Data = LoginServer.ServicesSystem.Services.GameUtilitiesService.CosmeticCollection().ToByteArray() });
					EnqueueTickAction(joinedPlayer.ApplyCosmetics);
					EnqueueTickAction(joinedPlayer.DeliverMailedItems);
					EnqueueTickAction(joinedPlayer.BringFollowerBack);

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

					{
						foreach (var plr in Players.Values)
							if (plr.ActiveHireling != null)
							{
								plr.ActiveHireling.Dismiss();
								plr.ActiveHireling = null;
							}
					}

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

						CurrentQuest = 0x0004C46D;
						if (CurrentStep == -1) QuestManager.Advance();

						ShowOpenWorldHud(joinedPlayer);
					}
				}

				if (joinsOthers) EndPauses(joinedPlayer);

				// The adventure client sets its rich presence from this trickle, after it knows the mode. Movement sends
				// it too, but a player who joins and stands still would stay "In Menus" for their friends (#169).
				joinedPlayer.SendOwnTrickle();
			}).ContinueWith(join =>
			{
				try { if (join.IsFaulted) OnEnterFailed(joinedPlayer, join); }
				finally { if (held) EndJoin(); }
			});
		}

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
					snoLevelArea = player.CurrentScene.Specification.SNOLevelAreas[0],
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
			RefreshMonsterStats();
		}

		public void EnablePerfTest(int charId)
		{

		}

		private static readonly int[] _questsOrderA1 =
			{ 87700, 72095, 72221, 72061, 117779, 72738, 73236, 72546, 72801, 136656 };

		private static readonly int[] _questsOrderA2 =
			{ 80322, 93396, 74128, 57331, 78264, 78266, 57335, 57337, 121792, 57339 };

		private static readonly int[] _questsOrderA3 = { 93595, 93684, 93697, 203595, 101756, 101750, 101758 };

		private static readonly int[] _questsOrderA4 = { 112498, 113910, 114795, 114901 };

		private static readonly int[] _questsOrderA5 = { 251355, 284683, 285098, 257120, 263851, 273790, 269552, 273408 };

		private readonly int[] _questsOrderOpenWorld = { 312429 };

		public int? ActOfCampaignQuest(int questSno) =>
			_questsOrderA1.Contains(questSno) ? 0 :
			_questsOrderA2.Contains(questSno) ? 100 :
			_questsOrderA3.Contains(questSno) ? 200 :
			_questsOrderA4.Contains(questSno) ? 300 :
			_questsOrderA5.Contains(questSno) ? 400 : null;

		public bool IsFinalQuestOfAct(int questSno) =>
			questSno == _questsOrderA1[^1] ||
			questSno == _questsOrderA2[^1] ||
			questSno == _questsOrderA3[^1] ||
			questSno == _questsOrderA4[^1] ||
			questSno == _questsOrderA5[^1];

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

				OpenReachedWaypoints();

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
					SetAct(0);
					QuestsOrder = new[] { -1 };
					StartingWorldSno = WorldSno.weekly_challenge_hub;
					QuestProgress = new QuestRegistry(this);
					Challenge = ChallengeRiftWeek.Current;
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
			if (act < 3000) QuestManager.SaveQuestProgress(false);
			OpenedWaypoints = new List<int>() { };
			OpenReachedWaypoints();
			QuestManager.BeginAct();
			foreach (var plr in Players)
			{
				// Without OnJoin a campaign client plays the act's cinematic (Cain's funeral for Act II) and queues the
				// PlayCutscene(0) map after it (0x1405bcf60).
				plr.Key.SendMessage(new ActTransitionMessage
				{
					Act = act,
					OnJoin = act >= 3000,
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
						Act = Math.Min(CurrentAct, 3000),
						InitialMonsterLevel = InitialMonsterLevel,
						RandomWeatherSeed = WeatherSeed,
						OpenWorldMode = Modes.Mode,
						OpenWorldModeAct = -1,
						OpenWorldModeParam = -1,
						OpenWorldTransitionTime = Modes.TransitionTick ?? 0,
						OpenWorldDefaultAct = -1,
						OpenWorldBonusAct = -1,
						RiftOpen = 0,
						LootRunOpen = NephalemGreater ? NephalemGreaterLevel : GameMode == Mode.ChallengeRift ? 0 : -1,
						OpenLootRunLevel = 0,
						LootRunBossDead = 0,
						HunterPlayerIdx = 0,
						LootRunBossActive = 0,
						TieredLootRunFailed = 0,
						LootRunChallengeCompleted = 0,
						SetDungeonActive = -1,
						Pregame = 0,
						PregameEnd = 0,
						RoundStart = 0,
						RoundEnd = 0,
						PVPGameOver = 0x0,
						field_v273 = 0x0,
						TeamWins = new[] { 0x0, 0x0 },
						TeamScore = new[] { 0x0, 0x0 },
						PVPGameResult = new[] { -1, -1 },
						PartyGuideHeroId = Votes.GuideHeroId,
						TiredRiftPaticipatingHeroID = new long[] { 0x0, 0x0, 0x0, 0x0 },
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

			QuestManager.PublishStep();
		}

		private void ApplyReloadedMods()
		{
			var mods = GameModsConfig.Instance;
			if (ReferenceEquals(_appliedMods, mods)) return;
			bool reloaded = _appliedMods != null;
			_appliedMods = mods;
			if (reloaded) RefreshMonsterStats();
		}

		private void RefreshMonsterStats()
		{
			var scaling = Monster.ScalingFor(this);
			foreach (var world in _worlds.Values)
			foreach (var monster in world.Monsters)
				if (!monster.Dead)
					monster.UpdateStats(scaling);
		}

		public void UpdateLevel(int level)
		{
			MonsterLevel = level;
			RefreshMonsterStats();
		}

		public void SetDifficulty(int diff)
		{
			Difficulty = Math.Clamp(diff, 0, 19);
			var levels = (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][256027].Data;
			var row = levels.HandicapLevelTables[Difficulty + 1];
			_baseHpModifier = Difficulty == 0 && row.HPMod == 0 ? 1f : row.HPMod;
			_baseDmgModifier = Difficulty == 0 && row.DmgMod == 0 ? 1f : row.DmgMod;
			_baseXpModifier = 1f + row.XPMod;
			_baseGoldModifier = 1f + row.GoldMod;
			Logger.Info($"$[italic]$Updated Game #$[underline]${GameId}$[/]$ difficulty to {Difficulty}.$[/]$");

			RefreshMonsterStats();
			foreach (var plr in Players.Values)
				plr.InGameClient.SendMessage(
					new MessageSystem.Message.Definitions.Misc.HandicapMessage(Opcodes.HandicapMessage)
						{ Difficulty = (uint)Difficulty });
		}

		public void UnlockTeleport(int waypointId, Player finder = null)
		{
			if (OpenedWaypoints.Contains(waypointId)) return;
			OpenedWaypoints.Add(waypointId);
			// The second one lights the first too.
			foreach (var waypoint in Worlds.SelectMany(world => world.GetAllWaypoints()).Where(w => w.IsLit))
			{
				var found = waypoint.WaypointId == waypointId;
				if (!found && OpenedWaypoints.Count != 2) continue;
				foreach (var player in waypoint.World.Players.Values.Where(waypoint.IsRevealedToPlayer))
					player.InGameClient.SendMessage(waypoint.Activated(player, found && finder != null ? finder : player, found && finder != null));
			}
			// The client targets a waypoint only while its saved data holds that one and another to travel to (#332).
			foreach (var player in Players.Values.Where(p => p.World != null))
				player.UpdateHeroState();
		}

		/// <summary>
		/// Opens the campaign waypoints whose own quest range has started, as retail does without a "found waypoint" line.
		/// A hero stepping on one opens it earlier (#364).
		/// </summary>
		public void OpenReachedWaypoints()
		{
			if (PvP || CurrentAct is < 0 or 3000) return;
			var waypoints = MapWaypoints();
			for (int id = 0; id < waypoints.Count; id++)
				if (MPQStorage.Data.Assets[SNOGroup.QuestRange].TryGetValue(waypoints[id].SNOQuestRange, out var asset) &&
				    asset.Data is DiIiS_NA.Core.MPQ.FileFormats.QuestRange range &&
				    range.Enitys.Any(e => e != null && QuestManager.HasReachedDataStep(e.Start.SNOQuest, e.Start.StepID)))
					UnlockTeleport(id);
		}

		public Actor GetHearthPortal()
		{
			return StartingWorld.Actors.Values.Where(x => x.SNO == ActorSno._hearthportal).First();
		}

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

		private LoginServer.GamesSystem.GameDescriptor BattleNetGame(Player player) =>
			player.InGameClient.BnetClient?.Account?.GameAccount?.CurrentGameSession is { } game && game.DynamicId == (ulong)GameId ? game : null;

		// OpenedGameToPublicMessage (388): the 2.8.0 client marks its game session public ("GameSession promoted to
		// public"), which it otherwise does only for a game it created or found itself. Field0 is the game's name, Field1
		// asks a party leader's client to update the party's game settings, which a joining player has no need of.
		private static void TellGameIsPublic(Player player, LoginServer.GamesSystem.GameDescriptor game)
		{
			var name = game.GameCreateParams is { HasName: true } p ? p.Name : "";
			if (name.Length > 15) name = name[..15];
			player.InGameClient.SendMessage(new OpenGameToPublicMessage(Opcodes.OpenedGameToPublicMessage) { Field0 = name });
		}

		private void OnPause(GameClient client, PauseGameMessage message)
		{
			if (Players.Count == 1)
			{
				Logger.Trace("Game state is paused: {0}", message.Field0);
				Paused = message.Field0;
				Freeze(Players.First().Value, message.Field0);
			}
			else if (!message.Field0)
				client.SendMessage(new FreezeGameMessage { Field0 = false });
		}

		private static void Freeze(Player player, bool frozen)
		{
			player.Attributes[GameAttributes.Disabled] = frozen;
			player.Attributes[GameAttributes.Immobolize] = frozen;
			player.Attributes.BroadcastChangedIfRevealed();
			player.InGameClient.SendMessage(new FreezeGameMessage { Field0 = frozen });
		}

		// The client's clock only starts again on the server's word, and it asks for nothing while somebody is loading.
		private void EndPauses(Player joined)
		{
			lock (_updateLock)
			{
				var (paused, softPaused) = (_paused, _softPaused);
				Paused = _softPaused = false;
				foreach (var player in Players.Values.Where(p => p != joined))
				{
					if (paused) Freeze(player, false);
					if (softPaused) SoftPause(player, false);
				}
			}
		}

		public void SoftPause(Player player, bool paused)
		{
			paused &= Players.Count == 1;
			if (paused != _softPaused) Logger.Trace("Soft pause: {0}", paused);
			_softPaused = paused;
			player.InGameClient?.SendMessage(new BoolDataMessage(Opcodes.SoftPauseStateMessage) { Field0 = paused });
		}

		private bool _softPaused;

		public bool SoftPaused => _softPaused && Players.Count == 1;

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
				.GetPlayerBanner());
		}

		public void BroadcastMessage(string message)
		{
			foreach (var plr in Players.Keys)
				plr.SendMessage(new BroadcastTextMessage() { Field0 = message });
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
					}
				}));
			}));
		}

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

			var encAsset =
				(DiIiS_NA.Core.MPQ.FileFormats.BossEncounter)MPQStorage.Data.Assets[SNOGroup.BossEncounter][snoId].Data;
			World encWorld = GetWorld((WorldSno)encAsset.Worlds[0]);
			Logger.Debug("TeleportToBossEncounter, worldId: {0}", encAsset.Worlds[0]);
			Vector3D startPoint = null;
			switch (snoId)
			{
				case 168925:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 159592:
					startPoint = encWorld.GetStartingPointById(23).Position;
					break;
				case 181436:
					startPoint = encWorld.GetStartingPointById(30).Position;
					break;
				case 159591:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 158915:
					startPoint = encWorld.GetStartingPointById(191).Position;
					break;
				case 195234:
					startPoint = encWorld.StartingPoints.First().Position;
					break;
				case 226716:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 188021:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 182960:
					startPoint = encWorld.GetStartingPointById(287).Position;
					break;
				case 220541:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				case 161280:
					startPoint = encWorld.GetStartingPointById(172).Position;
					break;
				default:
					startPoint = encWorld.StartingPoints.First().Position;
					break;
			}

			var proximity = new RectangleF(startPoint.X - 1f, startPoint.Y - 1f, 2f, 2f);
			var scenes = encWorld.QuadTree.Query<Scene>(proximity);
			if (scenes.Count == 0) return;

			var scene = scenes[0];

			if (scenes.Count == 2)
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

			if (QuestProgress.QuestTriggers.TryGetValue(levelArea, out var trigger))
			{
				if (trigger.TriggerType == QuestStepObjectiveType.EnterLevelArea)
				{
					try
					{
						trigger.QuestEvent.Execute(encWorld);
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			if (GameMode == Mode.Campaign)
				switch (snoId)
				{
					case 159592:

						break;
					case 158915:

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
									plr.Conversations.StartConversation(211980);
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
			if (Players.Values.Any(p => ((accepted | declined) & (1 << p.PlayerIndex)) == 0)) return;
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
			CurrentAct != 3000 && worldSno == WorldSno.x1_tristram_adventure_mode_hub
				? WorldSno.trout_town
				: worldSno;

		public Task<World> PrepareWorldAsync(WorldSno worldSno) => PrepareWorldAsync(worldSno, null);

		public Task<World> PrepareWorldAsync(WorldSno worldSno, int? seed)
		{
			if (worldSno == WorldSno.__NONE || !Working)
				return Task.FromResult<World>(null);

			worldSno = NormalizeWorldSno(worldSno);
			if (_worlds.TryGetValue(worldSno, out var existing))
				return Task.FromResult(existing);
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

		internal void TrackBuildingWorld(World world) => _buildingWorlds[world.SNO] = world;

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

		public World GetWorldIfLoaded(WorldSno worldSno) => _worlds.TryGetValue(worldSno, out var world) ? world : null;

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

		private static readonly (int ActSno, WorldSno Town)[] AdventureActTowns =
		{
			(70015, WorldSno.x1_tristram_adventure_mode_hub),
			(70016, WorldSno.caout_refugeecamp),
			(70017, WorldSno.a3dun_hub_keep),
			(70018, WorldSno.a4dun_heaven_hub_keep),
			(236915, WorldSno.x1_westmarch_hub),
		};

		private static Dictionary<int, WorldSno> _adventureTownByLevelArea;
		private static readonly object _adventureTownLock = new();

		public WorldSno AdventureTownForLevelArea(int levelArea)
		{
			if (_adventureTownByLevelArea == null)
			{
				lock (_adventureTownLock)
				{
					if (_adventureTownByLevelArea == null)
					{
						var map = new Dictionary<int, WorldSno>();
						foreach (var (actSno, town) in AdventureActTowns)
						{
							if (!MPQStorage.Data.Assets[SNOGroup.Act].TryGetValue(actSno, out var asset) || asset.Data is not Act act)
								continue;
							foreach (var wp in act.WayPointInfo)
								if (wp.SNOWorld != -1 && wp.SNOLevelArea != -1)
									map.TryAdd(wp.SNOLevelArea, town);
						}
						_adventureTownByLevelArea = map;
					}
				}
			}
			return _adventureTownByLevelArea.TryGetValue(levelArea, out var result) ? result : WorldSno.__NONE;
		}

		public static bool IsAdventureTown(WorldSno worldSno) =>
			Array.Exists(AdventureActTowns, entry => entry.Town == worldSno);

		public WaypointInfo GetWayPointInfoById(int id)
		{
			Logger.MethodTrace($"id {id}");
			var wayPointInfo = MapWaypoints();
			return id >= 0 && id < wayPointInfo.Count ? wayPointInfo[id] : null;
		}

		// The waypoints the client's map offers in this game, indexed as TryWaypointMessage.nWaypoint counts them.
		public List<WaypointInfo> MapWaypoints()
		{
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
				actData = ((Act)MPQStorage.Data.Assets[SNOGroup.Act][CurrentActSnoId].Data).WayPointInfo
					.ToImmutableArray();

			return actData.Where(w => w.Flags == 3 || (isOpenWorld ? (w.Flags == 2) : (w.Flags == 1))).ToList();
		}

		#endregion

	}
}
