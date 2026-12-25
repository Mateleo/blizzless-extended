using System.Collections.Generic;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// Guard near Haedrig's future spot has no ConversationList marker tag in CASC, and 108687 is orphaned in mpqdata.db.
	[HandledSNO(ActorSno._tristramfloatguard)]
	public sealed class TristramFloatGuard : InteractiveNPC
	{
		private static readonly ConversationList PanickedGuardList = new()
		{
			ConversationListEntries = new List<ConversationListEntry>
			{
				new(ConversationTypes.AmbientFloat, 0, 87700, 108687, 46, 0),
			},
		};

		public TristramFloatGuard(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		protected override void ReadTags()
		{
			base.ReadTags();
			ConversationList ??= PanickedGuardList;
		}
	}

	// "Burn those corpses" (136945) names 5997 and the invisible militiaman at the gate checkpoint as its speakers, not
	// the guard at the corpse wagon: retail is silent beside the wagon and says it as the hero crosses the checkpoint (#338).
	[HandledSNO(ActorSno._tristramfloatguardinvis)]
	public sealed class CheckpointGuard : InteractiveNPC
	{
		private static readonly ConversationList CorpseList = new()
		{
			ConversationListEntries = new List<ConversationListEntry>
			{
				new(ConversationTypes.AmbientFloat, 0, 87700, 136945, 46, 0),
			},
		};

		public CheckpointGuard(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.MinimapActive] = false;
		}

		protected override void ReadTags()
		{
			base.ReadTags();
			ConversationList ??= CorpseList;
		}
	}

	// The villager by the well has no ConversationList tag in town (QuestRange 222439 "RumfordVillagers"). He only has the
	// militia line; the gossip of the list his marker by the inn names is not his.
	[HandledSNO(ActorSno._omninpc_tristram_male_a_nolook)]
	public sealed class RumfordVillager : InteractiveNPC
	{
		private const int RumfordVillagers = 222439;

		private static readonly ConversationList MilitiaList = new()
		{
			ConversationListEntries = new List<ConversationListEntry>
			{
				new(ConversationTypes.AmbientFloat, 0, 87700, 151107, 50, 0),
			},
		};

		public RumfordVillager(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			if (ConversationList == null) Attributes[GameAttributes.MinimapActive] = false;
		}

		protected override void ReadTags()
		{
			base.ReadTags();
			if (Tags != null && Tags.ContainsKey(MarkerKeys.QuestRange) && Tags[MarkerKeys.QuestRange].Id == RumfordVillagers)
				ConversationList ??= MilitiaList;
		}
	}
}
