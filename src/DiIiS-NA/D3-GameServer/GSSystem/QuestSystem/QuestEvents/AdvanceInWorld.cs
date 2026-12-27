using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	// For a level area that several worlds share. A portal runs its trigger with the world it left, so the heroes tell.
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
			if (world.Game.Players.Values.Any(player => player.World?.SNO == _world))
				world.Game.QuestManager.Advance();
		}
	}
}
