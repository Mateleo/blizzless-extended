using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    [HandledSNO(ActorSno._barbarian_kkg, ActorSno._barbarian_kkg_event)]
	public class Barbarian_KKG : NPC
	{
		public Barbarian_KKG(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			this.PlayActionAnimation(AnimationSno.barbarian_kkg_follower_hth_kkgevent_sit, ticksToPlay: UntilReplaced);
		}
	}
}
