using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    // Quest talkers whose markers carry no conversation list: by their data alone they are plain monsters nobody can talk to.
    [HandledSNO(ActorSno._templarnpc_imprisoned, ActorSno._ghostknight1_festering)]
    public class StorySpeaker : InteractiveNPC
    {
        public StorySpeaker(World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
        {
            Attributes[GameAttributes.Invulnerable] = true;
        }
    }
}
