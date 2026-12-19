using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	/// <summary>The Altar of Rites: a click opens its window, which the player must stay close to.</summary>
	[HandledSNO(ActorSno._p75_darkalchemy_gizmo_altar)]
	public class DarkAlchemyAltar : Gizmo
	{
		public DarkAlchemyAltar(MapSystem.World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
		{
			Attributes[GameAttributes.MinimapActive] = true;
			Attributes[GameAttributes.NPC_Is_Operatable] = true;
			Attributes[GameAttributes.Operatable] = true;
		}

		public override void OnTargeted(Player player, TargetMessage message) =>
			player.InGameClient.SendMessage(new DWordDataMessage((int)Opcodes.OpenAltarMessage) { Field0 = (int)DynamicID(player) });
	}
}
