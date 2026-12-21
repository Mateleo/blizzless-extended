using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
	[HandledSNO(ActorSno._pt_blacksmith )]
	public class Blacksmith : Artisan
	{
		public Blacksmith(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		public override void OnCraft(Player player)
		{
			base.OnCraft(player);
			player.CurrentArtisan = ArtisanType.Blacksmith;
		}

		protected override bool OnReveal(Player player)
		{
			if (!player.HasBlacksmith || !base.OnReveal(player)) return false;
			player.UpdateArtisanWorkshops();
			return true;
		}

		protected override void QuestProgress()
		{
			base.QuestProgress();
			RefreshRevealState();
		}
	}
}
