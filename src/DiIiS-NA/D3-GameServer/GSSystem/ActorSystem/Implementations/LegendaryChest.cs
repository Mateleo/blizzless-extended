using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(ActorSno._a1dun_cath_chest_rare)]
	class LegendaryChest : LootContainer
	{
		public bool ChestActive = false;

		public LegendaryChest(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			NameSNO = ActorSno._caout_stingingwinds_chest;
			Field7 = 1;
		}

		protected override bool OnReveal(Player player)
		{
			if (!ChestActive) return false;
			return base.OnReveal(player);
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Disabled]) return;

			int chance = World.Game.IsHardcore ? 99 : 25;
			{

				player.Inventory.GetBag().GrabSomeItems(-110888638, 1);
				if (!World.Game.IsHardcore)
					player.Inventory.RemoveGoldAmount(250000);
				World.SpawnRandomEquip(player, player,
					FastRandom.Instance.Next(100) < chance ? LootManager.Epic : LootManager.Rare, player.Level);

				var toon = player.Toon.DbToon;
				toon.ChestsOpened++;
				World.Game.GameDbSession.SessionUpdate(toon);
			}

			base.OnTargeted(player, message);
		}
	}
}
