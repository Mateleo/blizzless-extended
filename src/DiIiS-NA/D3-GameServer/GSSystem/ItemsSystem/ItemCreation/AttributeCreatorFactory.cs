using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;

namespace DiIiS_NA.GameServer.GSSystem.ItemsSystem.ItemCreation
{
	internal class AttributeCreatorFactory
	{
		public List<IItemAttributeCreator> Create(ItemTypeTable itemType)
		{
			var creatorList = new List<IItemAttributeCreator> { new DefaultAttributeCreator() };

			return creatorList;
		}
	}
}
