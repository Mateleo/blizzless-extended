using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._trdun_cath_bonewall_a_door)]
	public class CathSpikes : Gizmo
	{
		public CathSpikes(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}


		protected override bool OnReveal(Player player)
		{
			return base.OnReveal(player);
			//return false;
		}

		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			return true;
		}

	}
}
