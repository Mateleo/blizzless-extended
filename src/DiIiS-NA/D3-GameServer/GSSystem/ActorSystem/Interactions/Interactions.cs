using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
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
		private static readonly Logger Logger = new Logger("ConversationInteraction");

		public int ConversationSNO;
		public bool Read;

		public ConversationInteraction(int conversationSNO, bool forceactive = true)
		{
			ConversationSNO = conversationSNO;
			Read = false; // Should read from players saved data /fasbat
			var Data = (DiIiS_NA.Core.MPQ.FileFormats.Conversation)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[Core.Types.SNO.SNOGroup.Conversation][conversationSNO].Data;

			if (Data.ConversationType == DiIiS_NA.Core.MPQ.FileFormats.ConversationTypes.GlobalFloat && forceactive)
				Read = true;
		}

		public NPCInteraction AsNPCInteraction(InteractiveNPC npc, Player player)
		{
			return new NPCInteraction()
			{
				Type = NPCInteractionType.Conversation,
				ConversationSNO = ConversationSNO,
				Field2 = -1,
				State = (Read ? NPCInteractionState.Used : NPCInteractionState.New),
			};
		}

		public void MarkAsRead() // Just a hack to show functionality /fasbat
		{
			//Logger.Debug(" (Mark as Read) ConversationSNO {0} is marked as Read ", ConversationSNO);
			Read = true;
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
