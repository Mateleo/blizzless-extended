using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class StartSceneinHome : QuestEvent
	{
		public StartSceneinHome()
			: base(0)
		{
		}

		public override void Execute(MapSystem.World world)
		{
			CainsHouseCinematic.Play(world.Game.GetWorld(WorldSno.trout_tristram_cainshouse_event));
		}
	}
}
