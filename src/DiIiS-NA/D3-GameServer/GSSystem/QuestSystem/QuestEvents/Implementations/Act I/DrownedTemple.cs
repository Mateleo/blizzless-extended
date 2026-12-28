using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
    class DrownedTemple1 : QuestEvent
    {
        public DrownedTemple1()
            : base(0)
        {
        }

        public override void Execute(MapSystem.World world)
        {
            var temple = world.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
            foreach (var skeleton in temple.GetActorsBySNO(ActorSno._skeletonarcher_b, ActorSno._shield_skeleton_b, ActorSno._skeletonsummoner_b))
            {
                temple.SpawnMonster(ActorSno._skeleton_b, skeleton.Position);
                skeleton.Destroy();
            }
            foreach (var ezek in temple.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton))
                ezek.Destroy();
        }
    }
}
