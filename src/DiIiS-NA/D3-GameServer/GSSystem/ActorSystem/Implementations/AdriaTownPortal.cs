using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// Its marker names no destination: the actor's own tags do (66497 world, 66502 level area, 66498 starting point).
	[HandledSNO(ActorSno._adria_town_portal)]
	public class AdriaTownPortal : Portal
	{
		public AdriaTownPortal(World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
		{
			Destination = new ResolvedPortalDestination
			{
				WorldSNO = (int)WorldSno.caout_refugeecamp,
				DestLevelAreaSNO = 168314,
				StartingPointActorTag = 59
			};
		}
	}
}
