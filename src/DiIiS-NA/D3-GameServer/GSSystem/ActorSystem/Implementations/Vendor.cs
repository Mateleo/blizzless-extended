using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using System;
using System.Collections.Generic;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._a1_uniquevendor_miner_intown,
		ActorSno._a1_uniquevendor_miner_intown_01,
		ActorSno._a1_uniquevendor_fence_intown,
		ActorSno._a1_uniquevendor_fence_intown_01,
		ActorSno._a1_uniquevendor_collector,
		ActorSno._a1_uniquevendor_collector_intown_01,
		ActorSno._a1_uniquevendor_collector_intown_02,
		ActorSno._a2_uniquevendor_peddler_intown,
		ActorSno._a2_uniquevendor_peddler_intown_01,
		ActorSno._a2_uniquevendor_miner_intown,
		ActorSno._a2_uniquevendor_miner_intown_01,
		ActorSno._a2_uniquevendor_fence_intown,
		ActorSno._a2_uniquevendor_fence_intown_01,
		ActorSno._a2_uniquevendor_collector_intown,
		ActorSno._a2_uniquevendor_collector_intown_01,
		ActorSno._a3_uniquevendor_collector_intown_01,
		ActorSno._a3_uniquevendor_miner_intown_01,
		ActorSno._a4_uniquevendor_collector_intown_01,
		ActorSno._a4_uniquevendor_fence_intown_01,
		ActorSno._a4_uniquevendor_miner_intown_01,
		ActorSno._x1_a5_uniquevendor_collector,
		ActorSno._x1_a5_uniquevendor_fence,
		ActorSno._x1_a5_uniquevendor_miner,
		ActorSno._x1_a5_uniquevendor_warehouseminer
		)]
	public class Vendor : InteractiveNPC
	{
		protected InventoryGrid _vendorGrid;

		protected int level = 1;
		private bool _collapsed = false;
		protected override bool? AlwaysInteractive => true;

		public Vendor(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.TeamID] = 0;
			Attributes[GameAttributes.MinimapActive] = true;
			level = World.Game.InitialMonsterLevel;
			_vendorGrid = new InventoryGrid(this, 1, 20, (int)EquipmentSlotId.Vendor);
			PopulateItems();
		}

		private static readonly List<ActorSno> _peddlers = new List<ActorSno>
		{
			ActorSno._a2_uniquevendor_peddler_intown,
			ActorSno._a2_uniquevendor_peddler_intown_01
		};

		protected virtual List<Item> GetVendorItems()
		{
            if (_peddlers.Contains(SNO))
			{
				return new List<Item>
				{
					ItemGenerator.CreateItem(this, ItemGenerator.GetItemDefinition(-799868536))
				};
			}

			return new List<Item>
			{
				ItemGenerator.GenerateRandomEquip(this, level, 3, 7),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 7),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 7),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 6),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 6),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 6),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),
				ItemGenerator.GenerateRandomEquip(this, level, 3, 5),

				ItemGenerator.GenerateRandomDye(this),
				ItemGenerator.GenerateRandomDye(this),
				ItemGenerator.GenerateRandomDye(this),
				ItemGenerator.GenerateRandomDye(this),
				ItemGenerator.GenerateRandomDye(this),
				ItemGenerator.GenerateRandomDye(this)
			};
		}

		private void PopulateItems()
		{
			var items = GetVendorItems();
			items.RemoveAll(item => item == null);
			if (items.Count > _vendorGrid.Columns)
			{
				_vendorGrid.ResizeGrid(1, items.Count);
			}

			foreach (var item in items)
			{
				if (item != null)
					_vendorGrid.AddVendorItem(-1, -1, item);
			}
		}

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;

			return true;
		}

		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			_vendorGrid.Unreveal(player);
			return true;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			base.OnTargeted(player, message);
			OpenShop(player);
		}

		public void OpenShop(Player player)
		{
			_vendorGrid.Reveal(player);
			player.InGameClient.SendMessage(new OpenTradeWindowMessage((int)DynamicID(player)));
		}

		public virtual void OnRequestBuyItem(Player player, uint itemId)
		{
			if (World != null && World.EncounterLocks.IsLocked((int)SNO))
				return;
			bool buyback = false;
			long currentGold = player.Inventory.GetGoldAmount();
			Item item = _vendorGrid.GetItemByDynId(player, itemId);
			if (item == null)
			{
				item = player.Inventory.GetBuybackGrid().GetItemByDynId(player, itemId);
				if (item == null)
					return;
				buyback = true;
			}

			if (!player.Inventory.HasInventorySpace(item))
			{
				return;
			}

			int cost = buyback ? item.SellValue()
				: item.BuyValue() * Math.Max(1, item.Attributes[GameAttributes.ItemStackQuantityLo]);
			if (currentGold < cost)
				return;

			player.Inventory.RemoveGoldAmount(cost);
			item.Unreveal(player);
			player.Inventory.BuyItem(this, item, buyback);
			player.Inventory.RefreshInventoryToClient();
			RefreshVendorWindow(player);

			if (buyback) return;
			if (item.GBHandle.GBID == -799868536)
				player.GrantAchievement(74987243307159);

			switch (item.ItemType.Name)
			{
				case "Sword":
				case "Sword2H":
					player.GrantCriteria(74987243307251);
					break;
				case "Mace":
				case "Mace2H":
					player.GrantCriteria(74987243309931);
					break;
				case "Mojo":
					player.GrantCriteria(74987243309932);
					break;
				case "Amulet":
					player.GrantCriteria(74987243309933);
					break;
				case "Belt":
					player.GrantCriteria(74987243309934);
					break;
				case "Boots":
					player.GrantCriteria(74987243309935);
					break;
				case "Bow":
					player.GrantCriteria(74987243309936);
					break;
				case "Bracers":
					player.GrantCriteria(74987243309937);
					break;
				case "CeremonialDagger":
					player.GrantCriteria(74987243309938);
					break;
				case "ChestArmor":
					player.GrantCriteria(74987243309939);
					break;
				case "CombatStaff":
					player.GrantCriteria(74987243309940);
					break;
				case "Crossbow":
					player.GrantCriteria(74987243309941);
					break;
				case "Dagger":
					player.GrantCriteria(74987243309942);
					break;
				case "Dye":
					player.GrantCriteria(74987243309943);
					break;
				case "FistWeapon":
					player.GrantCriteria(74987243309944);
					break;
				case "Gloves":
					player.GrantCriteria(74987243309945);
					break;
				case "HandXbow":
					player.GrantCriteria(74987243309946);
					break;
				case "Helm":
					player.GrantCriteria(74987243309947);
					break;
				case "Legs":
					player.GrantCriteria(74987243309948);
					break;
				case "MightyWeapon1H":
				case "MightyWeapon2H":
					player.GrantCriteria(74987243309948);
					break;
				case "Orb":
					player.GrantCriteria(74987243309950);
					break;
				case "Polearm":
					player.GrantCriteria(74987243309951);
					break;
				case "Quiver":
					player.GrantCriteria(74987243309952);
					break;
				case "Ring":
					player.GrantCriteria(74987243309953);
					break;
				case "Shield":
					player.GrantCriteria(74987243309954);
					break;
				case "Shoulders":
					player.GrantCriteria(74987243309955);
					break;
				case "Spear":
					player.GrantCriteria(74987243309956);
					break;
				case "SpiritStone_Monk":
					player.GrantCriteria(74987243309957);
					break;
				case "Staff":
					player.GrantCriteria(74987243309958);
					break;
				case "Wand":
					player.GrantCriteria(74987243309959);
					break;
			}
		}

		public virtual void OnRequestSellItem(Player player, int itemId)
		{
			if (World != null && World.EncounterLocks.IsLocked((int)SNO))
				return;
			player.Inventory.SellItem(this, itemId);
		}

		private void RefreshVendorWindow(Player player)
		{
			foreach (var item in _vendorGrid.Items.Values)
			{
				item.Unreveal(player);
				item.Reveal(player);
			}
			player.InGameClient.SendMessage(new OpenTradeWindowMessage((int)DynamicID(player)));
		}

		public void AddBuybackItem(Item item, Player player)
		{
			var buybackGrid = player.Inventory.GetBuybackGrid();
			if (player.Inventory.GetBuybackItems().Count >= 20)
				return;

			if (player.Inventory.GetBuybackItems().Contains(item)) return;

			if (buybackGrid.Items.Count == buybackGrid.Columns)
				buybackGrid.ResizeGrid(1, buybackGrid.Items.Count + 1);

			if (item != null)
			{
				buybackGrid.AddVendorItem(-1, -1, item);
				item.Reveal(player);
				player.Inventory.RefreshInventoryToClient();
				RefreshVendorWindow(player);
			}
		}

		public void DeleteItem(Item item)
		{
			_vendorGrid.DeleteItem(item);
		}

		public override void OnPlayerApproaching(Player player)
		{
			base.OnPlayerApproaching(player);
			try
			{
				if (Visible)
					if (player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale * Scale && !_collapsed)
					{
						_collapsed = true;

						int convId = -1;

						switch (SNO)
						{
							case ActorSno._a1_uniquevendor_miner_intown:
							case ActorSno._a1_uniquevendor_miner_intown_01:
								convId = 210879; break;

							case ActorSno._a2_uniquevendor_miner_intown:
							case ActorSno._a2_uniquevendor_miner_intown_01:
								convId = 211399; break;

							case ActorSno._a3_uniquevendor_miner_intown_01:
								convId = 211267; break;

							case ActorSno._a4_uniquevendor_miner_intown_01:
								convId = 211447; break;

							case ActorSno._x1_a5_uniquevendor_miner:
							case ActorSno._x1_a5_uniquevendor_warehouseminer:
								convId = 309840; break;

						}
						if (convId != -1)
                        {
							player.Conversations.StartConversation(convId);
                        }
					}
			}
			catch { }
		}
	}
}
