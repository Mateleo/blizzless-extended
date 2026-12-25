using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.Core;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.LoginServer.AccountsSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using static DiIiS_NA.Core.MPQ.FileFormats.GameBalance;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	public class Inventory : IMessageConsumer, IRevealable
	{

		static readonly Logger Logger = LogManager.CreateLogger();

		private readonly Player _owner;

		private readonly int[] _stashBuyValue = { 100000, 200000, 300000 };

		public bool Loaded { get; private set; }
		public bool StashLoaded { get; private set; }
		public bool StashRevealed { get; set; }
		private Equipment _equipment;
		private InventoryGrid _inventoryGrid;
		private InventoryGrid _stashGrid;
		private InventoryGrid _buybackGrid;
		private Item _inventoryGold;
		public int Platinum;
		private uint[] _skillSocketRunes;

		public Inventory(Player owner)
		{
			_owner = owner;
			_equipment = new Equipment(owner);
			_inventoryGrid = new InventoryGrid(owner, owner.Attributes[GameAttributes.Backpack_Slots] / 10, 10);
			_stashGrid = new InventoryGrid(owner, owner.Attributes[GameAttributes.Shared_Stash_Slots] / 7, 7, (int)EquipmentSlotId.Stash);
			_buybackGrid = new InventoryGrid(owner, 1, 20, (int)EquipmentSlotId.VendorBuyback);
			_skillSocketRunes = new uint[6];
			StashRevealed = false;
		}

		private void AcceptMoveRequest(Item item)
		{
			UpdateCurrencies();
		}

		public List<Item> GetBackPackItems()
		{
			return new List<Item>(_inventoryGrid.Items.Values);
		}

		public InventoryGrid GetBag()
		{
			return _inventoryGrid;
		}

		public List<Item> GetStashItems()
		{
			return new List<Item>(_stashGrid.Items.Values);
		}

		public List<Item> GetEquippedItems()
		{
			return _equipment.Items.Values.ToList();
		}

		public List<Item> GetBuybackItems()
		{
			return new List<Item>(_buybackGrid.Items.Values);
		}

		public InventoryGrid GetBuybackGrid()
		{
			return _buybackGrid;
		}

		public bool HaveEnough(int gBid, int count, Player player = null)
		{
            if (player != null && gBid == 2087837753)
            {
                var playerAcc = player.InGameClient.BnetClient.Account.GameAccount;
                return playerAcc.CraftItem4 >= count;
            }

            return (_inventoryGrid.TotalItemCount(gBid) + _stashGrid.TotalItemCount(gBid)) >= count;
		}

		public void GrabSomeItems(int gBid, int count)
		{

            if (_inventoryGrid.HaveEnough(gBid, count))
				_inventoryGrid.GrabSomeItems(gBid, count);
			else
			{
				int inBag = _inventoryGrid.TotalItemCount(gBid);
				_inventoryGrid.GrabSomeItems(gBid, inBag);
				count -= inBag;
				_stashGrid.GrabSomeItems(gBid, count);
			}
		}

		public int GetGearScore()
		{
			return GetEquippedItems().Where(item => item.Attributes[GameAttributes.Item_Binding_Level_Override] == 0).Select(i => i.Rating).Sum();
		}

		public int GetAvgLevel()
		{
			if (GetEquippedItems().Count == 0) return 0;
			return (int)GetEquippedItems().Select(item => item.ItemDefinition.ItemLevel).Average();
		}

		public void SendVisualInventory(Player player)
		{
			player.World.BroadcastIfRevealed(plr => new VisualInventoryMessage()
			{
				ActorID = _owner.DynamicID(plr),
				EquipmentList = new VisualEquipment()
				{
					Equipment = _equipment.GetVisualEquipment(),
					CosmeticEquipment = _equipment.GetVisualCosmeticEquipment()
				},
			}, _owner);
		}

		public D3.Hero.VisualEquipment GetVisualEquipment()
		{
			return _equipment.GetVisualEquipmentForToon();
		}

		public bool HasInventorySpace(Item item)
		{
			return _inventoryGrid.HasFreeSpace(item);
		}

		public bool PickUp(Item item)
		{

			if (_inventoryGrid.Contains(item) || _equipment.IsItemEquipped(item))
				return false;

			if (item.IsStackable())
			{
				List<Item> baseItems = FindSameItems(item.GBHandle.GBID);
				foreach (Item baseItem in baseItems)
				{
					if (baseItem.Attributes[GameAttributes.ItemStackQuantityLo] + item.Attributes[GameAttributes.ItemStackQuantityLo] <= baseItem.ItemDefinition.MaxStackSize)
					{
						baseItem.UpdateStackCount(baseItem.Attributes[GameAttributes.ItemStackQuantityLo] + item.Attributes[GameAttributes.ItemStackQuantityLo]);
						baseItem.Attributes.SendChangedMessage(_owner.InGameClient);

						item.Destroy();
						return true;
					}
				}
			}

			bool success = false;
			if (!_inventoryGrid.HasFreeSpace(item))
			{
				_owner.InGameClient.SendMessage(new ACDPickupFailedMessage()
				{
					IsCurrency = false,
					Reason = ACDPickupFailedMessage.Reasons.InventoryFull,
					ItemID = unchecked((uint)-1)
				});
				_owner.PlayEffect(Effect.PickupFailOverburden1, null, false);
			}
			else
			{
				item.CurrentState = ItemState.PickingUp;
				if (item.HasWorldLocation && item.World != null)
				{
					item.Owner = _owner;
					item.World.Leave(item);
				}

				_inventoryGrid.AddItem(item);

				if (_owner.GroundItems.ContainsKey(item.GlobalID))
					_owner.GroundItems.Remove(item.GlobalID);
				success = true;
				item.CurrentState = ItemState.Normal;

				foreach (var plr in _owner.World.Players.Values)
					if (plr != _owner)
						item.Unreveal(plr);
				AcceptMoveRequest(item);
			}

			if (item.ItemType.Name.Contains("TemplarSpecial"))
				_owner.GrantCriteria(74987243307208);
			if (item.ItemType.Name.Contains("EnchantressSpecial"))
				_owner.GrantCriteria(74987243308421);
			if (item.ItemType.Name.Contains("ScoundrelSpecial"))
				_owner.GrantCriteria(74987243308422);

			_owner.PlayEffect(Effect.Sound, 196576);
			return success;
		}

		public void EquipItem(Item item, int slot, bool save = true)
		{
			_equipment.EquipItem(item, slot, save);
			if (save) ChangeItemSlotDB(slot, item);
		}

		public List<Item> PublicFindSameItems(int gbid)
		{
			return FindSameItems(gbid);
		}

		private List<Item> FindSameItems(int gbid)
		{
			return _inventoryGrid.Items.Values.Where(i => i.GBHandle.GBID == gbid).ToList();
		}

		private static readonly List<string> OneHandedWeapons = new List<string>{
			"Axe",
			"Sword",
			"Mace",
			"FistWeapon",
			"MightyWeapon1H",
			"Flail1H",
			"CeremonialDagger",
			"Dagger",
			"Spear",
			"HandXbow",
			"Wand",
			"Scythe1H"
		};

		private static readonly List<string> TwoHandedWeapons = new List<string>{
			"Axe2H",
			"Sword2H",
			"Mace2H",
			"CombatStaff",
			"MightyWeapon2H",
			"Staff",
			"Flail2H",
			"Polearm",
			"Bow",
			"Crossbow",
			"Scythe2H"
		};

		public static List<ItemTypeTable> GambleTypes(string placeholderName)
		{
			string itemType = placeholderName.Substring(3);
			if (itemType.Contains("Pants"))
				itemType = "Legs";
			if (itemType.Contains("Phylactery"))
				itemType = "NecromancerOffhand";
			var itemTypes = itemType.Contains("1HWeapon") ? OneHandedWeapons
				: itemType.Contains("2HWeapon") ? TwoHandedWeapons
				: new List<string> { itemType };
			return itemTypes.Select(ItemGroup.FromString).Where(type => type != null).ToList();
		}

		public bool BuyItem(ActorSystem.Actor vendor, Item originalItem, bool buyback)
		{
			if (originalItem.ItemDefinition.Name.StartsWith("PH_"))
			{
				var gambled = ItemGenerator.GetRandomItemOfType(_owner, GambleTypes(originalItem.ItemDefinition.Name));
				if (AltarOfRites.Has(_owner, AltarOfRites.KadalaLegendaries) && gambled?.Attributes[GameAttributes.Item_Quality_Level] < 9 &&
				    ItemGenerator.GetRandomItemOfType(_owner, GambleTypes(originalItem.ItemDefinition.Name)) is { } second &&
				    second.Attributes[GameAttributes.Item_Quality_Level] >= 9) gambled = second;
				if (gambled == null)
				{
					Logger.Warn("No item to gamble for {0} at level {1}.", originalItem.ItemDefinition.Name, _owner.Level);
					return false;
				}
				_inventoryGrid.AddItem(gambled);
			}
			else
			{
				if (Item.IsDye(originalItem.ItemType) || Item.IsPotion(originalItem.ItemType))
				{
					Item newItem = ItemGenerator.CloneItem(originalItem);
					newItem.DBInventory = null;
					_inventoryGrid.AddItem(newItem);
				}
				else
				{
					if (buyback)
						_buybackGrid.DeleteItem(originalItem);
					else
						(vendor as Vendor).DeleteItem(originalItem);
					_inventoryGrid.AddItem(originalItem);
				}
			}
			return true;
		}

		public void SellItem(ActorSystem.Actor vendor, int itemId)
		{
			Item item = _inventoryGrid.GetItemByDynId(_owner, (uint)itemId);
			if (item == null) return;
			int cost = item.SellValue();
			_inventoryGrid.RemoveItem(item);
			item.Unreveal(_owner);
			AddGoldAmount(cost);
			(vendor as Vendor).AddBuybackItem(item, _owner);
			_owner.PlayEffect(Effect.Sound, 36744);
		}

		public bool CheckItemSlots(Item target_item, int destination_slot)
		{
			if (destination_slot == 0 || destination_slot == 15) return true;

			if (Item.IsGem(target_item.ItemType)) return false;

			if (target_item.Attributes[GameAttributes.Requirement, 67] > (_owner.Level + 5) && !AltarOfRites.Has(_owner, AltarOfRites.NoLevelRequirement)) return false;
			if (destination_slot == 14 || destination_slot == 16 || destination_slot == 17)
				return false;

			if (!(destination_slot == 3 || destination_slot == 4 || destination_slot == 21 || destination_slot == 22) && Item.IsWeapon(target_item.ItemType)) return false;
			if (destination_slot != 1 && destination_slot != 27 && Item.IsHelm(target_item.ItemType)) return false;
			if (destination_slot != 2 && destination_slot != 28 && Item.IsChestArmor(target_item.ItemType)) return false;
			if (!(destination_slot == 13 || destination_slot == 24) && Item.IsAmulet(target_item.ItemType)) return false;
			if (!(destination_slot == 11 || destination_slot == 12 || destination_slot == 25 || destination_slot == 26) && Item.IsRing(target_item.ItemType)) return false;

			if (destination_slot is >= 1 and <= 13)
			{
				var type = target_item.ItemType;
				if ((int)type.BodySlot1 != destination_slot && (int)type.BodySlot2 != destination_slot &&
				    (int)type.BodySlot3 != destination_slot && (int)type.BodySlot4 != destination_slot)
					return false;
			}

			return true;
		}

		public const int PotionButtonSlot = 17;

		public Item GetButtonPotion() => _equipment.GetEquipment(PotionButtonSlot);

		public void EquipPotion(Item item)
		{
			int x = item.InventoryLocation.X, y = item.InventoryLocation.Y;
			var old = _equipment.GetEquipment(PotionButtonSlot);
			_inventoryGrid.UnplaceItem(item);
			if (old != null)
			{
				_equipment.UnequipItem(old);
				ChangeItemSlotDB(0, old);
				ChangeItemLocationDB(x, y, old);
				old.SetInventoryLocation(0, x, y);
				_inventoryGrid.PlaceItem(old, y, x);
			}
			_equipment.EquipItem(item, PotionButtonSlot);
			_owner.SetPotionButton(item);
		}

		public bool UnequipPotion()
		{
			var potion = _equipment.GetEquipment(PotionButtonSlot);
			if (potion == null) return true;
			if (_inventoryGrid.FindSlotForItem(-1, -1, potion) is not { } slot) return false;
			_equipment.UnequipItem(potion);
			ChangeItemSlotDB(0, potion);
			ChangeItemLocationDB(slot.Column, slot.Row, potion);
			_inventoryGrid.PlaceItem(potion, slot.Row, slot.Column);
			_owner.SetPotionButton(null);
			return true;
		}

		public void HandleInventoryRequestMoveMessage(InventoryRequestMoveMessage request)
		{
			Item item = GetItemByDynId(_owner, request.ItemID);

			if (item == null)
			{
				if (_owner.ActiveHireling == null)
					return;
				else
					item = _owner.ActiveHireling.GetItemByDynId(_owner, request.ItemID);
			}

			// The potion button: the 2.8 client drops a potion on it as a move to equipment slot 17 (no
			// ChangeUsableItemMessage). The potion stays in the bag; the button points at it.
			if (request.Location.EquipmentSlot == PotionButtonSlot)
			{
				if (Item.IsPotion(item.ItemType) && _inventoryGrid.Items.ContainsKey(item.GlobalID))
					EquipPotion(item);
				return;
			}

			if (!CheckItemSlots(item, request.Location.EquipmentSlot)) return;

			if (item.InvLoc(_owner).EquipmentSlot > 20)
			{
				if (_owner.ActiveHireling != null)
					_owner.ActiveHireling.UnequipItem(_owner, item.InvLoc(_owner).EquipmentSlot, item);
				return;
			}

			if (request.Location.EquipmentSlot > 20)
			{
				var sourceGrid = (item.InvLoc(_owner).EquipmentSlot == 0 ? _inventoryGrid : item.InvLoc(_owner).EquipmentSlot == (int)EquipmentSlotId.Stash ? _stashGrid : null);
				sourceGrid.UnplaceItem(item);
				if (_owner.ActiveHireling != null)
				{
					_owner.ActiveHireling.UnequipItemFromSlot(_owner, request.Location.EquipmentSlot);
					_owner.ActiveHireling.EquipItem(_owner, request.Location.EquipmentSlot, item);
				}
				return;
			}
			if (request.Location.EquipmentSlot != 0 && request.Location.EquipmentSlot != (int)EquipmentSlotId.Stash)
			{
				var sourceGrid = (item.InvLoc(_owner).EquipmentSlot == 0 ? _inventoryGrid :
					item.InvLoc(_owner).EquipmentSlot == (int)EquipmentSlotId.Stash ? _stashGrid : null);

				int targetEquipSlot = request.Location.EquipmentSlot;
				if (Item.Is2H(item.ItemType)) targetEquipSlot = (int)EquipmentSlotId.Main_Hand;

				if (IsValidEquipmentRequest(item, targetEquipSlot))
				{
					Item oldEquipItem = _equipment.GetEquipment(targetEquipSlot);

					if (oldEquipItem == null)
					{
						if (sourceGrid == null)
							_equipment.UnequipItem(item);
						else
							sourceGrid.UnplaceItem(item);
						_equipment.EquipItem(item, targetEquipSlot);
						AcceptMoveRequest(item);
					}
					else
					{
						if (_equipment.IsItemEquipped(item))
						{
							if (!IsValidEquipmentRequest(oldEquipItem, item.EquipmentSlot))
								return;

							int oldEquipmentSlot = _equipment.UnequipItem(item);
							_equipment.EquipItem(item, targetEquipSlot);
							_equipment.EquipItem(oldEquipItem, oldEquipmentSlot);

						}
						else
						{
							int x = item.InventoryLocation.X;
							int y = item.InventoryLocation.Y;
							sourceGrid.UnplaceItem(item);
							int oldEquipmentSlot = item.EquipmentSlot;
							_equipment.UnequipItem(oldEquipItem);
							ChangeItemSlotDB(oldEquipmentSlot, oldEquipItem);
							ChangeItemLocationDB(x, y, oldEquipItem);
							Logger.Trace("HandleInventoryRequestMoveMessage, Slot: {0}, x: {1}, y: {2}", targetEquipSlot, request.Location.Column, request.Location.Row);
							oldEquipItem.SetInventoryLocation(oldEquipmentSlot, x, y);
							sourceGrid.PlaceItem(oldEquipItem, y, x);
							_equipment.EquipItem(item, targetEquipSlot);
						}
						AcceptMoveRequest(item);
						AcceptMoveRequest(oldEquipItem);
					}

					SendVisualInventory(_owner);
				}
			}
			else
			{
				var destGrid = (request.Location.EquipmentSlot == 0 ? _inventoryGrid : _stashGrid);
				var sourceGrid = (item.EquipmentSlot == 0 ? _inventoryGrid : _stashGrid);

				if (destGrid.HasFreeSpace(item, request.Location.Row, request.Location.Column))
				{
					if (sourceGrid.GetItemInventorySize(item).Height == 2)
					{
						try
						{
							Item crossitem = sourceGrid.GetItem(request.Location.Row + 1, request.Location.Column);
							if (crossitem != null)
							{
								sourceGrid.GetItem(request.Location.Row + 1, request.Location.Column);
								ChangeItemSlotDB(item.EquipmentSlot, crossitem);
								ChangeItemLocationDB(item.InventoryLocation.X, item.InventoryLocation.Y + 1, crossitem);
								sourceGrid.PlaceItem(crossitem, item.InventoryLocation.Y + 1, item.InventoryLocation.X);
							}
						}
						catch
						{
							Item crossitem = sourceGrid.GetItem(request.Location.Column, request.Location.Row + 1);
							if (crossitem != null)
							{
								sourceGrid.GetItem(request.Location.Row + 1, request.Location.Column);
								ChangeItemSlotDB(item.EquipmentSlot, crossitem);
								ChangeItemLocationDB(item.InventoryLocation.X, item.InventoryLocation.Y + 1, crossitem);
								sourceGrid.PlaceItem(crossitem, item.InventoryLocation.Y + 1, item.InventoryLocation.X);
							}
						}
					}

					if (_equipment.IsItemEquipped(item))
					{
						if (_equipment.UnequipItem(item) == PotionButtonSlot)
							_owner.SetPotionButton(null);
						SendVisualInventory(_owner);
					}
					else
					{
						sourceGrid.UnplaceItem(item);
					}
					ChangeItemSlotDB(request.Location.EquipmentSlot, item);
					ChangeItemLocationDB(request.Location.Column, request.Location.Row, item);
					if (item.InvLoc(_owner).EquipmentSlot != request.Location.EquipmentSlot)
						AcceptMoveRequest(item);
					destGrid.PlaceItem(item, request.Location.Row, request.Location.Column);
					Logger.Trace("HandleInventoryRequestMoveMessage, Slot: {0}, x: {1}, y: {2}", request.Location.EquipmentSlot, request.Location.Column, request.Location.Row);
				}
				else
				{
					if (_equipment.IsItemEquipped(item))
					{
						SendVisualInventory(_owner);
						return;
					}

					Item oldItem = destGrid.GetItem(request.Location.Row, request.Location.Column);

					if (item.IsStackable() && item.GBHandle.GBID == oldItem.GBHandle.GBID && oldItem.Attributes[GameAttributes.ItemStackQuantityLo] < oldItem.ItemDefinition.MaxStackSize)
					{
						if (item.Attributes[GameAttributes.ItemStackQuantityLo] + oldItem.Attributes[GameAttributes.ItemStackQuantityLo] <= oldItem.ItemDefinition.MaxStackSize)
						{
							oldItem.UpdateStackCount(oldItem.Attributes[GameAttributes.ItemStackQuantityLo] + item.Attributes[GameAttributes.ItemStackQuantityLo]);
							DestroyInventoryItem(item);
							oldItem.Attributes.SendChangedMessage((_owner as Player).InGameClient);
						}
						else
						{
							item.UpdateStackCount(item.Attributes[GameAttributes.ItemStackQuantityLo] - (oldItem.ItemDefinition.MaxStackSize - oldItem.Attributes[GameAttributes.ItemStackQuantityLo]));
							item.Attributes.SendChangedMessage((_owner as Player).InGameClient);
							oldItem.UpdateStackCount(oldItem.ItemDefinition.MaxStackSize);
							oldItem.Attributes.SendChangedMessage((_owner as Player).InGameClient);
						}
						Logger.Trace("HandleInventoryRequestMoveMessage(StackMerge) Slot: {0}, x: {1}, y: {2}", request.Location.EquipmentSlot, request.Location.Row, request.Location.Column);
					}
					else
					{
						bool Replaced = false;
						bool ReplacedNew = false;
						if (oldItem == null) oldItem = destGrid.GetItem(request.Location.Row + 1, request.Location.Column);
						if (oldItem == null) oldItem = destGrid.GetItem(request.Location.Row + 2, request.Location.Column);
						int oldEquipmentSlot = item.EquipmentSlot;
						int new_x = item.InventoryLocation.X;
						int new_y = item.InventoryLocation.Y;
						int old_x = oldItem.InventoryLocation.X;
						int old_y = oldItem.InventoryLocation.Y;
						sourceGrid.UnplaceItem(item);
						destGrid.UnplaceItem(oldItem);
						if (sourceGrid.GetItemInventorySize(item).Height == 2 && destGrid.GetItemInventorySize(oldItem).Height == 1 && new_x == old_x)
						{
							if (new_y - old_y < 2 && new_y - old_y > -2)
								new_y++;
						}
						else if (sourceGrid.GetItemInventorySize(item).Height == 1 && destGrid.GetItemInventorySize(oldItem).Height == 2 && new_x == old_x)
						{
							if (sourceGrid.HasFreeSpace(oldItem, new_y, new_x))
							{
								if (new_y - old_y <= 2 && new_y - old_y >= -2)
									new_y--;
								if (item.InventoryLocation.Y > 0)
								{
									var addedItem = destGrid.GetItem(item.InvLoc(_owner).Row - 1, item.InvLoc(_owner).Column);
									if (addedItem != null)
									{
										ChangeItemSlotDB(request.Location.EquipmentSlot, addedItem);
										ChangeItemLocationDB(old_x, old_y++, addedItem);
										destGrid.PlaceItem(addedItem, old_y++, old_x);
									}
								}
								else
								{
									new_y++;
									old_y++;
								}

							}
							else
							{
								if (new_y < 5)
								{
									var addedItem = destGrid.GetItem(item.InvLoc(_owner).Row + 1, item.InvLoc(_owner).Column);
									if (addedItem != null)
									{
										if (sourceGrid.GetItemInventorySize(addedItem).Height != 2)
										{
											ChangeItemSlotDB(request.Location.EquipmentSlot, addedItem);
											ChangeItemLocationDB(old_x, old_y + 1, addedItem);
											destGrid.PlaceItem(addedItem, old_y + 1, old_x);
										}
									}
									;
								}
								else
								{
									new_y--;
								}
							}
						}
						else if (sourceGrid.GetItemInventorySize(item).Height == 1 && destGrid.GetItemInventorySize(oldItem).Height == 2 && new_x != old_x)
						{
							if (!sourceGrid.HasFreeSpace(oldItem, item.InvLoc(_owner).Row + 1, item.InvLoc(_owner).Column))
							{
								if (new_y < 5)
								{
									var addedItem = destGrid.GetItem(item.InventoryLocation.Y + 1, item.InventoryLocation.X);
									if (addedItem != null)
									{
										if (sourceGrid.GetItemInventorySize(addedItem).Height == 2)
										{
											if (!sourceGrid.HasFreeSpace(oldItem))
											{
												_owner.InGameClient.SendMessage(new ACDPickupFailedMessage()
												{
													IsCurrency = false,
													Reason = ACDPickupFailedMessage.Reasons.InventoryFull,
													ItemID = unchecked((uint)-1)
												});
												_owner.PlayEffect(Effect.PickupFailOverburden1, null, false);
											}
											else
											{
												sourceGrid.RemoveItem(oldItem);
												sourceGrid.AddItem(oldItem);
												ChangeItemSlotDB(oldEquipmentSlot, oldItem);
												ChangeItemLocationDB(oldItem.InventoryLocation.X, oldItem.InventoryLocation.Y, oldItem);
												Replaced = true;
											}
										}
										else
										{
											ChangeItemSlotDB(request.Location.EquipmentSlot, addedItem);
											ChangeItemLocationDB(old_x, old_y + 1, addedItem);
											destGrid.PlaceItem(addedItem, old_y + 1, old_x);
										}
									}
								}
								else
								{
									new_y--;
								}
							}
						}
						else if (sourceGrid.GetItemInventorySize(item).Height == 2 && destGrid.GetItemInventorySize(oldItem).Height == 2)
						{
							old_x = request.Location.Column;
							old_y = request.Location.Row;
							if (!sourceGrid.HasFreeSpace(oldItem))
							{
								_owner.InGameClient.SendMessage(new ACDPickupFailedMessage()
								{
									IsCurrency = false,
									Reason = ACDPickupFailedMessage.Reasons.InventoryFull,
									ItemID = unchecked((uint)-1)
								});
								_owner.PlayEffect(Effect.PickupFailOverburden1, null, false);
								Replaced = true;
								ReplacedNew = true;
							}
							else
							{
								Replaced = true;
							}
						}

						if (!Replaced)
						{
							ChangeItemSlotDB(oldEquipmentSlot, oldItem);
							ChangeItemLocationDB(new_x, new_y, oldItem);
						}
						if (!ReplacedNew)
						{
							ChangeItemSlotDB(request.Location.EquipmentSlot, item);
							ChangeItemLocationDB(old_x, old_y, item);
						}
						Logger.Trace("HandleInventoryRequestMoveMessage, Slot: {0}, x: {1}, y: {2}", request.Location.EquipmentSlot, request.Location.Row, request.Location.Column);
						if (!ReplacedNew)
							destGrid.PlaceItem(item, old_y, old_x);
						if (!Replaced)
							sourceGrid.PlaceItem(oldItem, new_y, new_x);
						if (Replaced)
						{
							sourceGrid.RemoveItem(oldItem);
							sourceGrid.AddItem(oldItem);
							ChangeItemSlotDB(oldEquipmentSlot, oldItem);
							ChangeItemLocationDB(oldItem.InventoryLocation.X, oldItem.InventoryLocation.Y, oldItem);
						}
					}
				}
			}

			RefreshInventoryToClient();
			CheckAchievements();
		}

		private void Recheckall()
		{

		}

		private void CheckAchievements()
		{
			if (GetEquippedItems().Count == 0) return;

			if (GetAvgLevel() >= 25)
				_owner.GrantAchievement(74987243307124);
			if (GetAvgLevel() >= 60)
				_owner.GrantAchievement(74987243307126);

			var items = GetEquippedItems();
			if (items.Any(item => ItemGroup.IsSubType(item.ItemType, "Belt_Barbarian")) && (items.Any(item => ItemGroup.IsSubType(item.ItemType, "MightyWeapon1H")) || items.Any(item => ItemGroup.IsSubType(item.ItemType, "MightyWeapon2H"))))
				_owner.GrantAchievement(74987243307046);
			if (items.Any(item => ItemGroup.IsSubType(item.ItemType, "Cloak")) && items.Any(item => ItemGroup.IsSubType(item.ItemType, "HandXbow")))
				_owner.GrantAchievement(74987243307058);
			if (items.Any(item => ItemGroup.IsSubType(item.ItemType, "SpiritStone_Monk")) && (items.Any(item => ItemGroup.IsSubType(item.ItemType, "FistWeapon")) || items.Any(item => ItemGroup.IsSubType(item.ItemType, "CombatStaff"))))
				_owner.GrantAchievement(74987243307544);
			if (items.Any(item => ItemGroup.IsSubType(item.ItemType, "VoodooMask")) && items.Any(item => ItemGroup.IsSubType(item.ItemType, "CeremonialDagger")) && items.Any(item => ItemGroup.IsSubType(item.ItemType, "Mojo")))
				_owner.GrantAchievement(74987243307561);
			if (items.Any(item => ItemGroup.IsSubType(item.ItemType, "WizardHat")) && items.Any(item => ItemGroup.IsSubType(item.ItemType, "Wand")) && items.Any(item => ItemGroup.IsSubType(item.ItemType, "Orb")))
				_owner.GrantAchievement(74987243307582);
		}

		public void HandleInventoryRequestQuickMoveMessage(InventoryRequestQuickMoveMessage request)
		{
			Item item = GetItemByDynId(_owner, request.ItemID);
			if (item == null || (request.DestEquipmentSlot != (int)EquipmentSlotId.Stash && request.DestEquipmentSlot != (int)EquipmentSlotId.Inventory))
				return;

			if (!CheckItemSlots(item, request.DestEquipmentSlot)) return;
			var destinationGrid = request.DestEquipmentSlot == 0 ? _inventoryGrid : _stashGrid;

			var sourceGrid = request.DestEquipmentSlot == 0 ? _stashGrid : _inventoryGrid;

			if (destinationGrid.HasFreeSpace(request.DestRowStart, request.DestRowEnd, item))
			{
				var slot = destinationGrid.FindSlotForItem(request.DestRowStart, request.DestRowEnd, item);
				if (!slot.HasValue) return;
				sourceGrid.UnplaceItem(item);
				ChangeItemSlotDB(request.DestEquipmentSlot, item);
				ChangeItemLocationDB(slot.Value.Column, slot.Value.Row, item);
				destinationGrid.PlaceItem(item, slot.Value.Row, slot.Value.Column);
				Logger.Trace("HandleInventoryRequestQuickMoveMessage, Slot: {0}, pos: {1}|{2}, DestRow: {3}|{4}", request.DestEquipmentSlot, slot.Value.Row, slot.Value.Column, request.DestRowStart, request.DestRowEnd);
			}
		}

		public void CheckWeapons()
		{
			Item itemMainHand = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
			Item itemOffHand = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
			bool bugged = false;
			if (itemOffHand == null) return;

			if (Item.Is2H(itemOffHand.ItemType)) bugged = true;

			if (itemMainHand != null)
			{
				if (Item.Is2H(itemMainHand.ItemType))
				{
					if (Item.IsShield(itemOffHand.ItemType) && !_owner.Attributes[GameAttributes.Allow_2H_And_Shield])
						bugged = true;

					if (Item.IsBow(itemMainHand.ItemType) && !Item.IsQuiver(itemOffHand.ItemType))
						bugged = true;
				}
				else
				{
					if (Item.IsHandXbow(itemMainHand.ItemType) && !Item.IsHandXbow(itemOffHand.ItemType) && !Item.IsQuiver(itemOffHand.ItemType))
						bugged = true;

					if (!Item.IsHandXbow(itemMainHand.ItemType) && Item.IsHandXbow(itemOffHand.ItemType))
						bugged = true;
				}
			}

			if (bugged)
			{
				_equipment.UnequipItem(itemMainHand);
				RemoveItemFromDB(itemMainHand);
				_inventoryGrid.AddItem(itemMainHand);

				_equipment.UnequipItem(itemOffHand);
				RemoveItemFromDB(itemOffHand);
				_inventoryGrid.AddItem(itemOffHand);

				SendVisualInventory(_owner);
			}
		}

		public float AdjustDualWieldMin(PowerSystem.DamageType damageType)
		{
			float mainDmgMin = 0f;
			float offDmgMin = 0f;

			Item itemMainHand = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
			Item itemOffHand = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
			if (itemMainHand != null && Counts(itemMainHand))
				if (itemOffHand != null && Counts(itemOffHand) && !Item.IsOffhand(itemOffHand.ItemType))
				{
					mainDmgMin = itemMainHand.Attributes[GameAttributes.Damage_Weapon_Min_Total, damageType.AttributeKey];
					offDmgMin = itemOffHand.Attributes[GameAttributes.Damage_Weapon_Min_Total, damageType.AttributeKey];
				}

			return (mainDmgMin + offDmgMin) * 0.5f;
		}

		public float AdjustDualWieldDelta(PowerSystem.DamageType damageType)
		{
			float mainDmgDelta = 0f;
			float offDmgDelta = 0f;

			Item itemMainHand = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
			Item itemOffHand = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
			if (itemMainHand != null && Counts(itemMainHand))
				if (itemOffHand != null && Counts(itemOffHand) && !Item.IsOffhand(itemOffHand.ItemType))
				{
					mainDmgDelta = itemMainHand.Attributes[GameAttributes.Damage_Weapon_Delta_Total, damageType.AttributeKey];
					offDmgDelta = itemOffHand.Attributes[GameAttributes.Damage_Weapon_Delta_Total, damageType.AttributeKey];
				}

			return (mainDmgDelta + offDmgDelta) * 0.5f;
		}

		public bool IsDualWielding()
		{
			Item main = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
			Item off = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
			return main != null && off != null && Counts(main) && Counts(off) && !Item.IsOffhand(off.ItemType)
				&& main.Attributes[GameAttributes.Attacks_Per_Second_Item] > 0f && off.Attributes[GameAttributes.Attacks_Per_Second_Item] > 0f;
		}

		public float GetAPS()
		{
			float aps = 0f;

			Item itemMainHand = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
			Item itemOffHand = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
			if (itemMainHand != null)
			{
				float main_aps = itemMainHand.Attributes[GameAttributes.Attacks_Per_Second_Item];
				aps = main_aps;
				if (itemOffHand != null && !Item.IsOffhand(itemOffHand.ItemType))
				{
					float off_aps = itemOffHand.Attributes[GameAttributes.Attacks_Per_Second_Item];
					if (main_aps > 0f && off_aps > 0f)
						aps = 2f / ((1f / (main_aps * 1.15f)) + (1f / (off_aps * 1.15f)));
				}
			}
			else if (itemOffHand != null)
			{
				aps = itemOffHand.Attributes[GameAttributes.Attacks_Per_Second_Item];
			}

			if (aps < 0.5f)
				aps = 0.5f;

			return Math.Min(aps, 4f);
		}

		public float GetMagicFind()
		{
			if (_owner.World == null)
				return GetItemBonus(GameAttributes.Magic_Find);

			var difficulty = _owner.World.Game.Difficulty;
			var mult = 1f;

			switch (difficulty)
			{
				case 0: mult = 0.1f; break;
				case 1: mult = 0.2f; break;
				case 2: mult = 0.3f; break;
				case 3: mult = 0.4f; break;
				case 4: mult = 0.5f; break;
				case 5: mult = 0.6f; break;
				case 6: mult = 0.7f; break;
				case 7: mult = 0.8f; break;
				case 8: mult = 0.9f; break;
				case 9: mult = 1f; break;
				default: mult = 1f; break;
			}

			return GetItemBonus(GameAttributes.Magic_Find) * mult;
		}

		public float GetGoldFind()
		{
			if (_owner.World == null)
				return GetItemBonus(GameAttributes.Gold_Find);

			var difficulty = _owner.World.Game.Difficulty;
			var mult = 1f;

			switch (difficulty)
			{
				case 0: mult = 0.1f; break;
				case 1: mult = 0.2f; break;
				case 2: mult = 0.3f; break;
				case 3: mult = 0.4f; break;
				case 4: mult = 0.5f; break;
				case 5: mult = 0.6f; break;
				case 6: mult = 0.7f; break;
				case 7: mult = 0.8f; break;
				case 8: mult = 0.9f; break;
				case 9: mult = 1f; break;
				default: mult = 1f; break;
			}

			return GetItemBonus(GameAttributes.Gold_Find) * mult;
		}

		private bool IsValidEquipmentRequest(Item item, int equipmentSlot)
		{
			ItemTypeTable type = item.ItemType;

			if (equipmentSlot == (int)EquipmentSlotId.Main_Hand)
			{
				if (!Item.IsWeapon(type))
					return false;

				if (Item.Is2H(type))
				{
					Item itemOffHand = _equipment.GetEquipment(EquipmentSlotId.Off_Hand);
					if (itemOffHand != null)
					{
						if (Item.IsQuiver(itemOffHand.ItemType) && (item.Attributes[GameAttributes.Bow] > 0 || _owner.Attributes[GameAttributes.Crossbow] > 0))
							return true;

						if (Item.IsShield(itemOffHand.ItemType) && _owner.Attributes[GameAttributes.Allow_2H_And_Shield])
							if (!Item.IsBow(type) && (_owner.Attributes[GameAttributes.Crossbow] <= 0))
								return true;

						_equipment.UnequipItem(itemOffHand);
						RemoveItemFromDB(itemOffHand);
						if (!_inventoryGrid.AddItem(itemOffHand))
						{
							_equipment.EquipItem(itemOffHand, (int)EquipmentSlotId.Off_Hand);
							return false;
						}
						AcceptMoveRequest(itemOffHand);
					}
				}
			}
			else if (equipmentSlot == (int)EquipmentSlotId.Off_Hand)
			{
				Item itemMainHand = _equipment.GetEquipment(EquipmentSlotId.Main_Hand);
				if (Item.Is2H(type))
				{

					if (itemMainHand != null)
					{
						_equipment.UnequipItem(itemMainHand);
						RemoveItemFromDB(itemMainHand);
						_inventoryGrid.AddItem(itemMainHand);
						AcceptMoveRequest(itemMainHand);
					}

					AcceptMoveRequest(item);

					SendVisualInventory(_owner);

					return true;
				}
				else if (Item.IsQuiver(type))
				{
					return (_owner.Attributes[GameAttributes.Bow] > 0 || _owner.Attributes[GameAttributes.Crossbow] > 0);
				}
				else if (Item.IsShield(type) && _owner.Attributes[GameAttributes.Allow_2H_And_Shield])
				{
					return true;
				}

				if (itemMainHand != null)
				{
					if (Item.Is2H(itemMainHand.ItemType))
					{
						_equipment.UnequipItem(itemMainHand);
						RemoveItemFromDB(itemMainHand);
						if (!_inventoryGrid.AddItem(itemMainHand))
						{
							_equipment.EquipItem(itemMainHand, (int)EquipmentSlotId.Main_Hand);
							return false;
						}
						AcceptMoveRequest(itemMainHand);
					}
				}
			}
			return true;
		}

		public void OnInventorySplitStackMessage(InventorySplitStackMessage msg)
		{
			Logger.Trace("OnInventorySplitStackMessage()");
			Item itemFrom = GetItemByDynId(_owner, (uint)msg.FromID);
			int amount = Math.Min((int)msg.Amount, itemFrom.Attributes[GameAttributes.ItemStackQuantityLo] - 1);
			itemFrom.UpdateStackCount(itemFrom.Attributes[GameAttributes.ItemStackQuantityLo] - amount);
			itemFrom.Attributes.SendChangedMessage(_owner.InGameClient);

			Item item = ItemGenerator.CreateItem(_owner, itemFrom.ItemDefinition);
			item.Owner = _owner;

			InventoryGrid targetGrid = (msg.InvLoc.EquipmentSlot == (int)EquipmentSlotId.Stash) ? _stashGrid : _inventoryGrid;
			SaveItemToDB(_owner.Toon.GameAccount.DBGameAccount, _owner.Toon.DbToon, EquipmentSlotId.Inventory, item);
			ChangeItemLocationDB(msg.InvLoc.Column, msg.InvLoc.Row, item);
			item.UpdateStackCount(amount);
			targetGrid.PlaceItem(item, msg.InvLoc.Row, msg.InvLoc.Column);
		}

		public void OnInventoryStackTransferMessage(InventoryStackTransferMessage msg)
		{
			Item itemFrom = GetItemByDynId(_owner, msg.FromID);
			Item itemTo = GetItemByDynId(_owner, msg.ToID);
			int amount = Math.Min((int)msg.Amount, itemFrom.Attributes[GameAttributes.ItemStackQuantityLo] - 1);

			itemFrom.UpdateStackCount(itemFrom.Attributes[GameAttributes.ItemStackQuantityLo] - amount);
			itemTo.UpdateStackCount(itemTo.Attributes[GameAttributes.ItemStackQuantityLo] + amount);

			itemFrom.Attributes.SendChangedMessage(_owner.InGameClient);
			itemTo.Attributes.SendChangedMessage(_owner.InGameClient);
		}

		private void OnInventoryDropItemMessage(InventoryDropItemMessage msg)
		{
			if (_owner.World != null && _owner.World.IsPvP) return;
			var item = GetItemByDynId(_owner, msg.ItemID);
			if (item == null)
				return;

			if (_equipment.IsItemEquipped(item))
			{
				_equipment.UnequipItem(item);
				SendVisualInventory(_owner);
				RemoveItemFromDB(item);
			}
			else
			{
				var sourceGrid = (item.InvLoc(_owner).EquipmentSlot == 0 ? _inventoryGrid : _stashGrid);
				sourceGrid.RemoveItem(item);
			}

			item.CurrentState = ItemState.Dropping;
			item.Unreveal(_owner);
			item.SetNewWorld(_owner.World);
			_owner.World.DropItem(_owner, item);
			item.DBInventory = null;
			item.CurrentState = ItemState.Normal;
			AcceptMoveRequest(item);
		}

		public void Consume(GameClient client, GameMessage message)
		{
			if (client.Game.PvP) return;
			if (_owner.IsCasting) _owner.StopCasting();
			if (message is InventoryRequestMoveMessage moveMessage) HandleInventoryRequestMoveMessage(moveMessage);
			else if (message is InventoryRequestQuickMoveMessage quickMoveMessage) HandleInventoryRequestQuickMoveMessage(quickMoveMessage);
			else if (message is InventorySplitStackMessage stackMessage) OnInventorySplitStackMessage(stackMessage);
			else if (message is InventoryStackTransferMessage transferMessage) OnInventoryStackTransferMessage(transferMessage);
			else if (message is InventoryDropItemMessage dropItemMessage) OnInventoryDropItemMessage(dropItemMessage);
			else if (message is InventoryRequestUseMessage useMessage) OnInventoryRequestUseMessage(useMessage);
			else if (message is InventoryRequestSocketMessage socketMessage) OnSocketMessage(socketMessage);
			else if (message is InventoryGemsExtractMessage extractMessage) OnGemsExtractMessage(extractMessage);
			else if (message is RequestBuySharedStashSlotsMessage slotsMessage) OnBuySharedStashSlots(slotsMessage);
			else if (message is InventoryIdentifyItemMessage identifyItemMessage) OnInventoryIdentifyItemMessage(identifyItemMessage);
			else if (message is InventoryUseIdentifyItemMessage itemMessage) OnInventoryUseIdentifyItemMessage(itemMessage);
			else if (message is TrySalvageMessage salvageMessage) OnTrySalvageMessage(salvageMessage);
			else if (message is TrySalvageAllMessage allMessage) OnTrySalvageAllMessage(allMessage);
			else if (message is CraftItemsMessage itemsMessage) CraftRecipe(client, itemsMessage.GBIDRecipe, itemsMessage.Count);
			else if (message is GBIDDataMessage { Id: (int)Opcodes.CraftItemMessage } craftMessage) CraftRecipe(client, craftMessage.Field0, 1);
			else if (message is EnchantAffixMessage affixMessage) OnEnchantAffixMessage(client, affixMessage);
			else if (message is TryTransmogItemMessage transmogItemMessage) OnTryTransmogItemMessage(client, transmogItemMessage);
			else if (message is DyeItemMessage dyeItemMessage) OnDyeItemMessage(client, dyeItemMessage);
			else if (message is IntDataMessage { Id: (int)Opcodes.ServerChooseEnchantAffix } chooseMessage) OnChooseEnchantAffix(chooseMessage.Field0);
			else if (message is SimpleMessage { Id: (int)Opcodes.UseIdentifyAllItemMessagge }) IdentifyAll();
			else if (message is GenericBlobMessage { Id: (int)Opcodes.UnlockedDyesRequestMessage }) SendUnlockedDyes();
			else if (message is StackPortionMessage { Id: (int)Opcodes.InventoryDropStackPortion } dropPortionMessage) OnDropStackPortion(dropPortionMessage);
			else if (message is InventoryRepairAllMessage) RepairAll();
			else if (message is InventoryRepairEquippedMessage) RepairEquipment();
			else Logger.Warn("Inventory: no handler for {0} (opcode {1}).", message.GetType().Name, message.Id);

			if (_equipment.EquipmentChanged)
			{
				_owner.World.BuffManager.RemoveAllBuffs(_owner, false);
				_owner.SetAttributesByItems();
				_owner.SetAttributesByItemProcs();
				_owner.SetAttributesByGems();
				_owner.SetAttributesByItemSets();
				_owner.SetAttributesByPassives();
				_owner.SetAttributesByParagon();
				_owner.SetAttributesSkillSets();
				CheckWeapons();
				_owner.Attributes.BroadcastChangedIfRevealed();
				_owner.SaveStats();
				_owner.UpdatePercentageHP(_owner.PercHPbeforeChange);
				_owner.Toon.PvERating = GetGearScore();
				_equipment.EquipmentChanged = false;
				_owner.ToonStateChanged();
			}
		}
		private void OnDyeItemMessage(GameClient client, DyeItemMessage msg)
		{
			_equipment.EquipmentChanged = true;
			var Item = GetItemByDynId(_owner, msg.ItemID);
			;
			Item.Attributes[GameAttributes.DyeType] = msg.DyeID;
			Item.Attributes.BroadcastChangedIfRevealed();
			RefreshInventoryToClient();
		}

		private void OnEnchantAffixMessage(GameClient client, EnchantAffixMessage msg)
		{
			List<Affix> ListWithoutNo = new List<Affix>();
			Affix ReloadAffix = null;

			var Item = GetItemByDynId(_owner, (uint)msg.Field0);
			if (Item == null) return;
			// The client is told the affix the item rolled in the enchanted slot (Item.ClientAffixGbids), so it names that
			// one when the enchanted property is enchanted again (#202).
			var toReroll = msg.GBIDAffixToReroll;
			var enchantedGbid = Item.Attributes[GameAttributes.EnchantedAffixNew];
			if (enchantedGbid != -1 && toReroll == Item.Attributes[GameAttributes.EnchantedAffixOld])
				toReroll = enchantedGbid;
			foreach (var aff in Item.AffixList)
				if (aff.AffixGbid != toReroll)
					ListWithoutNo.Add(aff);
				else
					ReloadAffix = aff;

			if (ReloadAffix == null) return;
			// As on live, once a property was enchanted only that one can be enchanted again (#202).
			if (enchantedGbid != -1 && enchantedGbid != ReloadAffix.AffixGbid)
			{
				Logger.Warn("Mystic: {0} was enchanted on {1}, refusing to enchant {2}.", enchantedGbid, Item.ItemDefinition.Name, ReloadAffix.AffixGbid);
				return;
			}

			var useCount = Item.Attributes[GameAttributes.EnchantedAffixCount];
			var costScale = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][346698].Data).EnchantItemAffixUseCountCostScalarsTables
				.Where(t => t.UseCount <= useCount).OrderBy(t => t.UseCount).LastOrDefault()?.CostMultiplier ?? 1f;
			var enchantGold = (int)(Item.ItemDefinition.EnchantAffixCostX1 * costScale);
			var enchantIngredients = Item.ItemDefinition.EnchantAffixIngredientsX1;
			if (!HasIngredients(enchantGold, enchantIngredients, costScale)) return;
			#region Affix lookup
			bool IsUnique = Item.ItemDefinition.Name.Contains("Unique_");
			List<int> itemTypes = ItemGroup.HierarchyToHashList(Item.ItemType);
			int levelToFind = (Item.ItemLevel < 5 ? 0 : Math.Min(Item.ItemLevel, 70));
			if (Item.GBHandle.GBID == -4139386) levelToFind = 10;
			if (itemTypes[0] == 828360981)
				itemTypes.Add(-1028103400);
			else if (itemTypes[0] == -947867741)
				itemTypes.Add(3851110);
			else if (itemTypes[0] == 110504)
				itemTypes.Add(395678127);
			else if (itemTypes[0] == 151398954)
				itemTypes.Add(140775496);

			var takenFamilies = Item.AffixList.Where(a => a != ReloadAffix).Select(a => a.Definition).Where(d => d != null)
				.SelectMany(d => new[] { d.AffixFamily0, d.AffixFamily1 }).Where(f => f != -1).ToHashSet();
			takenFamilies.UnionWith(Item.AffixFamilies);
			takenFamilies.Remove(ReloadAffix.Definition.AffixFamily0);

			Dictionary<int, AffixTable> Candidates(Func<AffixTable, bool> levelOk)
			{
				var filteredList = AffixGenerator.AllAffix.Where(a =>
					itemTypes.ContainsAtLeastOne(a.ItemGroup) &&
					levelOk(a) &&
					(a.OverrideLevelReq <= Item.ItemDefinition.RequiredLevel)
					);

				if (!ReloadAffix.Definition.Name.Contains("Secondary")) filteredList = filteredList.Where(a => !a.Name.Contains("Secondary"));
				if (!ReloadAffix.Definition.Name.Contains("Experience")) filteredList = filteredList.Where(a => !a.Name.Contains("Experience"));
				if (!ReloadAffix.Definition.Name.Contains("Archon")) filteredList = filteredList.Where(a => !a.Name.Contains("Archon"));
				filteredList = filteredList.Where(a => a.Hash != ReloadAffix.Definition.Hash);
				if (Item.GBHandle.GBID == -4139386) filteredList = filteredList.Where(a => !a.Name.Contains("Str") && !a.Name.Contains("Dex") && !a.Name.Contains("Int") && !a.Name.Contains("Vit"));

				var best = new Dictionary<int, AffixTable>();
				foreach (var affix_group in filteredList.GroupBy(a => a.AffixFamily0))
				{
					var first = affix_group.First();
					if (takenFamilies.Contains(first.AffixFamily0) || (first.AffixFamily1 != -1 && takenFamilies.Contains(first.AffixFamily1))) continue;
					best[first.AffixFamily0] = first;
				}
				return best;
			}

			var bestDefinitions = Candidates(a => a.AffixLevelMax <= ReloadAffix.Definition.AffixLevelMax && a.AffixLevelMin >= ReloadAffix.Definition.AffixLevelMin);
			if (bestDefinitions.Count == 0)
				bestDefinitions = Candidates(a => a.AffixLevelMin <= levelToFind && levelToFind <= a.AffixLevelMax);

			var SocketsAffixs = AffixGenerator.AllAffix.Where(a => a.Name.ToLower().Contains("1xx_socket") && itemTypes.ContainsAtLeastOne(a.ItemGroup)).ToList();

			List<AffixTable> selectedGroups = bestDefinitions.Values
				.OrderBy(_ => FastRandom.Instance.Next())
				.GroupBy(x => x.AffixFamily1 == -1 ? x.AffixFamily0 : x.AffixFamily1)
				.Select(x => x.First())
				.Take(2)
				.ToList();
			if (selectedGroups.Count == 0)
				if (ReloadAffix.Definition.Name.ToLower().Contains("socket"))
				{
					selectedGroups = SocketsAffixs
						.Where(x => x.OverrideLevelReq <= ReloadAffix.Definition.AffixLevelMax)
						.OrderBy(_ => FastRandom.Instance.Next())
						.Take(2)
						.ToList();
				}
				else
					return;
			#endregion
			TakeIngredients(enchantGold, enchantIngredients, costScale);
			Item.Attributes[GameAttributes.EnchantedAffixCount] = useCount + 1;
			if (Item.DBInventory != null)
			{
				ItemGenerator.SaveToDB(Item);
				_owner.World.Game.GameDbSession.SessionUpdate(Item.DBInventory);
			}

			// As on live, the Mystic offers the old property and the new rolls, and the player picks one: the client
			// sends its index in this list (ServerChooseEnchantAffix). A choice of -1 is "keep the old property", shown
			// as the affix being replaced. A new property's values come from its seed, so what is applied is what was
			// offered (#183).
			var choices = new List<(AffixTable def, int seed)> { (null, 0) };
			foreach (var def in selectedGroups.Where(d => d != null))
				choices.Add((def, FastRandom.Instance.Next()));
			_pendingEnchant = new PendingEnchant(Item, ReloadAffix, ListWithoutNo, choices, IsUnique);
			var offered = new EnchantAffixChoice[6];
			for (int i = 0; i < offered.Length; i++)
				offered[i] = i < choices.Count
					? new EnchantAffixChoice { GbId = choices[i].def?.Hash ?? -1, Seed = choices[i].seed }
					: new EnchantAffixChoice { GbId = -1 };
			_owner.InGameClient.SendMessage(new EnchantAffixChooseMessage
			{
				Field0 = (int)Item.DynamicID(_owner),
				EnchantAffixChoices = offered,
				EnchantAffixChoicesCount = choices.Count,
			});
		}

		private sealed record PendingEnchant(Item Item, Affix Old, List<Affix> Kept, List<(AffixTable def, int seed)> Choices, bool IsUnique);
		private PendingEnchant _pendingEnchant;

		private void OnChooseEnchantAffix(int index)
		{
			var pending = _pendingEnchant;
			if (pending == null || index < 0 || index >= pending.Choices.Count
				|| !GetBackPackItems().Contains(pending.Item) && !_equipment.IsItemEquipped(pending.Item)
				|| !pending.Item.TryGetDynamicID(_owner, out var itemId))
			{
				Logger.Warn("Mystic: choice {0} without an offer for an item the hero has.", index);
				return;
			}
			_pendingEnchant = null;
			var item = pending.Item;
			var old = pending.Old;
			var (def, seed) = pending.Choices[index];
			if (def != null)
			{
				_equipment.EquipmentChanged = true;
				if (item.RandomGenerator == null)
					item.RandomGenerator = new ItemRandomHelper(item.Attributes[GameAttributes.Seed]);
				static float TowardZero(float current, float rolled) =>
					current == 0 || Math.Sign(current - rolled) == Math.Sign(current) ? current - rolled : 0;
				if (!old.RemoveFrom(item))
				{
					foreach (var effect in old.Definition.AttributeSpecifier)
					{
						if (effect.AttributeId > 0)
						{
							float result;
							float minValue;
							float maxValue;

							if (FormulaScript.Evaluate(effect.Formula.ToArray(), item.RandomGenerator, out result, out minValue, out maxValue))
							{
								if (effect.AttributeId == 369) continue;
								if (effect.AttributeId == 380)
								{
									result = Math.Max(result, 1f);
									if (old.Definition.Name.Contains("Chest"))
										result = (float)FastRandom.Instance.Next(1, 4);
									if (old.Definition.Name.Contains("Bracer"))
										result = (float)FastRandom.Instance.Next(1, 3);
								}

								if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeF)
								{
									var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
									if (effect.SNOParam != -1)
										item.Attributes[attr, effect.SNOParam] = TowardZero(item.Attributes[attr, effect.SNOParam], result);
									else
										item.Attributes[attr] = TowardZero(item.Attributes[attr], result);
								}
								else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
								{
									var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
									if (effect.SNOParam != -1)
										item.Attributes[attr, effect.SNOParam] = (int)TowardZero(item.Attributes[attr, effect.SNOParam], (int)result);
									else
										item.Attributes[attr] = (int)TowardZero(item.Attributes[attr], (int)result);
								}
							}
						}
					}
				}
				item.Attributes.BroadcastChangedIfRevealed();

				var random = new ItemRandomHelper(seed);
				var valuesBefore = Affix.Snapshot(item, def);
				List<float> Scores = new List<float>();
				foreach (var effect in def.AttributeSpecifier)
				{
					if (effect.AttributeId > 0)
					{
						float result;
						float minValue;
						float maxValue;

						if (FormulaScript.Evaluate(effect.Formula.ToArray(), random, out result, out minValue, out maxValue))
						{
							if (effect.AttributeId == 369) continue;
							if (effect.AttributeId == 380)
							{
								result = Math.Max(result, 1f);
								if (def.Name.Contains("Chest"))
									result = (float)FastRandom.Instance.Next(1, 4);
								if (def.Name.Contains("Bracer"))
									result = (float)FastRandom.Instance.Next(1, 3);
							}
							float score = (minValue == maxValue ? 0.5f : ((result - minValue) / (maxValue - minValue)));
							Scores.Add(score);

							if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeF)
							{
								var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeF;
								if (effect.SNOParam != -1)
									item.Attributes[attr, effect.SNOParam] += result;
								else
									item.Attributes[attr] += result;
							}
							else if (GameAttributes.Attributes[effect.AttributeId] is GameAttributeI)
							{
								var attr = GameAttributes.Attributes[effect.AttributeId] as GameAttributeI;
								if (effect.SNOParam != -1)
									item.Attributes[attr, effect.SNOParam] += (int)result;
								else
									item.Attributes[attr] += (int)result;
							}
						}
					}
				}
				var affix = new Affix(def.Hash);
				affix.Score = (Scores.Count == 0 ? 0 : Scores.Average());
				affix.Record(item, valuesBefore);
				var slot = item.AffixList.IndexOf(old);
				item.AffixList.Clear();
				foreach (var kept in pending.Kept)
					item.AffixList.Add(kept);
				item.AffixList.Insert(slot < 0 ? item.AffixList.Count : Math.Min(slot, item.AffixList.Count), affix);
				// The client rolls the values it shows from the item's seed, except for the enchanted property: it rolls
				// that one from EnchantedAffixSeed, so the tooltip shows what was offered and applied (#202). Old stays the
				// property the item rolled there through later enchants.
				if (item.Attributes[GameAttributes.EnchantedAffixOld] == -1)
					item.Attributes[GameAttributes.EnchantedAffixOld] = old.AffixGbid;
				item.Attributes[GameAttributes.EnchantedAffixNew] = def.Hash;
				item.Attributes[GameAttributes.EnchantedAffixSeed] = seed;

				if (!pending.IsUnique && !item.ItemDefinition.Name.Contains("StaffOfCow"))
					item.RareItemName = AffixGenerator.GenerateItemName();

				_owner.InGameClient.SendMessage(new AffixMessage()
				{
					ActorID = itemId,
					Field1 = (item.Unidentified ? 0x00000002 : 0x00000001),
					aAffixGBIDs = item.ClientAffixGbids(),
				});
				item.Attributes.BroadcastChangedIfRevealed();
				if (item.DBInventory != null)
				{
					ItemGenerator.SaveToDB(item);
					_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
				}
			}
			_owner.InGameClient.SendMessage(new ANNDataMessage(Opcodes.ClientChooseEnchantAffix) { ActorID = itemId });
			_owner.GrantCriteria(74987255495718);
		}

		private void OnTrySalvageAllMessage(TrySalvageAllMessage msg)
		{
			int last_item_gbid = 0;
			int last_item_quality = 0;
			int count_reward = 0;
			switch (msg.SalvageType)
			{

				case 0:
					foreach (var item in GetBackPackItems())
						if (!item.ItemDefinition.Name.ToLower().Contains("potion") &&
							!item.ItemDefinition.Name.ToLower().Contains("gem") &&
							!item.ItemType.Name.ToLower().Contains("gem") &&
							!item.ItemDefinition.Name.ToLower().Contains("book") &&
							!item.ItemDefinition.Name.ToLower().Contains("potion") &&
							!item.ItemDefinition.Name.ToLower().Contains("plan") &&
							!item.ItemDefinition.Name.ToLower().Contains("key") &&
							!item.ItemDefinition.Name.ToLower().Contains("horadric") &&
							!item.ItemDefinition.Name.ToLower().Contains("dye"))
							if (item.Attributes[GameAttributes.Item_Quality_Level] < 3)
							{
								last_item_gbid = item.GBHandle.GBID;
								last_item_quality = item.Attributes[GameAttributes.Item_Quality_Level];
								count_reward += SalvageItem(item);
							}
					break;
				case 1:
					foreach (var item in GetBackPackItems())
						if (item.Attributes[GameAttributes.Item_Quality_Level] > 2 &
							item.Attributes[GameAttributes.Item_Quality_Level] < 6)
						{
							last_item_gbid = item.GBHandle.GBID;
							last_item_quality = item.Attributes[GameAttributes.Item_Quality_Level];
							count_reward += SalvageItem(item);
						}
					break;
				case 2:
					foreach (var item in GetBackPackItems())
						if (item.Attributes[GameAttributes.Item_Quality_Level] > 5 &
							item.Attributes[GameAttributes.Item_Quality_Level] < 9)
						{
							last_item_gbid = item.GBHandle.GBID;
							last_item_quality = item.Attributes[GameAttributes.Item_Quality_Level];
							count_reward += SalvageItem(item);
						}
					break;
			}
			_owner.InGameClient.SendMessage(new SalvageResultsMessage()
			{
				gbidOriginalItem = last_item_gbid,
				IQLOriginalItem = Math.Min(last_item_quality, 9),
				MaterialsResults = 1,
				gbidNewItems = new int[] { msg.SalvageType == 0 ? -363607620 : msg.SalvageType == 1 ? -1585802162 : -605947593, -1, -1, -1 },
				MaterialsCounts = new int[] { count_reward, 0, 0, 0 }
			});
		}

		public void SalvageOnGround(Item item)
		{
			if (SalvageItem(item) > 0) item.Destroy();
		}

		private int SalvageItem(Item salvageitem)
		{
			var item = salvageitem;
			if (item == null)
				return 0;

			if (item.Attributes[GameAttributes.IsCrafted] == true && item.DBInventory.Version > 1)
				return 0;

			if (item.Attributes[GameAttributes.Item_Equipped] == true)
				return 0;

			string rewardName = "Crafting_";

			if (item.ItemLevel >= 60)
			{
				if (item.Attributes[GameAttributes.Item_Quality_Level] > 5)
					rewardName += "Rare_01";
				else
					if (item.Attributes[GameAttributes.Item_Quality_Level] > 2)
					rewardName += "Magic_01";
				else
					rewardName += "AssortedParts_01";
			}
			else
				if (item.Attributes[GameAttributes.Item_Quality_Level] > 5)
				rewardName += "Rare_01";
			else
					if (item.Attributes[GameAttributes.Item_Quality_Level] > 2)
				rewardName += "Magic_01";
			else
				rewardName += "AssortedParts_01";

			Item reward = ItemGenerator.Cook(_owner, rewardName);
			int count_reward = RandomHelper.Next(1, 5) * (10 - item.Attributes[GameAttributes.Item_Quality_Level]);
			var playerAcc = _owner.Toon.GameAccount;
			if (reward == null) return 0;
			for (int i = 0; i < count_reward; i++)
			{
				switch (rewardName)
				{
					case "Crafting_AssortedParts_01": playerAcc.CraftItem1++; break;
					case "Crafting_Magic_01": playerAcc.CraftItem2++; break;
					case "Crafting_Rare_01": playerAcc.CraftItem3++; break;
				}
			}

			if (item.DBInventory != null && item.DBInventory.FirstGem != -1)
			{
				_owner.InGameClient.SendMessage(new GemNotificationMessage());

				_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.FirstGem, item.DBInventory.FirstGemRank));

				if (item.DBInventory.SecondGem != -1)
					_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.SecondGem, item.DBInventory.SecondGemRank));
				if (item.DBInventory.ThirdGem != -1)
					_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.ThirdGem, item.DBInventory.ThirdGemRank));

				foreach (var gem in item.Gems)
					gem.Unreveal(_owner);

				item.Gems.Clear();
				item.Attributes[GameAttributes.Sockets_Filled] = 0;
				item.Attributes.BroadcastChangedIfRevealed();
			}

			_inventoryGrid.RemoveItem(item);
			item.Unreveal(_owner);

			bool haveBrimstone = false;
			Item brimstone = null;
			if (item.Attributes[GameAttributes.Item_Quality_Level] > 8 || FastRandom.Instance.Next(1, 1000) == 1)
			{
				if (item.ItemLevel >= 60)
					rewardName = "Crafting_Legendary_01";
				else
					rewardName = "Crafting_Legendary_01";
				brimstone = ItemGenerator.Cook(_owner, rewardName);
				if (brimstone != null)
				{
					_owner.Toon.GameAccount.CraftItem5++;
					haveBrimstone = true;
				}
			}

			UpdateCurrencies();

			_owner.CheckSalvageItemCriteria(reward.GBHandle.GBID);
			if (haveBrimstone)
				_owner.CheckSalvageItemCriteria(brimstone.GBHandle.GBID);

			if (Item.IsWeapon(item.ItemType))
				_owner.GrantCriteria(74987243307733);
			if (Item.IsArmor(item.ItemType))
				_owner.GrantCriteria(74987243307734);
			if (Item.IsAmulet(item.ItemType))
				_owner.GrantCriteria(74987243307735);
			if (Item.IsRing(item.ItemType))
				_owner.GrantCriteria(74987243309909);

			return count_reward;
		}

		private void OnInventoryIdentifyItemMessage(InventoryIdentifyItemMessage msg)
		{
			var item = GetItemByDynId(_owner, msg.ItemID);
			if (item == null)
				return;
			Logger.Warn("Identifying items not implemented yet");
		}

		internal const int IdentifyWithCastPower = 226757;
		internal const int IdentifyWithCastLegendaryPower = 259848;
		internal const int IdentifyAllWithCastPower = 293981;
		internal const int IdentifySuccessEffectGroup = 230762;

		private void OnInventoryUseIdentifyItemMessage(InventoryUseIdentifyItemMessage msg)
		{
			var item = GetItemByDynId(_owner, msg.ItemID);
			if (item == null)
				return;

			int idDuration = 60;
			_owner.StartCasting(idDuration, new Action(() =>
			{
				item.Identify();
				_owner.PlayEffectGroup(IdentifySuccessEffectGroup);
			}), item.Quality >= 9 ? IdentifyWithCastLegendaryPower : IdentifyWithCastPower);
			_owner.PlayChannelAnimation(idDuration);
		}
		public void IdentifyAll()
		{
			if (!GetBackPackItems().Any(i => i.Unidentified)) return;
			int idDuration = 60;
			_owner.StartCasting(idDuration, new Action(() =>
			{
				foreach (var item in GetBackPackItems().Where(i => i.Unidentified).ToList())
					item.Identify();
				_owner.PlayEffectGroup(IdentifySuccessEffectGroup);
			}), IdentifyAllWithCastPower);
			_owner.PlayChannelAnimation(idDuration);
		}

		private void SendUnlockedDyes()
		{
			var dyeType = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("Dye");
			var dyes = D3.GameMessage.UnlockedDyesData.CreateBuilder();
			foreach (var gbid in ItemGenerator.Items.Where(d => d.Value.ItemTypesGBID == dyeType).Select(d => d.Key).OrderBy(g => g))
				dyes.AddDyeGbids(gbid);
			_owner.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.UnlockedDyesResultsMessage) { Data = dyes.Build().ToByteArray() });
		}

		private void OnDropStackPortion(StackPortionMessage msg)
		{
			if (_owner.World == null || _owner.World.IsPvP) return;
			var stack = GetItemByDynId(_owner, msg.ItemID);
			if (stack == null || msg.Amount <= 0 || _equipment.IsItemEquipped(stack)) return;
			var count = stack.Attributes[GameAttributes.ItemStackQuantityLo];
			if (msg.Amount >= count)
			{
				OnInventoryDropItemMessage(new InventoryDropItemMessage { ItemID = msg.ItemID });
				return;
			}
			var dropped = ItemGenerator.CreateItem(_owner, stack.ItemDefinition);
			if (dropped == null) return;
			stack.UpdateStackCount(count - (int)msg.Amount);
			dropped.Attributes[GameAttributes.ItemStackQuantityLo] = (int)msg.Amount;
			_owner.World.DropItem(_owner, dropped);
		}

		private void OnTrySalvageMessage(TrySalvageMessage msg)
		{

			var item = GetItemByDynId(_owner, msg.ActorID);
			if (item == null)
				return;

			if (item.Attributes[GameAttributes.Item_Equipped] == true)
				return;

			string rewardName = "Crafting_";

			if (item.ItemLevel >= 60)
			{
				if (item.Attributes[GameAttributes.Item_Quality_Level] > 5)
					rewardName += "Rare_01";
				else
					if (item.Attributes[GameAttributes.Item_Quality_Level] > 2)
					rewardName += "Magic_01";
				else
					rewardName += "AssortedParts_01";
			}
			else
				if (item.Attributes[GameAttributes.Item_Quality_Level] > 5)
				rewardName += "Rare_01";
			else
					if (item.Attributes[GameAttributes.Item_Quality_Level] > 2)
				rewardName += "Magic_01";
			else
				rewardName += "AssortedParts_01";

			Item reward = ItemGenerator.Cook(_owner, rewardName);
			int count_reward = RandomHelper.Next(1, 5) * (10 - item.Attributes[GameAttributes.Item_Quality_Level]);
			if (item.Attributes[GameAttributes.IsCrafted] == true)
				count_reward /= 4;
			if (reward == null) return;
			for (int i = 0; i < count_reward; i++)
			{
				switch (rewardName)
				{
					case "Crafting_AssortedParts_01": _owner.Toon.GameAccount.CraftItem1++; break;
					case "Crafting_Magic_01": _owner.Toon.GameAccount.CraftItem2++; break;
					case "Crafting_Rare_01": _owner.Toon.GameAccount.CraftItem3++; break;
				}
			}

			if (item.DBInventory != null && item.DBInventory.FirstGem != -1)
			{
				_owner.InGameClient.SendMessage(new GemNotificationMessage());

				_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.FirstGem, item.DBInventory.FirstGemRank));

				if (item.DBInventory.SecondGem != -1)
					_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.SecondGem, item.DBInventory.SecondGemRank));
				if (item.DBInventory.ThirdGem != -1)
					_inventoryGrid.AddItem(ItemGenerator.CookGem(_owner.World, item.DBInventory.ThirdGem, item.DBInventory.ThirdGemRank));

				foreach (var gem in item.Gems)
					gem.Unreveal(_owner);

				item.Gems.Clear();
				item.Attributes[GameAttributes.Sockets_Filled] = 0;
				item.Attributes.BroadcastChangedIfRevealed();
			}

			_inventoryGrid.RemoveItem(item);
			item.Unreveal(_owner);

			bool haveBrimstone = false;
			Item brimstone = null;
			if (item.Attributes[GameAttributes.Item_Quality_Level] > 8 || FastRandom.Instance.Next(1, 1000) == 1)
			{
				if (item.ItemLevel >= 60)
					rewardName = "Crafting_Legendary_01";
				else
					rewardName = "Crafting_Legendary_01";
				brimstone = ItemGenerator.Cook(_owner, rewardName);
				if (brimstone != null)
				{
					_owner.Toon.GameAccount.CraftItem5++;
					haveBrimstone = true;
				}
			}

			_owner.InGameClient.SendMessage(new SalvageResultsMessage()
			{
				gbidOriginalItem = item.GBHandle.GBID,
				IQLOriginalItem = Math.Min(item.Attributes[GameAttributes.Item_Quality_Level], 9),
				MaterialsResults = haveBrimstone ? 2 : 1,
				gbidNewItems = new int[] { reward.GBHandle.GBID, haveBrimstone ? brimstone.GBHandle.GBID : -1, -1, -1 },
				MaterialsCounts = new int[] { count_reward, haveBrimstone ? 1 : 0, 0, 0 }

			});

			UpdateCurrencies();

			_owner.CheckSalvageItemCriteria(reward.GBHandle.GBID);
			if (haveBrimstone)
				_owner.CheckSalvageItemCriteria(brimstone.GBHandle.GBID);

			if (Item.IsWeapon(item.ItemType))
				_owner.GrantCriteria(74987243307733);
			if (Item.IsArmor(item.ItemType))
				_owner.GrantCriteria(74987243307734);
			if (Item.IsAmulet(item.ItemType))
				_owner.GrantCriteria(74987243307735);
			if (Item.IsRing(item.ItemType))
				_owner.GrantCriteria(74987243309909);

		}
		private bool _achievementGranted = false;
		private bool _radiantAchievementGranted = false;
		internal static readonly Dictionary<string, (Func<GameAccount, int> Get, Action<GameAccount, int> Set)> CraftingCurrencies = new()
		{
			["Crafting_AssortedParts_01"] = (a => a.CraftItem1, (a, v) => a.CraftItem1 = v),
			["Crafting_Magic_01"] = (a => a.CraftItem2, (a, v) => a.CraftItem2 = v),
			["Crafting_Rare_01"] = (a => a.CraftItem3, (a, v) => a.CraftItem3 = v),
			["Crafting_Looted_Reagent_01"] = (a => a.CraftItem4, (a, v) => a.CraftItem4 = v),
			["Crafting_Legendary_01"] = (a => a.CraftItem5, (a, v) => a.CraftItem5 = v),
			["p2_ActBountyReagent_01"] = (a => a.HoradricA1Res, (a, v) => a.HoradricA1Res = v),
			["p2_ActBountyReagent_02"] = (a => a.HoradricA2Res, (a, v) => a.HoradricA2Res = v),
			["p2_ActBountyReagent_03"] = (a => a.HoradricA3Res, (a, v) => a.HoradricA3Res = v),
			["p2_ActBountyReagent_04"] = (a => a.HoradricA4Res, (a, v) => a.HoradricA4Res = v),
			["p2_ActBountyReagent_05"] = (a => a.HoradricA5Res, (a, v) => a.HoradricA5Res = v),
			["DemonOrgan_SkeletonKing_x1"] = (a => a.LeorikKey, (a, v) => a.LeorikKey = v),
			["DemonOrgan_Ghom_x1"] = (a => a.VialofPutridness, (a, v) => a.VialofPutridness = v),
			["DemonOrgan_SiegeBreaker_x1"] = (a => a.IdolofTerror, (a, v) => a.IdolofTerror = v),
			["DemonOrgan_Diablo_x1"] = (a => a.HeartofFright, (a, v) => a.HeartofFright = v),
		};

		private const int MaxItemCraftsPerRequest = 100;

		private void CraftRecipe(GameClient client, int recipeGBId, int count)
		{
			var recipeDefinition = ItemGenerator.GetRecipeDefinition(recipeGBId);
			var recipe = recipeDefinition != null && MPQStorage.Data.Assets[SNOGroup.Recipe].TryGetValue(recipeDefinition.SNORecipe, out var asset)
				? asset.Data as Recipe
				: null;
			var rewardDefinition = recipe == null ? null : ItemGenerator.GetItemDefinition(recipe.ItemSpecifierData.ItemGBId);
			if (rewardDefinition == null)
			{
				Logger.Warn("Craft request for recipe {0} ({1}), which has no item to craft.", recipeGBId, recipeDefinition?.Name ?? "unknown");
				return;
			}

			var stackable = rewardDefinition.MaxStackSize > 1;
			count = Math.Clamp(count, 1, stackable ? rewardDefinition.MaxStackSize : MaxItemCraftsPerRequest);
			Logger.Debug("Crafting {0} x{1}.", recipeDefinition.Name, count);

			Item result = null;
			var crafted = 0;
			for (; crafted < count && HasIngredients(recipeDefinition); crafted++)
			{
				if (stackable)
				{
					TakeIngredients(recipeDefinition);
					continue;
				}

				var item = CreateCraftedItem(recipeDefinition, recipe, rewardDefinition);
				if (!_inventoryGrid.HasFreeSpace(item)) break;
				TakeIngredients(recipeDefinition);
				_inventoryGrid.AddItem(item);
				GrantCraftingCriteria(item);
				result = item;
			}

			if (crafted == 0)
			{
				Logger.Debug("Couldn't craft {0}: not enough gold or materials, or no backpack space.", recipeDefinition.Name);
				return;
			}

			if (stackable)
			{
				result = CreateCraftedItem(recipeDefinition, recipe, rewardDefinition);
				result.Attributes[GameAttributes.ItemStackQuantityLo] = crafted;
				_inventoryGrid.AddItem(result);
				GrantCraftingCriteria(result);
				if (!_inventoryGrid.Contains(result))
					result = FindSameItems(result.GBHandle.GBID).FirstOrDefault() ?? result;
			}

			_owner.UpdateQuantity(74987243307366, (uint)crafted);
			_owner.UpdateQuantity(74987243307371, (uint)crafted);
			_owner.UpdateQuantity(74987243307374, (uint)crafted);

			client.SendMessage(new CraftingResultsMessage { annItem = result.GlobalID, GBIDItem = recipe.ItemSpecifierData.ItemGBId, IQL = result.Attributes[GameAttributes.Item_Quality_Level] });
			UpdateCurrencies();
		}

		private int CountIngredient(RecipeIngredient ingredient)
		{
			var name = ItemGenerator.GetItemDefinition(ingredient.ItemsGBID)?.Name;
			if (name != null && CraftingCurrencies.TryGetValue(name, out var currency))
				return currency.Get(_owner.Toon.GameAccount);
			return _inventoryGrid.TotalItemCount(ingredient.ItemsGBID) + _stashGrid.TotalItemCount(ingredient.ItemsGBID);
		}

		private static bool IsUsedIngredient(RecipeIngredient ingredient) =>
			ingredient.ItemsGBID != 0 && ingredient.ItemsGBID != -1 && ingredient.Count > 0;

		private bool HasIngredients(RecipeTable recipeDefinition) => HasIngredients(recipeDefinition.Gold, recipeDefinition.Ingredients);

		private void TakeIngredients(RecipeTable recipeDefinition) => TakeIngredients(recipeDefinition.Gold, recipeDefinition.Ingredients);

		private static int ScaledCount(RecipeIngredient ingredient, float scale) => (int)Math.Round(ingredient.Count * scale);

		private bool HasIngredients(int gold, IEnumerable<RecipeIngredient> ingredients, float scale = 1f) =>
			GetGoldAmount() >= gold &&
			ingredients.Where(IsUsedIngredient).All(ingredient => CountIngredient(ingredient) >= ScaledCount(ingredient, scale));

		private void TakeIngredients(int gold, IEnumerable<RecipeIngredient> ingredients, float scale = 1f)
		{
			foreach (var ingredient in ingredients.Where(IsUsedIngredient))
			{
				var count = ScaledCount(ingredient, scale);
				var name = ItemGenerator.GetItemDefinition(ingredient.ItemsGBID)?.Name;
				if (name != null && CraftingCurrencies.TryGetValue(name, out var currency))
					currency.Set(_owner.Toon.GameAccount, currency.Get(_owner.Toon.GameAccount) - count);
				else
					GrabSomeItems(ingredient.ItemsGBID, count);
			}
			RemoveGoldAmount(gold);
		}

		private Item CreateCraftedItem(RecipeTable recipeDefinition, Recipe recipe, ItemTable rewardDefinition)
		{
			var extraAffixCount = recipe.ItemSpecifierData.AdditionalRandomAffixes + FastRandom.Instance.Next(0, recipe.ItemSpecifierData.AdditionalRandomAffixesDelta);
			var reward = ItemGenerator.CookFromDefinition(_owner.World, rewardDefinition, Math.Min(extraAffixCount, 9), false, true);

			if (Item.IsGem(reward.ItemType))
				reward.Attributes[GameAttributes.Item_Quality_Level] = 1;
			else
			{
				foreach (int affixId in recipe.ItemSpecifierData.GBIdAffixes)
					if (affixId != -1)
						AffixGenerator.AddAffix(reward, affixId, true);

				if (reward.ItemDefinition.Name.StartsWith("Unique_"))
				{
					AffixGenerator.Generate(reward, recipe.ItemSpecifierData.AdditionalRandomAffixes, true);
					reward.Attributes[GameAttributes.Item_Quality_Level] = 9;
				}
				if (!(recipeDefinition.Name.StartsWith("T12_") || recipeDefinition.Name.StartsWith("T11_")))
					reward.Attributes[GameAttributes.Item_Quality_Level] = Math.Min(recipe.ItemSpecifierData.AdditionalRandomAffixes + 2, 9);
				if (reward.Attributes[GameAttributes.Item_Quality_Level] < 9)
					AffixGenerator.Generate(reward, recipe.ItemSpecifierData.AdditionalRandomAffixes, true);
			}
			reward.Attributes[GameAttributes.IsCrafted] = true;
			reward.Attributes[GameAttributes.Attachment_Handled_By_Client] = true;
			reward.Attributes[GameAttributes.ItemStackQuantityLo] = 1;
			return reward;
		}

		private void GrantCraftingCriteria(Item reward)
		{
			if (reward.ItemLevel >= 70)
				_owner.GrantCriteria(Item.IsAmulet(reward.ItemType) || Item.IsRing(reward.ItemType) ? 74987254245219UL : 74987254004798UL);

			if (Item.IsGem(reward.ItemType))
			{
				if (!_achievementGranted)
				{
					_achievementGranted = true;
					_owner.GrantAchievement(74987243307784);
				}
				if (_owner.Toon.IsSeasoned)
					if (Int32.Parse(reward.ItemDefinition.Name.Split('_')[2]) >= 7)
					{
						_owner.GrantCriteria(74987245885431);
					}

				if (reward.ItemDefinition.Name.Contains("_06") && !_radiantAchievementGranted)
				{
					_radiantAchievementGranted = true;
					_owner.GrantAchievement(74987243307785);
				}

				if (reward.ItemDefinition.Name.Contains("Amethyst"))
					_owner.GrantCriteria(74987243308254);
				if (reward.ItemDefinition.Name.Contains("Emerald"))
					_owner.GrantCriteria(74987243309059);
				if (reward.ItemDefinition.Name.Contains("Ruby"))
					_owner.GrantCriteria(74987243309060);
				if (reward.ItemDefinition.Name.Contains("Topaz"))
					_owner.GrantCriteria(74987243309061);

				if (reward.ItemDefinition.Name.Contains("_14"))
				{
					_owner.GrantAchievement(74987243307787);

					if (reward.ItemDefinition.Name.Contains("Amethyst"))
						_owner.GrantCriteria(74987243309067);
					if (reward.ItemDefinition.Name.Contains("Emerald"))
						_owner.GrantCriteria(74987243308256);
					if (reward.ItemDefinition.Name.Contains("Ruby"))
						_owner.GrantCriteria(74987243309066);
					if (reward.ItemDefinition.Name.Contains("Topaz"))
						_owner.GrantCriteria(74987243309065);
				}
			}
			else
			{
				if (reward.Attributes[GameAttributes.Strength_Item] > 0)
					_owner.GrantCriteria(74987243308238);
				if (reward.Attributes[GameAttributes.Dexterity_Item] > 0)
					_owner.GrantCriteria(74987243308941);
				if (reward.Attributes[GameAttributes.Intelligence_Item] > 0)
					_owner.GrantCriteria(74987243308942);
				if (reward.Attributes[GameAttributes.Vitality_Item] > 0)
					_owner.GrantCriteria(74987243308943);

				if (reward.Attributes[GameAttributes.Block_Chance_Item_Total] > 0)
					_owner.GrantCriteria(74987243308239);
				if (reward.Attributes[GameAttributes.Thorns_Percent_Total] > 0 || reward.Attributes[GameAttributes.Thorns_Fixed, 0] > 0)
					_owner.GrantCriteria(74987243308945);
				if (reward.Attributes[GameAttributes.Sockets] > 0)
					_owner.GrantCriteria(74987243308946);
				if (reward.Attributes[GameAttributes.Experience_Bonus] > 0 || reward.Attributes[GameAttributes.Experience_Bonus_Percent] > 0)
					_owner.GrantCriteria(74987243308947);
				if (reward.Attributes[GameAttributes.Gold_Find_Total] > 0)
					_owner.GrantCriteria(74987243308948);
				if (reward.Attributes[GameAttributes.Attacks_Per_Second_Item_Bonus] > 0 || reward.Attributes[GameAttributes.Attacks_Per_Second_Item_Percent] > 0)
					_owner.GrantCriteria(74987243308949);
				if (reward.Attributes[GameAttributes.Hitpoints_Regen_Per_Second] > 0)
					_owner.GrantCriteria(74987243308950);
				if (reward.Attributes[GameAttributes.Magic_Find_Total] > 0)
					_owner.GrantCriteria(74987243308951);
				if (reward.Attributes[GameAttributes.Crit_Percent_Bonus_Capped] > 0 || reward.Attributes[GameAttributes.Crit_Damage_Percent] > 0)
					_owner.GrantCriteria(74987243308952);
				if (reward.Attributes[GameAttributes.Movement_Scalar] > 0)
					_owner.GrantCriteria(74987243312486);

				if (reward.Attributes[GameAttributes.Resistance, 3] > 0)
					_owner.GrantCriteria(74987243308240);
				if (reward.Attributes[GameAttributes.Resource_Regen_Per_Second, 3] > 0)
					_owner.GrantCriteria(74987243308954);
				if (reward.Attributes[GameAttributes.Resource_Max_Bonus, 6] > 0)
					_owner.GrantCriteria(74987243308955);
				if (reward.Attributes[GameAttributes.Resistance, 5] > 0)
					_owner.GrantCriteria(74987243308956);
				if (reward.Attributes[GameAttributes.Resistance, 1] > 0)
					_owner.GrantCriteria(74987243308957);
				if (reward.Attributes[GameAttributes.Resistance, 2] > 0)
					_owner.GrantCriteria(74987243308958);
				if (reward.Attributes[GameAttributes.Resistance, 4] > 0)
					_owner.GrantCriteria(74987243308959);
				if (reward.Attributes[GameAttributes.Resource_Max_Bonus, 2] > 0)
					_owner.GrantCriteria(74987243308960);
				if (reward.Attributes[GameAttributes.Resource_Max_Bonus, 1] > 0)
					_owner.GrantCriteria(74987243308961);
				if (reward.Attributes[GameAttributes.Resource_Max_Bonus, 0] > 0)
					_owner.GrantCriteria(74987243308962);
				if (reward.Attributes[GameAttributes.Resistance_All] > 0)
					_owner.GrantCriteria(74987243308963);
				if (reward.Attributes[GameAttributes.Hitpoints_On_Hit] > 0 || reward.Attributes[GameAttributes.Steal_Health_Percent] > 0)
					_owner.GrantCriteria(74987243308966);
				if (reward.Attributes[GameAttributes.Health_Globe_Bonus_Health] > 0)
					_owner.GrantCriteria(74987243308967);
				if (reward.Attributes[GameAttributes.Armor_Bonus_Item] > 0 || reward.Attributes[GameAttributes.Armor_Item_Percent] > 0)
					_owner.GrantCriteria(74987243308968);
			}
		}

		private void OnTryTransmogItemMessage(GameClient client, TryTransmogItemMessage msg)
		{
			Logger.Debug("OnTryTransmogItemMessage, itemID: {0}, GBIDTransmog: {1}", msg.annItem, msg.GBIDTransmog);
			var item = _inventoryGrid.GetItemByDynId(_owner, msg.annItem);
			if (item == null)
			{
				item = _equipment.GetItemByDynId(_owner, msg.annItem);
				if (item == null) return;
			}

			var transmogItem = ItemGenerator.GetItemDefinition(msg.GBIDTransmog);
			if (transmogItem == null) return;

			int amount = transmogItem.TransmogCost;
			if (GetGoldAmount() >= amount)
			{
				RemoveGoldAmount(amount);
				item.UpdateTransmog(msg.GBIDTransmog);
				item.Attributes.BroadcastChangedIfRevealed();
				SendVisualInventory(_owner);
			}
			_owner.GrantCriteria(74987253143400);
		}
		public void OnBuySharedStashSlots(RequestBuySharedStashSlotsMessage requestBuySharedStashSlotsMessage)
		{
			int amount = 0;

			if (_stashGrid.Rows % 10 == 0)
			{
				if (_stashGrid.Rows / 10 - 1 >= _stashBuyValue.Length)
					return;
				amount = _stashBuyValue[_stashGrid.Rows / 10 - 1];
			}

			if (GetGoldAmount() >= amount)
			{
				RemoveGoldAmount(amount);
				_owner.Attributes[GameAttributes.Shared_Stash_Slots] += 70;
				_owner.Attributes.BroadcastChangedIfRevealed();
				_stashGrid.ResizeGrid(_owner.Attributes[GameAttributes.Shared_Stash_Slots] / 7, 7);
				var dbGAcc = _owner.Toon.GameAccount.DBGameAccount;
				dbGAcc.StashSize = _owner.Attributes[GameAttributes.Shared_Stash_Slots];
				_owner.World.Game.GameDbSession.SessionUpdate(dbGAcc);
			}

			if (_owner.Attributes[GameAttributes.Shared_Stash_Slots] >= 280)
				_owner.GrantAchievement(74987243307163);
		}

		private void OnSocketMessage(InventoryRequestSocketMessage requestSocketMessage)
		{
			Logger.Debug("requestSocketMessage, Field0: {0}, Field1: {1}", requestSocketMessage.annGem, requestSocketMessage.annItemToReceiveGem);
			var gem = _inventoryGrid.GetItemByDynId(_owner, requestSocketMessage.annGem);
			var item = _inventoryGrid.GetItemByDynId(_owner, requestSocketMessage.annItemToReceiveGem);
			if (item == null)
			{
				item = _equipment.GetItemByDynId(_owner, requestSocketMessage.annItemToReceiveGem);
				if (item == null) return;
			}
			if (item.Attributes[GameAttributes.Sockets_Filled] >= item.Attributes[GameAttributes.Sockets]) return;
			gem.Owner = item;
			gem.SetInventoryLocation(20, 0, item.Attributes[GameAttributes.Sockets_Filled]);
			(item.Owner as Player).InGameClient.SendMessage(gem.ACDInventoryPositionMessage(item.Owner as Player));
			item.Gems.Add(gem);

			switch (item.Gems.Count)
			{
				case 1:
					item.DBInventory.FirstGem = gem.GBHandle.GBID;
					item.DBInventory.FirstGemRank = gem.Attributes[GameAttributes.Jewel_Rank];
					_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
					break;
				case 2:
					item.DBInventory.SecondGem = gem.GBHandle.GBID;
					item.DBInventory.SecondGemRank = gem.Attributes[GameAttributes.Jewel_Rank];
					_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
					break;
				case 3:
					item.DBInventory.ThirdGem = gem.GBHandle.GBID;
					item.DBInventory.ThirdGemRank = gem.Attributes[GameAttributes.Jewel_Rank];
					_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
					break;
			}

			if (gem.Attributes[GameAttributes.ItemStackQuantityLo] > 1)
			{
				var compensation = ItemGenerator.CookFromDefinition(_owner.World, ItemGenerator.GetItemDefinition(gem.GBHandle.GBID), 1);
				compensation.Attributes[GameAttributes.ItemStackQuantityLo] = gem.Attributes[GameAttributes.ItemStackQuantityLo] - 1;
				gem.Attributes[GameAttributes.ItemStackQuantityLo] = 1;
				_inventoryGrid.RemoveItem(gem);
				_inventoryGrid.AddItem(compensation);
			}
			else
			{
				_inventoryGrid.RemoveItem(gem);
			}

			_owner.SetAttributesByItems();
			_owner.SetAttributesByItemProcs();
			_owner.SetAttributesByGems();

			item.Attributes[GameAttributes.Sockets_Filled] = item.Gems.Count;
			item.Attributes.BroadcastChangedIfRevealed();

			_owner.GrantAchievement(74987243307166);

			if (gem.ItemDefinition.Name.Contains("Topaz"))
				_owner.GrantCriteria(74987243307541);
			if (gem.ItemDefinition.Name.Contains("Emerald"))
				_owner.GrantCriteria(74987243307549);
			if (gem.ItemDefinition.Name.Contains("Ruby"))
				_owner.GrantCriteria(74987243307550);
			if (gem.ItemDefinition.Name.Contains("Amethyst"))
				_owner.GrantCriteria(74987243307552);
			_owner.UpdatePercentageHP(_owner.PercHPbeforeChange);

		}
		private void OnGemsExtractMessage(InventoryGemsExtractMessage msg)
		{
			Logger.Debug("OnGemsExtractMessage");

			var item = _inventoryGrid.GetItemByDynId(_owner, msg.ItemID);
			if (item == null)
			{
				item = _equipment.GetItemByDynId(_owner, msg.ItemID);
				if (item == null) return;
			}

			if (item.DBInventory.FirstGem != -1)
			{
				PickUp(ItemGenerator.CookGem(_owner.World, item.DBInventory.FirstGem, item.DBInventory.FirstGemRank));
			}

			if (item.DBInventory.SecondGem != -1)
				PickUp(ItemGenerator.CookGem(_owner.World, item.DBInventory.SecondGem, item.DBInventory.SecondGemRank));

			if (item.DBInventory.ThirdGem != -1)
				PickUp(ItemGenerator.CookGem(_owner.World, item.DBInventory.ThirdGem, item.DBInventory.ThirdGemRank));

			item.DBInventory.FirstGem = -1;
			item.DBInventory.SecondGem = -1;
			item.DBInventory.ThirdGem = -1;

			_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);

			foreach (var gem in item.Gems)
				gem.Unreveal(_owner);

			item.Gems.Clear();
			item.Attributes[GameAttributes.Sockets_Filled] = 0;
			item.Attributes.BroadcastChangedIfRevealed();

			_owner.SetAttributesByItems();
			_owner.SetAttributesByItemProcs();
			_owner.SetAttributesByGems();

			_owner.GrantAchievement(74987243307789);
		}
		public void RepairAll() => Repair(GetEquippedItems().Concat(GetBackPackItems()));

		public void RepairEquipment() => Repair(GetEquippedItems());

		public void RepairItem(uint itemId)
		{
			var item = GetItemByDynId(_owner, itemId);
			if (item != null) Repair(new[] { item });
		}

		private void Repair(IEnumerable<Item> items)
		{
			float discount = _owner.Attributes[GameAttributes.Repair_Discount_Percent];
			var damaged = items.Where(item => item.RepairCost(discount) > 0).ToList();
			if (damaged.Count == 0) return;
			int cost = damaged.Sum(item => item.RepairCost(discount));
			if (GetGoldAmount() < cost) return;
			var fixedBroken = damaged.Any(item => item.Attributes[GameAttributes.Item_Equipped] && !Counts(item));
			foreach (var item in damaged)
				item.UpdateDurability(item.Attributes[GameAttributes.Durability_Max]);
			RemoveGoldAmount(cost);
			if (fixedBroken) _owner.SetAttributesByItems();
			_owner.GrantAchievement(74987243307773);
		}

		public void PickUpGold(Item item)
		{
			int amount = item.Attributes[GameAttributes.Gold];
			AddGoldAmount(amount, false);
		}

		public void PickUpBloodShard(Item item)
		{
			int amount = item.Attributes[GameAttributes.ItemStackQuantityLo];
			AddBloodShardsAmount(amount, false);
		}

		public void PickUpPlatinum(Item item)
		{
			int amount = item.Attributes[GameAttributes.ItemStackQuantityLo];
			AddPlatinumAmount(amount);
		}

		private void OnInventoryRequestUseMessage(InventoryRequestUseMessage inventoryRequestUseMessage)
		{
			uint targetItemId = inventoryRequestUseMessage.UsedOnItem;
			uint usedItemId = inventoryRequestUseMessage.UsedItem;
			int actionId = inventoryRequestUseMessage.Type;
			Item usedItem = GetItemByDynId(_owner, usedItemId);
			Item targetItem = GetItemByDynId(_owner, targetItemId);

			if (usedItem != null)
				usedItem.OnRequestUse(_owner, targetItem, actionId, inventoryRequestUseMessage.Location);
		}

		public void DecreaseItemStack(Item item, int count = 1)
		{
			GrabSomeItems(item.GBHandle.GBID, count);
		}

		public void DestroyInventoryItem(Item item)
		{
			if (_equipment.IsItemEquipped(item))
			{
				_equipment.UnequipItem(item);
				SendVisualInventory(_owner);
			}
			else
			{
				_inventoryGrid.RemoveItem(item);
				_stashGrid.RemoveItem(item);
			}
			item.Unreveal(_owner);
			item.Destroy();
		}

		public bool Reveal(Player player)
		{
			_equipment.Reveal(player);
			if (player == _owner)
			{
			}
			return true;
		}

		public bool Unreveal(Player player)
		{
			_equipment.Unreveal(player);
			if (player == _owner)
			{
			}

			return true;
		}

		public Item GetItem(uint itemId)
		{
			Item result;
			if (!_inventoryGrid.Items.TryGetValue(itemId, out result) &&
				!_stashGrid.Items.TryGetValue(itemId, out result) &&
				!_equipment.Items.TryGetValue(itemId, out result))
			{
				return null;
			}
			return result;
		}

		public Item GetItemByDynId(Player plr, uint dynId)
		{
			if (_inventoryGrid.Items.Values.Union(_stashGrid.Items.Values).Union(_equipment.Items.Values).Any(it => it.IsRevealedToPlayer(plr) && it.DynamicID(plr) == dynId))
				return _inventoryGrid.Items.Values.Union(_stashGrid.Items.Values).Union(_equipment.Items.Values).Single(it => it.IsRevealedToPlayer(plr) && it.DynamicID(plr) == dynId);

			return null;
		}

		public Item GetBackpackItemByDynId(Player plr, uint dynId) =>
			_inventoryGrid.Items.Values.FirstOrDefault(it => it.IsRevealedToPlayer(plr) && it.DynamicID(plr) == dynId);

		public void RemoveFromBackpack(Item item) => _inventoryGrid.RemoveItem(item);

		public bool TryAddToBackpack(Item item)
		{
			if (_inventoryGrid.FindSlotForItem(-1, -1, item) == null) return false;
			return _inventoryGrid.AddItem(item);
		}

		public bool HasItem(int GBid)
		{
			return _inventoryGrid.HaveEnough(GBid, 1);
		}

		public bool HasGold(int amount)
		{
			return GetGoldAmount() >= amount;
		}

		public Item GetEquippedWeapon()
		{
			return _equipment.GetWeapon();
		}

		public Item GetEquippedOffHand()
		{
			return _equipment.GetOffHand();
		}

		public void AddGoldAmount(int amount, bool immediately = true)
		{
			SetGold(GetGoldAmount() + amount);
			if (immediately)
			{
				_owner.Toon.GameAccount.Gold += (ulong)amount;
			}
			else
				_owner.GoldCollectedTempCount += amount;
			UpdateCurrencies();
		}

		public void RemoveGoldAmount(int amount)
		{
			SetGold(GetGoldAmount() - amount);
			_owner.Toon.GameAccount.Gold -= (ulong)amount;
			UpdateCurrencies();
		}

		// Gold can pass 2^31 (#34): the client reads the 64-bit stack quantity, split over Lo and Hi.
		public long GetGoldAmount() => _inventoryGold == null ? -1
			: (uint)_inventoryGold.Attributes[GameAttributes.ItemStackQuantityLo] | (long)_inventoryGold.Attributes[GameAttributes.ItemStackQuantityHi] << 32;

		private void SetGold(long amount)
		{
			_inventoryGold.Attributes[GameAttributes.Gold] = (int)Math.Min(amount, int.MaxValue);
			_inventoryGold.Attributes[GameAttributes.ItemStackQuantityLo] = unchecked((int)amount);
			_inventoryGold.Attributes[GameAttributes.ItemStackQuantityHi] = (int)(amount >> 32);
			_inventoryGold.Attributes.SendChangedMessage(_owner.InGameClient);
		}

		public void AddBloodShardsAmount(int amount, bool immediately = true)
		{
			int C1 = 0; foreach (var item in FindSameItems(-363607620)) C1 += item.Attributes[GameAttributes.ItemStackQuantityLo];
			int C2 = 0; foreach (var item in FindSameItems(-1585802162)) C2 += item.Attributes[GameAttributes.ItemStackQuantityLo];
			int C3 = 0; foreach (var item in FindSameItems(-605947593)) C3 += item.Attributes[GameAttributes.ItemStackQuantityLo];

			var Moneys = D3.Items.CurrencySavedData.CreateBuilder();
			D3.Items.CurrencyData GoldData = D3.Items.CurrencyData.CreateBuilder().SetId(0).SetCount((long)GetGoldAmount()).Build();
			var BloodShardsElement = D3.Items.CurrencyData.CreateBuilder().SetId(1);
			if (immediately)
			{
				BloodShardsElement.SetCount(_owner.Toon.GameAccount.BloodShards);
			}
			else
			{
				_owner.BloodShardsCollectedTempCount += amount;
				if (_owner.World.Game.IsHardcore)
					BloodShardsElement.SetCount(_owner.BloodShardsCollectedTempCount + _owner.Toon.GameAccount.BloodShards);
			}
		}

		public void UpdateCurrencies()
		{
			var moneys = D3.Items.CurrencySavedData.CreateBuilder();
			var playerAcc = _owner.InGameClient.BnetClient.Account.GameAccount;
			var db = playerAcc.DBGameAccount;
			var hc = playerAcc.CurrentToon?.IsHardcore == true;
			D3.Items.CurrencyData[] consumables = {
				D3.Items.CurrencyData.CreateBuilder().SetId(0).SetCount(GetGoldAmount()).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(1).SetCount(hc ? db.HardcoreBloodShards : db.BloodShards).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(2).SetCount(hc ? db.HardPlatinum : db.Platinum).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(3).SetCount(hc ? db.HardCraftItem1 : db.CraftItem1).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(4).SetCount(hc ? db.HardCraftItem2 : db.CraftItem2).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(5).SetCount(hc ? db.HardCraftItem3 : db.CraftItem3).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(6).SetCount(hc ? db.HardCraftItem4 : db.CraftItem4).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(7).SetCount(hc ? db.HardCraftItem5 : db.CraftItem5).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(20).SetCount(hc ? db.HardBigPortalKey : db.BigPortalKey).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(8).SetCount(hc ? db.HardHoradricA1 : db.HoradricA1).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(9).SetCount(hc ? db.HardHoradricA2 : db.HoradricA2).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(10).SetCount(hc ? db.HardHoradricA3 : db.HoradricA3).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(11).SetCount(hc ? db.HardHoradricA4 : db.HoradricA4).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(12).SetCount(hc ? db.HardHoradricA5 : db.HoradricA5).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(13).SetCount(hc ? db.HardHeartofFright : db.HeartofFright).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(14).SetCount(hc ? db.HardVialofPutridness : db.VialofPutridness).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(15).SetCount(hc ? db.HardIdolofTerror : db.IdolofTerror).Build(),
				D3.Items.CurrencyData.CreateBuilder().SetId(16).SetCount(hc ? db.HardLeorikKey : db.LeorikKey).Build()
			};

			foreach (var consumable in consumables)
			{
				moneys.AddCurrency(consumable);
			}

			_owner.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CurrencyDataFull) { Data = moneys.Build().ToByteArray() });
		}

		public void AddPlatinumAmount(int amount)
		{
			_owner.Toon.GameAccount.Platinum += amount;
			UpdateCurrencies();
		}

		public void RemoveBloodShardsAmount(int amount)
		{
			_owner.SaveCollectedBloodShards();
			_owner.Toon.GameAccount.BloodShards -= amount;
			UpdateCurrencies();
		}

		public int GetBloodShardsAmount()
		{
			return _owner.Toon.GameAccount.BloodShards + _owner.BloodShardsCollectedTempCount;
		}

		public void LoadFromDB()
		{

			Item item = null;
			long goldAmount = (long)_owner.World.Game.GameDbSession.SessionGet<DBGameAccount>(_owner.Toon.GameAccount.PersistentID).Gold;
			_inventoryGrid.Clear();
			var slots = _owner.World.Game.GameDbSession.SessionGet<DBGameAccount>(_owner.Toon.GameAccount.PersistentID).StashSize;
			if (slots > 0)
			{
				_owner.Attributes[GameAttributes.Shared_Stash_Slots] = slots;
				_owner.Attributes.BroadcastChangedIfRevealed();
				_stashGrid.ResizeGrid(_owner.Attributes[GameAttributes.Shared_Stash_Slots] / 7, 7);
			}

			var allInventoryItems = _owner.World.Game.GameDbSession.SessionQueryWhere<DBInventory>(
					dbi =>
					dbi.DBToon != null &&
					dbi.HirelingId == 0 &&
					dbi.DBToon.Id == _owner.Toon.PersistentID).ToList();

			foreach (var inv in allInventoryItems)
			{
				var slot = inv.EquipmentSlot;
				if (slot >= (int)EquipmentSlotId.Inventory && slot <= (int)EquipmentSlotId.Neck || slot == PotionButtonSlot)
				{
					item = ItemGenerator.LoadFromDB(_owner, inv);
					if (slot == (int)EquipmentSlotId.Inventory)
					{
						_inventoryGrid.PlaceItem(item, inv.LocationY, inv.LocationX);
					}
					else
					{
						_equipment.EquipItem(item, (int)slot, false);
					}
				}
			}
			SendVisualInventory(_owner);
			_owner.SetAttributesByItems();
			_owner.SetAttributesByItemProcs();
			_owner.SetAttributesByGems();
			_owner.SetAttributesByItemSets();
			_owner.SetAttributesByPassives();
			_owner.SetAttributesByParagon();
			CheckWeapons();
			_owner.Attributes.BroadcastChangedIfRevealed();
			try
			{
				_owner.CheckBonusSets();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "Couldn't check account bonus sets:");
			}

			_inventoryGold = ItemGenerator.CreateGold(_owner, (int)Math.Min(goldAmount, int.MaxValue));
			_inventoryGold.Owner = _owner;
			_inventoryGold.SetInventoryLocation((int)EquipmentSlotId.Gold, 0, 0);
			SetGold(goldAmount);

			Loaded = true;
			UpdateCurrencies();
			_owner.UpdatePercentageHP(_owner.PercHPbeforeChange);

		}

		public void LoadStashFromDB()
		{
			Item item = null;
			_stashGrid.Clear();

			var stashInventoryItems =
				_owner.World.Game.GameDbSession.SessionQueryWhere<DBInventory>(
					dbi =>
					dbi.DBGameAccount.Id == _owner.Toon.GameAccount.PersistentID &&
					dbi.HirelingId == 0 &&
					dbi.DBToon == null &&
					dbi.isHardcore == _owner.World.Game.IsHardcore).ToList();

			foreach (var inv in stashInventoryItems)
			{
				var slot = inv.EquipmentSlot;
				if (slot == (int)EquipmentSlotId.Stash)
				{
					item = ItemGenerator.LoadFromDB(_owner, inv);
					item.DBInventory = inv;
					_stashGrid.PlaceItem(item, inv.LocationY, inv.LocationX);
				}
			}

			StashLoaded = true;
		}

		public void UnrevealStash()
		{
			_stashGrid.Unreveal(_owner);
		}

		public void RefreshInventoryToClient()
		{
			var itemsToUpdate = new List<Item>();
			itemsToUpdate.AddRange(_inventoryGrid.Items.Values);
			if (StashRevealed)
				itemsToUpdate.AddRange(_stashGrid.Items.Values);
			itemsToUpdate.AddRange(_buybackGrid.Items.Values);
			itemsToUpdate.Add(_inventoryGold);
			foreach (var itm in itemsToUpdate)
			{
				if (itm.Owner is Player)
				{
					var player = (itm.Owner as Player);
					if (!itm.Reveal(player))
					{
						player.InGameClient.SendMessage(itm.ACDInventoryPositionMessage(player));
					}
				}
			}
			SendVisualInventory(_owner);
			_owner.SetAttributesByItems();
			_owner.SetAttributesByItemProcs();
			_owner.SetAttributesByGems();
			_owner.SetAttributesByItemSets();
			_owner.SetAttributesByPassives();
			_owner.SetAttributesByParagon();
			_owner.Attributes.BroadcastChangedIfRevealed();
			UpdateCurrencies();
			_owner.UpdatePercentageHP(_owner.PercHPbeforeChange);

		}

		public void SaveItemToDB(DBGameAccount dbGameAccount, DBToon dbToon, EquipmentSlotId slotId, Item item)
		{
			if (item == null)
				return;
			item.DBInventory = new DBInventory();

			item.DBInventory.DBGameAccount = dbGameAccount;
			item.DBInventory.DBToon = dbToon;
			item.DBInventory.LocationX = item.InventoryLocation.X;
			item.DBInventory.LocationY = item.InventoryLocation.Y;
			item.DBInventory.EquipmentSlot = (int)slotId;
			item.DBInventory.isHardcore = item.Owner.World.Game.IsHardcore;
			item.DBInventory.FirstGem = -1;
			item.DBInventory.SecondGem = -1;
			item.DBInventory.ThirdGem = -1;
			item.DBInventory.Unidentified = item.Unidentified;
			item.DBInventory.TransmogGBID = -1;

			if (item.Gems.Count > 0)
			{
				item.DBInventory.FirstGem = item.Gems[0].GBHandle.GBID;
				item.DBInventory.FirstGemRank = item.Gems[0].Attributes[GameAttributes.Jewel_Rank];

				if (item.Gems.Count > 1)
				{
					item.DBInventory.SecondGem = item.Gems[1].GBHandle.GBID;
					item.DBInventory.SecondGemRank = item.Gems[1].Attributes[GameAttributes.Jewel_Rank];

					if (item.Gems.Count > 2)
					{
						item.DBInventory.ThirdGem = item.Gems[2].GBHandle.GBID;
						item.DBInventory.ThirdGemRank = item.Gems[2].Attributes[GameAttributes.Jewel_Rank];
					}
				}
			}

			ItemGenerator.SaveToDB(item);

			_owner.World.Game.GameDbSession.SessionSave(item.DBInventory);
		}

		public void RemoveItemFromDB(Item item)
		{
			if (item == null)
				return;
			if (item.DBInventory == null)
				return;

			_owner.World.Game.GameDbSession.SessionDelete(item.DBInventory);

			item.DBInventory = null;
		}

		public void ChangeItemSlotDB(int slotId, Item item)
		{
			if (item == null)
				return;
			if (item.DBInventory == null)
				return;

			item.DBInventory.EquipmentSlot = slotId;
			item.DBInventory.LocationX = 0;
			item.DBInventory.LocationY = 0;

			if (slotId == 15)
				item.DBInventory.DBToon = null;
			else
				item.DBInventory.DBToon = (_owner as Player).Toon.DbToon;

			item.Owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
		}

		public void SaveSocketedGemRank(Item item, Item gem)
		{
			var rank = gem.Attributes[GameAttributes.Jewel_Rank];
			switch (item.Gems.IndexOf(gem))
			{
				case 0: item.DBInventory.FirstGemRank = rank; break;
				case 1: item.DBInventory.SecondGemRank = rank; break;
				case 2: item.DBInventory.ThirdGemRank = rank; break;
			}
			_owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
		}

		public bool HasSetBonus()
		{
			return GetEquippedItems().Where(i => i.ItemDefinition.SNOSet != -1).GroupBy(i => i.ItemDefinition.SNOSet)
				.Any(set => Enumerable.Range(1, set.Count()).Any(count => ItemGenerator.GetItemSetEffectDefinition(set.Key, count) != null));
		}

		public void ChangeItemLocationDB(int locX, int locY, Item item)
		{
			if (item == null)
				return;
			if (item.DBInventory == null)
				return;

			item.DBInventory.LocationX = locX;
			item.DBInventory.LocationY = locY;

			item.Owner.World.Game.GameDbSession.SessionUpdate(item.DBInventory);
		}

		#region EqupimentStats
		static bool Counts(Item item) => item.Attributes[GameAttributes.Durability_Cur] > 0 || item.Attributes[GameAttributes.Durability_Max] == 0;

		public float GetItemBonus(GameAttributeF attributeF)
		{
			if (!Loaded) return _owner.Attributes[attributeF];

			var stats = GetEquippedItems().Where(Counts);

			return stats.Sum(item => item.Attributes[attributeF]);
		}

		public int GetItemBonus(GameAttributeI attributeI)
		{
			return Loaded ? GetEquippedItems().Where(Counts).Sum(item => item.Attributes[attributeI]) : _owner.Attributes[attributeI];
		}

		public bool GetItemBonus(GameAttributeB attributeB)
		{
			return Loaded ? GetEquippedItems().Any(item => item.Attributes[attributeB]) : _owner.Attributes[attributeB];
		}

		public float GetItemBonus(GameAttributeF attributeF, int attributeKey)
		{
			if (attributeF == GameAttributes.Item_Power_Passive &&
				_owner.CubedPowerValues != null && _owner.CubedPowerValues.TryGetValue(attributeKey, out var cubed))
				return cubed;
			return Loaded ? GetEquippedItems().Where(Counts).Sum(item => item.Attributes[attributeF, attributeKey]) : _owner.Attributes[attributeF];
		}

		public int GetItemBonus(GameAttributeI attributeI, int attributeKey)
		{
			return Loaded ? GetEquippedItems().Where(Counts).Sum(item => item.Attributes[attributeI, attributeKey]) : _owner.Attributes[attributeI];
		}

		public void SetGemBonuses()
		{
			uint countofGems = 0;
			foreach (var equip in GetEquippedItems())
			{
				foreach (var gem in equip.Gems)
				{
					if (gem.ItemDefinition.Name.StartsWith("p72_soulshard_", StringComparison.OrdinalIgnoreCase))
					{
						ApplySoulShardBonuses(gem);
						countofGems++;
						if (_owner.InGameClient.Game.IsSeasoned && countofGems >= 5)
							_owner.GrantCriteria(74987254401623);
						continue;
					}

					var effect = ItemGenerator.GetGemEffectDefinition(gem.GBHandle.GBID, equip.EquipGemType);
					if (effect == null) continue;
					foreach (var attr in effect.Attribute)
					{
						float result;
						if (attr.AttributeId > 0)
							if (FormulaScript.Evaluate(attr.Formula.ToArray(), new ItemRandomHelper(35674658), out result))
							{
								if (equip.EquipGemType == 3851110 && !gem.ItemDefinition.Name.StartsWith("Unique_Gem_", StringComparison.OrdinalIgnoreCase))
									result *= 1f + equip.Attributes[GameAttributes.Gem_Attributes_Multiplier];
								if (GameAttributes.Attributes[attr.AttributeId] is GameAttributeF attribF)
								{
									if (attr.SNOParam != -1)
										_owner.Attributes[attribF, attr.SNOParam] += result;
									else
										_owner.Attributes[attribF] += result;
								}
								else if (GameAttributes.Attributes[attr.AttributeId] is GameAttributeI attribI)
								{
									if (attr.SNOParam != -1)
										_owner.Attributes[attribI, attr.SNOParam] += (int)result;
									else
										_owner.Attributes[attribI] += (int)result;
								}
							}
					}
					_owner.Attributes.BroadcastChangedIfRevealed();
					countofGems++;
					if (_owner.InGameClient.Game.IsSeasoned && countofGems >= 5)
						_owner.GrantCriteria(74987254401623);
				}
			}
		}

		private void ApplySoulShardBonuses(Item shard)
		{
			var applied = new HashSet<(int AttrId, int Param)>();
			var specs = shard.ItemDefinition.Attribute
				.Concat(shard.AffixList.Where(a => a.Definition != null).SelectMany(a => a.Definition.AttributeSpecifier));
			foreach (var spec in specs)
			{
				if (spec.AttributeId <= 0 || spec.AttributeId == 369) continue;
				if (!applied.Add((spec.AttributeId, spec.SNOParam))) continue;

				if (GameAttributes.Attributes[spec.AttributeId] is GameAttributeF attrF)
				{
					float val = spec.SNOParam != -1 ? shard.Attributes[attrF, spec.SNOParam] : shard.Attributes[attrF];
					if (val == 0f) continue;
					if (spec.SNOParam != -1)
						_owner.Attributes[attrF, spec.SNOParam] += val;
					else
						_owner.Attributes[attrF] += val;

					if (spec.AttributeId == 239)
						_owner.Attributes[GameAttributes.Damage_Weapon_Min, 0] += val;
				}
				else if (GameAttributes.Attributes[spec.AttributeId] is GameAttributeI attrI)
				{
					int val = spec.SNOParam != -1 ? shard.Attributes[attrI, spec.SNOParam] : shard.Attributes[attrI];
					if (val == 0) continue;
					if (spec.SNOParam != -1)
						_owner.Attributes[attrI, spec.SNOParam] += val;
					else
						_owner.Attributes[attrI] += val;
				}
			}
			_owner.Attributes.BroadcastChangedIfRevealed();
		}

		public void SetItemSetBonuses()
		{
			foreach (var set in GetEquippedItems().Where(i => i.ItemDefinition.SNOSet != -1).GroupBy(i => i.ItemDefinition.SNOSet))
			{
				for (int c = 1; c <= set.Count(); c++)
				{
					var effect = ItemGenerator.GetItemSetEffectDefinition(set.First().ItemDefinition.SNOSet, c);
					if (effect == null) continue;
					foreach (var attr in effect.Attribute)
					{
						float result;
						if (attr.AttributeId > 0)
							if (FormulaScript.Evaluate(attr.Formula.ToArray(), new ItemRandomHelper(35674658), out result))
							{
								var attrib = GameAttributes.Attributes[attr.AttributeId] as GameAttributeF;
								if (attrib == GameAttributes.Dexterity_Item || attrib == GameAttributes.Vitality_Item || attrib == GameAttributes.Strength_Item || attrib == GameAttributes.Intelligence_Item) result /= 1065353216;
								if (attr.SNOParam != -1)
									_owner.Attributes[attrib, attr.SNOParam] += result;
								else
									_owner.Attributes[attrib] += result;
							}
					}
				}
				_owner.Attributes[GameAttributes.Set_Item_Count, set.First().ItemDefinition.SNOSet] = set.Count();
				if (set.Count() >= 6)
					_owner.GrantAchievement(74987243307160);
			}
			_owner.Attributes.BroadcastChangedIfRevealed();
		}

		public void DecreaseDurability(float percent)
		{
			var broke = false;
			foreach (var equip in GetEquippedItems())
			{
				if (equip.Attributes[GameAttributes.Item_Indestructible] == false)
				{
					var counted = Counts(equip);
					equip.UpdateDurability(Math.Max(0, (equip.Attributes[GameAttributes.Durability_Cur] - (int)((float)equip.Attributes[GameAttributes.Durability_Max] * percent))));
					equip.Attributes.SendChangedMessage(_owner.InGameClient);
					broke |= counted && !Counts(equip);
				}
			}
			if (broke) _owner.SetAttributesByItems();
		}

		#endregion
	}
}
