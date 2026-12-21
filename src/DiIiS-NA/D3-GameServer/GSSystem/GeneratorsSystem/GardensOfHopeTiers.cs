using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Scene;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using ResolvedPortalDestination = DiIiS_NA.GameServer.MessageSystem.Message.Fields.ResolvedPortalDestination;
using SceneAsset = DiIiS_NA.Core.MPQ.FileFormats.Scene;
using WorldAsset = DiIiS_NA.Core.MPQ.FileFormats.World;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	public static class GardensOfHopeTiers
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public readonly record struct Tier(string Prefix, int Area, bool Stone, ResolvedPortalDestination Back, ResolvedPortalDestination Next);

		static ResolvedPortalDestination To(WorldSno world, int area, int tag) =>
			new() { WorldSNO = (int)world, DestLevelAreaSNO = area, StartingPointActorTag = tag };

		static readonly Dictionary<WorldSno, Tier> Tiers = new()
		{
			[WorldSno.a4dun_garden_of_hope_random_a] = new("a4dun_garden_level_02_", 409512, false,
				To(WorldSno.a4dun_garden_of_hope_01, 109514, 171), To(WorldSno.a4dun_garden_of_hope_random_b, 409517, 172)),
			[WorldSno.a4dun_garden_of_hope_random_b] = new("a4dun_garden_level_03_", 409517, true,
				To(WorldSno.a4dun_garden_of_hope_random_a, 409512, 171), To(WorldSno.a4dun_garden3_spireentrance, 119882, 172)),
		};

		static readonly Vector3D ThirdTierExit = new(310.65f, 760.95f, 15.52f);

		const WorldSno Template = WorldSno.a4dun_garden_of_hope_random;

		static readonly Regex Cell = new(@"^(?<ew>[EW])(?<row>\d\d)_(?<ns>[NS])(?<col>\d\d)(?<stone>_Dungeonstone)?$", RegexOptions.IgnoreCase);

		public static SceneParams Scenes(WorldSno world)
		{
			if (!Tiers.TryGetValue(world, out var tier)) return null;
			var template = MPQStorage.Data.Assets[SNOGroup.Worlds].TryGetValue((int)Template, out var t)
				? ((WorldAsset)t.Data).SceneParams?.SceneChunks?.FirstOrDefault()?.SceneSpecification
				: null;
			var cells = new Dictionary<(int X, int Y), (int Id, SceneAsset Scene, bool Stone)>();
			foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
			{
				if (!asset.Name.StartsWith(tier.Prefix, StringComparison.OrdinalIgnoreCase)) continue;
				var m = Cell.Match(asset.Name.Substring(tier.Prefix.Length));
				if (!m.Success || asset.Data is not SceneAsset scene) continue;
				var row = int.Parse(m.Groups["row"].Value);
				var col = int.Parse(m.Groups["col"].Value);
				var x = m.Groups["ns"].Value.ToUpperInvariant() == "S" ? (col - 1) * 240 : -col * 240;
				var y = m.Groups["ew"].Value.ToUpperInvariant() == "E" ? (row - 1) * 240 : -row * 240;
				var stone = m.Groups["stone"].Success;
				if (cells.TryGetValue((x, y), out var have) && (have.Stone == tier.Stone || stone != tier.Stone)) continue;
				cells[(x, y)] = (id, scene, stone);
			}
			if (cells.Count == 0)
			{
				Logger.Error("{0}: no scene named {1}*.", world, tier.Prefix);
				return null;
			}
			Logger.Info("{0}: built from {1} scenes {2}*, level area {3}.", world, cells.Count, tier.Prefix, tier.Area);
			return new SceneParams
			{
				ChunkCount = cells.Count,
				SceneChunks = cells.OrderBy(c => c.Key.Y).ThenBy(c => c.Key.X).Select(c =>
					SetDungeonLayouts.Chunk(c.Value.Id, c.Value.Scene, c.Key.X, c.Key.Y, tier.Area, template)).ToList(),
			};
		}

		public static void Link(MapSystem.World world)
		{
			if (!Tiers.TryGetValue(world.SNO, out var tier)) return;
			if (tier.Stone && world.GetStartingPointById(171) == null)
			{
				var tags = new TagMap();
				tags.Add(MarkerKeys.ActorTag, new TagMapEntry(MarkerKeys.ActorTag.ID, 171, 0));
				new StartingPoint(world, ActorSno._exit_location_1, tags).EnterWorld(ThirdTierExit);
			}
			var entrance = world.GetStartingPointById(172);
			var exit = world.GetStartingPointById(171);
			foreach (var portal in world.Portals.Where(p => p.SNO == ActorSno._g_portal_heaventeal))
			{
				var back = entrance == null ? float.MaxValue : PowerSystem.PowerMath.Distance2D(portal.Position, entrance.Position);
				var on = exit == null ? float.MaxValue : PowerSystem.PowerMath.Distance2D(portal.Position, exit.Position);
				var to = back <= on ? tier.Back : tier.Next;
				portal.Destination = To((WorldSno)to.WorldSNO, to.DestLevelAreaSNO, to.StartingPointActorTag);
			}
			foreach (var stone in world.Actors.Values.OfType<DungeonStonePortal>())
				stone.LeadTo(To((WorldSno)tier.Next.WorldSNO, tier.Next.DestLevelAreaSNO, tier.Next.StartingPointActorTag));
		}
	}
}
