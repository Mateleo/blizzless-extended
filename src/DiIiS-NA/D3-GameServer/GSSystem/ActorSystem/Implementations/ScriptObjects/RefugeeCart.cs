using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._evacuation_refugee_cart)]
	public class RefugeeCart : Gizmo
	{
		public RefugeeCart(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Gizmo_Has_Been_Operated] || World.Game.QuestProgress is not ActII story || !story.OpenCart(this, player)) return;
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
			base.OnTargeted(player, message);
			Attributes[GameAttributes.Disabled] = true;
			Attributes.BroadcastChangedIfRevealed();
		}
	}
}
