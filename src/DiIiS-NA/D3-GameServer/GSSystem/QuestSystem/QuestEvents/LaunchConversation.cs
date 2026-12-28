using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	class LaunchConversation : QuestEvent
	{

		int ConversationId = -1;

		public LaunchConversation(int convSNOid)
			: base(0)
		{
			ConversationId = convSNOid;
		}

		// Retail plays a talk without a quest icon on approach, and marks its speaker nowhere (Imperius, 273790/41).
		internal bool HasNoIcon => ConversationMetadata.Get(ConversationId) is { ConversationIcon: 0 };

		public override void Execute(MapSystem.World world)
		{
			foreach (var plr in world.Players.Values)
			{
				plr.Conversations.StartConversation(ConversationId);
			}
		}
	}
}
