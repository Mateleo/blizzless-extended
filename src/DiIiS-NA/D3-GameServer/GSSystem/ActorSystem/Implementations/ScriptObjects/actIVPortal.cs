using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._event47_bigportal)]
	public class ActIVPortal : Gizmo
	{
		public ActIVPortal(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			//this.Attributes[GameAttribute.MinimapActive] = true;
		}


		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;

			player.InGameClient.SendMessage(new SetIdleAnimationMessage
			{
				ActorID = DynamicID(player),
				AnimationSNO = AnimationSetKeys.Open.ID
			});

			return true;
		}

		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			return true;
		}
	}
}
