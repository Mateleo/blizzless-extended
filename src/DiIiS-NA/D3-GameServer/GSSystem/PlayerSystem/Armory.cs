using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	/// <summary>
	/// The armory (the client's "EquipmentManager"): ten named loadouts per hero, each with the 13 equipped items, the
	/// six skills with their runes, four passives, the Kanai's Cube powers and the potion. 2.8.0.99920 client
	/// (Diablo III64.exe), from the UI callbacks UI_EquipmentManager_* and the receive handlers:
	/// <list type="bullet">
	/// <item>client → server: 531 save the current gear into a loadout (index, name), 535 rename (index, name),
	/// 532 clear (index), 534 tab icon (index, icon), 530 equip (index), 528 window closed.</item>
	/// <item>server → client: 537 a loadout's contents (marks it defined), 539 tab icon, which also resets the loadout
	/// to empty, 541 equip result (notification, plus the items the equip moved out of the way).</item>
	/// </list>
	/// The client keeps loadouts 0-9. Items are saved by database id (as D3.Hero.LoadoutItem.item_id_low) and sent by
	/// the dynamic id the client knows them by. The loadouts are saved on the hero as a D3.Hero.EquipmentManagerData.
	/// </summary>
	public sealed class Armory
	{
		static readonly Logger Logger = LogManager.CreateLogger(nameof(Armory));

		public const int Loadouts = 10;
		/// <summary>
		/// Loadout item n is the item in equipment slot n + 1 (Helm 1 to Neck 13): the client's "current gear matches
		/// loadout" check (0x140740530) compares item n with the item in slot n + 1 and its gems with slot 20.
		/// </summary>
		public const int Items = 13;

		/// <summary>The potion button's default: the bottomless health potion every hero has.</summary>
		static readonly int BottomlessPotion = DiIiS_NA.Core.Helpers.Hash.StringHashHelper.HashItemName("HealthPotionBottomless");

		readonly Player _player;
		readonly D3.Hero.Loadout[] _loadouts = new D3.Hero.Loadout[Loadouts];

		public Armory(Player player)
		{
			_player = player;
			var saved = player.Toon.DbToon.EquipmentManager;
			if (saved == null) return;
			try
			{
				var data = D3.Hero.EquipmentManagerData.ParseFrom(saved);
				for (var i = 0; i < Loadouts && i < data.LoadoutsCount; i++)
					_loadouts[i] = data.GetLoadouts(i);
			}
			catch (Google.ProtocolBuffers.InvalidProtocolBufferException e)
			{
				Logger.Warn("{0}: unreadable armory data ({1}); starting empty.", player.Toon.Name, e.Message);
			}
		}

		/// <summary>A loadout is defined once it has been saved; a cleared or never used one only keeps its tab icon.</summary>
		public bool IsDefined(int index) => _loadouts[index]?.HasName == true;

		public D3.Hero.Loadout Get(int index) => _loadouts[index];

		public bool Consume(GameMessage message)
		{
			switch (message)
			{
				case PlayerLoadoutSaveMessage { Id: (int)Opcodes.PlayerLoadoutSaveMessage } save:
					Save(save.Field0, save.Name);
					return true;
				case PlayerLoadoutSaveMessage { Id: (int)Opcodes.PlayerLoadoutRenameMessage } rename:
					Rename(rename.Field0, rename.Name);
					return true;
				case IntDataMessage { Id: (int)Opcodes.PlayerLoadoutClearMessage } clear:
					Clear(clear.Field0);
					return true;
				case IntDataMessage { Id: (int)Opcodes.PlayerLoadoutEquipMessage } equip:
					Equip(equip.Field0);
					return true;
				case PlayerLoadoutTabIconMessage { Id: (int)Opcodes.PlayerLoadoutTabIconMessage } icon:
					SetIcon(icon.Field0, icon.TabIcon);
					return true;
				case SimpleMessage { Id: (int)Opcodes.EquipmentManagerClosedMessage }:
					return true; // nothing to answer: every change was sent when it was made
				default:
					return false;
			}
		}

		/// <summary>The client's name field is a fixed char array: drop the padding.</summary>
		static string Clean(string name) => Fit(name?.Trim('\0', ' ') ?? "");

		/// <summary>
		/// The longest name the client decodes: its char[53] decoder (0x1406f7f60) fails the whole message when the length
		/// is 53 bytes or more. A name cut inside a UTF-8 character comes back from the decoder longer (U+FFFD is 3
		/// bytes), so the name is cut again here, at a character boundary.
		/// </summary>
		public const int MaxNameBytes = 52;

		static string Fit(string name)
		{
			if (System.Text.Encoding.UTF8.GetByteCount(name) <= MaxNameBytes) return name;
			var chars = name.Replace("�", "");
			while (chars.Length > 0 && System.Text.Encoding.UTF8.GetByteCount(chars) > MaxNameBytes)
				chars = chars.Substring(0, char.IsLowSurrogate(chars[^1]) && chars.Length > 1 ? chars.Length - 2 : chars.Length - 1);
			return chars;
		}

		/// <summary>The client reads a loadout skill's rune as a bounded value in [-1, 4] (3 bits) and fails the message outside it.</summary>
		static int Rune(int rune) => rune is >= -1 and <= 4 ? rune : -1;

		static bool Valid(int index) => index is >= 0 and < Loadouts;

		int TabIcon(int index) => _loadouts[index]?.HasTabIcon == true ? _loadouts[index].TabIcon : index;

		/// <summary>Armory -> Save: the hero's current gear, skills, passives, cube powers and potion, under <paramref name="name"/>.</summary>
		public void Save(int index, string name)
		{
			if (!Valid(index) || string.IsNullOrWhiteSpace(Clean(name))) return;
			var skills = _player.SkillSet;
			var loadout = D3.Hero.Loadout.CreateBuilder().SetName(Clean(name)).SetTabIcon(TabIcon(index));
			for (var slot = 1; slot <= Items; slot++)
			{
				var item = _player.Inventory.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == slot);
				var entry = D3.Hero.LoadoutItem.CreateBuilder().SetItemIdLow(item?.DBInventory != null ? (long)item.DBInventory.Id : -1);
				if (item != null)
					entry.AddRangeGbidSockets(item.Gems.Select(g => g.GBHandle.GBID));
				loadout.AddEquippedItems(entry);
			}
			foreach (var skill in skills.ActiveSkills)
				loadout.AddActiveSkills(D3.Hero.SkillWithRune.CreateBuilder().SetSnoSkill(skill.snoSkill).SetRuneType(skill.snoRune));
			loadout.AddRangeSnoTraits(skills.PassiveSkills);
			loadout.AddRangeGbidLegendaryPowers(skills.LegendaryPowers);
			// the potion the button shows: the saved one while the hero carries it, else the bottomless health potion,
			// which is a real backpack item; the client draws the loadout's potion from that item
			var potionGbid = _player.Toon.DbActiveSkills.PotionGBID;
			var potion = _player.Inventory.GetButtonPotion()
				?? (potionGbid == -1 ? null : _player.Inventory.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == potionGbid))
				?? _player.Inventory.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == BottomlessPotion);
			loadout.SetEquippedPotion(D3.Hero.LoadoutPotion.CreateBuilder()
				.SetItemIdLow(potion?.DBInventory != null ? (long)potion.DBInventory.Id : -1).SetGbidPotion(potion?.GBHandle.GBID ?? BottomlessPotion));
			_loadouts[index] = loadout.Build();
			Persist();
			Send(index);
			Logger.Debug("{0} saved armory loadout {1} \"{2}\".", _player.Toon.Name, index, name);
		}

		public void Rename(int index, string name)
		{
			if (!Valid(index) || !IsDefined(index) || string.IsNullOrWhiteSpace(Clean(name))) return;
			_loadouts[index] = _loadouts[index].ToBuilder().SetName(Clean(name)).Build();
			Persist();
			Send(index);
		}

		public void Clear(int index)
		{
			if (!Valid(index)) return;
			var icon = TabIcon(index);
			_loadouts[index] = D3.Hero.Loadout.CreateBuilder().SetTabIcon(icon).Build();
			Persist();
			Send(index);
		}

		public void SetIcon(int index, int icon)
		{
			if (!Valid(index) || icon < 0) return;
			_loadouts[index] = (_loadouts[index]?.ToBuilder() ?? D3.Hero.Loadout.CreateBuilder()).SetTabIcon(icon).Build();
			Persist(); // the client shows the new icon already
		}

		/// <summary>
		/// Armory -> Equip: puts on the loadout's items (from the backpack, the stash or another equipment slot), then
		/// sets its skills, passives, cube powers and potion through the same handlers the client's own requests use.
		/// A slot the loadout leaves empty, or whose item is gone, keeps what is worn.
		/// </summary>
		public void Equip(int index)
		{
			if (!Valid(index) || !IsDefined(index)) return;
			var loadout = _loadouts[index];
			var client = _player.InGameClient;
			var inventory = _player.Inventory;
			var moved = new List<Item>();
			var owned = inventory.GetEquippedItems().Concat(inventory.GetBackPackItems()).Concat(inventory.GetStashItems())
				.Where(i => i.DBInventory != null).GroupBy(i => (long)i.DBInventory.Id).ToDictionary(g => g.Key, g => g.First());

			for (var n = 0; n < loadout.EquippedItemsCount && n < Items; n++)
			{
				var slot = n + 1;
				if (!owned.TryGetValue(loadout.GetEquippedItems(n).ItemIdLow, out var item) || item.EquipmentSlot == slot) continue;
				var replaced = inventory.GetEquippedItems().FirstOrDefault(i => i.EquipmentSlot == slot);
				inventory.Consume(client, new InventoryRequestMoveMessage
				{
					ItemID = item.DynamicID(_player),
					Location = new InvLoc { OwnerID = _player.DynamicID(_player), EquipmentSlot = slot, Column = 0, Row = 0 },
				});
				if (item.EquipmentSlot != slot)
					Logger.Warn("{0}: armory loadout {1} could not equip {2} in slot {3}.", _player.Toon.Name, index, item.ItemDefinition.Name, slot);
				else if (replaced != null && replaced != item && replaced.EquipmentSlot != slot)
					moved.Add(replaced);
			}

			for (var n = 0; n < loadout.ActiveSkillsCount && n < _player.SkillSet.ActiveSkills.Length; n++)
			{
				var skill = loadout.GetActiveSkills(n);
				var current = _player.SkillSet.ActiveSkills[n];
				if (current.snoSkill == skill.SnoSkill && current.snoRune == skill.RuneType) continue;
				if (skill.SnoSkill == -1)
					_player.Consume(client, new UnassignSkillMessage { SkillIndex = n });
				else
					_player.Consume(client, new AssignSkillMessage { SNOSkill = skill.SnoSkill, RuneIndex = skill.RuneType, SkillIndex = n });
			}

			var traits = Enumerable.Range(0, 4).Select(i => i < loadout.SnoTraitsCount ? loadout.GetSnoTraits(i) : -1).ToArray();
			if (!traits.SequenceEqual(_player.SkillSet.PassiveSkills))
				_player.Consume(client, new AssignTraitsMessage { SNOPowers = traits });

			for (var slot = 0; slot < 3 && slot < loadout.GbidLegendaryPowersCount; slot++)
				if (_player.SkillSet.LegendaryPowers[slot] != loadout.GetGbidLegendaryPowers(slot))
					_player.Consume(client, new AssignLegendaryPowerMessage { SNOSkill = loadout.GetGbidLegendaryPowers(slot), Field1 = slot });

			// the potion button is equipment slot 17: put the loadout's potion there from the bag, or take the one
			// there off for the bottomless potion
			var potionGbid = loadout.HasEquippedPotion ? loadout.EquippedPotion.GbidPotion : -1;
			var onButton = inventory.GetButtonPotion();
			var wanted = potionGbid == -1 || potionGbid == BottomlessPotion || onButton?.GBHandle.GBID == potionGbid ? null :
				inventory.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == potionGbid);
			if (wanted != null)
				inventory.EquipPotion(wanted);
			else if ((potionGbid == -1 || potionGbid == BottomlessPotion) && (onButton != null || _player.Toon.DbActiveSkills.PotionGBID != -1))
			{
				if (onButton != null) inventory.UnequipPotion();
				_player.UpdateSavedSkills(row => row.PotionGBID = -1); // back to the bottomless potion
			}
			_player.UpdateHeroState();

			client.SendMessage(new PlayerLoadoutEquipResultsMessage
			{
				SocketsChanged = false,
				RemovedItemANNs = moved.Select(i => i.TryGetDynamicID(_player, out var ann) ? (int)ann : -1).Where(a => a != -1).ToArray(),
			});
			Logger.Debug("{0} equipped armory loadout {1} \"{2}\".", _player.Toon.Name, index, loadout.Name);
		}

		/// <summary>Every loadout, as at the start of a game: icons for all, then the contents of the defined ones.</summary>
		public void SendAll()
		{
			for (var i = 0; i < Loadouts; i++)
				Send(i);
		}

		void Send(int index)
		{
			var client = _player.InGameClient;
			if (client == null) return;
			if (!IsDefined(index))
			{
				// opcode 534 is the client's own request; the client drops a game that sends it ("game assets don't match")
				client.SendMessage(new PlayerLoadoutTabIconMessage(Opcodes.PlayerLoadoutTabIconMessage1) { Field0 = index, TabIcon = TabIcon(index) });
				return;
			}
			client.SendMessage(Describe(index));
		}

		int Ann(long dbId)
		{
			if (dbId == -1) return -1;
			var inventory = _player.Inventory;
			var item = inventory.GetEquippedItems().Concat(inventory.GetBackPackItems()).Concat(inventory.GetStashItems())
				.FirstOrDefault(i => i.DBInventory != null && (long)i.DBInventory.Id == dbId);
			return item != null && item.TryGetDynamicID(_player, out var ann) ? (int)ann : -1;
		}

		/// <summary>
		/// The loadout's potion as the client draws it: from the item's ANN. With no item (ANN -1) the client shows its
		/// magenta "I need an icon" placeholder whatever the GBID, so the default potion (GBID -1 or the bottomless one,
		/// as loadouts saved before stored it) points at the bottomless health potion the hero carries in its backpack.
		/// </summary>
		LoadoutPotionData Potion(D3.Hero.Loadout loadout)
		{
			var gbid = loadout.HasEquippedPotion && loadout.EquippedPotion.GbidPotion != -1 ? loadout.EquippedPotion.GbidPotion : BottomlessPotion;
			var ann = loadout.HasEquippedPotion ? Ann(loadout.EquippedPotion.ItemIdLow) : -1;
			if (ann == -1)
			{
				var bottomless = _player.Inventory.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == BottomlessPotion);
				if (bottomless != null && bottomless.TryGetDynamicID(_player, out var id))
				{
					ann = (int)id;
					gbid = BottomlessPotion;
				}
			}
			return new LoadoutPotionData { Field0 = ann, Field1 = gbid };
		}

		public PlayerLoadoutDataMessage Describe(int index)
		{
			var loadout = _loadouts[index];
			var message = new PlayerLoadoutDataMessage(Opcodes.PlayerLoadoutDataMessage)
			{
				LoadoutIndex = index,
				Name = Fit(loadout.Name),
				TabIcon = TabIcon(index),
				EqippedPotion = Potion(loadout),
			};
			for (var n = 0; n < Items; n++)
			{
				var item = n < loadout.EquippedItemsCount ? loadout.GetEquippedItems(n) : null;
				message.Equipment[n] = new LoadoutItemData
				{
					annItem = item == null ? -1 : Ann(item.ItemIdLow),
					Field1 = item?.GbidSocketsList.Take(3).ToArray() ?? Array.Empty<int>(),
					field2 = -1,
				};
			}
			for (var n = 0; n < message.ActiveSkills.Length; n++)
			{
				var skill = n < loadout.ActiveSkillsCount ? loadout.GetActiveSkills(n) : null;
				message.ActiveSkills[n] = new LoadoutSkillData { Field0 = skill?.SnoSkill ?? -1, Field1 = Rune(skill?.RuneType ?? -1) };
			}
			for (var n = 0; n < message.SnoTraits.Length; n++)
				message.SnoTraits[n] = n < loadout.SnoTraitsCount ? loadout.GetSnoTraits(n) : -1;
			for (var n = 0; n < message.GbidLegendaryPowers.Length; n++)
				message.GbidLegendaryPowers[n] = n < loadout.GbidLegendaryPowersCount ? loadout.GetGbidLegendaryPowers(n) : -1;
			return message;
		}

		void Persist()
		{
			var data = D3.Hero.EquipmentManagerData.CreateBuilder();
			for (var i = 0; i < Loadouts; i++)
				data.AddLoadouts(_loadouts[i] ?? D3.Hero.Loadout.CreateBuilder().SetTabIcon(i).Build());
			var dbToon = _player.Toon.DbToon;
			lock (dbToon)
			{
				dbToon.EquipmentManager = data.Build().ToByteArray();
				_player.World.Game.GameDbSession.SessionUpdate(dbToon);
			}
		}
	}
}
