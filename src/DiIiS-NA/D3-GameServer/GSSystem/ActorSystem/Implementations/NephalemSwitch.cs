using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// Three of them ward the treasure room of Lost Treasure of the Nephalem. Each works once.
	[HandledSNO(ActorSno._x1_catacombs_nephalem_event_switch)]
	public sealed class NephalemSwitch(World world, ActorSno sno, TagMap tags) : Gizmo(world, sno, tags)
	{
		public bool IsActivated => Attributes[GameAttributes.Gizmo_Has_Been_Operated];

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (IsActivated) return;
			base.OnTargeted(player, message);
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
			Attributes[GameAttributes.Gizmo_State] = 1;
			Attributes[GameAttributes.Disabled] = true;
			Attributes.BroadcastChangedIfRevealed();
		}
	}
}
