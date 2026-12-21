using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Trade;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	public sealed class PlayerTrade
	{
		static readonly Logger Logger = LogManager.CreateLogger(nameof(PlayerTrade));

		public const int Slots = 5;
		public const float MaxDistance = 60f;

		public enum Type
		{
			Request = 0, Cancel = 1, Accept = 2, RequestAccepted = 3, Complete = 5, Offer = 6, Busy = 7, Snapshot = 8, Withdraw = 9,
		}

		readonly Player[] _players;
		readonly Item[][] _offers = { new Item[Slots], new Item[Slots] };
		readonly bool[] _accepted = new bool[2];
		bool _open;

		PlayerTrade(Player requester, Player target) => _players = new[] { requester, target };

		public Player Requester => _players[0];
		public Player Target => _players[1];
		public IReadOnlyList<Item> OfferOf(Player p) => _offers[Index(p)];
		public bool HasAccepted(Player p) => _accepted[Index(p)];
		public Player PartnerOf(Player p) => _players[1 - Index(p)];

		int Index(Player p) => p == _players[0] ? 0 : 1;

		public static void Handle(Player player, TradeMessage message)
		{
			switch ((Type)message.MessageType)
			{
				case Type.Request: Request(player, (uint)message.Data); break;
				case Type.RequestAccepted: player.Trade?.Answered(player, true); break;
				case Type.Busy: player.Trade?.Answered(player, false); break;
				case Type.Cancel: player.Trade?.Cancel(player); break;
				case Type.Offer: player.Trade?.Offer(player, message.Data, (uint)message.Data2); break;
				case Type.Withdraw: player.Trade?.Withdraw(player, message.Data); break;
				case Type.Accept: player.Trade?.Accept(player); break;
				default:
					Logger.Warn("Trade: unexpected message type {0} from {1}.", message.MessageType, player.Toon?.Name);
					break;
			}
		}

		public static bool CanTrade(Player a, Player b) =>
			a != null && b != null && a != b && a.Trade == null && b.Trade == null && a.World != null && a.World == b.World
			&& !a.Dead && !b.Dead && PowerSystem.PowerMath.Distance2D(a.Position, b.Position) <= MaxDistance;

		public static void RequestFromPortrait(Player requester, uint targetId) => Request(requester, targetId);

		static void Request(Player requester, uint targetId)
		{
			var target = requester.World?.Game.Players.Values.FirstOrDefault(p => p != requester && p.IsRevealedToPlayer(requester) && p.DynamicID(requester) == targetId);
			if (!CanTrade(requester, target))
			{
				Send(requester, new TradeMessage { MessageType = (int)Type.Busy });
				Logger.Debug("Trade: {0} cannot trade with {1}.", requester.Toon?.Name, target?.Toon?.Name ?? $"hero {targetId}");
				return;
			}
			var trade = new PlayerTrade(requester, target);
			requester.Trade = target.Trade = trade;
			Send(target, new TradeMessage { MessageType = (int)Type.Request, Data = (int)requester.DynamicID(target) });
			Logger.Debug("Trade: {0} asks {1}.", requester.Toon.Name, target.Toon.Name);
		}

		void Answered(Player player, bool accepted)
		{
			if (player != Target || _open) return;
			if (!accepted)
			{
				Send(Requester, new TradeMessage { MessageType = (int)Type.Busy });
				End();
				return;
			}
			_open = true;
			Send(Requester, new TradeMessage { MessageType = (int)Type.RequestAccepted, Data = (int)Target.DynamicID(Requester) });
			foreach (var p in _players) SendSnapshots(p);
		}

		public void Cancel(Player player)
		{
			var partner = PartnerOf(player);
			if (partner.InGameClient != null) Send(partner, new TradeMessage { MessageType = (int)Type.Cancel });
			Logger.Debug("Trade between {0} and {1} cancelled by {2}.", Requester.Toon?.Name, Target.Toon?.Name, player.Toon?.Name);
			End();
		}

		void Offer(Player player, int slot, uint itemId)
		{
			if (!_open || slot < 0 || slot >= Slots) return;
			var offer = _offers[Index(player)];
			var item = player.Inventory.GetBackpackItemByDynId(player, itemId);
			if (item == null || offer.Contains(item) || !Tradeable(item))
			{
				SendSnapshots(player);
				return;
			}
			if (offer[slot] != null) Hide(offer[slot], PartnerOf(player));
			offer[slot] = item;
			item.Reveal(PartnerOf(player));
			Changed();
		}

		void Withdraw(Player player, int slot)
		{
			if (!_open || slot < 0 || slot >= Slots) return;
			var offer = _offers[Index(player)];
			if (offer[slot] != null) Hide(offer[slot], PartnerOf(player));
			offer[slot] = null;
			Changed();
		}

		void Accept(Player player)
		{
			if (!_open || _accepted[Index(player)]) return;
			_accepted[Index(player)] = true;
			foreach (var p in _players)
				Send(p, new TradeMessage { MessageType = (int)Type.Accept, ActorID = (int)player.DynamicID(p), Data = 1 });
			if (_accepted.All(a => a)) Complete();
		}

		void Changed()
		{
			_accepted[0] = _accepted[1] = false;
			foreach (var p in _players) SendSnapshots(p);
		}

		void SendSnapshots(Player recipient)
		{
			foreach (var owner in _players)
			{
				var offer = _offers[Index(owner)];
				Send(recipient, new TradeMessage
				{
					MessageType = (int)Type.Snapshot,
					ActorID = (int)owner.DynamicID(recipient),
					Data2 = _accepted[Index(owner)] ? 1 : 0,
					arrItems = offer.Select(i => i != null && i.IsRevealedToPlayer(recipient) ? (int)i.DynamicID(recipient) : -1).ToArray(),
				});
			}
		}

		void Complete()
		{
			var given = _players.Select(p => _offers[Index(p)].Where(i => i != null).ToList()).ToArray();
			bool stillThere = _players.All(p => given[Index(p)].All(i => p.Inventory.GetBackpackItemByDynId(p, i.DynamicID(p)) == i));
			if (!stillThere || !Swap(given))
			{
				Logger.Warn("Trade between {0} and {1} failed: items moved or no room.", Requester.Toon.Name, Target.Toon.Name);
				foreach (var p in _players) Send(p, new TradeMessage { MessageType = (int)Type.Cancel });
				End();
				return;
			}
			foreach (var p in _players)
				Send(p, new TradeMessage { MessageType = (int)Type.Complete, Data2 = PartnerOf(p).PlayerIndex });
			Logger.Info("Trade: {0} gave {1} item(s) to {2}, got {3}.", Requester.Toon.Name, given[0].Count, Target.Toon.Name, given[1].Count);
			Clear();
		}

		bool Swap(List<Item>[] given)
		{
			foreach (var p in _players)
				foreach (var item in given[Index(p)])
					p.Inventory.RemoveFromBackpack(item);

			var placed = new List<(Player To, Item Item)>();
			bool ok = true;
			foreach (var from in _players)
			{
				var to = PartnerOf(from);
				foreach (var item in given[Index(from)])
				{
					if (!to.Inventory.TryAddToBackpack(item)) { ok = false; break; }
					placed.Add((to, item));
				}
				if (!ok) break;
			}
			if (!ok)
			{
				foreach (var (to, item) in placed) to.Inventory.RemoveFromBackpack(item);
				foreach (var p in _players)
					foreach (var item in given[Index(p)])
						p.Inventory.TryAddToBackpack(item);
				return false;
			}
			foreach (var p in _players)
				foreach (var item in given[Index(p)])
					item.Unreveal(p);
			return true;
		}

		static bool Tradeable(Item item) => item.Attributes[GameAttributes.Item_Bound_To_ACD] < 0f;

		static void Hide(Item item, Player partner)
		{
			if (item.Owner != partner && item.IsRevealedToPlayer(partner)) item.Unreveal(partner);
		}

		void End()
		{
			foreach (var p in _players)
				foreach (var item in _offers[Index(p)].Where(i => i != null))
					Hide(item, PartnerOf(p));
			Clear();
		}

		void Clear()
		{
			foreach (var p in _players)
				if (p.Trade == this) p.Trade = null;
			_open = false;
		}

		static void Send(Player player, TradeMessage message)
		{
			message.Id = (int)Opcodes.ServerTradeMessage;
			message.arrItems ??= Enumerable.Repeat(-1, Slots).ToArray();
			player.InGameClient?.SendMessage(message);
		}
	}
}
