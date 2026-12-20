using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
	public class Artisan : InteractiveNPC
	{
		protected override bool? AlwaysInteractive => true;

		public Artisan(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Interactions.Add(new CraftInteraction());
			// The 2.8.0 client sends Identify All (374) only from an NPC menu's IdentifyAll option; it shows while the
			// backpack holds unidentified items (#183).
			Interactions.Add(new IdentifyAllInteraction());
		}

		public override void OnCraft(Player player)
		{
			player.InGameClient.SendMessage(new ANNDataMessage(Opcodes.OpenArtisanWindowMessage) { ActorID = DynamicID(player) });
		}

	}
}
