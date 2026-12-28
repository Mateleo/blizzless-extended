using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	// The totems of "Guardian Spirits": each one is opened once.
	[HandledSNO(ActorSno._ghosttotem)]
	class SoulPrison : Gizmo
	{
		public SoulPrison(World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
		{
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Disabled]) return;
			base.OnTargeted(player, message);
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
			Attributes[GameAttributes.Disabled] = true;
			Attributes.BroadcastChangedIfRevealed();
		}
	}
}
