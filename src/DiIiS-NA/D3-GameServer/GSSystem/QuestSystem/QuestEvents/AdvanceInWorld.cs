using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	class AdvanceInWorld : QuestEvent
	{
		private readonly WorldSno _world;

		public AdvanceInWorld(WorldSno world)
			: base(0)
		{
			_world = world;
		}

		public override void Execute(MapSystem.World world)
		{
			if (world.SNO == _world)
				world.Game.QuestManager.Advance();
		}
	}
}
