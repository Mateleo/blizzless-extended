using System.Collections.Generic;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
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

	// Corpse-wagon guard sits 18.5u from the town gate checkpoint; retail plays 136945 right on crossing the checkpoint
	// (via the paired invisible marker 136964 at 14.9u).
	[HandledSNO(ActorSno._tristramfloatguard_corpsewagon)]
	public sealed class CorpseWagonGuard : InteractiveNPC
	{
		protected override float DefaultBarkDistance => 22f;

		public CorpseWagonGuard(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}
	}
}
