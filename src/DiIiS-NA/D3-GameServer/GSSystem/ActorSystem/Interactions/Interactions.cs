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

		/// <summary>Whether the NPC's menu has this entry for the player right now.</summary>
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

		/// <summary>The conversation's asset, null when the game has none with that id.</summary>
		public DiIiS_NA.Core.MPQ.FileFormats.Conversation Conversation { get; }

		/// <summary>The NPC's conversation list offers it; otherwise a quest script put it there.</summary>
		internal bool FromList { get; init; }

		/// <summary>The current quest step has waited for this conversation.</summary>
		internal bool WasQuestTrigger { get; set; }

		/// <summary>Whether any hero has heard it from this NPC.</summary>
		public bool Read => !_plays.IsEmpty;

		/// <summary>How many times the hero has heard it from this NPC.</summary>
		public int PlaysFor(Player player) => player != null && _plays.TryGetValue(player.HeroKey, out var plays) ? plays : 0;

		public bool IsReadBy(Player player) => PlaysFor(player) > 0;

		public void MarkAsRead(Player player) => _plays.AddOrUpdate(player.HeroKey, 1, (_, plays) => plays + 1);

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Conversation,
				ConversationSNO = ConversationSNO,
				Field2 = -1,
				State = IsReadBy(player) ? NPCInteractionState.Used : NPCInteractionState.New,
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
		// Only while the backpack holds something to identify (#183).
		public bool IsOffered(Player player) => player.Inventory.GetBackPackItems().Any(item => item.Unidentified);

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.IdentifyAll,
				ConversationSNO = -1,
				Field2 = -1,
				State = NPCInteractionState.New // Has items to identify? If no disable,
			};
		}
	}

	/// <summary>Orek's "Close Greater Rift"; picking it sends CloseGreaterRiftMessage (332).</summary>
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
