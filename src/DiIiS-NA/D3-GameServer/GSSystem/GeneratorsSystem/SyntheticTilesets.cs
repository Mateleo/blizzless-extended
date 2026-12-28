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

		static readonly HashSet<WorldSno> Named = new()
		{
			WorldSno.caout_mine_abandoned_cellara, WorldSno.caout_oasis_cellar_d_refugeecellar,
		};

		static readonly HashSet<WorldSno> Listed = new()
		{
			WorldSno.caout_oasis_randomcellar_1, WorldSno.caout_oasis_randomcellar_2, WorldSno.caout_oasis_randomcellar_3,
			WorldSno.caout_oasis_randomcellar_4, WorldSno.caout_stingingwinds_randomcellar_1,
		};

		public static bool IsTileset(WorldSno world) => Tilesets.ContainsKey(world);

		public static int? SpawnTable(WorldSno world) => !Tilesets.TryGetValue(world, out var prefix) ? null
			: prefix == BogCave ? 258142
			: prefix == ZoltRandom ? 19798
			: null;

		public static bool Covers(WorldSno world) => Tilesets.ContainsKey(world) || Named.Contains(world) || Listed.Contains(world) || WestmarchHouses.Of(world) != null;

		public static int? NamedScene(WorldSno world, string worldName)
		{
			if (WestmarchHouses.Of(world) is { } house) return house.Scene;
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

		public static int LevelAreaFor(Game game, WorldSno world, string worldName) => WestmarchHouses.Of(world)?.LevelArea ?? game.Worlds
			.SelectMany(w => w.Portals).Select(p => p.Destination)
			.FirstOrDefault(d => d?.WorldSNO == (int)world && d.DestLevelAreaSNO > 0)?.DestLevelAreaSNO ?? LevelAreaNamed(worldName);

		public sealed class Layout
		{
			public List<List<DRLGEmuScene>> Containers;
			public long Range;
		}

		static readonly Regex Nav = new("^[NSEW]+$", RegexOptions.IgnoreCase);
		static readonly Regex Number = new("^[0-9]+$");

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
					size = Math.Max(size, scene.NavMesh.SquaresCountX * 2.5f);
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

		static int Kind(string[] t, bool connector)
		{
			if (t.Length == 2 && t[0].Equals("Filler", StringComparison.OrdinalIgnoreCase) && Number.IsMatch(t[1])) return 4;
			if (!Nav.IsMatch(t[0])) return -1;
			var rest = string.Join("_", t.Skip(1)).ToLowerInvariant();
			if (rest is "" || Number.IsMatch(rest)) return t[0].Length == 1 ? 3 : 2;
			if (t[0].Length != 1) return -1;
			if (Regex.IsMatch(rest, "^entrance_[0-9]+$")) return 0;
			if (connector ? Regex.IsMatch(rest, "^exit_[0-9]+_connector$") : Regex.IsMatch(rest, "^dungeonstone_exit_[0-9]+$")) return 1;
			return -1;
		}

		static int LevelAreaNamed(string worldName)
		{
			static string Flat(string s) => Regex.Replace(s, "[^a-z0-9]", "", RegexOptions.IgnoreCase).ToLowerInvariant();
			var flat = Flat(worldName);
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.LevelArea])
				if (Flat(asset.Name) == flat) return id;
			var best = -1;
			var length = 0;
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.LevelArea])
			{
				var name = Regex.Replace(Flat(asset.Name), "^a[0-9x]", "");
				if (name.Length > Math.Max(length, 12) && flat.StartsWith(name)) { best = id; length = name.Length; }
			}
			return best;
		}

		public sealed record ReturnSpot(World World, StartingPoint Point, Core.Types.Math.Vector3D Position);

		static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, ReturnSpot> returnSpots = new();

		public static ReturnSpot ReturnTo(World dungeon) => returnSpots.TryGetValue(dungeon, out var spot) ? spot : null;

		public static ResolvedPortalDestination WayBack(Game game, WorldSno world) => game.Worlds
			.Where(w => w.SNO != world)
			.SelectMany(w => w.Portals.Where(p => p.Destination?.WorldSNO == (int)world))
			.Select(p => Through(p, null)).FirstOrDefault(d => d != null);

		public static ResolvedPortalDestination Through(Portal portal, World dungeon)
		{
			static float Distance(Actor a, Actor b) => ActorSystem.Movement.MovementHelpers.GetDistance(a.Position, b.Position);
			var point = portal.World.StartingPoints.Where(sp => Distance(sp, portal) < 40f)
				.OrderBy(sp => Distance(sp, portal)).FirstOrDefault();
			var position = point?.Position ?? portal.World.NearestWalkable(portal.Position.X, portal.Position.Y, 5f, 40f);
			if (position == null) return null;
			if (dungeon != null) returnSpots.AddOrUpdate(dungeon, new ReturnSpot(portal.World, point, position));
			var area = portal.CurrentScene?.Specification?.SNOLevelAreas?.FirstOrDefault(a => a != -1) ?? -1;
			return new ResolvedPortalDestination { WorldSNO = (int)portal.World.SNO, DestLevelAreaSNO = area, StartingPointActorTag = point?.TargetId ?? -1 };
		}
	}
}
