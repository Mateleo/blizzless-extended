using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	class CompleteObjective : QuestEvent
	{
		private int objectiveId = 0;
		private bool outplayed;
		public override bool IsConsumed => outplayed;

		public CompleteObjective(int objId)
			: base(0)
		{
			objectiveId = objId;
		}

		public override void Execute(MapSystem.World world)
		{
			if (!outplayed)
			{
				outplayed = true;
				world.Game.QuestManager.CompleteObjective(objectiveId);
			}
		}
	}
}
