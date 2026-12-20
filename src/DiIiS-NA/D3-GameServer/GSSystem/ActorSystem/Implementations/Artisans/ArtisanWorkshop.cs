using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;

namespace DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans
{
	[HandledSNO(
		ActorSno._blacksmith_crafting_backbone ,
		ActorSno._jeweler_crafting_backbone ,
		ActorSno._mystic_crafting_backbone
	)]
	public class ArtisanWorkshop : ServerProp
	{
		public ArtisanWorkshop(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		private ArtisanType Artisan => SNO switch
		{
			ActorSno._blacksmith_crafting_backbone => ArtisanType.Blacksmith,
			ActorSno._jeweler_crafting_backbone => ArtisanType.Jeweler,
			_ => ArtisanType.Mystic
		};

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;

			UpdateLook(player);
			return true;
		}

		public void UpdateLook(Player player)
		{
			var idleTag = player.GetArtisanWorkshopIdleTag(Artisan);
			if (idleTag == null || !IsRevealedToPlayer(player))
				return;

			player.InGameClient.SendMessage(new SetIdleAnimationMessage
			{
				ActorID = DynamicID(player),
				AnimationSNO = idleTag.Value
			});
		}
	}
}
