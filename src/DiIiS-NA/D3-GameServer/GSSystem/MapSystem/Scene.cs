using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Collision;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Scene;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Scene;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using DiIiS_NA.D3_GameServer;
using Actor = DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor;

namespace DiIiS_NA.GameServer.GSSystem.MapSystem
{
	public sealed class Scene : WorldObject
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public static readonly Dictionary<int, List<Marker>> PreCachedMarkers = new Dictionary<int, List<Marker>>();

		/// <summary>
		/// Markers the Darkening of Tristram event adds to scenes it shares with other worlds (marker sets labelled
		/// "p43_..."): its portals, start points and lava pools belong to its own worlds only (#245).
		/// </summary>
		public static readonly Dictionary<int, List<Marker>> EventMarkers = new();
		private const string EventLabel = "p43_", EventWorlds = "p43_ad_";

		/// <summary>
		/// Markers of the "(UberBoss)" sets: the Infernal Machine's bosses, their trigger and gate. Act III's battlefield
		/// has them too, in every game mode, but they belong to the uber realms only (#365).
		/// </summary>
		public static readonly Dictionary<int, List<Marker>> UberMarkers = new();
		private const string UberLabel = "(UberBoss)";

		// Only the label of the marker set, "<scene> (Set Dungeons)", says that its markers belong to Adventure Mode:
		// few of them carry the AdventureModeOnly tag themselves (#365).
		private static readonly string[] AdventureLabels =
			{ "Set Dungeon", "SetDung_", "Adventure Mode", "AdventureMode", "- Adventure", "Open World", "OpenWorld" };

		private static bool IsAdventureMarkerSet(string name)
		{
			var label = name.IndexOf(" (", StringComparison.Ordinal);
			return label >= 0 && AdventureLabels.Any(l => name.IndexOf(l, label, StringComparison.OrdinalIgnoreCase) >= 0);
		}

		// Bastion's Keep has each vendor twice on one spot, Act III's and Act IV's, for Adventure Mode to keep Act IV's: the data tags
		// Act III's miner and fence StoryModeOnly, but misses the collector (#399).
		private static void TagKeepCollector(List<Marker> markers)
		{
			if (markers.All(m => m.SNOHandle.Id != (int)ActorSno._a4_uniquevendor_collector_intown_01)) return;
			foreach (var marker in markers.Where(m => m.SNOHandle.Id == (int)ActorSno._a3_uniquevendor_collector_intown_01 && !m.TagMap.ContainsKey(MarkerKeys.StoryModeOnly)))
				marker.TagMap.Add(MarkerKeys.StoryModeOnly, new TagMapEntry(0, MarkerKeys.StoryModeOnly.ID, 1, null));
		}

		// Where a scene has a story and an Adventure Mode version of an actor, live's data tags the story one StoryModeOnly.
		// Two events of Act V's battlefields, "(Demons)" and "(Forgotten War)", miss the tag and got both in Adventure Mode.
		private static void TagStoryTwins(List<Marker> markers, List<Marker> adventureMarkers)
		{
			foreach (var marker in markers.Except(adventureMarkers))
			{
				var at = marker.PRTransform.Vector3D;
				if (!marker.TagMap.ContainsKey(MarkerKeys.StoryModeOnly) && adventureMarkers.Any(twin => twin.Type == marker.Type &&
						twin.SNOHandle.Id == marker.SNOHandle.Id && twin.PRTransform.Vector3D.DistanceSquared(ref at) < 1f))
					marker.TagMap.Add(MarkerKeys.StoryModeOnly, new TagMapEntry(0, MarkerKeys.StoryModeOnly.ID, 1, null));
			}
		}

		/// <summary>
		/// Markers of an event's sets, by scene, with the worlds that load them. Live's world rules pick the labels of a world;
		/// the client data lacks all but a few old Act I rules, so every world got every set of its scenes (#391).
		/// </summary>
		public static readonly Dictionary<int, List<(string[] Worlds, List<Marker> Markers)>> BoundMarkers = new();

		private static readonly string[] Nowhere = Array.Empty<string>(), Rifts = { "x1_lr_" }, DateDungeon = { "p2_datedungeon_" },
			Scoundrel = { "p2_scoundrelevent", "x1_westm_scoundrelevent" }, Darkening = { EventWorlds }, AncientCity = { "x1_p4_forest_" };

		// Label: the start of the names of its worlds.
		private static readonly Dictionary<string, string[]> LabelWorlds = new(StringComparer.OrdinalIgnoreCase)
		{
			["Date"] = DateDungeon, ["DateDungeon"] = DateDungeon, ["DateEvent"] = DateDungeon, ["P2_DateDungeon_Event"] = DateDungeon,
			["Scoundrel"] = Scoundrel, ["Scoundrel2"] = Scoundrel, ["Scoundrel Event"] = Scoundrel, ["Scoundrel Event Entrance"] = Scoundrel,
			["ScoundrelEvent"] = Scoundrel, ["ScoundrelEvent02"] = Scoundrel, ["ScoundrelEvent2"] = Scoundrel,
			["ScoundrelJailEvent"] = Scoundrel, ["ScoundrelLighting"] = Scoundrel,
			// These still have a rule. Leoric's ruined tower in the Highlands has the event's entrance under the same label.
			["Tower of Power"] = new[] { "a1trdun_cath_tower_of_power", "trout_town" },
			["Event_Tower_Of_Power"] = new[] { "a1trdun_cath_tower_of_power" },
			["TemplarIntro"] = new[] { "a1trdun_level05_templar" },
			["NoCrown"] = new[] { "trdun_crypt_falsepassage_" },
			["PvP Starts"] = new[] { "pvp_" },
			// Side dungeons of the Darkening of Tristram whose sets miss the "p43_" of its others.
			["TheCurseOfKingLeoric"] = Darkening, ["HallsOfTheBlind"] = Darkening, ["ChamberOfBone"] = Darkening,
			["JarOfCows"] = new[] { "x1_lr_tileset_event_crypt_udderchaos", "x1_lr_tileset_crypt_small_udderchaos" },
			["Ancient City Adventure"] = AncientCity, ["Ancient Lich Adventure"] = AncientCity,
			// "Loot run" is the data's name for a rift. The Blood Marsh has its exits to the Catacombs in such sets only.
			["LootRun"] = new[] { "x1_lr_", "x1_bog_01" },
			["Loot Run"] = Rifts, ["LootRuns"] = Rifts, ["LootRun Exit"] = Rifts, ["LootRunDoor"] = Rifts,
			// No world, quest or bounty of the game data has these.
			["ShenAdventure"] = Nowhere, ["ShenAdventure2"] = Nowhere, ["MysticEntrance"] = Nowhere, ["TimedDungeon"] = Nowhere, ["Disabled"] = Nowhere,
		};

		// What stands in a scene without its cellar or event, and the label of that one: live loads one or the other. Here the
		// cellar or event always loads; a rift has no cellar behind the door.
		private static readonly Dictionary<string, (string[] Instead, string[] Worlds)> Fallbacks = new(StringComparer.OrdinalIgnoreCase)
		{
			["NoCellar"] = (new[] { "Cellar", "Vendor_Collector" }, Rifts),
			["NoRandomCellar"] = (new[] { "RandomCellar", "RandonCellar" }, Rifts),
			["WestNoCellar"] = (new[] { "WestCellar" }, Rifts),
			["EastNoCellar"] = (new[] { "EastCellar" }, Rifts),
			["Closed Cellar"] = (new[] { "Oasis Cellars A", "Zakarwa Merchant" }, Rifts),
			["NoEvent"] = (new[] { "FireGrateEvent", "The Descent Event", "Scare Zombie Event" }, Nowhere),
		};

		// The houses of Westmarch's events share their scenes with the rifts, where only the general encounters belong. By id:
		// both kinds are labelled alike.
		private static readonly Dictionary<int, string[]> SetWorlds = new()
		{
			[294635] = new[] { "x1_westm_int_rescue_guards_01" },
			[321957] = new[] { "x1_westm_int_gen_a_01_captainstokely" },
			[336243] = new[] { "x1_westm_int_gen_a_03_kingevent01" },
			[336841] = new[] { "x1_westm_int_gen_b_02_kingevent02" }, [356841] = new[] { "x1_westm_int_gen_b_02_kingevent02" },
			[336904] = new[] { "x1_westm_int_gen_a_04_kingevent03" },
			[302894] = new[] { "x1_westm_int_gen_a_01zombiesorcerer" },
			[294383] = Rifts, [289269] = Rifts, [331290] = Rifts, [362011] = Rifts, [362006] = Rifts,
		};

		private static string LabelOf(string set)
		{
			set = set.TrimEnd();
			var start = set.LastIndexOf('(');
			return start >= 0 && set.EndsWith(')') ? set[(start + 1)..^1].Trim() : "";
		}

		// The worlds a labelled set is bound to, null for one that loads with its scene.
		private static string[] WorldsOf(int set, string label, IEnumerable<string> sceneLabels)
		{
			if (SetWorlds.TryGetValue(set, out var bound)) return bound;
			if (LabelWorlds.TryGetValue(label, out var worlds)) return worlds;
			return Fallbacks.TryGetValue(label, out var fallback) && sceneLabels.Any(l => fallback.Instead.Contains(l, StringComparer.OrdinalIgnoreCase))
				? fallback.Worlds : null;
		}

		/// <summary>The markers a scene has in a world: its own, then those only that world's kind gets.</summary>
		public static List<Marker> MarkersIn(WorldSno world, int scene, out int own)
		{
			own = 0;
			if (!PreCachedMarkers.TryGetValue(scene, out var markers)) return new();
			var name = world.ToString();
			if (BoundMarkers.TryGetValue(scene, out var bound))
				markers = markers.Concat(bound.Where(b => b.Worlds.Any(w => name.StartsWith(w, StringComparison.Ordinal))).SelectMany(b => b.Markers)).ToList();
			own = markers.Count;
			if (name.StartsWith(EventWorlds) && EventMarkers.TryGetValue(scene, out var eventMarkers))
				markers = markers.Concat(eventMarkers).ToList();
			if (world.IsUberWorld() && UberMarkers.TryGetValue(scene, out var uberMarkers))
				markers = markers.Concat(uberMarkers).ToList();
			return markers;
		}

		public SNOHandle SceneSNO { get; private set; }

		public int SceneGroupSNO { get; set; }

		public DiIiS_NA.Core.MPQ.FileFormats.Scene SceneData
		{
			get
			{
				if (!MPQStorage.Data.Assets[SNOGroup.Scene].ContainsKey(SceneSNO.Id))
					Logger.Debug("AssetsForScene not found in MPQ Storage:Scene:{0}, Asset:{1}", SNOGroup.Scene, SceneSNO.Id);
				return MPQStorage.Data.Assets[SNOGroup.Scene][SceneSNO.Id].Data as DiIiS_NA.Core.MPQ.FileFormats.Scene;
			}
		}
		public int TileType { get; set; }

		public List<Scene> Subscenes { get; private set; }

		public Scene Parent;

		public uint ParentChunkID
		{
			get { return (Parent != null) ? Parent.GlobalID : 0xFFFFFFFF; }
		}

		public bool MiniMapVisibility { get; set; }

		public SceneSpecification Specification { get; set; }

		public int[] AppliedLabels;

		public int[] Field8;

		public PRTransform Transform
		{
			get { return new PRTransform { Quaternion = new Quaternion { W = RotationW, Vector3D = RotationAxis }, Vector3D = Position }; }
		}

		public AABB AABBBounds
		{
			get
			{
				return SceneData.AABBBounds;
			}
		}
		public AABB AABBMarketSetBounds
		{
			get
			{
				return SceneData.AABBMarketSetBounds;
			}
		}

		public DiIiS_NA.Core.MPQ.FileFormats.Scene.NavMeshDef NavMesh
		{
			get
			{
				return SceneData.NavMesh;
			}
		}

		private bool? _hasWalkableNavMesh;
		public bool HasWalkableNavMesh => _hasWalkableNavMesh ??= NavMesh?.Squares?.Any(q =>
			(q.Flags & DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk) != 0) == true;

		public List<int> MarkerSets
		{
			get
			{
				return SceneData.MarkerSets;
			}
		}

		public string LookLink
		{
			get
			{
				return SceneData.LookLink;
			}
		}

		public bool Populated = false;

		public DiIiS_NA.Core.MPQ.FileFormats.Scene.NavZoneDef NavZone
		{
			get
			{
				return SceneData.NavZone;
			}
		}

		public List<PRTransform>[] GizmoSpawningLocations { get; private set; }

		public Scene(World world, Vector3D position, int snoId, Scene parent)
			: base(world, world.NewSceneID)
		{
			SceneSNO = new SNOHandle(SNOGroup.Scene, snoId);
			Parent = parent;
			Subscenes = new List<Scene>();
			Scale = 1.0f;
			AppliedLabels = Array.Empty<int>();
			Field8 = Array.Empty<int>();
			Size = new Size(NavZone.V0.X * (int)NavZone.Float0, NavZone.V0.Y * (int)NavZone.Float0);
			Position = position;
			World.AddScene(this);
		}

		#region range-queries

		public List<Player> Players
		{
			get { return GetObjects<Player>(); }
		}

		public bool HasPlayers
		{
			get { return Players.Count > 0; }
		}

		public List<Actor> Actors
		{
			get { return GetObjects<Actor>(); }
		}

		public bool HasActors
		{
			get { return Actors.Count > 0; }
		}

		public List<T> GetObjects<T>() where T : WorldObject
		{
			return World.QuadTree.Query<T>(Bounds);
		}

		#endregion

		#region actor-loading

		public void LoadMarkers([CallerMemberName] string memberName = "", [CallerFilePath] string filePath = "", [CallerLineNumber] int lineNumber = 0)
		{
			GizmoSpawningLocations = new List<PRTransform>[26];

			var markers = MarkersIn(World.SNO, SceneSNO.Id, out var ownMarkers);

			for (var i = 0; i < markers.Count; i++)
			{
				var marker = markers[i];
				switch (marker.Type)
				{
					case MarkerType.Actor:
						if ((ActorSno)marker.SNOHandle.Id == ActorSno.__NONE)
						{
							var path = Path.GetFileName(filePath);
							Logger.Trace($"$[underline red on white]$Actor asset not found$[/]$, Method: $[olive]${memberName}()$[/]$ - $[underline white]${memberName}() in {path}:{lineNumber}$[/]$");
							continue;
						}
						var actor = ActorFactory.Create(World, (ActorSno)marker.SNOHandle.Id, marker.TagMap);
						if (actor == null) continue;
						if (World.SNO == WorldSno.a3_battlefields_02 && SceneSNO.Id == 145392 && actor is StartingPoint) continue;
						if (World.SNO == WorldSno.x1_westm_intro && SceneSNO.Id == 311310 && actor is StartingPoint) continue;

						var position = marker.PRTransform.Vector3D + Position;
						actor.RotationW = marker.PRTransform.Quaternion.W;
						actor.RotationAxis = marker.PRTransform.Quaternion.Vector3D;
						actor.AdjustPosition = false;
						if (actor is ActorSystem.Environment scenery) scenery.ClientBuilt = i < ownMarkers;
						var openWorld = World.Game.CurrentAct == 3000 || World.Game.IsCurrentOpenWorld;
						if (StartsHiddenActors.Hides(World.SNO, actor.SNO, marker.TagMap, openWorld)) actor.HideFromPlayers();
						actor.EnterWorld(position);
						break;

					case MarkerType.Encounter:
						try
						{
							var encounter = marker.SNOHandle.Target as Encounter;

							var selected = RandomHelper.RandomItem(encounter.Spawnoptions, x => x.Probability);

                            if ((ActorSno)selected.SNOSpawn == ActorSno.__NONE) continue;

                            if (!MPQStorage.Data.Assets[SNOGroup.Actor].ContainsKey(selected.SNOSpawn))
                            {
                                Logger.Debug($"[Encounter] Ignoring SNO {selected.SNOSpawn} (no asset)");
                                continue;
                            }

                            var actor2 = ActorFactory.Create(World, (ActorSno)selected.SNOSpawn, marker.TagMap);
                            if (actor2 == null) continue;

                            var position2 = marker.PRTransform.Vector3D + Position;
							actor2.RotationW = marker.PRTransform.Quaternion.W;
							actor2.RotationAxis = marker.PRTransform.Quaternion.Vector3D;
							actor2.AdjustPosition = false;
							actor2.EnterWorld(position2);
						}
						catch { }

						break;

					default:
						if ((int)marker.Type >= (int)MarkerType.GizmoLocationA && (int)marker.Type <= (int)MarkerType.GizmoLocationZ)
						{
							int index = (int)marker.Type - 50;

							GizmoSpawningLocations[index] ??= new List<PRTransform>();

							GizmoSpawningLocations[index].Add(new PRTransform(marker.PRTransform.Quaternion, marker.PRTransform.Vector3D + Position));
						}
						break;

				}
			}
		}

		private readonly struct MarkerDedupKey : IEquatable<MarkerDedupKey>
		{
			private readonly MarkerType _type;
			private readonly int _snoId;
			private readonly string _name;
			private readonly float _x, _y, _z;
			private readonly TagMap _tags;
			private readonly int _hash;

			public MarkerDedupKey(Marker marker)
			{
				_type = marker.Type;
				_snoId = marker.SNOHandle.Id;
				_name = marker.Name;
				var v = marker.PRTransform.Vector3D;
				_x = v.X;
				_y = v.Y;
				_z = v.Z;
				_tags = marker.TagMap;
				_hash = HashCode.Combine(_type, _snoId, _name, _x, _y, _z, _tags?.StructuralHashCode() ?? 0);
			}

			public bool Equals(MarkerDedupKey other) =>
				_type == other._type &&
				_snoId == other._snoId &&
				_x == other._x && _y == other._y && _z == other._z &&
				string.Equals(_name, other._name, StringComparison.Ordinal) &&
				(_tags == null ? other._tags == null : _tags.StructuralEquals(other._tags));

			public override bool Equals(object obj) => obj is MarkerDedupKey other && Equals(other);
			public override int GetHashCode() => _hash;
		}

		public static void PreCacheMarkers()
		{
			var sceneAssets = MPQStorage.Data.Assets[SNOGroup.Scene].Values.ToArray();
			var sceneMarkerSets = new (int SnoId, List<int> MarkerSets)[sceneAssets.Length];
			var neededMarkerSets = new ConcurrentDictionary<int, byte>();

			Parallel.For(0, sceneAssets.Length, i =>
			{
				if (sceneAssets[i] is not MPQAsset mpqAsset || mpqAsset.MpqFile == null || mpqAsset.MpqFile.Size == 0)
					return;
				try
				{
					var sets = DiIiS_NA.Core.MPQ.FileFormats.Scene.ReadMarkerSets(mpqAsset.MpqFile, out var snoId);
					sceneMarkerSets[i] = (snoId, sets);
					for (int j = 0; j < sets.Count; j++)
						neededMarkerSets.TryAdd(sets[j], 0);
				}
				catch (Exception e)
				{
					Logger.FatalException(e, "Bad MPQ detected, failed reading scene marker sets: {0}", mpqAsset.FileName);
				}
			});

			var markerSetAssets = MPQStorage.Data.Assets[SNOGroup.MarkerSet];
			var markerSetIds = neededMarkerSets.Keys.ToArray();
			var parsedMarkerSets = new ConcurrentDictionary<int, List<Marker>>();
			Parallel.ForEach(markerSetIds, markerSetId =>
			{
				if (!markerSetAssets.TryGetValue(markerSetId, out var msAsset)) return;
				if (msAsset is not MPQAsset mpqMs || mpqMs.MpqFile == null || mpqMs.MpqFile.Size == 0) return;
				try
				{
					var markers = MarkerSet.ReadPreCacheMarkers(mpqMs.MpqFile);
					if (markers != null && markers.Count > 0)
						parsedMarkerSets[markerSetId] = markers;
				}
				catch (Exception e)
				{
					Logger.FatalException(e, "Bad MPQ detected, failed reading marker set: {0}", mpqMs.FileName);
				}
			});

			int duplicates = 0;
			var seen = new HashSet<MarkerDedupKey>();
			var seenSets = new HashSet<int>();
			PreCachedMarkers.EnsureCapacity(sceneAssets.Length);

			for (int i = 0; i < sceneMarkerSets.Length; i++)
			{
				var (snoId, sets) = sceneMarkerSets[i];
				if (sets == null) continue;

				if (!PreCachedMarkers.TryGetValue(snoId, out var sceneMarkers))
				{
					sceneMarkers = new List<Marker>();
					PreCachedMarkers.Add(snoId, sceneMarkers);
				}

				List<Marker> eventMarkers = null, uberMarkers = null;
				var adventureMarkers = new List<Marker>();
				seen.Clear();
				seenSets.Clear();
				var labels = sets.Where(markerSetAssets.ContainsKey).Select(s => LabelOf(markerSetAssets[s].Name)).ToList();
				var boundSets = new List<(string[] Worlds, List<Marker> Markers)>();
				for (int j = 0; j < sets.Count; j++)
				{
					int markerSet = sets[j];
					if (!seenSets.Add(markerSet)) continue;
					if (!parsedMarkerSets.TryGetValue(markerSet, out var markers)) continue;
					var target = sceneMarkers;
					if (markerSetAssets[markerSet].Name.Contains(EventLabel, StringComparison.OrdinalIgnoreCase))
						target = eventMarkers ??= new List<Marker>();
					else if (markerSetAssets[markerSet].Name.EndsWith(UberLabel, StringComparison.OrdinalIgnoreCase))
						target = uberMarkers ??= new List<Marker>();
					else if (WorldsOf(markerSet, LabelOf(markerSetAssets[markerSet].Name), labels) is { } worlds)
					{
						boundSets.Add((worlds, markers));
						continue;
					}
					var adventureOnly = IsAdventureMarkerSet(markerSetAssets[markerSet].Name);

					for (int k = 0; k < markers.Count; k++)
					{
						var marker = markers[k];
						if (!seen.Add(new MarkerDedupKey(marker))) { duplicates++; continue; }
						if (adventureOnly && !marker.TagMap.ContainsKey(MarkerKeys.AdventureModeOnly))
							marker.TagMap.Add(MarkerKeys.AdventureModeOnly, new TagMapEntry(0, MarkerKeys.AdventureModeOnly.ID, 1, null));
						if (adventureOnly) adventureMarkers.Add(marker);
						target.Add(marker);
					}
				}
				// After the others: a marker both have loads everywhere.
				var bound = boundSets.GroupBy(b => b.Worlds)
					.Select(g => (g.Key, g.SelectMany(b => b.Markers).Where(m => !seen.Contains(new MarkerDedupKey(m))).DistinctBy(m => new MarkerDedupKey(m)).ToList()))
					.Where(b => b.Item2.Count > 0).ToList();
				if (bound.Count > 0) BoundMarkers[snoId] = bound;
				if (eventMarkers != null) EventMarkers[snoId] = eventMarkers;
				if (uberMarkers != null) UberMarkers[snoId] = uberMarkers;
				if (adventureMarkers.Count > 0) TagStoryTwins(sceneMarkers, adventureMarkers);
				TagKeepCollector(sceneMarkers);
				if (sceneMarkers.Capacity != sceneMarkers.Count)
					sceneMarkers.TrimExcess();
			}
			if (duplicates > 0) Logger.Info("Skipped {0} duplicate scene markers.", duplicates);
		}

		#endregion

		#region scene revealing & unrevealing

		public bool IsRevealedToPlayer(Player player) => player.RevealedObjects.ContainsKey(GlobalID);

		protected override bool OnReveal(Player player)
		{
			lock (player.RevealSync)
			{
				if (player.RevealedObjects.ContainsKey(GlobalID)) return false;

				player.RevealedObjects.TryAdd(GlobalID, GlobalID);

				RevealSceneMessage message = RevealMessage(player);
				if (player.EventWeatherEnabled)
					message.SceneSpec.SNOWeather = 75198;

				player.InGameClient.SendMessage(message);
				player.InGameClient.SendMessage(MapRevealMessage(player));

				foreach (var sub in Subscenes)
					sub.Reveal(player);

				return true;
			}
		}

		protected override bool OnUnreveal(Player player)
		{
			lock (player.RevealSync)
			{
				if (!player.RevealedObjects.ContainsKey(GlobalID)) return false;

				foreach (var actor in Actors) actor.Unreveal(player);
				player.InGameClient.SendMessage(new DestroySceneMessage() { WorldID = World.GlobalID, SceneID = GlobalID });

				foreach (var subScene in Subscenes) subScene.Unreveal(player);

				player.RevealedObjects.TryRemove(GlobalID, out _);
				return true;
			}
		}

		#endregion

		#region scene-related messages

		// The scenes of caOUT_Town name no sound of their own. By their weather: the Desolate Sands (from P76_Boneyard, the
		// game's own copy of them) and the Dahlgur Oasis.
		private static readonly Dictionary<int, (int Music, int Ambient)> ActTwoSound = new()
		{
			[50484] = (192404, 200007), // Music_A2_SunderedCanyon_ext, AS_WAmb_act2_boneyard
			[50486] = (192397, 197949), // Music_A2_DhalgurOasis_any, WAmb_caOut_oasis
		};

		public RevealSceneMessage RevealMessage(Player plr)
		{
			SceneSpecification specification = Specification;
			if (World.DRLGEmuActive)
			{
				specification.SNOMusic = World.Environment.snoMusic;
				specification.SNOCombatMusic = -1;
				specification.SNOAmbient = World.Environment.snoAmbient;
				specification.SNOReverb = World.Environment.snoReverb;
				specification.SNOPresetWorld = (int)World.ClientSNO;
			}
			else if (World.Environment != null)
			{
				var (asset, area) = (World.Asset, specification.SNOLevelAreas[0]);
				specification.SNOWeather = asset.AreaWeather.Of(specification.SNOWeather, area, World.Environment.snoWeather);
				var (music, ambient) = World.SNO == WorldSno.caout_town && ActTwoSound.TryGetValue(specification.SNOWeather, out var sound)
					? sound : (World.Environment.snoMusic, World.Environment.snoAmbient);
				specification.SNOMusic = asset.AreaMusic.Of(specification.SNOMusic, area, music);
				specification.SNOCombatMusic = -1;
				specification.SNOAmbient = asset.AreaAmbient.Of(specification.SNOAmbient, area, ambient);
				specification.SNOReverb = World.Environment.snoReverb;
				specification.SNOPresetWorld = (int)World.ClientSNO;

			}
			else
			{
				specification.SNOMusic = -1;
				specification.SNOCombatMusic = -1;
				specification.SNOAmbient = -1;
				specification.SNOReverb = -1;
				if (specification.SNOWeather == -1)
					specification.SNOWeather = 0x00013220;
				specification.SNOPresetWorld = (int)World.ClientSNO;
			}

			if (World.Game.InGreaterRift(World))
				specification.SNOLevelAreas[0] = 332339;

			switch (World.SNO)
			{
				case WorldSno.p43_ad_oldtristram: specification.SNOLevelAreas[0] = 455466; break;
				case WorldSno.p43_ad_cathedral_level_01: specification.SNOLevelAreas[0] = 452986; break;
				case WorldSno.p43_ad_cathedral_level_02: specification.SNOLevelAreas[0] = 452988; break;
				case WorldSno.p43_ad_cathedral_level_03: specification.SNOLevelAreas[0] = 452989; break;
				case WorldSno.p43_ad_cathedral_level_04: specification.SNOLevelAreas[0] = 452990; break;
				case WorldSno.p43_ad_catacombs_level_05: specification.SNOLevelAreas[0] = 452992; break;
				case WorldSno.p43_ad_catacombs_level_06: specification.SNOLevelAreas[0] = 452993; break;
				case WorldSno.p43_ad_catacombs_level_07: specification.SNOLevelAreas[0] = 452994; break;
				case WorldSno.p43_ad_catacombs_level_08: specification.SNOLevelAreas[0] = 452995; break;
				case WorldSno.p43_ad_caves_level_09: specification.SNOLevelAreas[0] = 453001; break;
				case WorldSno.p43_ad_caves_level_10: specification.SNOLevelAreas[0] = 453007; break;
				case WorldSno.p43_ad_caves_level_11: specification.SNOLevelAreas[0] = 453006; break;
				case WorldSno.p43_ad_caves_level_12: specification.SNOLevelAreas[0] = 453005; break;
				case WorldSno.p43_ad_hell_level_13: specification.SNOLevelAreas[0] = 453009; break;
				case WorldSno.p43_ad_hell_level_14: specification.SNOLevelAreas[0] = 453011; break;
				case WorldSno.p43_ad_hell_level_15: specification.SNOLevelAreas[0] = 453012; break;
				case WorldSno.p43_ad_hell_level_16: specification.SNOLevelAreas[0] = 453441; break;
				case WorldSno.p43_ad_level02_sidedungeon_darkpassage: specification.SNOLevelAreas[0] = 453441; break;
				case WorldSno.p43_ad_level03_sidedungeon_leoricstomb: specification.SNOLevelAreas[0] = 453471; break;
				case WorldSno.p43_ad_level06_sidedungeon_chamberofbone: specification.SNOLevelAreas[0] = 453583; break;
				case WorldSno.p43_ad_abandonedfarmstead: specification.SNOLevelAreas[0] = 458256; break;
				case WorldSno.p43_ad_level15_sidedungeon_unholyaltar: specification.SNOLevelAreas[0] = 454209; break;
				default: break;
			}
			return new RevealSceneMessage
			{
				WorldID = World.GlobalID,
				SceneSpec = specification,
				ChunkID = GlobalID,
				Transform = Transform,
				SceneSNO = SceneSNO.Id,
				ParentChunkID = ParentChunkID,
				SceneGroupSNO = SceneGroupSNO,
				arAppliedLabels = AppliedLabels,
				snoActors = Field8,
				Vista = 0
			};
		}

		public MapRevealSceneMessage MapRevealMessage(Player plr)
		{
			if (SceneSNO.Id is 1904 or 33342 or 33343 or 33347 or 33348 or 33349 or 414798 or 161516 or 161510 or 185542
				or 161507 or 161513 or 185545 or 172892 or 172880 or 172868 or 172888 or 172876 or 172863 or 172884
				or 172872 or 172908 or 183555 or 183556 or 183557 or 183502 or 183505 or 183507 or 183519 or 183545
				or 183553 or 315706 or 311307 or 311295 or 313849 or 311316 or 313845 or 315710 or 311310 or 311298
				or 313853 or 311313 or 311301 or 313857
			   )
			{
				return new MapRevealSceneMessage
				{
					ChunkID = GlobalID,
					SceneSNO = SceneSNO.Id,
					Transform = Transform,
					WorldID = World.GlobalID,
					MiniMapVisibility = true
				};
			}

			return new MapRevealSceneMessage
			{
				ChunkID = GlobalID,
				SceneSNO = SceneSNO.Id,
				Transform = Transform,
				WorldID = World.GlobalID,
				MiniMapVisibility = GameModsConfig.Instance.Minimap.ForceVisibility
			};
		}

		#endregion

		public override string ToString()
		{
			return string.Format("[Scene] SNOId: {0} DynamicId: {1} Name: {2}", SceneSNO.Id, GlobalID, SceneSNO.Name);
		}
	}

	public enum SceneMiniMapVisibility
	{
		Hidden = 0,
		Revealed = 1,
		Visited = 2
	}
}
