using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.Objects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.LoginServer.FriendsSystem
{
	public class UserManager : RPCObject
	{
		private static readonly UserManager _instance = new UserManager();
		public static UserManager Instance { get { return _instance; } }

		private static readonly object _stateLock = new();
		private static readonly Dictionary<ulong, List<bgs.protocol.user_manager.v1.RecentPlayer>> _recentPlayers = new();
		private static readonly Dictionary<ulong, HashSet<ulong>> _sessionBlocked = new();
		private const int MaxRecentPlayers = 50;

		private static readonly HashSet<ulong> _recentLoaded = new();
		private static long _recentPosition = DateTime.UtcNow.Ticks;

		/// <summary>Forgets the in-memory recent players so they are read from the database again, as after a server restart.</summary>
		public static void DropRecentPlayersCache()
		{
			lock (_stateLock)
			{
				_recentPlayers.Clear();
				_recentLoaded.Clear();
			}
		}

		/// <summary>Reads an account's recent players from the database once, newest first. Call under _stateLock.</summary>
		private static List<bgs.protocol.user_manager.v1.RecentPlayer> RecentListFor(ulong accountId, bool create)
		{
			if (!_recentLoaded.Contains(accountId))
			{
				try
				{
					var loaded = DBSessions.SessionQueryWhere<DBRecentPlayer>(r => r.OwnerId == (long)accountId)
						.OrderByDescending(r => r.Position)
						.Take(MaxRecentPlayers)
						.Select(r => bgs.protocol.user_manager.v1.RecentPlayer.ParseFrom(r.Data))
						.ToList();
					if (loaded.Count > 0) _recentPlayers[accountId] = loaded;
					_recentLoaded.Add(accountId);
				}
				catch (Exception e)
				{
					Logger.ErrorException(e, "UserManager.RecentListFor()");
				}
			}
			if (_recentPlayers.TryGetValue(accountId, out var list)) return list;
			if (!create) return null;
			list = new List<bgs.protocol.user_manager.v1.RecentPlayer>();
			_recentPlayers[accountId] = list;
			return list;
		}

		public static List<bgs.protocol.user_manager.v1.RecentPlayer> GetRecentPlayers(ulong accountId)
		{
			lock (_stateLock)
			{
				var list = RecentListFor(accountId, false);
				return list != null ? list.ToList() : new List<bgs.protocol.user_manager.v1.RecentPlayer>();
			}
		}

		public static void AddRecentPlayers(BattleClient client, IList<bgs.protocol.user_manager.v1.RecentPlayer> players)
		{
			if (client?.Account == null || players == null || players.Count == 0) return;
			var ownerId = client.Account.PersistentID;
			var added = new List<bgs.protocol.user_manager.v1.RecentPlayer>();

			lock (_stateLock)
			{
				var list = RecentListFor(ownerId, true);
				var dropped = new List<ulong>();
				foreach (var player in players)
				{
					if (!player.HasEntityId) continue;
					list.RemoveAll(p => p.HasEntityId && p.EntityId.Low == player.EntityId.Low);
					list.Insert(0, player);
					added.Add(player);
				}
				if (list.Count > MaxRecentPlayers)
				{
					dropped.AddRange(list.Skip(MaxRecentPlayers).Select(p => p.EntityId.Low));
					list.RemoveRange(MaxRecentPlayers, list.Count - MaxRecentPlayers);
				}
				SaveRecentPlayers(ownerId, added, dropped);
			}

			if (added.Count > 0)
			{
				var notif = bgs.protocol.user_manager.v1.RecentPlayersAddedNotification.CreateBuilder()
					.AddRangePlayer(added)
					.Build();
				client.MakeTargetedRpc(Instance, (lid) =>
					bgs.protocol.user_manager.v1.UserManagerListener.CreateStub(client)
						.OnRecentPlayersAdded(new HandlerController() { ListenerId = lid }, notif, callback => { }));
			}
		}

		public static void ClearRecentPlayers(BattleClient client)
		{
			if (client?.Account == null) return;
			var ownerId = client.Account.PersistentID;
			List<bgs.protocol.user_manager.v1.RecentPlayer> removed;

			lock (_stateLock)
			{
				var list = RecentListFor(ownerId, false);
				if (list == null || list.Count == 0) return;
				removed = list.ToList();
				list.Clear();
				DeleteRecentPlayers(ownerId, null);
			}

			var notif = bgs.protocol.user_manager.v1.RecentPlayersRemovedNotification.CreateBuilder()
				.AddRangePlayer(removed)
				.Build();
			client.MakeTargetedRpc(Instance, (lid) =>
				bgs.protocol.user_manager.v1.UserManagerListener.CreateStub(client)
					.OnRecentPlayersRemoved(new HandlerController() { ListenerId = lid }, notif, callback => { }));
		}

		private static void SaveRecentPlayers(ulong ownerId, IList<bgs.protocol.user_manager.v1.RecentPlayer> added, IList<ulong> dropped)
		{
			try
			{
				// Re-adding a player moves them to the front: replace the old row. Oldest rows past the cap go too.
				DeleteRecentPlayers(ownerId, added.Select(p => p.EntityId.Low).Concat(dropped).ToHashSet());
				foreach (var player in added.Reverse())
					DBSessions.SessionSave(new DBRecentPlayer
					{
						OwnerId = (long)ownerId,
						TargetId = (long)player.EntityId.Low,
						Position = ++_recentPosition,
						Data = player.ToByteArray()
					});
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UserManager.SaveRecentPlayers()");
			}
		}

		/// <summary>Deletes an account's recent-player rows: those of <paramref name="targets"/>, or all when null.</summary>
		private static void DeleteRecentPlayers(ulong ownerId, ISet<ulong> targets)
		{
			try
			{
				foreach (var row in DBSessions.SessionQueryWhere<DBRecentPlayer>(r => r.OwnerId == (long)ownerId))
					if (targets == null || targets.Contains((ulong)row.TargetId))
						DBSessions.SessionDelete(row);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UserManager.DeleteRecentPlayers()");
			}
		}

		private static Account ResolveTargetAccount(bgs.protocol.EntityId targetId)
		{
			if (targetId == null) return null;
			return targetId.GetHighIdType() switch
			{
				EntityIdHelper.HighIdType.AccountId => AccountManager.GetAccountByPersistentID(targetId.Low),
				EntityIdHelper.HighIdType.GameAccountId => GameAccountManager.GetAccountByPersistentID(targetId.Low)?.Owner,
				_ => AccountManager.GetAccountByPersistentID(targetId.Low) ?? GameAccountManager.GetAccountByPersistentID(targetId.Low)?.Owner,
			};
		}

		public static bool IsBlocked(Account blocker, ulong targetAccountId)
		{
			if (blocker == null) return false;
			if (blocker.IgnoreIds.Contains(targetAccountId)) return true;
			lock (_stateLock)
				return _sessionBlocked.TryGetValue(blocker.PersistentID, out var set) && set.Contains(targetAccountId);
		}

		public static void BlockAccountForSession(BattleClient client, bgs.protocol.user_manager.v1.BlockPlayerRequest request)
		{
			var target = ResolveTargetAccount(request.TargetId);
			var blocker = client?.Account;
			if (target == null || blocker == null) return;

			lock (_stateLock)
			{
				if (!_sessionBlocked.TryGetValue(blocker.PersistentID, out var set))
				{
					set = new HashSet<ulong>();
					_sessionBlocked[blocker.PersistentID] = set;
				}
				set.Add(target.PersistentID);
			}

			SendBlockedNotification(client, target);
		}

		public static void BlockAccount(BattleClient client, bgs.protocol.user_manager.v1.BlockPlayerRequest request)
		{
			var target = ResolveTargetAccount(request.TargetId);
			var blocker = client?.Account;
			if (target == null || blocker == null) return;

			if (!blocker.IgnoreIds.Contains(target.PersistentID))
				blocker.IgnoreIds.Add(target.PersistentID);
			AddIgnoreToDB(blocker, target);

			SendBlockedNotification(client, target);
		}

		private static void SendBlockedNotification(BattleClient client, Account target)
		{
			var blockedPlayer = bgs.protocol.user_manager.v1.BlockedPlayer.CreateBuilder()
				.SetAccountId(bgs.protocol.EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(target.PersistentID))
				.SetName(target.BattleTag)
				.Build();

			var notifyBlock = bgs.protocol.user_manager.v1.BlockedPlayerAddedNotification.CreateBuilder()
				.SetPlayer(blockedPlayer);
			if (target.GameAccount != null)
				notifyBlock.SetGameAccountId(target.GameAccount.BnetEntityId);

			client.MakeTargetedRpc(Instance, (lid) =>
				bgs.protocol.user_manager.v1.UserManagerListener.CreateStub(client).OnBlockedPlayerAdded(new HandlerController() { ListenerId = lid }, notifyBlock.Build(), callback => { }));
		}

		public static void UnblockAccount(BattleClient client, bgs.protocol.user_manager.v1.UnblockPlayerRequest request)
		{
			var blocked = ResolveTargetAccount(request.TargetId);
			var blocker = client?.Account;
			if (blocked == null || blocker == null) return;

			if (blocker.IgnoreIds.Contains(blocked.PersistentID))
				blocker.IgnoreIds.Remove(blocked.PersistentID);
			lock (_stateLock)
			{
				if (_sessionBlocked.TryGetValue(blocker.PersistentID, out var set))
					set.Remove(blocked.PersistentID);
			}
			RemoveIgnoreFromDB(blocker, blocked);

			var blockedPlayer = bgs.protocol.user_manager.v1.BlockedPlayer.CreateBuilder()
				.SetAccountId(bgs.protocol.EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(blocked.PersistentID))
				.SetName(blocked.BattleTag)
				.Build();

			var notifyUnblock = bgs.protocol.user_manager.v1.BlockedPlayerRemovedNotification.CreateBuilder()
				.SetPlayer(blockedPlayer);

			client.MakeTargetedRpc(Instance, (lid) =>
				bgs.protocol.user_manager.v1.UserManagerListener.CreateStub(client).OnBlockedPlayerRemoved(new HandlerController() { ListenerId = lid }, notifyUnblock.Build(), callback => { }));
		}

		private static void AddIgnoreToDB(Account owner, Account target)
		{
			Logger.MethodTrace($": owner {owner.PersistentID}, target {target.PersistentID}");
			try
			{
				if (DBSessions.SessionQueryWhere<DBAccountLists>(dbl => dbl.ListOwner.Id == owner.PersistentID && dbl.ListTarget.Id == target.PersistentID && dbl.Type == "IGNORE").Any()) return;

				var blockRecord = new DBAccountLists
				{
					ListOwner = owner.DBAccount,
					ListTarget = target.DBAccount,
					Type = "IGNORE"
				};
				DBSessions.SessionSave(blockRecord);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UserManager.AddIgnoreToDB()");
			}
		}

		private static void RemoveIgnoreFromDB(Account owner, Account target)
		{
			Logger.MethodTrace($": owner {owner.PersistentID}, target {target.PersistentID}");
			try
			{
				var blockRecords = DBSessions.SessionQueryWhere<DBAccountLists>(dbl => dbl.ListOwner.Id == owner.PersistentID && dbl.ListTarget.Id == target.PersistentID && dbl.Type == "IGNORE");
				foreach (var rec in blockRecords)
					DBSessions.SessionDelete(rec);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UserManager.RemoveIgnoreFromDB()");
			}
		}

	}
}
