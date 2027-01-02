using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions
{
	public interface IInteraction
	{
		NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player);

		bool IsOffered(Player player) => true;
	}

	public class ConversationInteraction : IInteraction
	{
		public readonly int ConversationSNO;

		private readonly ConcurrentDictionary<ulong, int> _plays = new();

		public ConversationInteraction(int conversationSNO)
		{
			ConversationSNO = conversationSNO;
			Conversation = ConversationMetadata.Get(conversationSNO);
		}

		public DiIiS_NA.Core.MPQ.FileFormats.Conversation Conversation { get; }

		internal bool FromList { get; init; }

		internal bool WasQuestTrigger { get; set; }

		public bool Read => !_plays.IsEmpty;

		public int PlaysFor(Player player) => player != null && _plays.TryGetValue(player.HeroKey, out var plays) ? plays : 0;

		private bool IsSavedTopic => Conversation?.ConversationType == DiIiS_NA.Core.MPQ.FileFormats.ConversationTypes.TalkMenuGossip;

		public bool IsReadBy(Player player) => PlaysFor(player) > 0 || player != null && IsSavedTopic && player.HasHeardTopic(ConversationSNO);

		public void MarkAsRead(Player player)
		{
			_plays.AddOrUpdate(player.HeroKey, 1, (_, plays) => plays + 1);
			if (IsSavedTopic) player.HearTopic(ConversationSNO);
		}

		// The row of a quest step that is over: grey, also for a hero who joined after it.
		private bool IsFinishedQuestRow(InteractiveNPC npc) => FromList && npc.ImportantConversationSNO != ConversationSNO &&
			Conversation?.ConversationType == DiIiS_NA.Core.MPQ.FileFormats.ConversationTypes.QuestEvent;

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Conversation,
				ConversationSNO = ConversationSNO,
				Field2 = -1,
				State = IsReadBy(player) || IsFinishedQuestRow(npc) ? NPCInteractionState.Used : NPCInteractionState.New,
			};
		}
	}

	public class HireInteraction : IInteraction
	{
		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Hire,
				ConversationSNO = -1,
				Field2 = -1,
				State = (npc as Hireling).HasHireling ? NPCInteractionState.New : NPCInteractionState.Disabled
			};
		}
	}

	public class IdentifyAllInteraction : IInteraction
	{
		public bool IsOffered(Player player) => player.Inventory.GetBackPackItems().Any(item => item.Unidentified);

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.IdentifyAll,
				ConversationSNO = -1,
				Field2 = -1,
				State = NPCInteractionState.New
			};
		}
	}

	public class CloseGreaterRiftInteraction : IInteraction
	{
		public bool IsOffered(Player player) => GameSystem.Rifts.CanClose(player);

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.CloseGreaterRift,
				ConversationSNO = -1,
				Field2 = -1,
				State = NPCInteractionState.New,
			};
		}
	}

	public class CraftInteraction : IInteraction
	{
		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Craft,
				ConversationSNO = -1,
				Field2 = -1,
				State = NPCInteractionState.New,
			};
		}
	}

	public class InventoryInteraction : IInteraction
	{
		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Inventory,
				ConversationSNO = -1,
				Field2 = -1,
				State = (npc as Hireling).HasProxy ? NPCInteractionState.New : NPCInteractionState.Disabled
			};
		}
	}
}
