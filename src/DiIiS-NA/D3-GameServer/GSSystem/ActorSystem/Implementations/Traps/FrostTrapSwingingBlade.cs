using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    [HandledSNO(ActorSno._p4_ruins_frost_trap_swinging_blade)]
    public class FrostTrapSwingingBlade : Monster
    {
		public FrostTrapSwingingBlade(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Field2 = 0x8;
			CollFlags = 0;
			WalkSpeed = 0;

			Attributes[GameAttributes.Movement_Scalar] = 0f;
			Attributes[GameAttributes.Run_Speed_Granted] = 0f;
			Spawner = true;
			Attributes[GameAttributes.Invulnerable] = true;
		}

	}
}
