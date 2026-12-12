using System;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using NavCellFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	/// <summary>
	/// The blue portals standing in Westmarch's sealed gateways (scene x1_westm_NSEW_08 and its kin): using one carries
	/// the player through the gateway, to the first walkable spot on the far side. As a plain gizmo it did nothing, and
	/// a party that walked into the fenced square could not get out (a rift there could not be finished).
	/// </summary>
	[HandledSNO(ActorSno._x1_warptoportal)]
	public sealed class WarpToPortal : Gizmo
	{
		public WarpToPortal(World world, ActorSno sno, TagMap tags) : base(world, sno, tags) { }

		/// <summary>Where a player at <paramref name="from"/> comes out: past the portal, along the line from the player,
		/// else the walkable spot around it farthest from the player.</summary>
		public Vector3D FarSide(Vector3D from)
		{
			var dx = Position.X - from.X;
			var dy = Position.Y - from.Y;
			var length = MathF.Sqrt(dx * dx + dy * dy);
			if (length < 0.5f) return null;
			dx /= length;
			dy /= length;
			for (var d = 8f; d <= 40f; d += 2f)
			{
				var spot = new Vector3D(Position.X + dx * d, Position.Y + dy * d, Position.Z);
				if (World.CheckLocationForFlag(spot, NavCellFlags.AllowWalk))
				{
					spot.Z = World.GetZForLocation(spot, Position.Z);
					return spot;
				}
			}
			// Used from the side of a gateway: the walkable spot around the portal farthest from the player
			Vector3D best = null;
			var bestDistance = 0f;
			for (var angle = 0; angle < 360; angle += 15)
			for (var d = 10f; d <= 24f; d += 2f)
			{
				var a = angle * MathF.PI / 180f;
				var spot = new Vector3D(Position.X + MathF.Cos(a) * d, Position.Y + MathF.Sin(a) * d, Position.Z);
				if (!World.CheckLocationForFlag(spot, NavCellFlags.AllowWalk)) continue;
				var ex = spot.X - from.X;
				var ey = spot.Y - from.Y;
				var distance = ex * ex + ey * ey;
				if (distance <= bestDistance) continue;
				bestDistance = distance;
				best = spot;
			}
			if (best != null) best.Z = World.GetZForLocation(best, Position.Z);
			return best;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			var spot = FarSide(player.Position);
			if (spot == null)
			{
				Logger.Warn("{0} at {1}: no walkable spot past it from {2}", SNO, Position, player.Position);
				return;
			}
			player.Teleport(spot);
		}
	}
}
