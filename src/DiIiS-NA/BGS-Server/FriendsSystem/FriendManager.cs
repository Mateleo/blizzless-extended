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

namespace DiIiS_NA.LoginServer.FriendsSystem
{
	public class FriendManager : RPCObject
	{
		private static readonly FriendManager _instance = new FriendManager();
		public static FriendManager Instance { get { return _instance; } }

	
		public static readonly Dictionary<ulong, bgs.protocol.friends.v1.ReceivedInvitation> OnGoingInvitations =
			new Dictionary<ulong, bgs.protocol.friends.v1.ReceivedInvitation>();

		public static ulong InvitationIdCounter = 1;

		static FriendManager()
		{
			_instance.BnetEntityId = bgs.protocol.EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.Unknown).SetLow(0x0000000110000000L + 1).Build();
		}


		private static readonly object _attrLock = new();
		private static readonly Dictionary<(ulong OwnerId, ulong TargetId), Dictionary<string, bgs.protocol.Attribute>> _friendAttributes = new();
		private static readonly HashSet<ulong> _attributesLoaded = new();

		/// <summary>Forgets the in-memory friend attributes so they are read from the database again, as after a server restart.</summary>
		public static void DropAttributeCache()
		{
			lock (_attrLock)
			{
				_friendAttributes.Clear();
				_attributesLoaded.Clear();
			}
		}

		/// <summary>Loads an account's friend attributes (the friend notes among them) from the database once. Call under _attrLock.</summary>
		private static void EnsureAttributesLoaded(ulong ownerId)
		{
			if (_attributesLoaded.Contains(ownerId)) return;
			try
			{
				foreach (var row in DBSessions.SessionQueryWhere<DBFriendAttribute>(a => a.OwnerId == (long)ownerId))
				{
					var key = (ownerId, (ulong)row.TargetId);
					if (!_friendAttributes.TryGetValue(key, out var map))
					{
						map = new Dictionary<string, bgs.protocol.Attribute>();
						_friendAttributes[key] = map;
					}
					map[row.Name] = bgs.protocol.Attribute.ParseFrom(row.Data);
				}
				_attributesLoaded.Add(ownerId);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "FriendManager.EnsureAttributesLoaded()");
			}
		}

		private static void SaveFriendAttributes(ulong ownerId, ulong targetId, IList<bgs.protocol.Attribute> attributes)
		{
			try
			{
				var existing = DBSessions.SessionQueryWhere<DBFriendAttribute>(a => a.OwnerId == (long)ownerId && a.TargetId == (long)targetId);
				foreach (var attr in attributes)
				{
					var row = existing.FirstOrDefault(r => r.Name == attr.Name);
					if (row != null)
					{
						row.Data = attr.ToByteArray();
						DBSessions.SessionUpdate(row);
					}
					else
						DBSessions.SessionSave(new DBFriendAttribute { OwnerId = (long)ownerId, TargetId = (long)targetId, Name = attr.Name, Data = attr.ToByteArray() });
				}
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "FriendManager.SaveFriendAttributes()");
			}
		}

		private static void DeleteFriendAttributes(ulong ownerId, ulong targetId)
		{
			lock (_attrLock)
				_friendAttributes.Remove((ownerId, targetId));
			try
			{
				foreach (var row in DBSessions.SessionQueryWhere<DBFriendAttribute>(a => a.OwnerId == (long)ownerId && a.TargetId == (long)targetId))
					DBSessions.SessionDelete(row);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "FriendManager.DeleteFriendAttributes()");
			}
		}

		public static List<bgs.protocol.Attribute> GetFriendAttributes(ulong ownerId, ulong targetId)
		{
			lock (_attrLock)
			{
				EnsureAttributesLoaded(ownerId);
				return _friendAttributes.TryGetValue((ownerId, targetId), out var attrs)
					? attrs.Values.ToList()
					: new List<bgs.protocol.Attribute>();
			}
		}

		public static void SetFriendAttributes(BattleClient client, ulong targetAccountId, IList<bgs.protocol.Attribute> attributes)
		{
			if (client?.Account == null || attributes == null || attributes.Count == 0) return;
			var ownerId = client.Account.PersistentID;
			List<bgs.protocol.Attribute> updated;
			lock (_attrLock)
			{
				EnsureAttributesLoaded(ownerId);
				var key = (ownerId, targetAccountId);
				if (!_friendAttributes.TryGetValue(key, out var map))
				{
					map = new Dictionary<string, bgs.protocol.Attribute>();
					_friendAttributes[key] = map;
				}
				foreach (var attr in attributes)
					map[attr.Name] = attr;
				updated = map.Values.ToList();
				SaveFriendAttributes(ownerId, targetAccountId, attributes);
			}

			var friendBuilder = bgs.protocol.friends.v1.Friend.CreateBuilder()
				.SetAccountId(bgs.protocol.EntityId.CreateBuilder()
					.SetHigh((ulong)EntityIdHelper.HighIdType.AccountId)
					.SetLow(targetAccountId))
				.SetPrivileges(384)
				.AddRole(1)
				.AddRangeAttribute(updated);

			var notif = bgs.protocol.friends.v1.UpdateFriendStateNotification.CreateBuilder()
				.SetChangedFriend(friendBuilder)
				.SetAccountId(client.Account.BnetEntityId)
				.Build();

			client.MakeTargetedRpc(Instance, (lid) =>
				bgs.protocol.friends.v1.FriendsListener.CreateStub(client)
					.OnUpdateFriendState(new HandlerController() { ListenerId = lid }, notif, callback => { }));
		}

		public static bool AreFriends(Account account1, Account account2)
		{

			foreach (ulong friendId in account1.FriendsIds)
			{
				if (friendId == account2.PersistentID) return true;
			}
			return false;
		}

		public static bool InvitationExists(Account inviter, Account invitee)
		{
			foreach (var invitation in OnGoingInvitations.Values)
			{
				if ((invitation.InviterIdentity.AccountId == inviter.BnetEntityId) && (invitation.InviteeIdentity.AccountId == invitee.BnetEntityId))
					return true;
			}
			return false;
		}
		//Done
		public static void HandleInvitation(BattleClient client, bgs.protocol.friends.v1.ReceivedInvitation invitation)
		{
			var invitee = AccountManager.GetAccountByPersistentID(invitation.InviteeIdentity.AccountId.Low);
			if (invitee == null) return;

			if (OnGoingInvitations.Values.Any(oldInvite => (oldInvite.InviteeIdentity.AccountId == invitation.InviteeIdentity.AccountId) && (oldInvite.InviterIdentity.AccountId == invitation.InviterIdentity.AccountId)))
				return;

			OnGoingInvitations.Add(invitation.Id, invitation); // track ongoing invitations so we can tranport it forth and back.

			if (invitee.IsOnline)
			{
				var inviter = AccountManager.GetAccountByPersistentID(invitation.InviterIdentity.AccountId.Low);

				var notification = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
					.SetInvitation(invitation)
					.SetAccountId(invitee.BnetEntityId);

				invitee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(invitee.GameAccount.LoggedInClient).OnReceivedInvitationAdded(new HandlerController() { ListenerId = lid }, notification.Build(), callback =>
					{
					}));
			}
		}
		//Done
		public static void HandleIgnore(BattleClient client, bgs.protocol.friends.v1.IgnoreInvitationRequest request)
		{
			if (!OnGoingInvitations.TryGetValue(request.InvitationId, out var invitation)) return;

			var inviter = AccountManager.GetAccountByPersistentID(invitation.InviterIdentity.AccountId.Low);
			var invitee = AccountManager.GetAccountByPersistentID(invitation.InviteeIdentity.AccountId.Low);


			var declinedNotification = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
				.SetInvitation(invitation)
				.SetAccountId(invitee.BnetEntityId)
				.SetReason((uint)InvitationRemoveReason.Ignored).Build();

			if (inviter.GameAccount.IsOnline)
			{
				inviter.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(inviter.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, declinedNotification, callback => { }));
			}

			if (invitee.GameAccount.IsOnline)
			{
				invitee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(invitee.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, declinedNotification, callback => { }));
			}

			OnGoingInvitations.Remove(request.InvitationId);
		}
		//Done
		public static void HandleAccept(BattleClient client, bgs.protocol.friends.v1.AcceptInvitationRequest request)
		{
			if (!OnGoingInvitations.ContainsKey(request.InvitationId)) return;
			var invitation = OnGoingInvitations[request.InvitationId];

			var inviter = AccountManager.GetAccountByPersistentID(invitation.InviterIdentity.AccountId.Low);
			var invitee = AccountManager.GetAccountByPersistentID(invitation.InviteeIdentity.AccountId.Low);
			var inviteeAsFriend = bgs.protocol.friends.v1.Friend.CreateBuilder()
				.SetAccountId(invitation.InviteeIdentity.AccountId)
				.AddRole(2)
				.SetPrivileges(3)
				.Build();
			var inviterAsFriend = bgs.protocol.friends.v1.Friend.CreateBuilder()
				.SetAccountId(invitation.InviterIdentity.AccountId)
				.AddRole(2)
				.SetPrivileges(3)
				.Build();

			var notificationToInviter = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
				.SetAccountId(inviter.BnetEntityId)
				.SetInvitation(invitation)
				.SetReason((uint)InvitationRemoveReason.Accepted)
				.Build();

			var notificationToInvitee = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
				.SetAccountId(invitee.BnetEntityId)
				.SetInvitation(invitation)
				.SetReason((uint)InvitationRemoveReason.Accepted)
				.Build();

			// Friendship is mutual: both in-memory lists must change, or AreFriends disagrees with the
			// database until the next restart (#117).
			if (!inviter.FriendsIds.Contains(invitee.PersistentID))
				inviter.FriendsIds.Add(invitee.PersistentID);
			if (!invitee.FriendsIds.Contains(inviter.PersistentID))
				invitee.FriendsIds.Add(inviter.PersistentID);
			AddFriendshipToDB(inviter, invitee);
			// Any other pending invitation between the two (e.g. both sent one) is settled by this one.
			RemoveInvitationsBetween(inviter, invitee, request.InvitationId);

			// send friend added notifications
			var friendAddedNotificationToInviter = bgs.protocol.friends.v1.FriendNotification.CreateBuilder()
				.SetTarget(inviteeAsFriend).SetAccountId(inviter.BnetEntityId).Build();
			var friendAddedNotificationToInvitee = bgs.protocol.friends.v1.FriendNotification.CreateBuilder()
				.SetTarget(inviterAsFriend).SetAccountId(invitee.BnetEntityId).Build();

			if (inviter.GameAccount.IsOnline)
			{
				inviter.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(inviter.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, notificationToInviter, callback => { }));

				inviter.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(inviter.GameAccount.LoggedInClient).OnFriendAdded(new HandlerController() { ListenerId = lid }, friendAddedNotificationToInviter, callback => { }));
			}

			if (invitee.GameAccount.IsOnline)
			{
				invitee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(invitee.GameAccount.LoggedInClient).OnFriendAdded(new HandlerController() { ListenerId = lid }, friendAddedNotificationToInvitee, callback => { }));

				invitee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(invitee.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, notificationToInvitee, callback => { }));
			}

			OnGoingInvitations.Remove(request.InvitationId);
		}

		public static void HandleDecline(BattleClient client, bgs.protocol.friends.v1.DeclineInvitationRequest request)
		{
			if (!OnGoingInvitations.ContainsKey(request.InvitationId)) return;
			var invitation = OnGoingInvitations[request.InvitationId];

			var inviter = AccountManager.GetAccountByPersistentID(invitation.InviterIdentity.AccountId.Low);
			var invitee = AccountManager.GetAccountByPersistentID(invitation.InviteeIdentity.AccountId.Low);

			var declinedNotification = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
				.SetInvitation(invitation)
				.SetReason((uint)InvitationRemoveReason.Declined).Build();

			if (inviter.GameAccount.IsOnline)
			{
				inviter.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(inviter.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, declinedNotification, callback => { }));
			}

			if (invitee.GameAccount.IsOnline)
			{
				invitee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(invitee.GameAccount.LoggedInClient).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, declinedNotification, callback => { }));
			}

			OnGoingInvitations.Remove(request.InvitationId);
		}

		public static void HandleRemove(BattleClient client, bgs.protocol.friends.v1.RemoveFriendRequest request)
		{
			var removee = AccountManager.GetAccountByPersistentID(request.TargetId.Low);
			if (removee == null) return;
			var remover = client.Account;

			var removeeAsFriend = bgs.protocol.friends.v1.Friend.CreateBuilder()
				.SetAccountId(removee.BnetEntityId)
				.SetPrivileges(1)
				.AddRole(1)
				.Build();
			var removerAsFriend = bgs.protocol.friends.v1.Friend.CreateBuilder()
				.SetAccountId(remover.BnetEntityId)
				.SetPrivileges(1)
				.AddRole(1)
				.Build();

			remover.FriendsIds.Remove(removee.PersistentID);
			removee.FriendsIds.Remove(remover.PersistentID); // #117: the removee could not re-add the remover
			RemoveFriendshipFromDB(remover, removee);
			DeleteFriendAttributes(remover.PersistentID, removee.PersistentID); // the note goes with the friendship
			DeleteFriendAttributes(removee.PersistentID, remover.PersistentID);

			var notifyRemover = bgs.protocol.friends.v1.FriendNotification.CreateBuilder()
				.SetTarget(removeeAsFriend)
				.SetAccountId(remover.BnetEntityId)
				.Build();

			client.MakeTargetedRpc(FriendManager.Instance, (lid) =>
				bgs.protocol.friends.v1.FriendsListener.CreateStub(client).OnFriendRemoved(new HandlerController() { ListenerId = lid }, notifyRemover, callback => { }));

			if (removee.GameAccount.IsOnline)
			{
				var notifyRemovee = bgs.protocol.friends.v1.FriendNotification.CreateBuilder().SetTarget(removerAsFriend).SetAccountId(removee.BnetEntityId).Build();
				removee.GameAccount.LoggedInClient.MakeTargetedRpc(FriendManager.Instance, (lid) => bgs.protocol.friends.v1.FriendsListener.CreateStub(removee.GameAccount.LoggedInClient).OnFriendRemoved(new HandlerController() { ListenerId = lid }, notifyRemovee, callback => { }));
			}
		}

		/// <summary>Drops pending invitations between two accounts, either way, except <paramref name="keepId"/>.</summary>
		private static void RemoveInvitationsBetween(Account a, Account b, ulong keepId)
		{
			var stale = OnGoingInvitations.Where(pair => pair.Key != keepId &&
				((pair.Value.InviterIdentity.AccountId.Low == a.PersistentID && pair.Value.InviteeIdentity.AccountId.Low == b.PersistentID) ||
				 (pair.Value.InviterIdentity.AccountId.Low == b.PersistentID && pair.Value.InviteeIdentity.AccountId.Low == a.PersistentID)))
				.Select(pair => pair.Key).ToList();
			foreach (var id in stale)
				RemoveInvitation(id, InvitationRemoveReason.Accepted);
		}

		/// <summary>
		/// Withdraws an invitation and tells both sides, so the inviter's "sent" entry and the invitee's
		/// request disappear (Revoke from the sender, or a duplicate settled by an accept).
		/// </summary>
		public static bool RemoveInvitation(ulong invitationId, InvitationRemoveReason reason)
		{
			if (!OnGoingInvitations.TryGetValue(invitationId, out var invitation)) return false;
			OnGoingInvitations.Remove(invitationId);
			foreach (var accountId in new[] { invitation.InviterIdentity.AccountId, invitation.InviteeIdentity.AccountId })
			{
				var account = AccountManager.GetAccountByPersistentID(accountId.Low);
				if (account?.GameAccount?.IsOnline != true) continue;
				var notification = bgs.protocol.friends.v1.InvitationNotification.CreateBuilder()
					.SetInvitation(invitation)
					.SetAccountId(account.BnetEntityId)
					.SetReason((uint)reason).Build();
				var client = account.GameAccount.LoggedInClient;
				client.MakeTargetedRpc(Instance, (lid) =>
					bgs.protocol.friends.v1.FriendsListener.CreateStub(client).OnReceivedInvitationRemoved(new HandlerController() { ListenerId = lid }, notification, callback => { }));
			}
			return true;
		}

		private static void AddFriendshipToDB(Account inviter, Account invitee)
		{
			try
			{
				var inviterRecord = new DBAccountLists
				{
					ListOwner = inviter.DBAccount,
					ListTarget = invitee.DBAccount,
					Type = "FRIEND"
				};
				DBSessions.SessionSave(inviterRecord);

				var inviteeRecord = new DBAccountLists
				{
					ListOwner = invitee.DBAccount,
					ListTarget = inviter.DBAccount,
					Type = "FRIEND"
				};
				DBSessions.SessionSave(inviteeRecord);

			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "FriendManager.AddFriendshipToDB()");
			}
		}

		private static void RemoveFriendshipFromDB(Account remover, Account removee)
		{
			try
			{
				var removerRecords = DBSessions.SessionQueryWhere<DBAccountLists>(dbl => dbl.ListOwner.Id == remover.PersistentID && dbl.ListTarget.Id == removee.PersistentID && dbl.Type == "FRIEND");
				foreach (var rec in removerRecords)
					DBSessions.SessionDelete(rec);

				var removeeRecords = DBSessions.SessionQueryWhere<DBAccountLists>(dbl => dbl.ListOwner.Id == removee.PersistentID && dbl.ListTarget.Id == remover.PersistentID && dbl.Type == "FRIEND");
				foreach (var rec in removeeRecords)
					DBSessions.SessionDelete(rec);
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "FriendManager.RemoveFriendshipFromDB()");
			}
		}

	}

	public enum InvitationRemoveReason : uint 
	{
		Accepted = 0x0,
		Declined = 0x1,
		Revoked = 0x2,
		Ignored = 0x3
	}
}
