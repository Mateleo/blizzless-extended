using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	class Banner : Gizmo
	{
		private static readonly Dictionary<int, ActorSno[]> bannerActors = new()
		{
			[0] = new ActorSno[] {
				ActorSno._banner_player_1,
				ActorSno._emotebanner_player_1,
				ActorSno._banner_player_1_act2,
				ActorSno._emotebanner_player_1_lit,
				ActorSno._banner_player_1_act5,
			},
			[1] = new ActorSno[] {
				ActorSno._banner_player_2,
				ActorSno._emotebanner_player_2,
				ActorSno._banner_player_2_act2,
				ActorSno._banner_player_2_act5,
			},
			[2] = new ActorSno[] {
				ActorSno._banner_player_3,
				ActorSno._emotebanner_player_3,
				ActorSno._banner_player_3_act2,
				ActorSno._banner_player_3_act5,
			},
			[3] = new ActorSno[] {
				ActorSno._banner_player_4,
				ActorSno._emotebanner_player_4,
				ActorSno._banner_player_4_act2,
				ActorSno._banner_player_4_act5,
			},
		};
		public Banner(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			BannerPlayerIndex = bannerActors.FirstOrDefault(x => x.Value.Contains(SNO)).Key;
		}

		public int BannerPlayerIndex = 0;

		protected override bool OnReveal(Player player)
		{
            return base.OnReveal(player);
        }

        public override void OnTargeted(Player player, TargetMessage message)
		{
			Logger.Trace("(OnTargeted) Banner {0} of player {1} activated by player {2}", SNO, BannerPlayerIndex, player.PlayerIndex);

			// Your own banner opens Customize Banner; a party member's banner takes you to them, the same short cast
			// as the portrait's Teleport to Player (no confirmation, as in the real game).
			if (World.Game.Players.Count == 1 || BannerPlayerIndex == player.PlayerIndex)
			{
				player.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Base.SimpleMessage(Opcodes.OpenBannerCustomizationMessage));
				return;
			}

			player.TeleportToPlayer(BannerPlayerIndex);
		}
	}
}
