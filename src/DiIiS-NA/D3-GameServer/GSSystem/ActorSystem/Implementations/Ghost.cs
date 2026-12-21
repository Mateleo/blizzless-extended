using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._maghda_a_tempprojection,
		ActorSno._skeletonking_ghost,
		ActorSno._maghda_nolaugh,
		ActorSno._diablo_endgame,
		ActorSno._demonvoiceover,
		ActorSno._x1_westm_heroworship03_vo, ActorSno._x1_westm_heroworship01_vo, ActorSno._x1_westm_heroworship02_vo,
		ActorSno._pt_mystic_novendor_nonglobalfollower,
		ActorSno._x1_urzael_invisible,
		ActorSno._x1_malthael_deathorbevent
	)]
	public class Ghost : InteractiveNPC
	{
		public Ghost(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			CollFlags = 0;
			WalkSpeed = 0;
			Attributes[GameAttributes.Invulnerable] = true;
		}
	}
}
