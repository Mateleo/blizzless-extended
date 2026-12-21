using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.StateMachines;
using Item = DiIiS_NA.GameServer.GSSystem.ItemsSystem.Item;

namespace DiIiS_NA.GameServer.Core
{
	public class InventoryGrid : IRevealable
	{
		static readonly Logger Logger = LogManager.CreateLogger(nameof(InventoryGrid));

		public int EquipmentSlot { get; private set; }
		public int Rows => _grid.Rows;
		public int Columns => _grid.Columns;
		public Dictionary<uint, Item> Items { get; private set; }
		private readonly InventoryGridModel _grid;

		private readonly Actor _owner;

		public struct InventorySize
		{
			public int Width;
			public int Height;
		}

		public struct InventorySlot
		{
			public int Row;
			public int Column;
		}

		public InventoryGrid(Actor owner, int rows, int columns, int slot = 0)
		{
			_grid = new InventoryGridModel(rows, columns);
			_owner = owner;
			Items = new Dictionary<uint, Item>();
			EquipmentSlot = slot;
		}

		public void ResizeGrid(int rows, int columns) => _grid.Resize(rows, columns);

		public void Clear()
		{
			Items.Clear();
			_grid.Clear();
		}

		public InventorySize GetItemInventorySize(Item item)
		{
			if (EquipmentSlot == (int)EquipmentSlotId.Vendor || EquipmentSlot == (int)EquipmentSlotId.VendorBuyback)
				return new InventorySize() { Width = 1, Height = 1 };

			if(item.ItemType.Name == "TreasureBag")
				return new InventorySize() { Width = 1, Height = 2 };

			if (Item.IsWeapon(item.ItemType) || Item.IsArmor(item.ItemType) || Item.IsOffhand(item.ItemType))
			{
				if (!Item.IsBelt(item.ItemType))
					return new InventorySize() { Width = 1, Height = 2 };
			}

			return new InventorySize() { Width = 1, Height = 1 };
		}

		public bool FreeSpace(Item item, int row, int column)
		{
			InventorySize size = GetItemInventorySize(item);
			return _grid.FreeSpace(item.GlobalID, row, column, size.Width, size.Height);
		}

		private int CollectOverlappingItems(Item item, int row, int column)
		{
			InventorySize dropSize = GetItemInventorySize(item);
			return _grid.CountOverlapping(item.GlobalID, row, column, dropSize.Width, dropSize.Height);
		}

		public void RemoveItem(Item item)
		{
			Items.Remove(item.GlobalID);
			_grid.Remove(item.GlobalID);
			if (_owner is Player ownerPlayer)
			{
				ownerPlayer.Inventory.RemoveItemFromDB(item);
			}
		}

		public void DeleteItem(Item item)
		{
			Items.Remove(item.GlobalID);
			_grid.Remove(item.GlobalID);

			foreach (var plr in _owner.World.Players.Values)
				item.Unreveal(plr);
		}

		public bool HaveEnough(int GBid, int count)
		{
			List<Item> baseItems = Items.Values.Where(i => i.GBHandle.GBID == GBid).ToList();
			int have = 0;
			foreach (var itm in baseItems)
				have += itm.Attributes[GameAttributes.ItemStackQuantityLo];

			Logger.MethodTrace($"gbid {GBid}, count {have}");

			return (have >= count);
		}

		public int TotalItemCount(int GBid)
		{
			List<Item> baseItems = Items.Values.Where(i => i.GBHandle.GBID == GBid).ToList();
			int have = 0;
			foreach (var itm in baseItems)
				have += itm.Attributes[GameAttributes.ItemStackQuantityLo];

			return have;
		}

		public void GrabSomeItems(int GBid, int count)
		{
			List<Item> baseItems = Items.Values.Where(i => i.GBHandle.GBID == GBid).ToList();
			int estimate = count;
			List<Item> consumed = new List<Item>();
			foreach (var itm in baseItems)
			{
				if (itm.Attributes[GameAttributes.ItemStackQuantityLo] > estimate)
				{
					itm.UpdateStackCount(itm.Attributes[GameAttributes.ItemStackQuantityLo] - estimate);
					break;
				}

				estimate -= itm.Attributes[GameAttributes.ItemStackQuantityLo];
				consumed.Add(itm);
			}
			foreach (var itm in consumed)
			{
				RemoveItem(itm);
				itm.Unreveal(itm.Owner as Player);
			}
		}

		public void UnplaceItem(Item item)
		{
			Items.Remove(item.GlobalID);
			_grid.Remove(item.GlobalID);
		}

		public void PlaceItem(Item item, int row, int column)
		{
			InventorySize size = GetItemInventorySize(item);

			if (!_grid.TryPlace(item.GlobalID, row, column, size.Width, size.Height)) return;

			if (!Items.ContainsKey(item.GlobalID)) Items.Add(item.GlobalID, item);

			item.Owner = _owner;
			item.SetInventoryLocation(EquipmentSlot, column, row);
		}

		public void AddItem(Item item, int row, int column)
		{
			InventorySize size = GetItemInventorySize(item);

			if (!_grid.InBounds(row, column, size.Width, size.Height)) return;

			if (item.IsStackable() && _owner is Player)
			{
				List<Item> baseItems = Items.Values.Where(i => i.GBHandle.GBID == item.GBHandle.GBID).ToList();
				foreach (var baseItem in baseItems.Where(baseItem => baseItem.Attributes[GameAttributes.ItemStackQuantityLo] + item.Attributes[GameAttributes.ItemStackQuantityLo] <= baseItem.ItemDefinition.MaxStackSize))
				{
					baseItem.UpdateStackCount(baseItem.Attributes[GameAttributes.ItemStackQuantityLo] + item.Attributes[GameAttributes.ItemStackQuantityLo]);
					baseItem.Attributes.SendChangedMessage((_owner as Player).InGameClient);

					return;
				}
			}

			if (!_grid.TryPlace(item.GlobalID, row, column, size.Width, size.Height)) return;

			if (!Items.ContainsKey(item.GlobalID)) Items.Add(item.GlobalID, item);

			item.Owner = _owner;
			if (_owner is Player ownerPlayer)
			{
				item.SetInventoryLocation(EquipmentSlot, column, row);
				if (EquipmentSlot == 15)
					ownerPlayer.Inventory.SaveItemToDB(ownerPlayer.Toon.GameAccount.DBGameAccount, null, EquipmentSlotId.Stash, item);
				else
					ownerPlayer.Inventory.SaveItemToDB(ownerPlayer.Toon.GameAccount.DBGameAccount, ownerPlayer.Toon.DbToon, EquipmentSlotId.Inventory, item);
			}
		}

		public bool AddItem(Item item)
		{
			return AddItem(-1, -1, item);
		}
		public bool AddItem(int minRow, int maxRow, Item item)
		{
			InventorySlot? slot = FindSlotForItem(minRow, maxRow, item);
			if (slot.HasValue)
			{
				AddItem(item, slot.Value.Row, slot.Value.Column);
				return true;
			}
			else
			{
				Logger.Error("Can't find slot in backpack to add item {0}", item.SNO);
				if (_owner is Player)
					_owner.World.DropItem((_owner as Player), item);
				return false;
			}
		}

		public bool AddVendorItem(int minRow, int maxRow, Item item)
		{
			InventorySlot? slot = FindSlotForItem(minRow, maxRow, item);
			if (slot.HasValue)
			{
				PlaceItem(item, slot.Value.Row, slot.Value.Column);
				return true;
			}
			else
			{
				Logger.Error("Can't find slot in backpack to add item {0}", item.SNO);
				return false;
			}
		}

		public Boolean HasFreeSpace(Item item)
		{
			return (FindSlotForItem(-1, -1, item) != null);
		}

		public Boolean HasFreeSpace(int minRow, int maxRow, Item item)
		{
			return (FindSlotForItem(minRow, maxRow, item) != null);
		}

		public Boolean HasFreeSpace(Item item, int row, int column)
		{
			InventorySize size = GetItemInventorySize(item);
			if (EquipmentSlot == 0 && size.Height > 1 && row > Rows - size.Height) return false;
			if (!_grid.FreeSpace(item.GlobalID, row, column, size.Width, size.Height)) return false;
			if (size.Height > 1 && row + 2 < Rows)
			{
				Item TryCheckItem2 = GetItem(row + 2, column);
				if (TryCheckItem2 != null && TryCheckItem2.InventoryLocation.X == column && TryCheckItem2.InventoryLocation.Y == row + 1)
					return false;
			}
			return true;
		}

		public bool Contains(uint itemId) => Items.ContainsKey(itemId);

		public bool Contains(Item item) => Contains(item.GlobalID);

		public InventorySlot? FindSlotForItem(int minRow, int maxRow, Item item)
		{
			InventorySize size = GetItemInventorySize(item);
			var found = _grid.FindSlot(item.GlobalID, minRow, maxRow, size.Width, size.Height);
			return found is { } slot ? new InventorySlot { Row = slot.Row, Column = slot.Col } : null;
		}

		public Item GetItem(int row, int column)
		{
			return GetItem(_grid.GetCell(row, column));
		}

		public bool Reveal(Player player)
		{
			if (_owner == null || _owner.World == null)
				return false;

			foreach (var item in Items.Values)
				item.Reveal(player);

			return true;
		}

		public bool Unreveal(Player player)
		{
			if (_owner == null || _owner.World == null)
				return false;

			foreach (var item in Items.Values)
				item.Unreveal(player);

			return true;
		}

		public Item GetItem(uint itemId)
		{
			if (!Items.TryGetValue(itemId, out var item))
				return null;
			return item;
		}

		public Item GetItemByDynId(Player plr, uint dynId)
		{
			return Items.Values.SingleOrDefault(it => it.IsRevealedToPlayer(plr) && it.DynamicID(plr) == dynId);
		}
	}
}
