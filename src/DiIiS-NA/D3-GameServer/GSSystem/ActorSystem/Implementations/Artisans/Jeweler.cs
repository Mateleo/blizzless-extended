using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
	[HandledSNO(ActorSno._pt_jeweler )]
	public class Jeweler : Artisan
	{
		public Jeweler(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		public void OnAddSocket(Player player, Item item)
		{
			item.Attributes[GameAttributes.Sockets] += 1;
			item.Attributes.SendChangedMessage(player.InGameClient);
		}

		public override void OnCraft(Player player)
		{
			base.OnCraft(player);
			player.CurrentArtisan = ArtisanType.Jeweler;
		}

		protected override bool OnReveal(Player player)
		{
			if (!player.JewelerUnlocked && player.InGameClient.Game.CurrentAct != 3000)
				return false;

			return base.OnReveal(player);
		}
	}
}
