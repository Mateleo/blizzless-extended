using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.QuadTrees;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.StateMachines;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.Toons;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;
using Circle = DiIiS_NA.GameServer.Core.Types.Misc.Circle;
using Environment = DiIiS_NA.Core.MPQ.FileFormats.Environment;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using ResolvedPortalDestination = DiIiS_NA.GameServer.MessageSystem.Message.Fields.ResolvedPortalDestination;

namespace DiIiS_NA.GameServer.GSSystem.MapSystem
{
	public sealed class World : DynamicObject, IRevealable, IUpdateable
	{
		static readonly Logger Logger = LogManager.CreateLogger();
		public readonly Dictionary<World, List<Item>> DbItems = new();
		public readonly Dictionary<ulong, Item> CachedItems = new();
		public readonly EncounterNpcLock EncounterLocks = new();

		public int LastCEId = 3000;

		public Game Game { get; private set; }

		public bool DRLGEmuActive = false;
		public SNOHandle WorldSNO { get; private set; }
        public WorldSno SNO => (WorldSno)WorldSNO.Id;

		public WorldSno ClientSNO { get; }

		private QuadTree _quadTree;
		public static QuadTree _PvPQuadTree = new(new Size(60, 60), 0);

		public QuadTree QuadTree
		{
			get => (IsPvP ? _PvPQuadTree : _quadTree);
			set { }
		}

		public DiIiS_NA.Core.MPQ.FileFormats.World worldData = new();

		public ResolvedPortalDestination NextLocation;

		public ResolvedPortalDestination PrevLocation;

		private readonly ConcurrentDictionary<uint, Scene> _scenes;

		private static readonly ConcurrentDictionary<uint, Scene> _PvPscenes = new();

		public ConcurrentDictionary<uint, Scene> Scenes
		{
			get => (IsPvP ? _PvPscenes : _scenes);
			set { }
		}

		private readonly ConcurrentDictionary<uint, Actor> _actors;

		public static readonly ConcurrentDictionary<uint, Actor> _PvPActors = new();

		public ConcurrentDictionary<uint, Actor> Actors
		{
			get => (IsPvP ? _PvPActors : _actors);
			set { }
		}

		public Dictionary<int, WorldSno> PortalOverrides = new();

		private readonly ConcurrentDictionary<uint, Player> _players;

		public static readonly ConcurrentDictionary<uint, Player> _PvPPlayers = new();

		public ConcurrentDictionary<uint, Player> Players => (IsPvP ? _PvPPlayers : _players);

		public bool HasPlayersIn => Players.Count > 0;

		public uint NewSceneID => IsPvP ? NewPvPSceneID : Game.NewSceneId;

		public bool IsPvP => SNO == WorldSno.pvp_duel_small_multi;

		public static bool PvPMapLoaded = false;

		public Scene GetSceneBySnoId(int SnoID)
		{
			Scene scene = null;
			foreach (var _scene in _scenes.Values)
			{
				if (_scene.SceneSNO.Id == SnoID)
					scene = _scene;
			}

			return scene;
		}

		public DiIiS_NA.Core.MPQ.FileFormats.World Asset => (DiIiS_NA.Core.MPQ.FileFormats.World)MPQStorage.Data.Assets[SNOGroup.Worlds][WorldSNO.Id].Data;
		public Environment Environment => Asset.Environment;

		private static uint _lastPvPObjectID = 10001;
		private static readonly object _obj = new();
		public static uint NewActorPvPID
		{
			get
			{
				lock (_obj)
				{
					_lastPvPObjectID++;
					return _lastPvPObjectID;
				}
			}
		}

		private static uint _lastPvPSceneID = 0x06000000;
		public static uint NewPvPSceneID
		{
			get
			{
				lock (_obj)
				{
					_lastPvPSceneID++;
					return _lastPvPSceneID;
				}
			}
		}

		public List<StartingPoint> StartingPoints
		{
			get { return Actors.LiveValues().OfType<StartingPoint>().Select(actor => actor).ToList(); }
		}

		public List<Portal> Portals => Actors.LiveValues().OfType<Portal>().Select(actor => actor).ToList();

		public List<Monster> Monsters
		{
			get { return Actors.LiveValues().OfType<Monster>().Select(actor => actor).ToList(); }
		}

		private PowerManager _powerManager;
		public static PowerManager _PvPPowerManager = new();

		public PowerManager PowerManager => IsPvP ? _PvPPowerManager : _powerManager;

		private BuffManager _buffManager;
		public static BuffManager _PvPBuffManager = new();

		public BuffManager BuffManager => IsPvP ? _PvPBuffManager : _buffManager;

		public World(Game game, WorldSno sno, bool registerInGame = true)
			: base(sno == WorldSno.pvp_duel_small_multi ? 99999 : game.NewWorldId)
		{
			WorldSNO = new SNOHandle(SNOGroup.Worlds, (int)sno);

			Game = game;
			ClientSNO = sno == game.WorldOfPortalNephalem ? WorldSno.x1_lr_level_01
				: sno == game.WorldOfPortalNephalemSec ? WorldSno.x1_lr_level_02
				: sno;

			_scenes = new ConcurrentDictionary<uint, Scene>();
			_actors = new ConcurrentDictionary<uint, Actor>();
			_players = new ConcurrentDictionary<uint, Player>();
			_quadTree = new QuadTree(new Size(60, 60), 0);
			NextLocation = PrevLocation = new ResolvedPortalDestination
			{
				WorldSNO = (int)WorldSno.__NONE,
				DestLevelAreaSNO = -1,
				StartingPointActorTag = -1
			};
			_powerManager = new PowerManager();
			_buffManager = new BuffManager();

			if (registerInGame)
				Game.AddWorld(this);
			else
				Game.TrackBuildingWorld(this);

			if (SNO == WorldSno.x1_bog_01)
			{
				var worlds = new List<WorldSno> { WorldSno.x1_catacombs_level01, WorldSno.x1_catacombs_fakeentrance_02, WorldSno.x1_catacombs_fakeentrance_03, WorldSno.x1_catacombs_fakeentrance_04 };
				var scenes = new List<int> { 265624, 265655, 265678, 265693 };
				foreach (var scene in scenes)
				{
					var wld = worlds.PickRandom();
					PortalOverrides.Add(scene, wld);
					worlds.Remove(wld);
				}
			}
		}

		#region update & tick logic

		public ImmutableArray<Portal> GetPortals(Actor actor, float? radius = null)
		{
			if (actor == null)
				throw new ArgumentNullException(nameof(actor));
			if (radius <= 0)
				throw new ArgumentOutOfRangeException(nameof(radius), "Radius must be greater than zero.");

			if (radius is { } r)
				Logger.MethodTrace(
					$"All portals near $[underline]${actor.SNO} ({actor.GetType().Name})$[/]$ within $[underline]${r}$[/]$ radius");
			else
				Logger.MethodTrace($"All portals near $[underline]${actor.SNO} ({actor.GetType().Name})$[/]$");

			return Portals
				.Where(portal =>
				{
					if (radius is not { } r) return true;
					var position = actor.Position;
					var distance = portal.Position.DistanceSquared(ref position);
					return distance <= radius.Value;
				})
				.OrderBy(s =>
				{
					var position = actor.Position;
					return s.Position.DistanceSquared(ref position);
				})
				.ToImmutableArray();
		}

		public void Update(int tickCounter)
		{
			foreach (var player in Players.Values)
			{
				if (player?.InGameClient == null || player.World != this) continue;
				player.InGameClient.SendTick();
			}

			var actorsToUpdate = new HashSet<IUpdateable>();

			foreach (var player in Players.Values)
			{
				if (player == null || player.World != this) continue;
				foreach (var actor in player.GetActorsInRange().OfType<IUpdateable>())
					actorsToUpdate.Add(actor);
			}
			foreach (var minion in Actors.LiveValues().OfType<Minion>())
				actorsToUpdate.Add(minion);
			foreach (var actor in actorsToUpdate)
			{
				if (actor is WorldObject wo && wo.World != this) continue;
				actor.Update(tickCounter);
			}
			ExpireEffectsOutOfRange(tickCounter, actorsToUpdate);
			UpdateWalkers(tickCounter);

			BuffManager.Update();
			PowerManager.Update();

			if (tickCounter % 6 == 0 && _flippyTimers.Any())
			{
				UpdateFlippy(tickCounter);
			}
		}

		private readonly List<Locomotor> _walkers = new();

		internal void AddWalker(Locomotor walker)
		{
			if (!_walkers.Contains(walker)) _walkers.Add(walker);
		}

		// First thing in an update: everyone who walks is where the clock says.
		internal void CatchUpWalkers()
		{
			foreach (var walker in _walkers.ToArray())
				if (walker.Actor.World == this) walker.CatchUp();
		}

		private void UpdateWalkers(int tickCounter)
		{
			foreach (var walker in _walkers.ToArray())
			{
				if (walker.Actor.World != this) { walker.Halt(); continue; }
				try
				{
					walker.Update(tickCounter);
				}
				catch (Exception e)
				{
					Logger.WarnException(e, $"walk of {walker.Actor.SNO} failed: ");
					walker.Halt();
				}
			}
			_walkers.RemoveAll(walker => !walker.Moving || walker.Actor.World != this);
		}

		private readonly ConcurrentDictionary<uint, Actor> _effects = new();

		private void ExpireEffectsOutOfRange(int tickCounter, HashSet<IUpdateable> updated)
		{
			foreach (var effect in _effects.LiveValues())
			{
				var timeout = effect is Projectile projectile ? projectile.Timeout : ((EffectActor)effect).Timeout;
				if (timeout is not { TimedOut: true } || effect.World != this || updated.Contains((IUpdateable)effect)) continue;
				try
				{
					((IUpdateable)effect).Update(tickCounter);
				}
				catch (Exception e)
				{
					Logger.WarnException(e, $"effect {effect.SNO} failed to time out: ");
					effect.Destroy();
				}
			}
		}

		#endregion

		#region message broadcasting

		public void BroadcastOperation(Action<Player> action)
		{
			foreach (var player in Players.Values)
			{
				if (player == null) continue;
				try
				{
					action(player);
				}
				catch (Exception ex)
				{
					throw new Exception("Error while broadcasting to player " + player.Name, ex);
				}
			}
		}

		public void BroadcastOperation(Func<Player, bool> predicate, Action<Player> action)
		{
			foreach (var player in Players.Values.Where(predicate))
			{
				if (player == null) continue;
				try
				{
					action(player);
				}
				catch (Exception ex)
				{
					throw new Exception("Error while broadcasting to player " + player.Name, ex);
				}
			}
		}

		public void BroadcastIfRevealed(Func<Player, GameMessage> message, Actor actor)
		{
			BroadcastOperation(player => player.RevealedObjects.ContainsKey(actor.GlobalID), player =>
			{
				lock (Game.RevealSync)
					if (player.RevealedObjects.ContainsKey(actor.GlobalID))
						player.InGameClient.SendMessage(message(player));
			});
		}

		public void BroadcastGlobal(Func<Player, GameMessage> message)
		{
			BroadcastOperation(player => player.InGameClient.SendMessage(message(player)));
		}

		public void BroadcastInclusive(Func<Player, GameMessage> message, Actor actor, float? radius = null)
		{
			var players = actor.GetPlayersInRange(radius);
			foreach (var player in players)
			{
				player.InGameClient.SendMessage(message(player));
			}
		}

		public void BroadcastExclusive(Func<Player, GameMessage> message, Actor actor, bool global = false)
		{
			var players = actor.GetPlayersInRange();
			if (global) players = Players.Values.ToList();
			foreach (var player in players.Where(player => player != actor))
			{
				lock (Game.RevealSync)
					if (player.RevealedObjects.ContainsKey(actor.GlobalID))
						player.InGameClient.SendMessage(message(player));
			}
		}

		#endregion

		#region reveal logic

		public bool Reveal(Player player)
		{
			lock (Game.RevealSync)
			{
				if (player.RevealedObjects.ContainsKey(GlobalID))
					return false;

				int sceneGridSize = SNO.IsUsingZoltCustomGrid() ? 100 : 60;

				player.InGameClient.SendMessage(new RevealWorldMessage()
				{
					WorldID = GlobalID,
					WorldSNO = (int)ClientSNO,
					OriginX = 540,
					OriginY = -600,
					StitchSizeInFeetX = sceneGridSize,
					StitchSizeInFeetY = sceneGridSize,
					WorldSizeInFeetX = 5040,
					WorldSizeInFeetY = 5040,
					snoDungeonFinderSourceWorld = ClientSNO != SNO ? (int)SNO : -1
				});
				player.InGameClient.SendMessage(new WorldStatusMessage { WorldID = GlobalID, Field1 = false });
				player.InGameClient.SendMessage(new WorldSyncedDataMessage
				{
					WorldID = GlobalID,
					SyncedData = new WorldSyncedData
					{
						SnoWeatherOverride = -1,
						WeatherIntensityOverride = 0,
						WeatherIntensityOverrideEnd = 0
					}
				});

				player.RevealedObjects.TryAdd(GlobalID, GlobalID);

				return true;
			}
		}

		public bool Unreveal(Player player)
		{
			lock (Game.RevealSync)
			{
				if (!player.RevealedObjects.ContainsKey(GlobalID)) return false;

				foreach (var scene in Scenes.Values) scene.Unreveal(player);
				player.RevealedObjects.TryRemove(GlobalID, out _);

				player.InGameClient.SendMessage(new WorldStatusMessage { WorldID = GlobalID, Field1 = true });
				player.InGameClient.SendMessage(new PrefetchDataMessage(Opcodes.PrefetchWorldMessage) { SNO = (int)ClientSNO });

				return true;
			}
		}

		#endregion

		#region actor enter & leave functionality

		public void Enter(Actor actor)
		{
			AddActor(actor);
			actor.OnEnter(this);

			foreach (var player in actor.GetPlayersInRange())
			{
				actor.Reveal(player);
			}
		}

		public void Leave(Actor actor)
		{
			actor.OnLeave(this);

			foreach (var player in Players.Values)
			{
				actor.Unreveal(player);
			}

			if (HasActor(actor.GlobalID))
				RemoveActor(actor);

			if (!(actor is Player)) return;

			PowerSystem.Implementations.Diablo_ShadowClones.OnHeroLeft(this, (Player)actor);

			var revealedObjects = (actor as Player).RevealedObjects.Keys.ToList();
			foreach (var obj_id in revealedObjects)
			{
				var obj = GetActorByGlobalId(obj_id);
				try
				{
					if (obj != null)
						obj.Unreveal(actor as Player);
				}
				catch { }
			}
		}

		#endregion

		#region Show specific NPC iteration only
		public Actor ShowOnlyNumNPC(ActorSno SNO, int Num)
		{
			Actor Setted = null;
			// An escort is a copy of the NPC with the same SNO: it is nobody's variant and stays with its hero.
			foreach (var actor in GetActorsBySNO(SNO).Where(actor => actor is not Minion))
			{
				var isVisible = actor.NumberInWorld == Num;
				if (isVisible)
					Setted = actor;

				actor.Hidden = !isVisible;
				actor.SetVisible(isVisible);
				foreach (var plr in Players.Values)
                {
                    if (isVisible) actor.Reveal(plr); else actor.Unreveal(plr);
				}
            }
			return Setted;
		}

        #endregion

        #region monster spawning & item drops

        public Actor SpawnMonster(ActorSno monsterSno, Vector3D position)
        {
            if (monsterSno == ActorSno.__NONE)  return null;
            Logger.MethodTrace($"Spawning monster {monsterSno} at {position}");
            return SpawnMonster(ActorFactory.Create(this, monsterSno, new TagMap()), position);
        }

        public Actor SpawnMonster(Actor monster, Vector3D position)
        {
            if (monster == null) return null;

            monster.EnterWorld(position);
            if (monster.AnimationSet == null) return monster;
            var animationTag = new[] { AnimationSetKeys.Spawn, AnimationSetKeys.Spawn2 }.FirstOrDefault(x => monster.AnimationSet.TagMapAnimDefault.ContainsKey(x));

            if (animationTag != null)
            {
	            monster.World.BroadcastIfRevealed(plr => new PlayAnimationMessage
	            {
		            ActorID = monster.DynamicID(plr),
		            AnimReason = 5,
		            UnitAniimStartTime = 0,
		            tAnim = new PlayAnimationMessageSpec[]
		            {
			            new()
			            {
				            Duration = 150,
				            AnimationSNO = monster.AnimationSet.TagMapAnimDefault[animationTag],
				            PermutationIndex = 0,
				            Speed = 1
			            }
		            }

	            }, monster);
            }
            return monster;
        }

        private Queue<Queue<Action>> _flippyTimers = new();

		private const int FlippyDurationInTicks = 10;
		private const int FlippyMaxDistanceManhattan = 10;
		private const int FlippyDefaultFlippy = 0x6d82;

		public void SpawnItem(Actor source, Player player, int GBid)
		{
			var item = ItemGenerator.CookFromDefinition(player.World, ItemGenerator.GetItemDefinition(GBid));
			if (item == null) return;
			player.GroundItems[item.GlobalID] = item;
			DropItem(source, null, item);
		}

		[Obsolete("Isn't used anymore. Is it useful?")]
		public void PlayPieAnimation(Actor actor, Actor user, int powerSNO, Vector3D targetPosition)
		{

			BroadcastIfRevealed(plr => new ACDTranslateDetPathPieWedgeMessage
			{
				ann = (int)actor.DynamicID(plr),
				StartPos = user.Position,
				FirstTagetPos = user.Position,
				MoveFlags = 9,
				AnimTag = 1,
				PieData = new DPathPieData
				{
					Field0 = targetPosition,
					Field1 = 1,
					Field2 = 1,
					Field3 = 1
				},
				Field6 = 1f,

			}, actor);
		}
		public void PlayCircleAnimation(Actor actor, Actor User, int PowerSNO, Vector3D TargetPosition)
		{

			BroadcastIfRevealed(plr => new ACDTranslateDetPathSinMessage
			{
				ActorID = actor.DynamicID(plr),
				DPath = 6,
				// 0 - crashes client
				// 1 - random scuttle (charged bolt effect)
				// 2 - random movement, random movement pauses (toads hopping)
				// 3 - clockwise spiral
				// 4 - counter-clockwise spiral
				Seed = 1,
				Carry = 1,
				TargetPostition = TargetPosition,
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				StartPosition = User.Position,
				MoveFlags = 1,
				AnimTag = 1,
				PowerSNO = PowerSNO,
				Var0Int = 1,
				Var0Fl = 1f,
				SinData = new DPathSinData
				{
					annOwner = (int)actor.DynamicID(plr),
					SinIncAccel = 0f,
					LateralMaxDistance = 9f,
					LateralStartDistance = 1f,
					OOLateralDistanceToScale = 5f,
					SinIncPerTick = 1f,
					Speed = 0.5f
				},
				SpeedMulti = 0.1f,

			}, actor);
		}
		public void PlayZigAnimation(Actor actor, Actor User, int PowerSNO, Vector3D TargetPosition)
		{

			BroadcastIfRevealed(plr => new ACDTranslateFacingMessage
			{
				ActorId = actor.DynamicID(plr),
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				TurnImmediately = true
			}, actor);

			BroadcastIfRevealed(plr => new ACDTranslateDetPathSinMessage
			{
				ActorID = actor.DynamicID(plr),
				DPath = 5,
				Seed = 1,
				Carry = 1,
				TargetPostition = TargetPosition,
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				StartPosition = User.Position,
				MoveFlags = 1,
				AnimTag = 1,
				PowerSNO = PowerSNO,
				Var0Int = 1,
				Var0Fl = 1f,
				SinData = new DPathSinData
				{
					annOwner = (int)actor.DynamicID(plr),
					SinIncAccel = 0f,
					LateralMaxDistance = 9f,
					LateralStartDistance = 1f,
					OOLateralDistanceToScale = 5f,
					SinIncPerTick = 0.2f,
					Speed = 0.5f
				},
				SpeedMulti = 1f,

			}, actor);
		}
		public void PlayReverSpiralAnimation(Actor actor, Actor User, int PowerSNO, Vector3D TargetPosition)
		{

			BroadcastIfRevealed(plr => new ACDTranslateFacingMessage
			{
				ActorId = actor.DynamicID(plr),
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				TurnImmediately = true
			}, actor);

			BroadcastIfRevealed(plr => new ACDTranslateDetPathSinMessage
			{
				ActorID = actor.DynamicID(plr),
				DPath = 4,
				Seed = 1,
				Carry = 1,
				TargetPostition = TargetPosition,
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				StartPosition = User.Position,
				MoveFlags = 1,
				AnimTag = 1,
				PowerSNO = PowerSNO,
				Var0Int = 1,
				Var0Fl = 1f,
				SinData = new DPathSinData
				{
					annOwner = (int)actor.DynamicID(plr),
					SinIncAccel = 0.2f,
					LateralMaxDistance = 0.1f,
					LateralStartDistance = 0.1f,
					OOLateralDistanceToScale = 0.1f,
					SinIncPerTick = 1f,
					Speed = 1f
				},
				SpeedMulti = 1f,

			}, actor);
		}
		public void PlaySpiralAnimation(Actor actor, Actor User, int PowerSNO, Vector3D TargetPosition)
		{

			BroadcastIfRevealed(plr => new ACDTranslateFacingMessage
			{
				ActorId = actor.DynamicID(plr),
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				TurnImmediately = true
			}, actor);

			BroadcastIfRevealed(plr => new ACDTranslateDetPathSinMessage
			{
				ActorID = actor.DynamicID(plr),
				DPath = 3,
				Seed = 1,
				Carry = 1,
				TargetPostition = TargetPosition,
				Angle = MovementHelpers.GetFacingAngle(User.Position, TargetPosition),
				StartPosition = User.Position,
				MoveFlags = 1,
				AnimTag = 1,
				PowerSNO = PowerSNO,
				Var0Int = 1,
				Var0Fl = 1f,
				SinData = new DPathSinData
				{
					annOwner = (int)actor.DynamicID(plr),
					SinIncAccel = 0.2f,
					LateralMaxDistance = 0.1f,
					LateralStartDistance = 0.1f,
					OOLateralDistanceToScale = 0.1f,
					SinIncPerTick = 1f,
					Speed = 1f
				},
				SpeedMulti = 1f,

			}, actor);
		}
		public Item SpawnRandomEquip(Actor source, Player player, int forceQuality = -1, int forceLevel = -1,
			GameBalance.ItemTypeTable type = null, bool canBeUnidentified = true, ToonClass toonClass = ToonClass.Unknown)
		{
			Logger.MethodTrace($"quality {forceQuality}");
			if (player != null)
			{
				int level = (forceLevel > 0 ? forceLevel : source.Attributes[GameAttributes.Level]);
				if (toonClass == ToonClass.Unknown && type == null)
					toonClass = ItemGenerator.SmartLootClass(player);
				var ancientChance = Game.InGreaterRift(this)
					? Game.GreaterRiftRow.AncientChance
					: LootRules.WorldAncientChance(Game.Difficulty);
				var item = ItemGenerator.GenerateRandomEquip(player, level, forceQuality, forceQuality, type: type,
					ownerClass: toonClass, canBeUnidentified: canBeUnidentified,
					torment: Game.InGreaterRift(this) ? Game.GreaterRiftRow.AncientChance > 0 : Game.Difficulty >= 4,
					ancientChance: ancientChance);
				if (item == null) return null;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);
				return item;
			}

			return null;
		}
		public void SpawnRandomLegOrSetEquip(Actor source, Player player)
		{
			if (player != null)
			{
				var item = ItemGenerator.GenerateLegOrSetRandom(player);
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;

				DropItem(source, null, item);
			}
		}
		public void SpawnRandomCraftItem(Actor source, Player player)
		{
			if (player != null)
			{
				var item = ItemGenerator.GenerateRandomCraftItem(player, source.Attributes[GameAttributes.Level], true);
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);

				if (source.Attributes[GameAttributes.Level] >= Program.MAX_LEVEL)
				{
					item = ItemGenerator.GenerateRandomCraftItem(player, 35);
					if (item == null) return;
					player.GroundItems[item.GlobalID] = item;
					DropItem(source, null, item);

					item = ItemGenerator.GenerateRandomCraftItem(player, 55);
					if (item == null) return;
					player.GroundItems[item.GlobalID] = item;
					DropItem(source, null, item);
				}
			}
		}
		public void SpawnRandomUniqueGem(Actor source, Player player)
		{
			if (player != null)
			{
				var item = ItemGenerator.GenerateRandomUniqueGem(player);
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);
			}
		}
		public void SpawnRandomGem(Actor source, Player player)
		{
			if (player != null &&
				player.Attributes[GameAttributes.Level] >= 15)
			{
				var item = ItemGenerator.GenerateRandomGem(player, source.Attributes[GameAttributes.Level], source is Goblin);
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);
			}
		}
		public void SpawnRandomPotion(Actor source, Player player)
		{
			if (player != null && !player.Inventory.HaveEnough(StringHashHelper.HashItemName("HealthPotionBottomless"), 1))
			{
				var item = ItemGenerator.GenerateRandomPotion(player);
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);
			}
		}
		public void SpawnEssence(Actor source, Player player)
		{
			int essence = (source.Attributes[GameAttributes.Level] > 60 ? 2087837753 : -152489231);
			if (player != null)
			{
				var item = ItemGenerator.CookFromDefinition(player.World, ItemGenerator.GetItemDefinition(essence));
				if (item == null) return;
				player.GroundItems[item.GlobalID] = item;
				DropItem(source, null, item);
			}
		}
		public void SpawnGold(Actor source, Player player, int Min = -1)
		{
			int amount = (int)(LootManager.GetGoldAmount(player.Attributes[GameAttributes.Level]) * Game.GoldModifier);
			if (Min != -1)
				amount += Min;
			var item = ItemGenerator.CreateGold(player, amount);
			player.GroundItems[item.GlobalID] = item;
			DropItem(source, player, item);
		}
		public void SpawnBloodShards(Actor source, Player player, int forceAmount = 0)
		{
			int amount = LootManager.GetBloodShardsAmount(Game.Difficulty + 3);
			if (forceAmount == 0 && amount == 0) return;
			var item = ItemGenerator.CreateBloodShards(player, forceAmount > 0 ? forceAmount : amount);
			player.GroundItems[item.GlobalID] = item;
			DropItem(source, player, item);
		}
		public Actor GetActorBySNO(ActorSno sno, bool onlyVisible = false)
		{
			return Actors.LiveValues().FirstOrDefault(x => x.SNO == sno && x is not ConversationStandIn && (!onlyVisible || (onlyVisible && x.Visible && !x.Hidden)));
		}
		public List<Portal> GetPortalsByLevelArea(int la)
		{
			List<Portal> portals = new List<Portal>();
			foreach (var actor in Actors.LiveValues())
			{
				if (actor is Portal)
					if ((actor as Portal).Destination != null)
						if ((actor as Portal).Destination.DestLevelAreaSNO == la)
						{
							bool alreadyAdded = false;
							foreach (var pt in portals)
								if (pt.Position == actor.Position) alreadyAdded = true;
							if (!alreadyAdded)
								portals.Add(actor as Portal);
						}
			}
			return portals;
		}
		public List<Actor> GetActorsBySNO(params ActorSno[] sno)
        {
			return Actors.LiveValues().Where(x => x is not ConversationStandIn && sno.Contains(x.SNO)).ToList();
        }
		public bool HasActorsInGroup(string group)
		{
			var groupHash = StringHashHelper.HashItemName(group);
			foreach (var actor in Actors.LiveValues())
			{
				if (actor.Tags != null)
					if (actor.Tags.ContainsKey(MarkerKeys.Group1Hash))
						if (actor.Tags[MarkerKeys.Group1Hash] == groupHash) return true;
			}
			return false;
		}
		public List<Actor> GetActorsInGroup(string group)
		{
			List<Actor> matchingActors = new List<Actor>();
			var groupHash = StringHashHelper.HashItemName(group);
			foreach (var actor in Actors.LiveValues())
			{
				if (actor.Tags != null)
					if (actor.Tags.ContainsKey(MarkerKeys.Group1Hash))
						if (actor.Tags[MarkerKeys.Group1Hash] == groupHash) matchingActors.Add(actor);
			}
			return matchingActors;
		}
		public List<Actor> GetActorsInGroup(int hash)
		{
			List<Actor> matchingActors = new List<Actor>();
			foreach (var actor in Actors.LiveValues())
			{
				if (actor.Tags != null)
					if (actor.Tags.ContainsKey(MarkerKeys.Group1Hash))
						if (actor.Tags[MarkerKeys.Group1Hash] == hash) matchingActors.Add(actor);
			}
			return matchingActors;
		}
		// While an encounter or a scripted beat runs, these NPCs can't be talked to or traded with and show no icon.
		public void LockNpcs(string encounter, params ActorSno[] npcs)
		{
			if (EncounterLocks.BeginEncounter(encounter, npcs.Select(sno => (int)sno))) RefreshNpcs();
		}

		public void LockAllNpcs(string encounter) =>
			LockNpcs(encounter, Actors.LiveValues().OfType<InteractiveNPC>().Select(npc => npc.SNO).Distinct().ToArray());

		public void UnlockNpcs(string encounter)
		{
			if (EncounterLocks.EndEncounter(encounter)) RefreshNpcs();
		}

		private void RefreshNpcs()
		{
			foreach (var npc in Actors.LiveValues().OfType<InteractiveNPC>())
				npc.UpdateConversationList();
		}

		public void SpawnHealthGlobe(Actor source, Player player, Vector3D position)
		{
			var item = ItemGenerator.CreateHealthGlobe(player, RandomHelper.Next(10, 15));
			DropItem(source, player, item);
		}
		public void SpawnArcaneGlobe(Actor source, Player player, Vector3D position)
		{
			var item = ItemGenerator.CreateArcaneGlobe(player);
			DropItem(source, player, item);
		}
		public void SpawnPowerGlobe(Actor source, Player player, Vector3D position)
		{
			var item = ItemGenerator.CreatePowerGlobe(player);
			DropItem(source, player, item);
		}
		private void UpdateFlippy(int tickCounter)
		{
			if (_flippyTimers.Peek() == null)
				_flippyTimers.Dequeue();

			if (_flippyTimers.Peek().Count() == 2)
				_flippyTimers.Peek().Dequeue().Invoke();
			else
			{
				_flippyTimers.Dequeue().Dequeue().Invoke();
				if (_flippyTimers.Any())
					_flippyTimers.Peek().Dequeue().Invoke();
			}
		}
		public void DropItem(Player player, Item item)
		{
			DropItem(player, player, item);
		}
		public void DropItem(Actor source, Player player, Item item)
		{
			float x = (float)(RandomHelper.NextDouble() - 0.5) * FlippyMaxDistanceManhattan;
			float y = (float)(RandomHelper.NextDouble() - 0.5) * FlippyMaxDistanceManhattan;
			item.Position = source.Position + new Vector3D(x, y, 0);
			if (worldData.DynamicWorld)
				item.Position.Z = GetZForLocation(item.Position, source.Position.Z);
			item.Unstuck();

			int particleSNO = -1;
			int actorSNO = -1;

			if (item.SnoFlippyParticle != null)
			{
				particleSNO = item.SnoFlippyParticle.Id;
			}
			else
			{
				actorSNO = item.SnoFlippyActory == null ? -1 : item.SnoFlippyActory.Id;
				particleSNO = FlippyDefaultFlippy;
			}

			var queue = new Queue<Action>();
			queue.Enqueue(() => {
				BroadcastIfRevealed(plr => new FlippyMessage
				{
					ActorID = (int)source.DynamicID(plr),
					Destination = item.Position,
					SNOFlippyActor = actorSNO,
					SNOParticleEffect = particleSNO
				}, source);
			});
			var thrownBy = item.Owner;
			queue.Enqueue(() =>
			{
				if (item.Owner == thrownBy && item.World != null)
					item.Drop(null, item.Position);
			});

			_flippyTimers.Enqueue(queue);
		}

		#endregion

		#region collections managemnet

		public void AddScene(Scene scene)
		{
			if (scene.GlobalID == 0 || HasScene(scene.GlobalID))
				throw new Exception($"Scene has an invalid ID or was already present (ID = {scene.GlobalID})");

			Scenes.TryAdd(scene.GlobalID, scene);
			QuadTree.Insert(scene);
			_nav?.Forget(scene.Bounds);
		}

		public void RemoveScene(Scene scene)
		{
			if (scene.GlobalID == 0 || !HasScene(scene.GlobalID))
				throw new Exception($"Scene has an invalid ID or was not present (ID = {scene.GlobalID})");

			Scenes.TryRemove(scene.GlobalID, out _);
			QuadTree.Remove(scene);
			_nav?.Forget(scene.Bounds);
		}

		public Scene GetScene(uint dynamicID)
		{
			Scenes.TryGetValue(dynamicID, out var scene);
			return scene;
		}

        internal object GetActorByDynamicId(uint actor)
        {
            throw new NotImplementedException();
        }

        public bool HasScene(uint dynamicID)
		{
			return Scenes.ContainsKey(dynamicID);
		}

		private void AddActor(Actor actor)
		{
			if (actor.GlobalID == 0 || HasActor(actor.GlobalID))
			{
				Logger.Warn("Actor has an invalid ID or was already present (ID = {0})", actor.GlobalID);
				return;
			}

			Actors.TryAdd(actor.GlobalID, actor);
			QuadTree.Insert(actor);
			if (actor is EffectActor or Projectile)
				_effects.TryAdd(actor.GlobalID, actor);

			if (actor.ActorType == ActorType.Player)
				AddPlayer((Player)actor);
		}

		private void RemoveActor(Actor actor)
		{
			if (actor.GlobalID == 0 || !Actors.ContainsKey(actor.GlobalID))
				throw new Exception($"Actor has an invalid ID or was not present (ID = {actor.GlobalID})");

			Actors.TryRemove(actor.GlobalID, out _);
			_effects.TryRemove(actor.GlobalID, out _);
			QuadTree.Remove(actor);

			if (actor.ActorType == ActorType.Player)
				RemovePlayer((Player)actor);
		}

		public Actor GetActorByGlobalId(uint globalID)
		{
			Actors.TryGetValue(globalID, out var actor);
			return actor;
		}

		public uint GetGlobalId(Player plr, uint dynamicID)
		{
			try
			{
				return plr.RevealedObjects.Single(a => a.Value == dynamicID).Key;
			}
			catch
			{
				return dynamicID;
			}
		}

		public Actor GetActorByGlobalId(uint dynamicID, ActorType matchType)
		{
			var actor = GetActorByGlobalId(dynamicID);
			if (actor != null)
			{
				if (actor.ActorType == matchType)
					return actor;
				Logger.Warn("Attempted to get actor ID {0} as a {1}, whereas the actor is type {2}",
					dynamicID, Enum.GetName(typeof(ActorType), matchType), Enum.GetName(typeof(ActorType), actor.ActorType));
			}
			return null;
		}

		public bool HasActor(uint dynamicID)
		{
			return Actors.ContainsKey(dynamicID);
		}

		public bool HasActor(uint dynamicID, ActorType matchType)
		{
			var actor = GetActorByGlobalId(dynamicID, matchType);
			return actor != null;
		}

		public T GetActorInstance<T>() where T : Actor
		{
			return Actors.LiveValues().OfType<T>().FirstOrDefault();
		}

		private bool AddPlayer(Player player)
		{
			if (player == null)
				throw new Exception($"Player in world {SNO} is null and cannot be removed.");

			if (player.GlobalID == 0 || HasPlayer(player.GlobalID))
				throw new Exception($"Player has an invalid ID or was already present (ID = {player.GlobalID})");

			return Players.TryAdd(player.GlobalID, player);
		}

		private bool RemovePlayer(Player player)
		{
			if (player == null)
				throw new Exception($"Player in world {SNO} is null and cannot be removed.");

			if (player.GlobalID == 0 || !Players.ContainsKey(player.GlobalID))
				throw new Exception($"Player has an invalid ID or was not present (ID = {player.GlobalID})");

			return Players.TryRemove(player.GlobalID, out _);
		}

		public bool TryGetPlayer(Func<Player, bool> predicate, out Player player)
		{
			player = Players.Values.FirstOrDefault(predicate);
			return player != null;
		}

		public bool HasPlayer(uint dynamicID) => Players.ContainsKey(dynamicID);

		public Item GetItem(uint dynamicID) => (Item)GetActorByGlobalId(dynamicID, ActorType.Item);

		public bool HasMonster(uint dynamicID) => HasActor(dynamicID, ActorType.Monster);

		public bool HasItem(uint dynamicID) => HasActor(dynamicID, ActorType.Item);

		#endregion

		#region misc-queries

		public StartingPoint GetStartingPointById(int id)
		{
			var points = Actors.LiveValues().OfType<StartingPoint>().Where(sp => sp.TargetId == id).ToList();
			if (points.Count < 2 || worldData?.DRLGParams == null) return points.FirstOrDefault();
			var arrivalTiles = worldData.DRLGParams.SelectMany(d => d.Tiles)
				.Where(t => t.TileType is (int)TileTypes.Entrance or (int)TileTypes.Exit).Select(t => t.SNOScene).ToHashSet();
			return points.FirstOrDefault(sp => QuadTree.Query<Scene>(sp.Bounds).Any(sc => arrivalTiles.Contains(sc.SceneSNO.Id))) ?? points[0];
		}

		public Actor FindActorAt(ActorSno actorSno, Vector3D position, float radius = 3.0f)
		{
			var proximityCircle = new Circle(position.X, position.Y, radius);
			var actors = QuadTree.Query<Actor>(proximityCircle);
			foreach (var actor in actors)
				if (actor.Attributes[GameAttributes.Disabled] == false && actor.Attributes[GameAttributes.Gizmo_Has_Been_Operated] == false && actor.SNO == actorSno) return actor;
			return null;
		}

		public Waypoint[] GetAllWaypoints() => Actors.LiveValues().OfType<Waypoint>().ToArray();

		public Waypoint[] GetAllWaypointsInWorld(WorldSno worldSno) => Actors.LiveValues().OfType<Waypoint>().Where(waypoint => waypoint.World.SNO == worldSno).ToArray();

		public Waypoint[] GetAllWaypointsInWorld(World world) => Actors.LiveValues().OfType<Waypoint>().Where(waypoint => waypoint.World == world).ToArray();

		#endregion

		#region destroy, ctor, finalizer

		public override void Destroy()
		{
			Logger.Trace($"$[red]$Destroying$[/]$ World #{GlobalID} $[underline red]${SNO}$[/]$");

			worldData = null;
			Game = null;
		}

		#endregion

		internal Scene NavSceneAt(Vector3D location)
		{
			Scene found = null;
			foreach (var s in Scenes.LiveValues())
			{
				if (!s.Bounds.Contains(location.X, location.Y)) continue;
				var scene = s.Parent ?? s;
				foreach (var subScene in s.Subscenes.Where(subScene => subScene.Bounds.Contains(location.X, location.Y)))
					scene = subScene;
				if (scene.HasWalkableNavMesh) return scene;
				found ??= scene;
			}
			return found;
		}

		private DiIiS_NA.Core.MPQ.FileFormats.Scene.NavMeshSquare? NavSquareAt(Vector3D location, out Scene scene)
		{
			scene = NavSceneAt(location);
			if (scene == null) return null;
			int x = (int)((location.X - scene.Bounds.Left) / 2.5f);
			int y = (int)((location.Y - scene.Bounds.Top) / 2.5f);
			int total = (y * scene.NavMesh.SquaresCountX) + x;
			if (total < 0 || total >= scene.NavMesh.Squares.Count)
			{
				Logger.Error("Navmesh overflow!");
				return null;
			}
			return scene.NavMesh.Squares[total];
		}

		private NavGrid _nav;

		public NavGrid Nav => _nav ??= new NavGrid(this);

		// NavSquareAt over a few scenes found beforehand: filling the path grid asks this for thousands of cells at once.
		internal bool WalkableIn(IReadOnlyList<Scene> near, float x, float y, out float z)
		{
			z = 0f;
			Scene found = null;
			foreach (var s in near)
			{
				if (!s.Bounds.Contains(x, y)) continue;
				var scene = s.Parent ?? s;
				foreach (var subScene in s.Subscenes)
					if (subScene.Bounds.Contains(x, y)) scene = subScene;
				if (scene.HasWalkableNavMesh) { found = scene; break; }
				found ??= scene;
			}
			if (found?.NavMesh?.Squares == null) return false;
			var cx = (int)((x - found.Bounds.Left) / 2.5f);
			var cy = (int)((y - found.Bounds.Top) / 2.5f);
			var index = cy * found.NavMesh.SquaresCountX + cx;
			if (cx < 0 || cy < 0 || cx >= found.NavMesh.SquaresCountX || index >= found.NavMesh.Squares.Count) return false;
			var square = found.NavMesh.Squares[index];
			z = square.Z + found.Position.Z;
			return (square.Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) != 0 &&
				(square.Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoNavMeshIntersected) == 0;
		}

		public bool CheckLocationForFlag(Vector3D location, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags flags)
		{
			var square = NavSquareAt(location, out _);
			return square is { } s && (s.Flags & flags) == flags;
		}

		/// <summary>
		/// The level area the client names at this spot, or -1. A scene can hold up to four; two bits of the nav cell say which.
		/// </summary>
		public int LevelAreaAt(Vector3D location)
		{
			var square = NavSquareAt(location, out var scene);
			if (scene?.Specification?.SNOLevelAreas is not { } areas) return -1;
			var flags = square?.Flags ?? 0;
			var index = (flags.HasFlag(DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.LevelAreaBit0) ? 1 : 0) +
				(flags.HasFlag(DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.LevelAreaBit1) ? 2 : 0);
			return areas[index] != -1 ? areas[index] : areas[0];
		}

		/// <summary>Whether a projectile can fly over this spot.</summary>
		public bool LetsProjectilesPass(Vector3D location) =>
			CheckLocationForFlag(location, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) ||
			CheckLocationForFlag(location, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowProjectile);

		// Sampled as finely as a projectile checks its own way, or a shooter that just came round a corner fires into it.
		public bool HasClearShot(Vector3D from, Vector3D to)
		{
			const float step = 1f;
			float dx = to.X - from.X, dy = to.Y - from.Y;
			var distance = (float)Math.Sqrt(dx * dx + dy * dy);
			for (var d = step; d < distance - step; d += step)
				if (!LetsProjectilesPass(new Vector3D(from.X + dx * d / distance, from.Y + dy * d / distance, from.Z)))
					return false;
			return true;
		}

		public float GetZForLocation(Vector3D location, float defaultZ)
		{
			var square = NavSquareAt(location, out var scene);
			if (square is not { } s || (s.Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) == 0)
				return defaultZ;
			return s.Z + scene.Position.Z;
		}

		public Vector3D NearestWalkable(float x, float y, float minRadius, float maxRadius)
		{
			for (var r = minRadius; r <= maxRadius; r += 2.5f)
			{
				var steps = r == 0f ? 1 : (int)(r * 2.5f);
				for (var i = 0; i < steps; i++)
				{
					var a = i * 2 * Math.PI / steps;
					var at = new Vector3D(x + r * (float)Math.Cos(a), y + r * (float)Math.Sin(a), 0);
					var z = GetZForLocation(at, float.NaN);
					if (!float.IsNaN(z)) return new Vector3D(at.X, at.Y, z);
				}
			}
			return null;
		}

		[Obsolete("Isn't used anymore")]
		public bool CheckRayPath(Vector3D start, Vector3D destination)
		{
			var proximity = new RectangleF(start.X - 1f, start.Y - 1f, 2f, 2f);
			var scenes = QuadTree.Query<Scene>(proximity);
			if (scenes.Count == 0) return false;

			if (scenes.Count == 2)
			{
				if (scenes[1].ParentChunkID != 0xFFFFFFFF)
				{
				}
			}

			return true;
		}

		public override string ToString()
		{
			return $"[World] SNOId: {WorldSNO.Id} GlobalId: {GlobalID} Name: {WorldSNO.Name}";
		}

		public ImmutableArray<Door> GetAllDoors() =>
			Actors.Select(a => a.Value).Where(a => a is Door).Cast<Door>().ToImmutableArray();
		public ImmutableArray<Door> GetAllDoors(ActorSno sno) =>
			Actors.Select(a => a.Value).Where(a => a is Door && a.SNO == sno).Cast<Door>().ToImmutableArray();
		public ImmutableArray<Door> OpenAllDoors()
		{
			List<Door> openedDoors = new();
			var doors = GetAllDoors();

			foreach (var door in doors)
			{
				openedDoors.Add(door);
				door.Open();
			}

			return openedDoors.ToImmutableArray();
		}
	}
}
