using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	/// <summary>
	/// Random side dungeons whose layout data the installed game lacks: no DRLG container in the world database
	/// and no DRLG tiles in the world asset (#99). Their tile lists are built from their tileset's scenes, which
	/// follow the stored tilesets' naming: &lt;tileset&gt;_&lt;exits&gt;_01 (one exit: dead end, more: path),
	/// _&lt;exit&gt;_Entrance_01, _&lt;exit&gt;_DungeonStone_Exit_01, _Filler_01.
	/// </summary>
	public static class SyntheticTilesets
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		const string BogCave = "x1_BogCave_";
		const string ZoltRandom = "a2dun_Zolt_Random_";

		static readonly Dictionary<WorldSno, string> Tilesets = new()
		{
			[WorldSno.x1_bogcave_random01] = BogCave,
			[WorldSno.x1_bogcave_random02] = BogCave,
			[WorldSno.x1_bogcave_random01_b] = BogCave,
			[WorldSno.x1_bogcave_random02_b] = BogCave,
			[WorldSno.x1_bogcave_random_connector] = BogCave,
			[WorldSno.a2dun_portalroulette_a] = ZoltRandom,
			[WorldSno.a2dun_zolt_random_portalroulette_02] = ZoltRandom,
		};

		/// <summary>Cellars whose world lists no scene, built from the scene of their name.</summary>
		static readonly HashSet<WorldSno> Named = new()
		{
			WorldSno.caout_mine_abandoned_cellara, WorldSno.caout_oasis_cellar_d_refugeecellar,
		};

		/// <summary>Cellars built from their own fixed scene list (no usable tile, see GenerateRandomDungeon). Their
		/// portal out leads nowhere else: it took the hero back to the cellar's own entrance.</summary>
		static readonly HashSet<WorldSno> Listed = new()
		{
			WorldSno.caout_oasis_randomcellar_1, WorldSno.caout_oasis_randomcellar_2, WorldSno.caout_oasis_randomcellar_3,
			WorldSno.caout_oasis_randomcellar_4, WorldSno.caout_stingingwinds_randomcellar_1,
		};

		public static bool IsTileset(WorldSno world) => Tilesets.ContainsKey(world);

		/// <summary>The spawn table (SpawnGenerator, by level area) a tileset's dungeons borrow: none of their own
		/// level areas has one. The bog caves take the Blood Marsh's, the Portal Roulette the Storm Halls' (the
		/// Archives of Zoltun Kulle, built from the same tiles).</summary>
		public static int? SpawnTable(WorldSno world) => !Tilesets.TryGetValue(world, out var prefix) ? null
			: prefix == BogCave ? 258142
			: prefix == ZoltRandom ? 19798
			: null;

		/// <summary>Worlds this class builds: their portals lead back through the one taken in.</summary>
		public static bool Covers(WorldSno world) => Tilesets.ContainsKey(world) || Named.Contains(world) || Listed.Contains(world);

		/// <summary>The scene the world is named after: caOut_Mine_Abandoned_CellarA, or caOut_Oasis_Cellar_D for
		/// caOut_Oasis_Cellar_D_RefugeeCellar. Null when there is none.</summary>
		public static int? NamedScene(string worldName)
		{
			int? best = null;
			var length = 0;
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
				if (asset.Name.Length > length && worldName.StartsWith(asset.Name, StringComparison.OrdinalIgnoreCase) &&
				    (worldName.Length == asset.Name.Length || worldName[asset.Name.Length] == '_'))
				{
					best = id;
					length = asset.Name.Length;
				}
			return best;
		}

		/// <summary>The level area a loaded portal into the world names, else the one named after the world.</summary>
		public static int LevelAreaFor(Game game, WorldSno world, string worldName) => game.Worlds
			.SelectMany(w => w.Portals).Select(p => p.Destination)
			.FirstOrDefault(d => d?.WorldSNO == (int)world && d.DestLevelAreaSNO > 0)?.DestLevelAreaSNO ?? LevelAreaNamed(worldName);

		public sealed class Layout
		{
			/// <summary>Entrances, exits, paths, dead ends, fillers: the order DRLGGenerateProcess reads them in.</summary>
			public List<List<DRLGEmuScene>> Containers;
			public long Range;
		}

		static readonly Regex Nav = new("^[NSEW]+$", RegexOptions.IgnoreCase);
		static readonly Regex Number = new("^[0-9]+$");

		/// <summary>The world's tile lists, or null when it isn't covered or its tileset can't make a level.</summary>
		public static Layout Build(WorldSno world, string worldName)
		{
			if (!Tilesets.TryGetValue(world, out var prefix)) return null;
			var connector = worldName.EndsWith("_Connector", StringComparison.OrdinalIgnoreCase);
			var levelArea = LevelAreaNamed(worldName);
			var lists = Enumerable.Range(0, 5).Select(_ => new List<DRLGEmuScene>()).ToList();
			float size = 0;
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
			{
				if (!asset.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
				var kind = Kind(asset.Name.Substring(prefix.Length).Split('_'), connector);
				if (kind < 0) continue;
				lists[kind].Add(new DRLGEmuScene(id, -1, -1, levelArea) { Asset = asset });
				if (kind == 2 && asset.Data is DiIiS_NA.Core.MPQ.FileFormats.Scene scene)
					size = Math.Max(size, scene.NavMesh.SquaresCountX * 2.5f); // nav cells are 2.5 units: a 96-cell tile is 240
			}
			if (lists[0].Count == 0 || lists[1].Count == 0 || lists[2].Count == 0 || lists[3].Count == 0 || size <= 0)
			{
				Logger.Error("Synthetic tileset {0} for {1}: entrances {2}, exits {3}, paths {4}, dead ends {5}, size {6}: not enough to build a level.",
					prefix, world, lists[0].Count, lists[1].Count, lists[2].Count, lists[3].Count, size);
				return null;
			}
			var range = (long)Math.Round(size / 10f) * 10;
			Logger.Info("Synthetic tileset {0} for {1}: level area {2}, entrances {3}, exits {4}, paths {5}, dead ends {6}, fillers {7}, range {8}.",
				prefix, world, levelArea, lists[0].Count, lists[1].Count, lists[2].Count, lists[3].Count, lists[4].Count, range);
			return new Layout { Containers = lists, Range = range };
		}

		/// <summary>0 entrance, 1 exit, 2 path, 3 dead end, 4 filler, -1 not a tile of a generated level.</summary>
		static int Kind(string[] t, bool connector)
		{
			if (t.Length == 2 && t[0].Equals("Filler", StringComparison.OrdinalIgnoreCase) && Number.IsMatch(t[1])) return 4;
			if (!Nav.IsMatch(t[0])) return -1;
			var rest = string.Join("_", t.Skip(1)).ToLowerInvariant();
			if (rest is "" || Number.IsMatch(rest)) return t[0].Length == 1 ? 3 : 2;
			if (t[0].Length != 1) return -1; // events and specials (x1_BogCave_NS_Event_01)
			if (Regex.IsMatch(rest, "^entrance_[0-9]+$")) return 0;
			// A connector level leads on to the next one; the others end on a dungeon stone back out.
			if (connector ? Regex.IsMatch(rest, "^exit_[0-9]+_connector$") : Regex.IsMatch(rest, "^dungeonstone_exit_[0-9]+$")) return 1;
			return -1;
		}

		/// <summary>The level area named after the world (x1_BogCave_Random01, A2_dun_PortalRoulette_A for a2dun_PortalRoulette_A).</summary>
		static int LevelAreaNamed(string worldName)
		{
			static string Flat(string s) => Regex.Replace(s, "[^a-z0-9]", "", RegexOptions.IgnoreCase).ToLowerInvariant();
			var flat = Flat(worldName);
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.LevelArea])
				if (Flat(asset.Name) == flat) return id;
			// Else the longest one that, without its act prefix, starts the world's name (A2_caOut_Mine_Abandoned_Cellar
			// for caOut_Mine_Abandoned_CellarA).
			var best = -1;
			var length = 0;
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.LevelArea])
			{
				var name = Regex.Replace(Flat(asset.Name), "^a[0-9x]", "");
				if (name.Length > Math.Max(length, 12) && flat.StartsWith(name)) { best = id; length = name.Length; }
			}
			return best;
		}

		/// <summary>Where the way out of a side dungeon lands: the starting point beside the portal taken in, or, when
		/// none stands close (the Blood Marsh's cave mouths), a walkable spot beside that portal.</summary>
		public sealed record ReturnSpot(World World, StartingPoint Point, Core.Types.Math.Vector3D Position);

		static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, ReturnSpot> returnSpots = new();

		/// <summary>Where the way out of <paramref name="dungeon"/> lands, after the hero took a portal into it.</summary>
		public static ReturnSpot ReturnTo(World dungeon) => returnSpots.TryGetValue(dungeon, out var spot) ? spot : null;

		/// <summary>Back out at a loaded portal that leads in, until the hero takes one (<see cref="Through"/>).
		/// Null when no loaded world has such a portal.</summary>
		public static ResolvedPortalDestination WayBack(Game game, WorldSno world) => game.Worlds
			.Where(w => w.SNO != world)
			.SelectMany(w => w.Portals.Where(p => p.Destination?.WorldSNO == (int)world))
			.Select(p => Through(p, null)).FirstOrDefault(d => d != null);

		/// <summary>Back out at this portal: its world, its scene's level area, and the starting point beside it, else
		/// a walkable spot beside it (untagged). Null when it has neither close by.</summary>
		public static ResolvedPortalDestination Through(Portal portal, World dungeon)
		{
			static float Distance(Actor a, Actor b) => ActorSystem.Movement.MovementHelpers.GetDistance(a.Position, b.Position);
			var point = portal.World.StartingPoints.Where(sp => Distance(sp, portal) < 40f)
				.OrderBy(sp => Distance(sp, portal)).FirstOrDefault();
			// A cave mouth has no starting point near it. Left without a way back, the dungeon's exits fell through to
			// SmartExitGenerate, which picks the hero's own world: the way out of the bog cave connector led back into it.
			var position = point?.Position ?? portal.World.NearestWalkable(portal.Position.X, portal.Position.Y, 5f, 40f);
			if (position == null) return null;
			if (dungeon != null) returnSpots.AddOrUpdate(dungeon, new ReturnSpot(portal.World, point, position));
			var area = portal.CurrentScene?.Specification?.SNOLevelAreas?.FirstOrDefault(a => a != -1) ?? -1;
			return new ResolvedPortalDestination { WorldSNO = (int)portal.World.SNO, DestLevelAreaSNO = area, StartingPointActorTag = point?.TargetId ?? -1 };
		}
	}
}
