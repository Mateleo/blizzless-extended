using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using NavCellFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	/// <summary>
	/// The houses of Westmarch's side events: worlds of one scene the data names no layout for. A street door leads into each,
	/// in a marker set of its own (an Adventure) that live placed on a door spot of the streets. Where live put which is not in
	/// the client data, so each game deals them out.
	/// </summary>
	public static class WestmarchHouses
	{
		public sealed record House(int Scene, int LevelArea, WorldSno Street, int Door);

		static readonly Dictionary<WorldSno, House> Houses = new()
		{
			[WorldSno.x1_westm_int_rescue_guards_01] = new(294320, 294634, WorldSno.x1_westm_zone_01, 332678),
			[WorldSno.x1_westm_int_gen_a_01_captainstokely] = new(288265, 321983, WorldSno.x1_westm_zone_01, 322427),
			[WorldSno.x1_westm_int_gen_a_03_kingevent01] = new(330688, 336846, WorldSno.x1_westm_zone_01, 337034),
			[WorldSno.x1_westm_int_rescue_guards_02] = new(306837, 306916, WorldSno.x1_westm_zone_01, 333112),
			[WorldSno.x1_westm_int_gen_b_02_kingevent02] = new(302629, 336847, WorldSno.x1_westm_zone_01, 337055),
			[WorldSno.x1_westm_int_gen_a_01zombiesorcerer] = new(302875, 303053, WorldSno.x1_westm_zone_01, 333058),
			[WorldSno.x1_westm_int_gen_a_04_kingevent03] = new(332149, 336848, WorldSno.x1_westm_zone_03, 337056),
		};

		// GizmoLocationK: on the walls of the streets, facing out. The Scoundrel's fixed street door stands on one.
		const int DoorSpots = 10;
		const float Apart = 40f;

		static readonly Logger Logger = LogManager.CreateLogger();

		public static House Of(WorldSno world) => Houses.GetValueOrDefault(world);

		public static IEnumerable<WorldSno> Streets => Houses.Values.Select(house => house.Street).Distinct();

		public static void OpenDoors(World street)
		{
			var spots = street.Scenes.Values.SelectMany(scene => scene.GizmoSpawningLocations?[DoorSpots] ?? []).Shuffle().ToList();
			var doors = street.Portals.Select(portal => portal.Position).ToList();
			foreach (var (world, house) in Houses.Where(house => house.Value.Street == street.SNO))
			{
				var markers = ((MarkerSet)MPQStorage.Data.Assets[SNOGroup.MarkerSet][house.Door].Data).Markers.Where(marker => marker.Type == MarkerType.Actor).ToList();
				var spot = spots.FirstOrDefault(spot => doors.All(door => MovementHelpers.GetDistance(door, spot.Vector3D) > Apart) &&
					markers.Where(marker => (ActorSno)marker.SNOHandle.Id == ActorSno._start_location_0).All(start => street.CheckLocationForFlag(Placed(spot, start), NavCellFlags.AllowWalk)));
				if (spot == null)
				{
					Logger.Warn("{0}: no door spot left in {1}.", world, street.SNO);
					continue;
				}
				spots.Remove(spot);
				doors.Add(spot.Vector3D);
				foreach (var marker in markers)
				{
					var actor = ActorFactory.Create(street, (ActorSno)marker.SNOHandle.Id, marker.TagMap);
					if (actor == null) continue;
					var facing = Turned(spot.Quaternion, marker.PRTransform.Quaternion);
					(actor.RotationW, actor.RotationAxis, actor.AdjustPosition) = (facing.W, facing.Vector3D, false);
					actor.EnterWorld(Placed(spot, marker));
				}
			}
		}

		static Vector3D Placed(PRTransform spot, Marker marker)
		{
			var (x, y) = (marker.PRTransform.Vector3D.X, marker.PRTransform.Vector3D.Y);
			var (w, z) = (spot.Quaternion.W, spot.Quaternion.Vector3D.Z);
			var (cos, sin) = (w * w - z * z, 2f * w * z);
			return spot.Vector3D + new Vector3D(x * cos - y * sin, x * sin + y * cos, marker.PRTransform.Vector3D.Z);
		}

		// Both turn around the vertical axis only.
		static Quaternion Turned(Quaternion a, Quaternion b) =>
			new(new Vector3D(0f, 0f, a.W * b.Vector3D.Z + a.Vector3D.Z * b.W), a.W * b.W - a.Vector3D.Z * b.Vector3D.Z);
	}
}
