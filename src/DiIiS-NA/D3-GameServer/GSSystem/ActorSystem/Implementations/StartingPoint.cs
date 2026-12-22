using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	public class StartingPoint : Gizmo
	{
		public int TargetId { get; private set; }

		// The animation tag heroes arrive with, e.g. the jump down into the Cathedral.
		public int ArrivalAnimationTag { get; private set; } = -1;

		public StartingPoint(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags, false)
		{
		}

		protected override void ReadTags()
		{
			if (Tags == null) return;

			if (Tags.ContainsKey(MarkerKeys.ActorTag))
				TargetId = Tags[MarkerKeys.ActorTag];
			if (Tags.ContainsKey(MarkerKeys.ArrivalAnimation))
				ArrivalAnimationTag = Tags[MarkerKeys.ArrivalAnimation];
		}

		protected override bool OnReveal(Player player)
		{
			return false;
		}
	}
}
