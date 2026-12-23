using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Environment : Actor
	{
		public override ActorType ActorType { get { return ActorType.Environment; } }

		public Environment(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Field2 = 0x10;
			Field7 = 0x00000000;
			CollFlags = 1;
		}

		// The client builds the scenery of a scene's own marker sets by itself. A second copy from the server doubles
		// every lamp's light, and the client then drops lights from some ground tiles.
		internal bool ClientBuilt { get; set; }

		protected override bool OnReveal(Player player) => !ClientBuilt && base.OnReveal(player);
	}
}
