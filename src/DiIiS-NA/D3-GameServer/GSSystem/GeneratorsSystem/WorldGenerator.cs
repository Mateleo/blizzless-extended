using System;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Collision;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using Affix = DiIiS_NA.GameServer.GSSystem.ItemsSystem.Affix;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.WorldSceneBase.Entities;
using DiIiS_NA.GameServer.Core.Types.Scene;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	public class DRLGEmuScene
	{
		public int SnoID;
		public Asset Asset;
		public int Weather;
		public int Music;
		public int LevelArea;

		public DRLGEmuScene(int _SnoID, int _Weather, int _Music, int _LevelArea)
		{
			SnoID = _SnoID;
			Weather = _Weather;
			Music = _Music;
			LevelArea = _LevelArea;
		}
	}

	public class WorldGenerator
	{
		static readonly Logger Logger = LogManager.CreateLogger();
		private static readonly ActorSno[] d1ModeHiddenActors = new ActorSno[]
		{
			ActorSno._x1_mysticintro_npc,
			ActorSno._tristramfemale,
			ActorSno._a1_uniquevendor_armorer,
			ActorSno._x1_lore_mysticnotes,
			ActorSno._templarnpc_imprisoned,
			ActorSno._adventurer_d_templarintrounique,
			ActorSno._x1_catacombs_jeweler,
			ActorSno._waypoint,
		};

		public Game Game { get; set; }

		public WorldGenerator(Game game)
		{
			Game = game;
			_ = MonsterAffixGenerator.AllRandomAffixes;
		}

		private static readonly ConcurrentDictionary<int, List<DRLG_Container>> _drlgContainersCache = new();
		private static readonly ConcurrentDictionary<ulong, List<DRLG_Tile>> _drlgTilesCache = new();

		private static List<DRLG_Container> GetDrlgContainers(int worldSno) =>
			_drlgContainersCache.GetOrAdd(worldSno, sno =>
			{
				using var session = DiIiS_NA.Core.Storage.WorldSceneBase.Provider.SessionFactory.OpenStatelessSession();
				return session.Query<DRLG_Container>().Where(dbt => dbt.WorldSNO == sno).ToList();
			});

		private static List<DRLG_Tile> GetDrlgTiles(ulong containerId) =>
			_drlgTilesCache.GetOrAdd(containerId, id =>
			{
				using var session = DiIiS_NA.Core.Storage.WorldSceneBase.Provider.SessionFactory.OpenStatelessSession();
				return session.Query<DRLG_Tile>().Where(dbt => dbt.Head_Container == (int)id).ToList();
			});

		private readonly object _lazyLock = new();
		private readonly List<int> LoadedLevelAreas = new();

		private readonly Queue<(World World, int LevelArea, Scene Scene)> _pendingLayouts = new();

		private const float ImmediateLayoutRange = 60f;

		// Retail places a set number of elite packs per campaign level area, however large (#222). Where the data has no
		// count, at most three: the most seen in any area of a full Act I video, estimated as one per eight scenes.
		private readonly Dictionary<Scene, Queue<MonsterType>> _eliteScenes = new();
		private readonly HashSet<Scene> _plannedScenes = new();

		private void PlanElitePacks(int levelArea, List<Scene> scenes)
		{
			// Adventure Mode and rifts keep the chance per pack: their progress counts on elites.
			if (Game.CurrentAct == 3000) return;
			var spawnable = scenes.Where(s => !s.SceneData.NoSpawn).OrderBy(_ => FastRandom.Instance.Next()).ToList();
			var packs = SpawnGenerator.ElitePacks(levelArea) is { } retail
				? Enumerable.Repeat(MonsterType.Champion, retail.Champions).Concat(Enumerable.Repeat(MonsterType.Elite, retail.Rares))
				: Enumerable.Range(0, Math.Min(3, (spawnable.Count + 4) / 8))
					.Select(_ => FastRandom.Instance.NextDouble() < 0.5 ? MonsterType.Champion : MonsterType.Elite);
			// A scene's first area is the one it stands in; the others only border it.
			var home = spawnable.Where(s => s.Specification.SNOLevelAreas[0] == levelArea).ToList();
			if (home.Count == 0) home = spawnable;
			// No monster is placed by a waypoint (LoadActor): a scene that holds one takes a pack last.
			home = home.OrderBy(s => s.World.QuadTree.Query<Waypoint>(s.Bounds).Count > 0).ToList();
			lock (_lazyLock)
			{
				_plannedScenes.UnionWith(spawnable);
				// One pack a scene, unless the area has fewer scenes than packs.
				var next = 0;
				foreach (var pack in packs)
				{
					if (home.Count == 0) break;
					var scene = home[next++ % home.Count];
					if (!_eliteScenes.TryGetValue(scene, out var due)) _eliteScenes[scene] = due = new();
					due.Enqueue(pack);
				}
			}
		}

		public void CheckLevelArea(World world, int levelAreaSNO, Vector3D near = null)
		{
			if (SpawnGenerator.Spawns.ContainsKey(levelAreaSNO) && SpawnGenerator.Spawns[levelAreaSNO].LazyLoad)
			{
				List<Scene> scenes;
				lock (_lazyLock)
				{
					if (LoadedLevelAreas.Contains(levelAreaSNO)) return;
					LoadedLevelAreas.Add(levelAreaSNO);
					_lazyLevelAreas.TryGetValue(levelAreaSNO, out scenes);
				}
				if (scenes != null)
					foreach (var scene in near == null ? scenes : scenes.OrderBy(s => DistanceTo(s, near)).ToList())
					{
						if (near == null || DistanceTo(scene, near) <= ImmediateLayoutRange)
							LoadMonstersLayout(world, levelAreaSNO, scene);
						else
							lock (_lazyLock)
								_pendingLayouts.Enqueue((world, levelAreaSNO, scene));
					}
			}
		}

		public void PopulatePendingLayouts(TimeSpan budget)
		{
			var start = System.Diagnostics.Stopwatch.GetTimestamp();
			while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < budget)
			{
				(World World, int LevelArea, Scene Scene) next;
				lock (_lazyLock)
					if (!_pendingLayouts.TryDequeue(out next))
						return;
				if (next.World.Game.GetWorldIfLoaded(next.World.SNO) != next.World)
					continue;
				LoadMonstersLayout(next.World, next.LevelArea, next.Scene);
			}
		}

		private static float DistanceTo(Scene scene, Vector3D point)
		{
			var bounds = scene.Bounds;
			var dx = Math.Max(Math.Max(bounds.Left - point.X, 0f), point.X - bounds.Right);
			var dy = Math.Max(Math.Max(bounds.Top - point.Y, 0f), point.Y - bounds.Bottom);
			return MathF.Sqrt(dx * dx + dy * dy);
		}

		public World Generate(WorldSno worldSNO)
		{
			if (!MPQStorage.Data.Assets[SNOGroup.Worlds].ContainsKey((int)worldSNO))
			{
				Logger.Error("Can't find a valid world definition for sno: {0}", worldSNO);
				return null;
			}

			var worldAsset = MPQStorage.Data.Assets[SNOGroup.Worlds][(int)worldSNO];
			Dictionary<int, List<Scene>> levelAreas = new Dictionary<int, List<Scene>>();
			World world = new World(Game, worldSNO, registerInGame: false);
			bool DRLGEmuActive = false;
			world.worldData = (DiIiS_NA.Core.MPQ.FileFormats.World)worldAsset.Data;
			if (worldSNO == WorldSno.a2dun_swr_swr_to_oasis_level01)
				world.worldData.DynamicWorld = true;
			SyntheticTilesets.Layout synthetic = null;
			if (SyntheticTilesets.IsTileset(worldSNO))
				world.worldData.DynamicWorld = true;
			if (WestmarchHouses.Of(worldSNO) != null)
				world.worldData.DynamicWorld = false;
			// Adventure Mode's Gardens of Hope tiers (#161) and the Set Dungeons (#185) have no layout data: built from
			// their scenes' grid.
			var fixedPlan = GardensOfHopeTiers.Scenes(worldSNO) ?? SetDungeonLayouts.Scenes(worldSNO);
			if (fixedPlan != null)
				world.worldData.SceneParams = fixedPlan;

			if (world.worldData.DynamicWorld && !worldSNO.IsNotDynamicWorld() && fixedPlan == null)
			{
				if (!GameServerConfig.Instance.DRLGemu)
					Logger.Warn("DRLG-Emu is Disabled.");
				string DRLGVersion = "1.8";
				var WorldContainer = GetDrlgContainers((int)worldSNO);
				if (WorldContainer.Count > 0 && worldSNO != WorldSno.a1trdun_level05_templar && GameServerConfig.Instance.DRLGemu)
				{
					DRLGEmuActive = true;
					Logger.Warn("World - {0} [{1}] is dynamic! Found container, DRLG-Emu v{2} Activated!", worldAsset.Name, worldAsset.SNOId, DRLGVersion);
				}
				else if (WorldContainer.Count == 0 && world.worldData.DRLGParams is not { Count: > 0 } &&
				         (synthetic = SyntheticTilesets.Build(worldSNO, worldAsset.Name)) != null)
				{
					DRLGEmuActive = true;
					world.PrevLocation = SyntheticTilesets.WayBack(Game, worldSNO) ?? new MessageSystem.Message.Fields.ResolvedPortalDestination
					{
						WorldSNO = (int)WorldSno.__NONE,
						DestLevelAreaSNO = -1,
						StartingPointActorTag = -1
					};
					Logger.Info("World {0}: built from its tileset's scenes; way back {1}/{2}/{3}.", worldSNO,
						(WorldSno)world.PrevLocation.WorldSNO, world.PrevLocation.DestLevelAreaSNO, world.PrevLocation.StartingPointActorTag);
				}
				else if (!GenerateRandomDungeon(worldSNO, world.worldData))
				{
					Logger.Error("DRLG-Emu v{2} - World - {0} [{1}] is dynamic! DRLG Engine can't find container! Template system is not configured for this world.", worldAsset.Name, worldAsset.SNOId, DRLGVersion);
					return null;
				}
				else
				{
					Logger.Debug("DRLG-Emu v{2} - World - {0} [{1}] is dynamic! DRLG Engine can't find container! Template system is started.", worldAsset.Name, worldAsset.SNOId, DRLGVersion);
					if (world.worldData.DRLGParams is { Count: > 0 })
					{
						world.NextLocation = new MessageSystem.Message.Fields.ResolvedPortalDestination
						{
							WorldSNO = world.worldData.DRLGParams[0].NextWorld,
							DestLevelAreaSNO = world.worldData.DRLGParams[0].NextLevelArea,
							StartingPointActorTag = world.worldData.DRLGParams[0].NextStartingPoint
						};
						world.PrevLocation = new MessageSystem.Message.Fields.ResolvedPortalDestination
						{
							WorldSNO = world.worldData.DRLGParams[0].PrevWorld,
							DestLevelAreaSNO = world.worldData.DRLGParams[0].PrevLevelArea,
							StartingPointActorTag = world.worldData.DRLGParams[0].PrevStartingPoint
						};
					}
					else if (world.worldData.DRLGParams == null)
					{
						Logger.Warn("DRLG-Emu v{2} - World - {0} [{1}] is dynamic! DRLG Engine can't find container! Template system is not configured for this world.", worldAsset.Name, worldAsset.SNOId, DRLGVersion);
						return null;
					}
				}

			}
			else
			{
				world.PrevLocation = new MessageSystem.Message.Fields.ResolvedPortalDestination
				{
					WorldSNO = (int)WorldSno.__NONE,
					DestLevelAreaSNO = -1,
					StartingPointActorTag = -1
				};
			}

			if (DRLGEmuActive && synthetic != null)
			{
				var built = false;
				for (var attempt = 0; attempt < 50 && !built; attempt++)
				{
					try
					{
						DRLGGenerateProcess(world, synthetic.Containers, synthetic.Containers[4], synthetic.Range);
						built = world.worldData.SceneParams.SceneChunks.Count > 0;
					}
					catch (Exception e)
					{
						Logger.Debug("Synthetic layout for {0}, attempt {1}: {2}", worldSNO, attempt, e.Message);
					}
				}
				if (!built)
				{
					Logger.Error("World {0}: no layout from its tileset's scenes after 50 attempts.", worldSNO);
					return null;
				}
			}
			else if (DRLGEmuActive)
			{
				List<List<DRLGEmuScene>> containers = new List<List<DRLGEmuScene>> { };
				List<DRLGEmuScene> enterChunks = new List<DRLGEmuScene> { };
				List<DRLGEmuScene> exitChunks = new List<DRLGEmuScene> { };
				List<DRLGEmuScene> wayChunks = new List<DRLGEmuScene> { };
				List<DRLGEmuScene> endChunks = new List<DRLGEmuScene> { };
				List<DRLGEmuScene> fillerChunks = new List<DRLGEmuScene> { };

				var WorldContainer = GetDrlgContainers((int)world.SNO).First();
				var tiles = GetDrlgTiles(WorldContainer.Id);

			REP:
				tiles = GetDrlgTiles(WorldContainer.Id);
				foreach (var Tile in tiles)
				{
					switch (Tile.Type)
					{
						case 0:
							enterChunks.Add(new DRLGEmuScene(Tile.SNOHandle_Id, Tile.SNOWeather, Tile.SNOMusic, Tile.SNOLevelArea));
							break;
						case 1:
							exitChunks.Add(new DRLGEmuScene(Tile.SNOHandle_Id, Tile.SNOWeather, Tile.SNOMusic, Tile.SNOLevelArea));
							break;
						case 2:
							wayChunks.Add(new DRLGEmuScene(Tile.SNOHandle_Id, Tile.SNOWeather, Tile.SNOMusic, Tile.SNOLevelArea));
							break;
						case 3:
							endChunks.Add(new DRLGEmuScene(Tile.SNOHandle_Id, Tile.SNOWeather, Tile.SNOMusic, Tile.SNOLevelArea));
							break;
						case 4:
							fillerChunks.Add(new DRLGEmuScene(Tile.SNOHandle_Id, Tile.SNOWeather, Tile.SNOMusic, Tile.SNOLevelArea));
							break;
					}
				}
				containers.Add(enterChunks);
				containers.Add(exitChunks);
				containers.Add(wayChunks);
				containers.Add(endChunks);
				containers.Add(fillerChunks);

				if (world.SNO.IsGenerated())
					while (true)
					{

						DRLGGenerateProcess(world, containers, fillerChunks, WorldContainer.RangeofScenes);
						if (world.worldData.SceneParams.ChunkCount > 15)
							break;

					}
				else
				{
					try
					{
						DRLGGenerateProcess(world, containers, fillerChunks, WorldContainer.RangeofScenes);
					}
					catch
					{
						Logger.Info("DRLG generator found an error in the calculation, repeat.");
						goto REP;
					}
				}
				Logger.Info("DRLG work - Completed");
			}

			var clusters = new Dictionary<int, SceneCluster>();
			if (world.worldData.SceneClusterSet != null)
			{
				foreach (var cluster in world.worldData.SceneClusterSet.SceneClusters)
					clusters[cluster.ClusterId] = cluster;
			}

			float minX = 0.0f;
			float minY = 0.0f;

			if (world.worldData.SceneParams?.SceneChunks is not { Count: > 0 } && SyntheticTilesets.Covers(worldSNO) &&
			    SyntheticTilesets.NamedScene(worldSNO, worldAsset.Name) is { } named)
			{
				var area = SyntheticTilesets.LevelAreaFor(Game, worldSNO, worldAsset.Name);
				world.worldData.CreateNewSceneParams();
				world.worldData.SceneParams.SceneChunks.Add(new SceneChunk
				{
					SNOHandle = new SNOHandle(SNOGroup.Scene, named),
					PRTransform = new PRTransform(new Quaternion(new Vector3D(0f, 0f, 0f), 1), new Vector3D(0, 0, 0)),
					SceneSpecification = new SceneSpecification(
						0, new Vector2D(0, 0), new int[4] { area, -1, -1, -1 },
						-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, new SceneCachedValues(-1, -1, -1,
							new AABB(new Vector3D(-1, -1, -1), new Vector3D(-1, -1, -1)), new AABB(new Vector3D(-1, -1, -1), new Vector3D(-1, -1, -1)),
							new int[4] { 0, 0, 0, 0 }, 0))
				});
				world.worldData.SceneParams.ChunkCount = 1;
				world.PrevLocation = SyntheticTilesets.WayBack(Game, worldSNO) ?? world.PrevLocation;
				Logger.Info("World {0}: built from scene {1}, level area {2}.", worldSNO, named, area);
			}
			if (world.worldData.SceneParams?.SceneChunks is not { Count: > 0 })
			{
				Logger.Error("World {0} has no scene to build it from.", worldSNO);
				return null;
			}
			minX = world.worldData.SceneParams.SceneChunks.Min(x => x.PRTransform.Vector3D.X);
			minY = world.worldData.SceneParams.SceneChunks.Min(x => x.PRTransform.Vector3D.Y);

			var clusterCount = new Dictionary<int, int>();

			foreach (var sceneChunk in world.worldData.SceneParams.SceneChunks)
			{
				var cID = sceneChunk.SceneSpecification.ClusterID;
				if (cID != -1 && clusters.ContainsKey(cID))
				{
					if (!clusterCount.ContainsKey(cID))
						clusterCount[cID] = 0;
					clusterCount[cID]++;
				}
			}

			var clusterSelected = new Dictionary<int, List<SubSceneEntry>>();
			foreach (var cID in clusterCount.Keys)
			{
				var selected = new List<SubSceneEntry>();
				clusterSelected[cID] = selected;
				var count = clusterCount[cID];
				foreach (var group in clusters[cID].SubSceneGroups)
				{
					for (int i = 0; i < group.I0 && count > 0; i++, count--)
					{
						var subSceneEntry = RandomHelper.RandomItem(group.Entries, entry => entry.Probability);
						selected.Add(subSceneEntry);
					}

					if (count == 0)
						break;
				}

				while (count > 0)
				{
					if (clusters[cID].SubSceneGroups.Count > 0)
					{
						var subSceneEntry = RandomHelper.RandomItem(clusters[cID].SubSceneGroups.First().Entries, entry => entry.Probability);
						selected.Add(subSceneEntry);
					}
					count--;
				}
			}

			if (!(world.IsPvP && World.PvPMapLoaded))
				foreach (var sceneChunk in world.worldData.SceneParams.SceneChunks)
				{
					var position = sceneChunk.PRTransform.Vector3D - new Vector3D(minX, minY, 0);
					var scene = new Scene(world, position, sceneChunk.SNOHandle.Id, null)
					{
						MiniMapVisibility = (world.Game.PvP || world.IsPvP),
						RotationW = sceneChunk.PRTransform.Quaternion.W,
						RotationAxis = sceneChunk.PRTransform.Quaternion.Vector3D,
						SceneGroupSNO = -1,
						Specification = sceneChunk.SceneSpecification,
						TileType = sceneChunk.SceneSpecification.OnPathBits
					};

					if (sceneChunk.SceneSpecification.ClusterID != -1)
					{
						if (!clusters.ContainsKey(sceneChunk.SceneSpecification.ClusterID))
						{
							Logger.Trace("Referenced clusterID {0} not found for chunk {1} in world {2}", sceneChunk.SceneSpecification.ClusterID, sceneChunk.SNOHandle.Id, worldSNO);
						}
						else
						{
							var entries = clusterSelected[sceneChunk.SceneSpecification.ClusterID];
							if (entries.TryPickRandom(out var subSceneEntry))
							{
								entries.Remove(subSceneEntry);
							}
							else
								Logger.Error("No SubScenes defined for cluster {0} in world {1}", sceneChunk.SceneSpecification.ClusterID, world.GlobalID);

							Vector3D pos = FindSubScenePosition(sceneChunk);

							if (pos == null)
							{
								Logger.Error("No scene position marker for SubScenes of Scene {0} found", sceneChunk.SNOHandle.Id);
							}
							else
							{
								if (subSceneEntry != null)
								{
									if (MPQStorage.Data.Assets[SNOGroup.Scene].ContainsKey(subSceneEntry.SNOScene))
									{
										var subScenePosition = scene.Position + pos;
										var subscene = new Scene(world, subScenePosition, subSceneEntry.SNOScene, scene)
										{
											MiniMapVisibility = false,
											RotationW = sceneChunk.PRTransform.Quaternion.W,
											RotationAxis = sceneChunk.PRTransform.Quaternion.Vector3D,
											Specification = sceneChunk.SceneSpecification
										};
										scene.Subscenes.Add(subscene);
										subscene.LoadMarkers();
									}
									else
									{
										Logger.Error("Scene not found in mpq storage: {0}", subSceneEntry.SNOScene);
									}
								}
							}
						}
					}
					scene.LoadMarkers();

					foreach (var levelArea in scene.Specification.SNOLevelAreas)
					{
						if (levelArea != -1)
						{
							if (!levelAreas.ContainsKey(levelArea))
								levelAreas.Add(levelArea, new List<Scene>());

							levelAreas[levelArea].Add(scene);
						}
					}
				}

			if (world.IsPvP)
				World.PvPMapLoaded = true;

			if (worldSNO == WorldSno.a1trdun_level05_templar)
				world.SpawnMonster(ActorSno._waypoint, new Vector3D { X = 700.67f, Y = 580.128f, Z = 0.1f });

			try
			{
				if (!world.IsPvP && GameSystem.SetDungeons.ByWorld(worldSNO) == null)
				{
					var actorsBefore = world.Actors.Count;
					LoadLevelAreas(levelAreas, world);
					GameSystem.SetDungeons.PlaceMissingTotems(world);
					Logger.Debug("Finished loading {0} level area entries for {1}; {2} actors added",
						levelAreas.Count, worldSNO, world.Actors.Count - actorsBefore);
				}
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "loadLevelAreas exception: ");
			}

			#region patches
			switch (worldSNO)
			{
				case WorldSno.x1_pand_ext_2_battlefields:
					QuestSystem.SiegeRunes.Guard(world);
					break;
				case WorldSno.x1_westm_zone_03:
					RandomSpawnInWorldWithLevelArea(world, ActorSno._x1_deathmaiden_unique_fire_a);
					RandomSpawnInWorldWithLevelArea(world, ActorSno._x1_deathmaiden_unique_fire_a);
					RandomSpawnInWorldWithLevelArea(world, ActorSno._x1_deathmaiden_unique_fire_a);
					break;
				case WorldSno.trdun_leoric_level03:
					Vector3D sceneOfPos = world.GetSceneBySnoId(78824).Position;
					world.SpawnMonster(ActorSno._waypoint, new Vector3D(sceneOfPos.X + 149.0907f, sceneOfPos.Y + 106.7075f, sceneOfPos.Z));
					break;
				case WorldSno.x1_westm_graveyard_deathorb:
					FilterWaypoints(world);
					break;
				case WorldSno.x1_lr_tileset_hexmaze:
					foreach (var actor in world.GetActorsBySNO(
						ActorSno._x1_pand_hexmaze_en_lore_sister1_chest,
						ActorSno._x1_pand_hexmaze_en_lore_sister2_chest,
						ActorSno._x1_pand_hexmaze_en_lore_sister3_chest,
						ActorSno._x1_pand_hexmaze_en_enchantress,
						ActorSno._x1_pand_hexmaze_en_eirenavo
						)) actor.Destroy();
					break;
				case WorldSno.trout_town:
					var templar = world.GetActorBySNO(ActorSno._templar);
					var hasMalthaelNpc = world.GetActorBySNO(ActorSno._x1_malthael_npc);

					if (hasMalthaelNpc == null)
					{
						ActorSystem.Implementations.Hirelings.MalthaelHireling malthaelHire = new ActorSystem.Implementations.Hirelings.MalthaelHireling(world, ActorSno._x1_malthael_npc_nocollision, templar.Tags)
							{
								RotationAxis = new Vector3D(0f, 0f, 0.4313562f),
								RotationW = 0.9021817f,
								Attributes =
								{
									[GameAttributes.Team_Override] = 2
								}
							};
						malthaelHire.EnterWorld(new Vector3D(3017.266f, 2851.986f, 24.04533f));
					}
					foreach (var door in world.GetActorsBySNO(ActorSno._house_door_trout_newtristram))
						door.Destroy();
					if (Game.CurrentActEnum == ActEnum.OpenWorld)
					{
						var townDoor = world.GetActorBySNO(ActorSno._trout_newtristram_gate_town);
						townDoor.Attributes[GameAttributes.Team_Override] = 2;
						townDoor.Attributes[GameAttributes.Untargetable] = true;
						townDoor.Attributes[GameAttributes.NPC_Is_Operatable] = false;
						townDoor.Attributes[GameAttributes.Operatable] = false;
						townDoor.Attributes[GameAttributes.Operatable_Story_Gizmo] = false;
						townDoor.Attributes[GameAttributes.Disabled] = true;
						townDoor.Attributes[GameAttributes.Immunity] = true;
						townDoor.Attributes.BroadcastChangedIfRevealed();
					}
					break;
				case WorldSno.a1trdun_level05_templar:
					foreach (var actor in world.GetActorsBySNO(
						ActorSno._x1_mysticintro_npc,
						ActorSno._tristramfemale,
						ActorSno._omninpc_tristram_male_e,
						ActorSno._x1_lore_mysticnotes,
						ActorSno._a1_uniquevendor_armorer
						)) actor.Destroy();
					break;

				case WorldSno.a2dun_swr_swr_to_oasis_level01:
					if (Game.CurrentAct != 3000)
						foreach (var waypoint in world.GetActorsBySNO(ActorSno._waypoint)) waypoint.Destroy();
					break;
				case WorldSno.a2dun_zolt_head_random01:
					foreach (var act in world.GetActorsBySNO(ActorSno._a2dun_zolt_blood_container_02)) act.Destroy();
					break;
				case WorldSno.a2dun_aqd_special_01:
					foreach (var port in world.Actors.Values)
						if (port is Portal portal)
							if (portal.Destination.WorldSNO == (int)WorldSno.a2dun_aqd_special_b_level01)
								portal.Destroy();
					break;
				case WorldSno.a3dun_keep_level04:
					if (Game.CurrentAct != 3000)
						foreach (var waypoint in world.GetActorsBySNO(ActorSno._waypoint)) waypoint.Destroy();
					break;
				#region kill all portals in demonic rifts on the first floor of the gardens (now and on the second floor), because there are a lot of them), the script will create a script to destroy the demon. Add the voice of Diablo to several areas;
				case WorldSno.a4dun_garden_of_hope_01:
					foreach (var hellPortal in world.GetActorsBySNO(ActorSno._a4_heaven_gardens_hellportal))
						hellPortal.Destroy();
					break;
				case WorldSno.a4dun_garden_of_hope_random:
					foreach (var hellPortal in world.GetActorsBySNO(ActorSno._a4_heaven_gardens_hellportal))
						hellPortal.Destroy();
					break;
				case WorldSno.a4dun_garden_of_hope_random_a:
				case WorldSno.a4dun_garden_of_hope_random_b:
					foreach (var hellPortal in world.GetActorsBySNO(ActorSno._a4_heaven_gardens_hellportal))
						hellPortal.Destroy();
					GardensOfHopeTiers.Link(world);
					break;
                #endregion
				case WorldSno.a4dun_spire_level_00:
					var leahGhost = world.SpawnMonster(ActorSno._a4dun_aspect_ghost_07, new Vector3D(570f, 570f, 0.1f)) as InteractiveNPC;
					leahGhost.OfferConversation(198600);
					break;
				case WorldSno.a4dun_spire_level_01:
					var zoltunGhost = world.SpawnMonster(ActorSno._a4dun_aspect_ghost_02, new Vector3D(428f, 836f, -2f)) as InteractiveNPC;
					zoltunGhost.OfferConversation(198402);
					break;
				case WorldSno.a3dun_ruins_frost_city_a_02:
					foreach (var waypoint in world.GetActorsBySNO(ActorSno._waypoint))
						waypoint.Destroy();
					break;
				case WorldSno.p43_ad_oldtristram:
					foreach (var waypoint in world.GetActorsBySNO(ActorSno._trout_oldtristram_exit_gate))
						waypoint.Destroy();
					break;
				case WorldSno.x1_tristram_adventure_mode_hub:

					world.ShowOnlyNumNPC(ActorSno._a1_uniquevendor_miner_intown_01, 0);
					world.ShowOnlyNumNPC(ActorSno._pt_mystic, 1);
					var Door = world.GetActorBySNO(ActorSno._trout_newtristram_gate_town);
					Door.Attributes[GameAttributes.Team_Override] = 2;
					Door.Attributes[GameAttributes.Untargetable] = true;
					Door.Attributes[GameAttributes.NPC_Is_Operatable] = false;
					Door.Attributes[GameAttributes.Operatable] = false;
					Door.Attributes[GameAttributes.Operatable_Story_Gizmo] = false;
					Door.Attributes[GameAttributes.Disabled] = true;
					Door.Attributes[GameAttributes.Immunity] = true;
					Door.Attributes.BroadcastChangedIfRevealed();
					PlayerSystem.AltarOfRites.Place(world);
					break;
				case WorldSno.p43_ad_cathedral_level_01:
				case WorldSno.p43_ad_cathedral_level_02:
				case WorldSno.p43_ad_cathedral_level_03:
				case WorldSno.p43_ad_cathedral_level_04:
				case WorldSno.p43_ad_catacombs_level_05:
				case WorldSno.p43_ad_catacombs_level_06:
				case WorldSno.p43_ad_catacombs_level_07:
				case WorldSno.p43_ad_catacombs_level_08:
					foreach (var actor in world.GetActorsBySNO(d1ModeHiddenActors))
						actor.Destroy();
					foreach (var actor in world.GetActorsBySNO(ActorSno._g_portal_townportal_red))
					{
						foreach (var startingPoint in actor.GetActorsInRange<StartingPoint>(20f)) startingPoint.Destroy();
						actor.Destroy();
					}
					break;
			}
			#endregion
			#region Global patch when generating
			foreach (var oldPoint in world.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal, ActorSno._x1_openworld_tiered_rifts_portal,
															   ActorSno._x1_openworld_tiered_rifts_challenge_portal, ActorSno._x1_westm_bridge_scoundrel))
			{
				oldPoint.Destroy();
			}
			foreach (var oldPoint in world.GetActorsBySNO(ActorSno._placedgold)) { foreach(var plr in world.Game.Players.Values) world.SpawnGold(oldPoint, plr); oldPoint.Destroy(); }

			if(world.SNO != WorldSno.a1trdun_level05_templar)
				foreach (var oldPoint in world.GetActorsBySNO(ActorSno._x1_openworld_tiered_rifts_challenge_portal)) { oldPoint.Destroy(); }
			#endregion

			return world;
		}

		public void RandomSpawnInWorldWithLevelArea(World world, ActorSno monsterSno, int levelArea = -1)
		{
			List<Scene> scenes = world.Scenes.Values.ToList();
			scenes = levelArea != -1
				? scenes.Where(sc => sc.Specification.SNOLevelAreas[0] == levelArea && !sc.SceneSNO.Name.ToLower().Contains("filler")).ToList()
				: scenes.Where(sc => !sc.SceneSNO.Name.ToLower().Contains("filler")).ToList();
			Vector3D randomScene = scenes.PickRandom().Position;
			Vector3D startingPoint = null;

			while (true)
			{
				startingPoint = new Vector3D(randomScene.X + RandomHelper.Next(0, 240), randomScene.Y + RandomHelper.Next(0, 240), randomScene.Z);
				if (world.CheckLocationForFlag(startingPoint, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
					break;
			}
			world.SpawnMonster(monsterSno, startingPoint);
		}

		public void FilterWaypoints(World world, int sceneSno = -1)
		{
			var waypoints = world.GetActorsBySNO(ActorSno._waypoint);
			if (sceneSno != -1) waypoints = waypoints.Where(wp => wp.CurrentScene.SceneSNO.Id == sceneSno).ToList();

			if (waypoints.Count > 1)
			{
				int randomPoint = RandomHelper.Next(0, waypoints.Count);
				for (int i = 0; i < waypoints.Count; i++)
				{
					if (i != randomPoint)
						waypoints[i].Destroy();
				}
			}
		}

		public enum ExitStatus
		{
			Free,
			Blocked,
			Open
		}
		private static string ExitsOf(string name, int positionOfNav)
		{
			var parts = name.Split('_');
			var at = name.Contains("hexmaze_edge", StringComparison.OrdinalIgnoreCase) ||
			         name.Contains("hexmaze_exit", StringComparison.OrdinalIgnoreCase) ? 4 : positionOfNav;
			return at < parts.Length ? parts[at] : "";
		}

		private const int MaxDrlgPickAttempts = 256;

		private readonly record struct DrlgDirection(char Dir, char Opposite, int Dx, int Dy);

		private static readonly DrlgDirection[] DrlgDirections =
		{
			new('S', 'N', 1, 0),
			new('N', 'S', -1, 0),
			new('E', 'W', 0, 1),
			new('W', 'E', 0, -1),
		};

		private static bool TryGetDirection(char dir, out DrlgDirection descriptor)
		{
			foreach (var candidate in DrlgDirections)
			{
				if (candidate.Dir == dir)
				{
					descriptor = candidate;
					return true;
				}
			}
			descriptor = default;
			return false;
		}

		private static Vector3D StepOffset(Vector3D origin, DrlgDirection dir, int range) =>
			new(origin.X + dir.Dx * range, origin.Y + dir.Dy * range, origin.Z);

		private static SceneChunk CreateSceneChunk(World world, bool rift, DRLGEmuScene scene, Vector3D position)
		{
			int primaryArea = rift
				? (world.SNO != world.Game.WorldOfPortalNephalem ? 288684 : 288482)
				: scene.LevelArea;
			int secondaryArea = rift ? scene.LevelArea : -1;

			return new SceneChunk
			{
				SNOHandle = new SNOHandle(SNOGroup.Scene, scene.SnoID),
				PRTransform = new PRTransform(new Quaternion(new Vector3D(0f, 0f, 0f), 1), position),
				SceneSpecification = new SceneSpecification(
					0, new Vector2D(0, 0), new int[4] { primaryArea, secondaryArea, -1, -1 },
					-1, -1, -1, -1, -1, -1, scene.Music, -1, -1, -1, scene.Weather, -1, -1, -1, -1, -1,
					new SceneCachedValues(-1, -1, -1,
						new AABB(new Vector3D(-1, -1, -1), new Vector3D(-1, -1, -1)),
						new AABB(new Vector3D(-1, -1, -1), new Vector3D(-1, -1, -1)),
						new int[4] { 0, 0, 0, 0 }, 0))
			};
		}

		private static DRLGEmuScene PickTileWithExit(
			List<DRLGEmuScene> pool,
			char requiredExit,
			int positionOfNav,
			int minExits = 1,
			int maxExits = int.MaxValue)
		{
			if (pool == null || pool.Count == 0)
				return null;

			for (int attempt = 0; attempt < MaxDrlgPickAttempts; attempt++)
			{
				var candidate = pool.PickRandom();
				if (candidate.Asset == null)
					continue;
				var exits = ExitsOf(candidate.Asset.Name, positionOfNav);
				if (exits.Contains(requiredExit) && exits.Length >= minExits && exits.Length <= maxExits)
					return candidate;
			}

			List<DRLGEmuScene> matches = null;
			foreach (var candidate in pool)
			{
				if (candidate.Asset == null)
					continue;
				var exits = ExitsOf(candidate.Asset.Name, positionOfNav);
				if (exits.Contains(requiredExit) && exits.Length >= minExits && exits.Length <= maxExits)
				{
					matches ??= new List<DRLGEmuScene>();
					matches.Add(candidate);
				}
			}

			return matches != null ? matches.PickRandom() : null;
		}

		private static (int X, int Y) GridKey(Vector3D p) => ((int)MathF.Round(p.X), (int)MathF.Round(p.Y));

		private static bool HasFreeOutgoingExits(
			Vector3D origin,
			string exits,
			char skipExit,
			int range,
			HashSet<(int X, int Y)> occupied)
		{
			foreach (var point in exits)
			{
				if (point == skipExit || !TryGetDirection(point, out var dir))
					continue;
				if (occupied.Contains(GridKey(StepOffset(origin, dir, range))))
					return false;
			}
			return true;
		}

		private static DRLGEmuScene PickNonCollidingWayTile(
			List<DRLGEmuScene> pool,
			char requiredExit,
			int positionOfNav,
			Vector3D origin,
			int range,
			HashSet<(int X, int Y)> occupied)
		{
			if (pool == null || pool.Count == 0)
				return null;

			for (int attempt = 0; attempt < MaxDrlgPickAttempts; attempt++)
			{
				var candidate = pool.PickRandom();
				if (candidate.Asset == null)
					continue;
				var exits = ExitsOf(candidate.Asset.Name, positionOfNav);
				if (exits.Contains(requiredExit) && exits.Length >= 2 &&
					HasFreeOutgoingExits(origin, exits, requiredExit, range, occupied))
					return candidate;
			}

			List<DRLGEmuScene> matches = null;
			foreach (var candidate in pool)
			{
				if (candidate.Asset == null)
					continue;
				var exits = ExitsOf(candidate.Asset.Name, positionOfNav);
				if (exits.Contains(requiredExit) && exits.Length >= 2 &&
					HasFreeOutgoingExits(origin, exits, requiredExit, range, occupied))
				{
					matches ??= new List<DRLGEmuScene>();
					matches.Add(candidate);
				}
			}

			return matches != null ? matches.PickRandom() : null;
		}

		private static void EnqueueNeighbors(
			List<(char Dir, Vector3D Pos)> target,
			Vector3D origin,
			string exits,
			char skipExit,
			int range,
			HashSet<(int X, int Y)> occupied)
		{
			foreach (var point in exits)
			{
				if (point == skipExit || !TryGetDirection(point, out var dir))
					continue;
				var nextPos = StepOffset(origin, dir, range);
				if (occupied.Add(GridKey(nextPos)))
					target.Add((point, nextPos));
			}
		}

		private static DRLGEmuScene PickCapTile(
			List<List<DRLGEmuScene>> containers,
			char requiredExit,
			int positionOfNav,
			ref bool hasExit,
			bool allowMultiExit)
		{
			if (!hasExit)
			{
				var exitTile = PickTileWithExit(containers[1], requiredExit, positionOfNav, minExits: 1, maxExits: 1)
					?? (allowMultiExit ? PickTileWithExit(containers[1], requiredExit, positionOfNav) : null);
				if (exitTile != null)
				{
					hasExit = true;
					return exitTile;
				}
			}
			return PickTileWithExit(containers[3], requiredExit, positionOfNav, minExits: 1, maxExits: 1);
		}

		public static void DRLGGenerateProcess(World world, List<List<DRLGEmuScene>> container, List<DRLGEmuScene> fillers, long range)
		{
			if (world.worldData.SceneParams == null)
				world.worldData.CreateNewSceneParams();

			world.worldData.SceneParams.SceneChunks.Clear();
			HashSet<(int X, int Y)> placed = new();
			HashSet<(int X, int Y)> occupied = new();
			List<(char Dir, Vector3D Pos)> waitChunks = new();
			List<(char Dir, Vector3D Pos)> nextWaitChunks = new();

			bool hasExit = false;

			List<List<DRLGEmuScene>> DRLGContainers = container;
			List<DRLGEmuScene> FillerChuncks = fillers;

			foreach (var Container in DRLGContainers)
				foreach (var Scene in Container)
					try
					{
						Scene.Asset = MPQStorage.Data.Assets[SNOGroup.Scene][Scene.SnoID];
					}
					catch
					{
						Logger.Error("Scene {0}, not added on DRLG", Scene.SnoID);
					}

			bool rift = world.SNO.IsGenerated();
			var entranceScene = DRLGContainers[0].PickRandom();
			var loadedScene = CreateSceneChunk(world, rift, entranceScene, new Vector3D(0, 0, 0));

			world.worldData.SceneParams.SceneChunks.Add(loadedScene);
			var entranceKey = GridKey(loadedScene.PRTransform.Vector3D);
			placed.Add(entranceKey);
			occupied.Add(entranceKey);

			var entranceName = loadedScene.SNOHandle.Name;
			var splits = entranceName.Split('_');
			int positionOfNav = 2;
			if (splits[0].StartsWith("p43", StringComparison.OrdinalIgnoreCase) ||
				(splits.Length > 2 && (splits[2].Contains("random", StringComparison.OrdinalIgnoreCase) ||
				                       splits[2].Contains("corrupt", StringComparison.OrdinalIgnoreCase))))
				positionOfNav = 3;
			else if (entranceName.StartsWith("x1_Pand"))
				positionOfNav = 4;

			int RangetoNext = (int)range;
			string entranceNav = positionOfNav < splits.Length ? splits[positionOfNav] : "";
			char[] initialDirs = entranceNav switch
			{
				"S" => new[] { 'S' },
				"N" => new[] { 'N' },
				"E" => new[] { 'E' },
				"W" => new[] { 'W' },
				"EW" => new[] { 'W', 'E' },
				_ => Array.Empty<char>(),
			};

			if (initialDirs.Length > 0 && entranceName.StartsWith("x1_Pand"))
				positionOfNav = 3;

			foreach (char dirChar in initialDirs)
			{
				if (TryGetDirection(dirChar, out var initDir))
					occupied.Add(GridKey(StepOffset(loadedScene.PRTransform.Vector3D, initDir, RangetoNext)));
			}

			foreach (char dirChar in initialDirs)
			{
				if (!TryGetDirection(dirChar, out var dir))
					continue;

				char currentNav = dir.Opposite;
				var placeToNewScene = StepOffset(loadedScene.PRTransform.Vector3D, dir, RangetoNext);
				var currentScene = PickNonCollidingWayTile(DRLGContainers[2], currentNav, positionOfNav, placeToNewScene, RangetoNext, occupied)
					?? PickCapTile(DRLGContainers, currentNav, positionOfNav, ref hasExit, allowMultiExit: false);
				if (currentScene == null)
				{
					Logger.Debug("DRLG: no initial way tile with exit '{0}' for world {1}", currentNav, world.SNO);
					continue;
				}

				EnqueueNeighbors(waitChunks, placeToNewScene, ExitsOf(currentScene.Asset.Name, positionOfNav), currentNav, RangetoNext, occupied);

				var nextScene = CreateSceneChunk(world, rift, currentScene, placeToNewScene);
				world.worldData.SceneParams.SceneChunks.Add(nextScene);
				var nextKey = GridKey(nextScene.PRTransform.Vector3D);
				placed.Add(nextKey);
				occupied.Add(nextKey);
			}

			int DRLGDeep = rift ? 20 : 5;
			int maxChunks = rift ? 40 : 16;

			for (int i = 0; i <= DRLGDeep && waitChunks.Count > 0; i++)
			{
				foreach (var waitedScene in waitChunks)
				{
					var slotKey = GridKey(waitedScene.Pos);
					if (placed.Contains(slotKey) || !TryGetDirection(waitedScene.Dir, out var dir))
						continue;

					char currentNav = dir.Opposite;
					bool mustCap = i >= DRLGDeep || world.worldData.SceneParams.SceneChunks.Count + waitChunks.Count + nextWaitChunks.Count >= maxChunks;
					DRLGEmuScene currentScene;

					if (mustCap)
					{
						currentScene = PickCapTile(DRLGContainers, currentNav, positionOfNav, ref hasExit, allowMultiExit: true);
					}
					else
					{
						currentScene = PickNonCollidingWayTile(DRLGContainers[2], currentNav, positionOfNav, waitedScene.Pos, RangetoNext, occupied)
							?? PickCapTile(DRLGContainers, currentNav, positionOfNav, ref hasExit, allowMultiExit: false);
					}

					if (currentScene == null)
					{
						Logger.Debug("DRLG: no matching tile for exit '{0}' at {1} in world {2}; skipping slot", currentNav, waitedScene.Pos, world.SNO);
						continue;
					}

					var placeToNewScene = waitedScene.Pos;
					if (!mustCap && i < DRLGDeep)
						EnqueueNeighbors(nextWaitChunks, placeToNewScene, ExitsOf(currentScene.Asset.Name, positionOfNav), currentNav, RangetoNext, occupied);

					var newScene = CreateSceneChunk(world, rift, currentScene, placeToNewScene);
					world.worldData.SceneParams.SceneChunks.Add(newScene);
					placed.Add(slotKey);
					occupied.Add(slotKey);
				}

				waitChunks.Clear();
				waitChunks.AddRange(nextWaitChunks);
				nextWaitChunks.Clear();
			}

			if (!hasExit)
			{
				for (int idx = 1; idx < world.worldData.SceneParams.SceneChunks.Count; idx++)
				{
					var chunk = world.worldData.SceneParams.SceneChunks[idx];
					var chunkExits = ExitsOf(chunk.SNOHandle.Name, positionOfNav);
					if (chunkExits.Length != 1)
						continue;

					char nav = chunkExits[0];
					var exitScene = PickTileWithExit(DRLGContainers[1], nav, positionOfNav);
					if (exitScene == null)
					{
						Logger.Debug("DRLG: no fallback exit tile with exit '{0}' for world {1}", nav, world.SNO);
						continue;
					}

					hasExit = true;
					var newSceneChunk = CreateSceneChunk(world, rift, exitScene, chunk.PRTransform.Vector3D);
					world.worldData.SceneParams.SceneChunks.RemoveAt(idx);
					world.worldData.SceneParams.SceneChunks.Add(newSceneChunk);
					break;
				}
			}

			//Forming Range
			// Fillers sit on the tiles' grid, which starts at the entrance (0, 0). A fixed -480 only matched 240-unit
			// tiles: with the 200-unit Zolt tiles they landed 80 units off and covered the rooms, and the client would
			// not move the hero there (#99, Portal Roulette).
			float chunkMinX = -(float)Math.Ceiling(480f / RangetoNext) * RangetoNext;
			float chunkMaxX = 0;
			float chunkMinY = chunkMinX;
			float chunkMaxY = 0;
			foreach (var chunk in world.worldData.SceneParams.SceneChunks)
			{
				if (chunk.PRTransform.Vector3D.X > chunkMaxX) chunkMaxX = chunk.PRTransform.Vector3D.X;
				if (chunk.PRTransform.Vector3D.Y > chunkMaxY) chunkMaxY = chunk.PRTransform.Vector3D.Y;
			}
			chunkMaxX += RangetoNext;
			chunkMaxY += RangetoNext;

			List<SceneChunk> FillerChunks = new List<SceneChunk>();
			if (FillerChuncks.Count > 0)
			{
				float x = chunkMinX;
				float y = chunkMinY;
				while (x < chunkMaxX)
				{
					float returnToMinY = chunkMinY;
					while (y < chunkMaxY)
					{
						bool busy = false;
						foreach (var chunk in world.worldData.SceneParams.SceneChunks)
							if (Math.Abs(chunk.PRTransform.Vector3D.X - x) < Globals.FLOAT_TOLERANCE & Math.Abs(chunk.PRTransform.Vector3D.Y - y) < Globals.FLOAT_TOLERANCE)
							{
								busy = true;
								break;
							}

						if (!busy)
						{
							var fillerScene = DRLGContainers[4].PickRandom();
							FillerChunks.Add(CreateSceneChunk(world, rift, fillerScene, new Vector3D(x, y, 0)));
						}
						busy = false;
						y += RangetoNext;
					}
					y = returnToMinY;
					x += RangetoNext;
				}

			}
			world.worldData.SceneParams.ChunkCount = world.worldData.SceneParams.SceneChunks.Count;
			foreach (var fil in FillerChunks)
			{
				world.worldData.SceneParams.SceneChunks.Add(fil);
			}

			world.DRLGEmuActive = true;
		}

		private bool GenerateRandomDungeon(WorldSno worldSNO, DiIiS_NA.Core.MPQ.FileFormats.World worldData)
		{
			if (worldData.SceneParams == null)
			{
				worldData.SceneParams = new SceneParams()
				{
					ChunkCount = 0 ,
					SceneChunks = new List<SceneChunk>()
					{

					}
				};
			}
			if (worldData.SceneParams.SceneChunks.Count > 0 &&
			    worldData.DRLGParams?.Any(d => d.Tiles?.Any(t => MPQStorage.Data.Assets[SNOGroup.Scene].ContainsKey(t.SNOScene)) == true) != true)
			{
				Logger.Info("RandomGeneration: world {0} has no usable tile; building its {1} listed scenes.", worldSNO, worldData.SceneParams.SceneChunks.Count);
				return true;
			}
			worldData.SceneParams.ChunkCount = 0;
			worldData.SceneParams.SceneChunks.Clear();
			Dictionary<int, TileInfo> tiles = new Dictionary<int, TileInfo>();

			Logger.Debug("Generating random world: {0}", worldSNO);
			if ((worldData.DRLGParams == null) || (worldData.DRLGParams.Count <= 0)) return true;
			foreach (var drlgParam in worldData.DRLGParams)
			{
				foreach (var tile in drlgParam.Tiles)
				{
					Logger.Trace("RandomGeneration: TileType: {0}", (TileTypes)tile.TileType);
					if (!MPQStorage.Data.Assets[SNOGroup.Scene].ContainsKey(tile.SNOScene))
					{
						Logger.Debug("RandomGeneration: skipping tile with scene {0}, which the game data does not have.", tile.SNOScene);
						continue;
					}
					tiles.Add(tile.SNOScene, tile);
				}

				TileInfo entrance = new TileInfo();
				if (worldSNO == WorldSno.a1trdun_cave_old_ruins_random01)
				{
					entrance = tiles[131902];
					tiles.Remove(131902);
				}
				else
					entrance = GetTileInfo(tiles, TileTypes.Entrance);
				if (entrance == null)
				{
					Logger.Error("RandomGeneration: world {0} has no usable entrance tile.", worldSNO);
					return false;
				}

				Dictionary<Vector3D, TileInfo> worldTiles = new Dictionary<Vector3D, TileInfo>();

				if (DRLGTemplate.Templates.ContainsKey(worldSNO))
				{
					DRLGTemplate.DRLGLayout world_layout = DRLGTemplate.Templates[worldSNO].PickRandom();
					int coordY = 0;

					foreach (List<int> row in world_layout.map)
					{
						int coordX = 0;
						foreach (int cell in row)
						{
							if (cell != -1)
							{
								Vector3D tilePosition = new Vector3D(drlgParam.ChunkSize * (coordY + 1),
									drlgParam.ChunkSize * (coordX + 1), 0);

								if (coordX == world_layout.enterPositionX && coordY == world_layout.enterPositionY)
								{
									worldTiles.Add(tilePosition,
										cell <= 115
											? GetTileInfo(tiles, TileTypes.Entrance, cell)
											: GetTile(tiles, cell));
								}
								else if (coordX == world_layout.exitPositionX &&
								         coordY == world_layout.exitPositionY)
								{
									worldTiles.Add(tilePosition,
										cell <= 115
											? GetTileInfo(tiles, TileTypes.Exit, cell)
											: GetTile(tiles, cell));
								}
								else
								{
									worldTiles.Add(tilePosition,
										cell <= 115
											? GetTileInfo(tiles, TileTypes.Normal, cell)
											: GetTile(tiles, cell));
								}
							}

							coordX++;
						}

						coordY++;
					}
				}
				else
				{
					Vector3D initialStartTilePosition = new Vector3D(480, 480, 0);
					worldTiles.Add(initialStartTilePosition, entrance);
					AddAdjacentTiles(worldTiles, entrance, drlgParam.ChunkSize, tiles, 0, initialStartTilePosition);
					AddFillers(worldTiles, tiles, drlgParam.ChunkSize);
				}

				foreach (var tile in worldTiles)
				{
					if (tile.Value == null)
					{
						Logger.Warn("RandomGeneration: world {0} has no tile for the slot at {1}; left empty.", worldSNO, tile.Key);
						continue;
					}
					AddTile(worldData, tile.Value, tile.Key);
				}

				Logger.Debug("RandomGeneration: LevelArea: {0}", drlgParam.LevelArea);
				foreach (var chunk in worldData.SceneParams.SceneChunks)
				{
					if (drlgParam.LevelArea != -1)
					{
						chunk.SceneSpecification.SNOLevelAreas[0] = CatacombsDeadEnds.GetValueOrDefault(worldSNO, drlgParam.LevelArea);
						chunk.SceneSpecification.SNOWeather = drlgParam.Weather;
					}
					if (worldSNO == WorldSno.x1_bog_01)
					{
						if (chunk.PRTransform.Vector3D.Y < 960 || chunk.PRTransform.Vector3D.X < 720)
							chunk.SceneSpecification.SNOLevelAreas[0] = 258142;
					}
				}
			}
			return true;
		}

		// The bog's three false passages. Their DRLG parameters name the Ruins' own area (283553), their scenes the ones here.
		internal static readonly FrozenDictionary<WorldSno, int> CatacombsDeadEnds = new Dictionary<WorldSno, int>
		{
			[WorldSno.x1_catacombs_fakeentrance_02] = 341036,
			[WorldSno.x1_catacombs_fakeentrance_03] = 341039,
			[WorldSno.x1_catacombs_fakeentrance_04] = 341041,
		}.ToFrozenDictionary();

		private void AddFillers(Dictionary<Vector3D, TileInfo> worldTiles, Dictionary<int, TileInfo> tiles, int chunkSize)
		{
			Dictionary<Vector3D, TileInfo> fillersToAdd = new Dictionary<Vector3D, TileInfo>();
			foreach (var tile in worldTiles)
			{
				Dictionary<TileExits, Vector3D> adjacentPositions = GetAdjacentPositions(tile.Key, chunkSize);
				foreach (var position in adjacentPositions)
				{
					if (GetExitStatus(worldTiles, position.Value, position.Key) == ExitStatus.Free && !worldTiles.ContainsKey(position.Value))
					{
						if (!fillersToAdd.ContainsKey(position.Value))
							fillersToAdd.Add(position.Value, GetTileInfo(tiles, 0));
					}
				}
			}

			foreach (var tile in fillersToAdd)
			{
				worldTiles.Add(tile.Key, tile.Value);
			}
		}

		private int AddAdjacentTiles(Dictionary<Vector3D, TileInfo> worldTiles, TileInfo tileInfo, int chunkSize, Dictionary<int, TileInfo> tiles, int counter, Vector3D position)
		{
			Logger.Trace("Counter: {0}, ExitDirectionbitsOfGivenTile: {1}", counter, tileInfo.ExitDirectionBits);
			var lookUpExits = GetLookUpExitBits(tileInfo.ExitDirectionBits);

			Dictionary<TileExits, Vector3D> randomizedExitTypes = GetAdjacentPositions(position, chunkSize, true).Where(exit => (lookUpExits & (int)exit.Key) > 0 && !worldTiles.ContainsKey(exit.Value)).ToDictionary(pair => pair.Key, pair => pair.Value);

			foreach (var exit in randomizedExitTypes)
			{
				if (worldTiles.ContainsKey(exit.Value)) continue;
				worldTiles.Add(exit.Value, null);
				if (exit.Key == randomizedExitTypes.Last().Key)
					counter = AdjacentTileAtExit(worldTiles, tiles, chunkSize, counter, exit.Value, false);
				else
					counter = AdjacentTileAtExit(worldTiles, tiles, chunkSize, counter, exit.Value, true);
			}

			return counter;
		}

		private bool CheckAdjacentTiles(Dictionary<Vector3D, TileInfo> worldTiles, TileInfo tileInfo, int chunkSize, Dictionary<int, TileInfo> tiles, Vector3D position)
		{
			var lookUpExits = GetLookUpExitBits(tileInfo.ExitDirectionBits);

			Dictionary<TileExits, Vector3D> randomizedExitTypes = GetAdjacentPositions(position, chunkSize, true).Where(exit => (lookUpExits & (int)exit.Key) > 0 && !worldTiles.ContainsKey(exit.Value)).ToDictionary(pair => pair.Key, pair => pair.Value);

			foreach (var exit in randomizedExitTypes)
			{
				if (GetTileInfo(tiles, (int)TileTypes.Normal, GetAdjacentExitStatus(worldTiles, exit.Value, chunkSize), true) == null) return false;
			}
			return true;
		}

		private int AdjacentTileAtExit(Dictionary<Vector3D, TileInfo> worldTiles, Dictionary<int, TileInfo> tiles, int chunkSize, int counter, Vector3D position, bool lookingForCork)
		{
			TileTypes tileTypeToFind = TileTypes.Normal;
			bool incCounter = true;
			if (counter > 30)
			{
				worldTiles.Remove(position);
				return counter;
			}
			if (lookingForCork) incCounter = false;

			Dictionary<TileExits, ExitStatus> exitStatus = GetAdjacentExitStatus(worldTiles, position, chunkSize);
			if (counter > 5)
			{
				if (!ContainsTileType(worldTiles, TileTypes.Exit))
					tileTypeToFind = TileTypes.Exit;
				lookingForCork = true;
			}
			if (tiles.ContainsKey(199783) && counter > 0)
			{
				lookingForCork = true;
			}

			TileInfo newTile = GetTileInfo(tiles, (int)tileTypeToFind, exitStatus, lookingForCork);

			if (tiles.ContainsKey(67021) && tiles.ContainsKey(91612) && !ContainsTileType(worldTiles, TileTypes.EventTile1) && incCounter)
			{
				newTile = GetTile(tiles, 67021);
			}
			if (tiles.ContainsKey(91612) && counter == 1 && incCounter)
			{
				newTile = GetTile(tiles, 91612);
			}
			// Stonefort: the lift ambush (a3dun_rmpt_EW_01) is missing from the world's tile list, then come the catapults.
			if (tiles.TryGetValue(72876, out var firstCatapult) && incCounter)
				newTile = counter switch
				{
					0 => firstCatapult.WithScene(71078),
					1 => firstCatapult,
					2 => GetTile(tiles, 111118),
					3 => GetTile(tiles, 71341),
					_ => newTile
				};

			if (tiles.ContainsKey(69230) && counter == 1 && incCounter)
			{
				newTile = GetTile(tiles, 69230);
			}
			if (newTile == null)
			{
				if (tiles.ContainsKey(109296) || tiles.ContainsKey(96987))
					newTile = GetTile(tiles, 74907);
				else
					newTile = GetTileInfo(tiles, (int)TileTypes.Exit, exitStatus, lookingForCork);
				if (newTile == null)
				{
					worldTiles.Remove(position);
					return counter;
				}
			}
			worldTiles[position] = newTile;
			int threshold = 0;
			if (!lookingForCork && !tiles.ContainsKey(72876))
				while (!CheckAdjacentTiles(worldTiles, newTile, chunkSize, tiles, position))
				{
					newTile = GetTileInfo(tiles, (int)tileTypeToFind, exitStatus, lookingForCork);
					worldTiles[position] = newTile;
					threshold++;
					if (threshold > 10) break;
				}
			Logger.Trace("Added tile: Type: {0}, SNOScene: {1}, ExitTypes: {2}", newTile.TileType, newTile.SNOScene, newTile.ExitDirectionBits);
			counter = AddAdjacentTiles(worldTiles, newTile, chunkSize, tiles, (incCounter ? counter + 1 : counter), position);
			return counter;
		}

		private Dictionary<TileExits, ExitStatus> GetAdjacentExitStatus(Dictionary<Vector3D, TileInfo> worldTiles, Vector3D position, int chunkSize)
		{
			Dictionary<TileExits, ExitStatus> exitStatusDict = new Dictionary<TileExits, ExitStatus>();
			Vector3D positionEast = new Vector3D(position.X + chunkSize, position.Y, position.Z);
			ExitStatus exitStatusEast = GetExitStatus(worldTiles, positionEast, TileExits.West);
			exitStatusDict.Add(TileExits.East, exitStatusEast);

			Vector3D positionWest = new Vector3D(position.X - chunkSize, position.Y, position.Z);
			ExitStatus exitStatusWest = GetExitStatus(worldTiles, positionWest, TileExits.East);
			exitStatusDict.Add(TileExits.West, exitStatusWest);

			Vector3D positionNorth = new Vector3D(position.X, position.Y + chunkSize, position.Z);
			ExitStatus exitStatusNorth = GetExitStatus(worldTiles, positionNorth, TileExits.South);
			exitStatusDict.Add(TileExits.North, exitStatusNorth);

			Vector3D positionSouth = new Vector3D(position.X, position.Y - chunkSize, position.Z);
			ExitStatus exitStatusSouth = GetExitStatus(worldTiles, positionSouth, TileExits.North);
			exitStatusDict.Add(TileExits.South, exitStatusSouth);

			return exitStatusDict;
		}

		private Dictionary<TileExits, Vector3D> GetAdjacentPositions(Vector3D position, int chunkSize, bool isRandom = false)
		{
			Vector3D positionEast = new Vector3D(position.X - chunkSize, position.Y, 0);
			Vector3D positionWest = new Vector3D(position.X + chunkSize, position.Y, 0);
			Vector3D positionNorth = new Vector3D(position.X, position.Y - chunkSize, 0);
			Vector3D positionSouth = new Vector3D(position.X, position.Y + chunkSize, 0);

			Dictionary<TileExits, Vector3D> exitTypes = new Dictionary<TileExits, Vector3D>
			{
				{ TileExits.East, positionEast },
				{ TileExits.West, positionWest },
				{ TileExits.North, positionNorth },
				{ TileExits.South, positionSouth }
			};

			if (!isRandom)
				return exitTypes;

			Dictionary<TileExits, Vector3D> randomExitTypes = new Dictionary<TileExits, Vector3D>();
			var count = exitTypes.Count;

			for (int i = 0; i < count; i++)
			{
				Vector3D chosenExitPosition = exitTypes.PickRandom().Value;
				var chosenExitDirection = (from pair in exitTypes
										   where pair.Value == chosenExitPosition
										   select pair.Key).FirstOrDefault();
				randomExitTypes.Add(chosenExitDirection, chosenExitPosition);
				exitTypes.Remove(chosenExitDirection);
			}

			return randomExitTypes;
		}

		private bool ContainsTileType(Dictionary<Vector3D, TileInfo> worldTiles, TileTypes tileType)
		{
			foreach (var tileInfo in worldTiles)
			{
				if (tileInfo.Value == null) continue;
				if (tileInfo.Value.TileType == (int)tileType) return true;
			}
			return false;
		}

		private ExitStatus GetExitStatus(Dictionary<Vector3D, TileInfo> worldTiles, Vector3D position, TileExits exit)
		{
			if (!worldTiles.ContainsKey(position) || worldTiles[position] == null) return ExitStatus.Free;
			else
			{
				if ((worldTiles[position].ExitDirectionBits & (int)exit) > 0) return ExitStatus.Open;
				else return ExitStatus.Blocked;
			}
		}

		private int GetLookUpExitBits(int exitDirectionBits)
		{
			return (((exitDirectionBits & ~3) & (int)0x4U) << 1 | ((exitDirectionBits & ~3) & (int)0x8U) >> 1)
				+ (((exitDirectionBits & ~12) & (int)0x1U) << 1 | ((exitDirectionBits & ~12) & (int)0x2U) >> 1);
		}

		private TileInfo GetTileInfo(Dictionary<int, TileInfo> tiles, int tileType, Dictionary<TileExits, ExitStatus> exitStatus, bool isCork)
		{
			int mustHaveExits = 0;
			Dictionary<int, TileInfo> acceptedTiles = tiles;
			foreach (TileExits exit in Enum.GetValues(typeof(TileExits)))
			{
				if (exitStatus[exit] == ExitStatus.Open) mustHaveExits += (int)exit;

				if (exitStatus[exit] == ExitStatus.Blocked || (isCork && exitStatus[exit] == ExitStatus.Free))
				{
					acceptedTiles = acceptedTiles.Where(pair => (pair.Value.ExitDirectionBits & (int)exit) == 0).ToDictionary(pair => pair.Key, pair => pair.Value);
				}
			}
			Logger.Trace("Looking for tile with Exits: {0}", mustHaveExits);
			if (isCork)
				return GetTileInfo(acceptedTiles
					.Where(pair => pair.Value.TileType == tileType)
					.ToDictionary(pair => pair.Key, pair => pair.Value), mustHaveExits);
			return GetTileInfo(acceptedTiles
				.Where(pair => pair.Value.TileType == tileType && !Enum.IsDefined(typeof(TileExits), pair.Value.ExitDirectionBits))
				.ToDictionary(pair => pair.Key, pair => pair.Value), mustHaveExits);
		}

		private TileInfo GetTileInfo(Dictionary<int, TileInfo> tiles, int exitDirectionBits)
		{
			if (exitDirectionBits == 0)
			{
				return GetTileInfo(tiles, TileTypes.Filler);
			}
			List<TileInfo> tilesWithRightDirection = (from pair in tiles where ((pair.Value.ExitDirectionBits & exitDirectionBits) > 0) select pair.Value).ToList();

			if (tilesWithRightDirection.Count == 0)
			{
				Logger.Trace("Did not find matching tile");
				return null;
			}

			return tilesWithRightDirection.PickRandom();
		}

		private TileInfo GetTile(Dictionary<int, TileInfo> tiles, int snoId)
		{
			if (!tiles.ContainsKey(snoId)) return null;
			return tiles.First(x => x.Key == snoId).Value;
		}

		private TileInfo GetTileInfo(Dictionary<int, TileInfo> tiles, TileTypes tileType)
		{
			var tilesWithRightType = tiles.Values.Where(tile => tile.TileType == (int)tileType).ToList();
			return tilesWithRightType.Count == 0 ? null : tilesWithRightType.PickRandom();
		}

		private TileInfo GetTileInfo(Dictionary<int, TileInfo> tiles, TileTypes tileType, int exitDirectionBits)
		{
			if (exitDirectionBits == 0)
			{
				return GetTileInfo(tiles, TileTypes.Filler);
			}
			List<TileInfo> tilesWithRightTypeAndDirection;

			if (tileType == TileTypes.Normal)
				tilesWithRightTypeAndDirection = (from pair in tiles where (pair.Value.TileType is 100 or 101 or 102 && pair.Value.ExitDirectionBits == exitDirectionBits) select pair.Value).ToList<TileInfo>();
			else
				tilesWithRightTypeAndDirection = (from pair in tiles where (pair.Value.TileType == (int)tileType && pair.Value.ExitDirectionBits == exitDirectionBits) select pair.Value).ToList<TileInfo>();
			if (tilesWithRightTypeAndDirection.Any())
				return RandomHelper.RandomItem(tilesWithRightTypeAndDirection, entry => entry.Probability);

			Logger.Error("Did not find matching tile for template! Type: {0}, Direction: {1}", tileType, exitDirectionBits);
			return null;

		}

		private void AddTile(DiIiS_NA.Core.MPQ.FileFormats.World worldData, TileInfo tileInfo, Vector3D location)
		{
			var sceneChunk = new SceneChunk
			{
				SNOHandle = new SNOHandle(tileInfo.SNOScene),
				PRTransform = new PRTransform
				{
					Quaternion = new Quaternion
					{
						W = 1.0f,
						Vector3D = new Vector3D(0, 0, 0)
					},
					Vector3D = new Vector3D()
				}
			};
			sceneChunk.PRTransform.Vector3D = location;

			var spec = new SceneSpecification
			{
				Cell = new Vector2D() { X = 0, Y = 0 },
				CellZ = 0,
				SNOLevelAreas = new[] { -1, -1, -1, -1 },
				SNOMusic = -1,
				SNONextLevelArea = -1,
				SNONextWorld = -1,
				SNOPresetWorld = -1,
				SNOPrevLevelArea = -1,
				SNOPrevWorld = -1,
				SNOReverb = -1,
				SNOWeather = 50542,
				SNOCombatMusic = -1,
				SNOAmbient = -1,
				ClusterID = -1,
				PrevEntranceGUID = 14,
				DRLGIndex = 5,
				SceneChunk = -1,
				OnPathBits = tileInfo.TileType,
				SceneCachedValues = new SceneCachedValues
				{
					CachedValuesValid = 63,
					NavMeshSizeX = 96,
					NavMeshSizeY = 96
				}
			};
			var sceneFile = MPQStorage.Data.Assets[SNOGroup.Scene][tileInfo.SNOScene];
			var sceneData = (DiIiS_NA.Core.MPQ.FileFormats.Scene)sceneFile.Data;
			spec.SceneCachedValues.AABB1 = sceneData.AABBBounds;
			spec.SceneCachedValues.AABB2 = sceneData.AABBMarketSetBounds;
			spec.SceneCachedValues.Unknown4 = new int[4] { 0, 0, 0, 0 };

			sceneChunk.SceneSpecification = spec;

			worldData.SceneParams.SceneChunks.Add(sceneChunk);
			worldData.SceneParams.ChunkCount++;
		}

		private static readonly Dictionary<int, float> GizmosToSpawn = new()
		{
			{51300, 0.3f},
			{138989, 0.3f},
			{176074, 0.06f},
			{176075, 0.06f},
			{176076, 0.06f},
			{176077, 0.06f},
			{79319, 0.06f},
			{62860, 0.05f},
			{373463, 0.05f},
		};

		private static readonly List<int> Goblins = new()
		{
			{5984},
			{5985},
			{5987},
			{5988}
		};

		private readonly Dictionary<int, List<Scene>> _lazyLevelAreas = new();

		private void LoadLevelAreas(Dictionary<int, List<Scene>> levelAreas, World world)
		{
			Dictionary<PRTransform, DiIiS_NA.Core.MPQ.FileFormats.ActorData> dict = new Dictionary<PRTransform, DiIiS_NA.Core.MPQ.FileFormats.ActorData>();
			// Planned before any layout: an outdoor scene belongs to several areas, and the first to lay it lays them all.
			if (!world.DRLGEmuActive)
				foreach (var (area, scenes) in levelAreas)
					if (SpawnGenerator.Spawns.ContainsKey(area)) PlanElitePacks(area, scenes);
			foreach (int la in levelAreas.Keys)
			{
				SNOHandle levelAreaHandle = new SNOHandle(SNOGroup.LevelArea, la);
				if (!levelAreaHandle.IsValid)
				{
					Logger.Warn("Level area {0} does not exist", la);
					continue;
				}
				var levelArea = levelAreaHandle.Target as LevelArea;

				List<PRTransform> gizmoLocations = new List<PRTransform>();

				for (int i = 0; i < 26; i++)
				{
					foreach (var scene in levelAreas[la])
					{
						if (scene.GizmoSpawningLocations[i] != null)
							gizmoLocations.AddRange(scene.GizmoSpawningLocations[i]);
						foreach (Scene subScene in scene.Subscenes)
						{
							if (subScene.GizmoSpawningLocations[i] != null)
								gizmoLocations.AddRange(subScene.GizmoSpawningLocations[i]);
						}
					}
				}

				List<PRTransform> finalLocationsList = new List<PRTransform>();
				foreach (PRTransform currValue in gizmoLocations)
				{
					if (!finalLocationsList.Contains(currValue) && world.CheckLocationForFlag(currValue.Vector3D, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
					{
						finalLocationsList.Add(currValue);
					}
				}

				gizmoLocations = finalLocationsList;

				if (world.SNO == WorldSno.a2dun_cave_mapdungeon_level01)
				{
					var handle = new SNOHandle(207706);
					if (handle == null || gizmoLocations.Count == 0) continue;
					LazyLoadActor(handle, gizmoLocations.PickRandom(), world, ((DiIiS_NA.Core.MPQ.FileFormats.ActorData)handle.Target).TagMap);
				}
				else
					foreach (var location in gizmoLocations)
					{
						if (FastRandom.Instance.Next(100) < 1)
						{
							SNOHandle gizmoHandle = null;
							float seed = (float)FastRandom.Instance.NextDouble();
							foreach (var pair in GizmosToSpawn)
							{
								if (seed < pair.Value)
								{
									gizmoHandle = new SNOHandle(pair.Key);
									break;
								}
								else
									seed -= pair.Value;
							}
							if (gizmoHandle == null) continue;
							LazyLoadActor(gizmoHandle, location, world, ((DiIiS_NA.Core.MPQ.FileFormats.ActorData)gizmoHandle.Target).TagMap);
						}
					}

				if (gizmoLocations.Count > 0 && world.Game.MonsterLevel >= Program.MAX_LEVEL && FastRandom.Instance.Next(100) < 30)
				{
					var handleChest = new SNOHandle(96993);
					if (handleChest == null) continue;
					var goldenChest = LoadActor(handleChest, gizmoLocations.PickRandom(), world, ((DiIiS_NA.Core.MPQ.FileFormats.ActorData)handleChest.Target).TagMap);
					if (goldenChest > 0)
						(world.GetActorByGlobalId(goldenChest) as LegendaryChest).ChestActive = true;
				}

				if (world.DRLGEmuActive)
				{
					int wid = SyntheticTilesets.SpawnTable(world.SNO) ?? (int)world.SNO;
					if (SpawnGenerator.Spawns.ContainsKey(wid)) PlanElitePacks(wid, levelAreas.First().Value);
					foreach (var scene in levelAreas.First().Value)
					{
						if (!SpawnGenerator.Spawns.ContainsKey(wid)) break;
						if (SpawnGenerator.Spawns[wid].LazyLoad)
						{
							lock (_lazyLock) _lazyLevelAreas[wid] = levelAreas.First().Value;
							break;
						}
						else
							LoadMonstersLayout(world, wid, scene);
					}
					#region unique spawn
					var uniques = SpawnGenerator.UniquePool(wid, Game.CurrentActEnum == ActEnum.OpenWorld);
					if (uniques.Count > 0 && FastRandom.Instance.NextDouble() < 0.5)
					{
						var randomUnique = new SNOHandle(uniques.PickRandom());
						var scene = levelAreas.First().Value.PickRandom();
						int x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
						int y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						int threshold = 0;
						while ((scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoSpawn) != 0)
						{
							threshold++;
							if (threshold >= 20)
							{
								break;
							}
							x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
							y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						}

						var uniq = LoadActor(
							randomUnique,
							new PRTransform
							{
								Vector3D = ScatteredSpawnPosition(world, scene, x, y),
								Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
							},
							world,
							new TagMap()
						);

						if (uniq > 0)
							if (world.GetActorByGlobalId(uniq) as Unique != null)
								(world.GetActorByGlobalId(uniq) as Unique).CanDropKey = true;
					}
					#endregion
					#region goblin spawn
					if (SpawnGenerator.Spawns.ContainsKey(wid) && SpawnGenerator.Spawns[wid].CanSpawnGoblin && FastRandom.Instance.NextDouble() < 0.5)
					{
						var randomGoblin = new SNOHandle(Goblins.PickRandom());
						if (world.Game.IsHardcore) randomGoblin = new SNOHandle(3852);
						var scene = levelAreas.First().Value.PickRandom();
						int x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
						int y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						int threshold = 0;
						while ((scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoSpawn) != 0)
						{
							threshold++;
							if (threshold >= 20)
							{
								break;
							}
							x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
							y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						}

						LazyLoadActor(
							randomGoblin,
							new PRTransform
							{
								Vector3D = ScatteredSpawnPosition(world, scene, x, y),
								Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
							},
							world,
							new TagMap()
						);
					}
					#endregion
				}
				else
				{
					foreach (var scene in levelAreas[la])
					{
						if (!SpawnGenerator.Spawns.ContainsKey(la)) break;
						if (SpawnGenerator.Spawns[la].LazyLoad)
						{
							lock (_lazyLock) _lazyLevelAreas[la] = levelAreas[la];
							break;
						}
						else
							LoadMonstersLayout(world, la, scene);
					}
					#region unique spawn
					var uniques = SpawnGenerator.UniquePool(la, Game.CurrentActEnum == ActEnum.OpenWorld);
					if (uniques.Count > 0 && FastRandom.Instance.NextDouble() < 0.5)
					{
						var randomUnique = new SNOHandle(uniques.PickRandom());
						var scene = levelAreas[la].PickRandom();
						int x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
						int y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						int threshold = 0;
						while ((scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoSpawn) != 0)
						{
							threshold++;
							if (threshold >= 20)
							{
								break;
							}
							x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
							y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						}

						var uniq = LoadActor(
							randomUnique,
							new PRTransform
							{
								Vector3D = ScatteredSpawnPosition(world, scene, x, y),
								Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
							},
							world,
							new TagMap()
						);

						if (uniq > 0)
							if (world.GetActorByGlobalId(uniq) as Unique != null)
								(world.GetActorByGlobalId(uniq) as Unique).CanDropKey = true;
					}
					#endregion
					#region goblin spawn
					if (SpawnGenerator.Spawns.ContainsKey(la) && SpawnGenerator.Spawns[la].CanSpawnGoblin && FastRandom.Instance.NextDouble() < 0.5)
					{
						var randomGoblin = new SNOHandle(Goblins.PickRandom());
						if (world.Game.IsHardcore) randomGoblin = new SNOHandle(3852);
						var scene = levelAreas[la].PickRandom();
						int x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
						int y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						int threshold = 0;
						while ((scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoSpawn) != 0)
						{
							threshold++;
							if (threshold >= 20)
							{
								break;
							}
							x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
							y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
						}

						LazyLoadActor(
							randomGoblin,
							new PRTransform
							{
								Vector3D = ScatteredSpawnPosition(world, scene, x, y),
								Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
							},
							world,
							new TagMap()
						);
					}
					#endregion
				}
			}
		}

		// Set so that Act I's open areas have the monsters of a full retail video, four to nine on 10,000 square units. Small
		// caves come out at about twelve, where the video has six to nine.
		private const float GroundPerPack = 4000f;

		// A scene gets no more packs than its ground holds: a map of many small scenes was several times too crowded (#222).
		private int PacksOnTheGround(Scene scene, int packs, float crowding)
		{
			// Adventure Mode and rifts keep theirs: their progress counts on them.
			if (Game.CurrentAct == 3000) return packs;
			var cells = scene.NavMesh.Squares;
			if (cells.Count == 0) return packs;
			var ground = scene.Bounds.Width * scene.Bounds.Height / cells.Count * cells.Count(cell => (cell.Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) != 0);
			var held = Math.Min(packs, ground / GroundPerPack * crowding);
			var laid = (int)held + (FastRandom.Instance.NextDouble() < held - (int)held ? 1 : 0);
			lock (_lazyLock)
				return Math.Max(laid, _eliteScenes.TryGetValue(scene, out var due) ? due.Count : 0);
		}

		public void LoadMonstersLayout(World world, int la, Scene scene)
		{
			if (scene.Populated) return;
			scene.Populated = true;
			if (!SpawnGenerator.Spawns.ContainsKey(la)) return;
			if (scene.SceneData.NoSpawn) return;

			List<Affix> packAffixes = new List<Affix>();
			int packs_count = world.worldData.DynamicWorld ? 5 : 4;

			if (world.worldData.DRLGParams != null && world.worldData.DRLGParams.Count > 0)
			{
				if (world.worldData.DRLGParams.First().ChunkSize == 120)
					packs_count -= 2;
				if (world.worldData.DRLGParams.First().ChunkSize > 240)
					packs_count += 2;
			}

			var normal = packs_count;
			packs_count += Game.Difficulty / 3;
			if (Game.Difficulty > 4)
				packs_count += SpawnGenerator.Spawns[la].AdditionalDensity;
			packs_count = PacksOnTheGround(scene, packs_count, packs_count / (float)normal);

			var groupId = 0;
			// A quest monster in a random pool: retail has one Wretched Mother with her pack, not several per pack (#222).
			const int wretchedMother = (int)ActorSno._zombiefemale_a_tristramquest_unique;
			var motherPlaced = false;
			var eliteRetries = 20;

			for (int i = 0; i < packs_count; i++)
			{
				int x = FastRandom.Instance.Next(scene.NavMesh.SquaresCountX);
				int y = FastRandom.Instance.Next(scene.NavMesh.SquaresCountY);
				groupId = FastRandom.Instance.Next();

				if ((scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.NoSpawn) == 0)
				{
					bool planned;
					var due = MonsterType.Default;
					lock (_lazyLock)
					{
						planned = _plannedScenes.Contains(scene);
						if (_eliteScenes.TryGetValue(scene, out var waiting) && waiting.Count > 0) due = waiting.Dequeue();
					}
					bool isElite = planned ? due == MonsterType.Elite : FastRandom.Instance.NextDouble() < 0.03;
					if (isElite)
					{
						#region elite spawn
						int randomMeleeMonsterId = -1;
						int randomRangedMonsterId = -1;
						if (SpawnGenerator.Spawns[la].Melee.Count > 0) randomMeleeMonsterId = SpawnGenerator.Spawns[la].Melee.PickRandom();
						if (SpawnGenerator.Spawns[la].Range.Count > 0) randomRangedMonsterId = SpawnGenerator.Spawns[la].Range.PickRandom();
						SNOHandle meleeMonsterHandle = (randomMeleeMonsterId == -1 ? null : new SNOHandle(randomMeleeMonsterId));
						SNOHandle rangedMonsterHandle = (randomRangedMonsterId == -1 ? null : new SNOHandle(randomRangedMonsterId));
						if (rangedMonsterHandle == null || randomRangedMonsterId == wretchedMother) rangedMonsterHandle = meleeMonsterHandle;
						else
							if (meleeMonsterHandle == null) meleeMonsterHandle = rangedMonsterHandle;
						int maxMembers = 5;
						for (int n = 0; n < maxMembers; n++)
						{
							if (n == 0 || FastRandom.Instance.NextDouble() < 0.85)
							{
								uint actor = LoadActor(
								(n == 0 ? (FastRandom.Instance.NextDouble() < 0.5 ? meleeMonsterHandle : rangedMonsterHandle) : meleeMonsterHandle),
									new PRTransform
									{
										Vector3D = ScatteredSpawnPosition(world, scene, x, y),
										Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
									},
									world,
									new TagMap(),
									(n == 0 ? MonsterType.Elite : MonsterType.EliteMinion),
									groupId
								);
								if (n == 0 && actor == 0 && planned && eliteRetries-- > 0)
								{
									RequeuePack(scene, due);
									i--;
									break;
								}
								if (actor > 0)
									if (n == 0)
									{
										var leader = world.GetActorByGlobalId(actor);
										if (leader is ActorSystem.Monster rare) rare.PackLevelArea = scene.Specification.SNOLevelAreas[0];
										packAffixes = MonsterAffixGenerator.Generate(leader, MonsterAffixGenerator.AffixCount(leader));
										if (leader != null && leader.Attributes[GameAttributes.Minion_Count_Bonus_Percent] > 0f)
											maxMembers = 9;
									}
									else
										MonsterAffixGenerator.CopyAffixes(world.GetActorByGlobalId(actor), packAffixes);
							}
						}
					}
					#endregion
					else
					{
						bool isChampion = planned ? due == MonsterType.Champion : FastRandom.Instance.NextDouble() < 0.07;
						if (!isChampion)
						#region default spawn
						{
							int randomMeleeMonsterId = -1;
							int randomRangedMonsterId = -1;
							if (SpawnGenerator.Spawns[la].Melee.Count > 0) randomMeleeMonsterId = SpawnGenerator.Spawns[la].Melee.PickRandom();
							if (SpawnGenerator.Spawns[la].Range.Count > 0) randomRangedMonsterId = SpawnGenerator.Spawns[la].Range.PickRandom();
							SNOHandle meleeMonsterHandle = (randomMeleeMonsterId == -1 ? null : new SNOHandle(randomMeleeMonsterId));
							SNOHandle rangedMonsterHandle = (randomRangedMonsterId == -1 ? null : new SNOHandle(randomRangedMonsterId));
							for (int n = 0; n < 6; n++)
							{
								if (n == 0 || FastRandom.Instance.NextDouble() < 0.6)
								{
									var handle = meleeMonsterHandle == null ? rangedMonsterHandle : (rangedMonsterHandle == null ? meleeMonsterHandle : (FastRandom.Instance.NextDouble() < 0.65 ? meleeMonsterHandle : rangedMonsterHandle));
									if (handle?.Id == wretchedMother)
									{
										if (motherPlaced) handle = meleeMonsterHandle;
										motherPlaced = true;
									}
									LazyLoadActor(
										handle,
										new PRTransform
										{
											Vector3D = ScatteredSpawnPosition(world, scene, x, y),
											Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
										},
										world,
										new TagMap(),
										MonsterType.Default
									);
								}
							}
						}
						#endregion
						else
						#region champion spawn
						{
							SNOHandle championHandle = new SNOHandle(SpawnGenerator.Spawns[la].Melee.PickRandom());
							groupId = FastRandom.Instance.Next();
							for (int n = 0; n < 4; n++)
							{
								if (n == 0 || FastRandom.Instance.NextDouble() < 0.85)
								{
									uint actor = LoadActor(
										championHandle,
										new PRTransform
										{
											Vector3D = ScatteredSpawnPosition(world, scene, x, y),
											Quaternion = Quaternion.FacingRotation((float)(FastRandom.Instance.NextDouble() * Math.PI * 2))
										},
										world,
										new TagMap(),
										MonsterType.Champion,
										groupId
									);
									if (n == 0 && actor == 0 && planned && eliteRetries-- > 0)
									{
										RequeuePack(scene, due);
										i--;
										break;
									}
									if (world.GetActorByGlobalId(actor) is ActorSystem.Monster champion) champion.PackLevelArea = scene.Specification.SNOLevelAreas[0];
									if (actor > 0)
										if (n == 0)
										{
											var leader = world.GetActorByGlobalId(actor);
											packAffixes = MonsterAffixGenerator.Generate(leader, MonsterAffixGenerator.AffixCount(leader));
										}
										else
											MonsterAffixGenerator.CopyAffixes(world.GetActorByGlobalId(actor), packAffixes);
								}
							}
						}
						#endregion
					}
				}
				else i--;
			}
		}

		// A waypoint or a portal refused the leader's spot: the area still gets its pack, on another cell of the scene.
		private void RequeuePack(Scene scene, MonsterType pack)
		{
			lock (_lazyLock) _eliteScenes[scene].Enqueue(pack);
		}

		private static Vector3D ScatteredSpawnPosition(World world, Scene scene, int x, int y)
		{
			var cellZ = scene.NavMesh.Squares[y * scene.NavMesh.SquaresCountX + x].Z + scene.Position.Z;
			Vector3D position = null;
			for (var attempt = 0; attempt < 8; attempt++)
			{
				position = new Vector3D(
					(float)(x * 2.4 + scene.Position.X) + (float)(FastRandom.Instance.NextDouble() * 20 - 10),
					(float)(y * 2.4 + scene.Position.Y) + (float)(FastRandom.Instance.NextDouble() * 20 - 10), cellZ);
				var z = world.GetZForLocation(position, float.NaN);
				if (float.IsNaN(z)) continue;
				position.Z = z;
				return position;
			}

			var walkable = Enumerable.Range(0, scene.NavMesh.Squares.Count).Where(i =>
				(scene.NavMesh.Squares[i].Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) != 0).ToList();
			foreach (var square in walkable.OrderBy(_ => FastRandom.Instance.Next()).Take(64))
			{
				var spot = new Vector3D(scene.Position.X + (square % scene.NavMesh.SquaresCountX) * 2.5f + 1.25f,
					scene.Position.Y + square / scene.NavMesh.SquaresCountX * 2.5f + 1.25f, 0);
				var z = world.GetZForLocation(spot, float.NaN);
				if (float.IsNaN(z)) continue;
				spot.Z = z;
				return spot;
			}
			var width = scene.NavMesh.SquaresCountX * 2.5f;
			var height = scene.NavMesh.SquaresCountY * 2.5f;
			for (var attempt = 0; attempt < 200; attempt++)
			{
				var spot = new Vector3D(scene.Position.X + (float)FastRandom.Instance.NextDouble() * width,
					scene.Position.Y + (float)FastRandom.Instance.NextDouble() * height, 0);
				var z = world.GetZForLocation(spot, float.NaN);
				if (float.IsNaN(z)) continue;
				spot.Z = z;
				return spot;
			}
			Logger.Debug("No walkable spot in scene {0} for a spawn: skipped.", scene.SceneSNO.Name);
			return null;
		}

		// Nobody waits for a hero who steps off a waypoint or the ferry. Retail's dock in Wortham is empty; the fight starts past
		// the first house.
		private static bool HeroesArriveAt(World world, Vector3D spot)
		{
			var around = new Core.Types.Misc.Circle(spot.X, spot.Y, 60f);
			return world.QuadTree.Query<Waypoint>(around).Count > 0 ||
				world.SNO == WorldSno.trout_townattack && world.QuadTree.Query<InteractiveNPC>(around).Any(npc => npc.SNO == ActorSno._ferryman);
		}

		public uint LoadActor(SNOHandle actorHandle, PRTransform location, World world, TagMap tagMap, MonsterType monsterType = MonsterType.Default, int groupId = 0)
		{
			try
			{
				var actorSno = (ActorSno)actorHandle.Id;
				if (location.Vector3D == null) return 0;
				if (HeroesArriveAt(world, location.Vector3D) ||
				    world.QuadTree
					    .Query<Portal>(new Core.Types.Misc.Circle(location.Vector3D.X, location.Vector3D.Y, 5f)).Count >
				    0)
				{
					Logger.Debug("Load actor {0} ignored - waypoint nearby.", actorSno);
					return 0;
				}

				var actor = ActorFactory.Create(world, actorSno, tagMap);

				switch (monsterType)
				{
					case MonsterType.Champion:
						actor = new Champion(world, actorSno, tagMap);
						actor.GroupId = groupId;
						break;
					case MonsterType.Elite:
						actor = new Rare(world, actorSno, tagMap);
						actor.GroupId = groupId;
						break;
					case MonsterType.EliteMinion:
						actor = new RareMinion(world, actorSno, tagMap);
						actor.GroupId = groupId;
						break;
				}

				if (actor == null)
				{
					if (actorSno != ActorSno.__NONE)
						Logger.Warn("ActorFactory did not load actor {0}", actorHandle);
					return 0;
				}

				actor.RotationW = location.Quaternion.W;
				actor.RotationAxis = location.Quaternion.Vector3D;
				actor.EnterWorld(location.Vector3D);
				return actor.GlobalID;
			}
			catch (Exception ex)
			{
				Logger.Error("Error loading actor {0} at {1}: {2}", actorHandle.Id, location, ex.Message);
				return 0;
			}
		}

		public void LazyLoadActor(SNOHandle actorHandle, PRTransform location, World world, TagMap tagMap, MonsterType monsterType = MonsterType.Default)
		{
			var actorSno = (ActorSno)actorHandle.Id;
			if (location.Vector3D == null) return;
			if (HeroesArriveAt(world, location.Vector3D) ||
				world.QuadTree.Query<Portal>(new DiIiS_NA.GameServer.Core.Types.Misc.Circle(location.Vector3D.X, location.Vector3D.Y, 40f)).Count > 0)
			{
				Logger.Debug("Load actor {0} ignored - waypoint nearby.", actorSno);
				return;
			}

			ActorFactory.LazyCreate(world, actorSno, tagMap, location.Vector3D, ((actor, spawn_pos) =>
			{
                switch (monsterType)
                {
                    case MonsterType.Champion:
                        actor = new Champion(world, actorSno, tagMap);
                        break;
                    case MonsterType.Elite:
                        actor = new Rare(world, actorSno, tagMap);
                        break;
                    case MonsterType.EliteMinion:
                        actor = new RareMinion(world, actorSno, tagMap);
                        break;
                }

                if (actor == null)
				{
					if (actorSno != ActorSno.__NONE)
						Logger.Warn("ActorFactory did not load actor {0}", actorSno);
				}
				else
				{
					actor.RotationW = location.Quaternion.W;
					actor.RotationAxis = location.Quaternion.Vector3D;
					actor.EnterWorld(spawn_pos);
				}
			}));
		}

		public enum MonsterType
		{
			Default,
			Champion,
			Elite,
			EliteMinion
		}

		private Vector3D FindSubScenePosition(SceneChunk sceneChunk)
		{
			var mpqScene = MPQStorage.Data.Assets[SNOGroup.Scene][sceneChunk.SNOHandle.Id].Data as DiIiS_NA.Core.MPQ.FileFormats.Scene;

			foreach (var markerSet in mpqScene.MarkerSets)
			{
				var mpqMarkerSet = MPQStorage.Data.Assets[SNOGroup.MarkerSet][markerSet].Data as MarkerSet;
				foreach (var marker in mpqMarkerSet.Markers)
					if (marker.Type == MarkerType.SubScenePosition)
						return marker.PRTransform.Vector3D;
			}
			return null;
		}
	}
}
