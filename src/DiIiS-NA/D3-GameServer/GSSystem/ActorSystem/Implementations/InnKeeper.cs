using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		 ActorSno._trout_barkeep,
		 ActorSno._a2_uniquevendor_innkeeper,
		 ActorSno._a3_uniquevendor_innkeeper,
		 ActorSno._a4_uniquevendor_innkeeper,
		 ActorSno._x1_a5_uniquevendor_innkeeper
	)]
	public class Innkeeper : Vendor
	{
		public Innkeeper(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
		}

		protected override List<ItemsSystem.Item> GetVendorItems()
		{
			var list = new List<ItemsSystem.Item>
			{
                ItemsSystem.ItemGenerator.CookFromDefinition(World, ItemsSystem.ItemGenerator.GetItemDefinition(DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("HealthPotionBottomless")), 1, false)
			};

			return list;
		}
	}
}
