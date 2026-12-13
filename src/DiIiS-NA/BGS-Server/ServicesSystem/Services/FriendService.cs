using bgs.protocol;
using bgs.protocol.friends.v1;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.FriendsSystem;
using DiIiS_NA.LoginServer.Helpers;
using Google.ProtocolBuffers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x36, serviceName: "bnet.protocol.friends.FriendsService")]
    public class FriendService : FriendsService, IServerService
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public override void Subscribe(IRpcController controller, SubscribeRequest request, Action<SubscribeResponse> done)
		{
			Logger.Trace("Subscribe() {0}", (((HandlerController) controller).Client));


			FriendManager.Instance.AddSubscriber((((HandlerController) controller).Client), request.ObjectId);

			var builder = SubscribeResponse.CreateBuilder()
				.SetMaxFriends(127)
				.SetMaxReceivedInvitations(127)
				.SetMaxSentInvitations(127)
				.AddRole(Role.CreateBuilder().SetId(1).SetName("battle_tag_friend").Build())
				.AddRole(Role.CreateBuilder().SetId(2).SetName("real_id_friend").Build());

			var client = ((HandlerController) controller).Client;
			var friendsIDs = client.Account.FriendsIds;
			foreach (var dbidFriend in friendsIDs) // send friends list.
			{
				var resp = Friend.CreateBuilder()
					.SetAccountId(EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(dbidFriend))
					.SetPrivileges(384)
					.AddRole(1)
					.AddRangeAttribute(FriendManager.GetFriendAttributes(client.Account.PersistentID, dbidFriend));
				builder.AddFriends(resp.Build());
			}

			var invitations = new List<ReceivedInvitation>();

			foreach (var invitation in FriendManager.OnGoingInvitations.Values)
			{
				if (invitation.InviteeIdentity.AccountId == (((HandlerController) controller).Client).Account.BnetEntityId && !friendsIDs.Contains(invitation.InviterIdentity.AccountId.Low))
				{
					invitations.Add(invitation);
				}
			}

			if (invitations.Count > 0)
				builder.AddRangeReceivedInvitations(invitations);

			done(builder.Build());
		}
		public override void SendInvitation(IRpcController controller, SendInvitationRequest request, Action<NoData> done)
		{
			ByteString extensionPayload = null;
			FriendInvitationParams friendRequest = null;
			if (request.HasParams && request.Params.HasExtension(FriendInvitationParams.FriendParams))
			{
				friendRequest = request.Params.GetExtension(FriendInvitationParams.FriendParams);
				extensionPayload = friendRequest.ToByteString();
			}
			else if (request.HasParams && request.Params.UnknownFields.FieldDictionary.TryGetValue(103, out var extField) && extField.LengthDelimitedList.Count > 0)
			{
				extensionPayload = extField.LengthDelimitedList[0];
				friendRequest = FriendInvitationParams.ParseFrom(extensionPayload.ToByteArray());
			}
			else
			{
				friendRequest = FriendInvitationParams.DefaultInstance;
			}

			var response = NoData.CreateBuilder();

			if (friendRequest.HasTargetEmail && friendRequest.TargetEmail.ToLower() == (((HandlerController) controller).Client).Account.Email.ToLower())
			{
				(((HandlerController) controller).Status) = 317202;
				done(response.Build());
				return;
			}

			// The client may echo back the decorated tag it was shown (#113), so compare plain tags.
			if (friendRequest.HasTargetBattleTag && string.Equals(AccountManager.StripBattleTagMarkup(friendRequest.TargetBattleTag),
				(((HandlerController) controller).Client).Account.BattleTagRaw, StringComparison.OrdinalIgnoreCase))
			{
				(((HandlerController) controller).Status) = 317202;
				done(response.Build());
				return;
			}

			Account invitee = null;

			Logger.Trace("Friend request body: {0}", friendRequest.ToString());

			if (friendRequest.HasTargetEmail)
				invitee = AccountManager.GetAccountByEmail(friendRequest.TargetEmail);
			else if (friendRequest.HasTargetBattleTag)
				invitee = AccountManager.GetAccountByBattletag(friendRequest.TargetBattleTag);
			else if (request.HasTargetId)
				invitee = AccountManager.GetAccountByPersistentID(request.TargetId.Low);

			if (invitee == null)
			{
				if (friendRequest.HasTargetEmail)
					(((HandlerController) controller).Status) = 4;
				else
					(((HandlerController) controller).Status) = 317203;
				done(response.Build());
				return;
			}
			else if (invitee.PersistentID == (((HandlerController) controller).Client).Account.PersistentID)
			{
				(((HandlerController) controller).Status) = 317202;
				done(response.Build());
				return;
			}
			else if (FriendManager.AreFriends((((HandlerController) controller).Client).Account, invitee))
			{
				if (friendRequest.HasTargetEmail)
					(((HandlerController) controller).Status) = 317201;
				else
					(((HandlerController) controller).Status) = 5003;
				done(response.Build());
				return;
			}
			else if (FriendManager.InvitationExists((((HandlerController) controller).Client).Account, invitee))
			{
				if (friendRequest.HasTargetEmail)
					(((HandlerController) controller).Status) = 317200;
				else
					(((HandlerController) controller).Status) = 5005;
				done(response.Build());
				return;
			}
			else if (invitee.IgnoreIds.Contains(((HandlerController) controller).Client.Account.PersistentID))
			{
				(((HandlerController) controller).Status) = 5006;
				done(response.Build());
				return;
			}

			Logger.Trace("{0} sent {1} friend invitation.", (((HandlerController) controller).Client).Account, invitee);

			var unknownFields = UnknownFieldSet.CreateBuilder()
				.AddField(9, UnknownField.CreateBuilder().AddFixed32(17459).Build());
			if (extensionPayload != null)
				unknownFields.AddField(103, UnknownField.CreateBuilder().AddLengthDelimited(extensionPayload).Build());

			var invitation = ReceivedInvitation.CreateBuilder()
				.SetId(FriendManager.InvitationIdCounter++) // we may actually need to store invitation ids in database with the actual invitation there. /raist.				
				.SetInviterIdentity(Identity.CreateBuilder().SetAccountId((((HandlerController) controller).Client).Account.BnetEntityId))
				.SetInviteeIdentity(Identity.CreateBuilder().SetAccountId(invitee.BnetEntityId))
				.SetInviterName((((HandlerController) controller).Client).Account.BattleTagName)
				.SetInviteeName(invitee.BattleTagName)
				.SetCreationTime(DateTime.Now.ToUnixTime())
				.SetUnknownFields(unknownFields.Build());

			done(response.Build());

			// notify the invitee on invitation.
			FriendManager.HandleInvitation((((HandlerController) controller).Client), invitation.Build());
			FriendManager.Instance.NotifyUpdate();
			((HandlerController) controller).Client.Account.NotifyUpdate();
			((HandlerController) controller).Client.Account.GameAccount.NotifyUpdate();
		}
		public override void AcceptInvitation(IRpcController controller, AcceptInvitationRequest request, Action<NoData> done)
		{
			Logger.Trace("{0} accepted friend invitation.", (((HandlerController) controller).Client).Account);

			var response = NoData.CreateBuilder();
			done(response.Build());

			FriendManager.HandleAccept((((HandlerController) controller).Client), request);
		}
		public override void RevokeInvitation(IRpcController controller, RevokeInvitationRequest request, Action<NoData> done)
		{
			Logger.Trace("{0} revoked friend invitation {1}.", (((HandlerController) controller).Client).Account, request.InvitationId);
			done(NoData.DefaultInstance);
			FriendManager.RemoveInvitation(request.InvitationId, InvitationRemoveReason.Revoked);
		}
		public override void DeclineInvitation(IRpcController controller, DeclineInvitationRequest request, Action<NoData> done)
		{
			Logger.Trace("{0} declined friend invitation.", (((HandlerController) controller).Client).Account);

			var response = NoData.CreateBuilder();
			done(response.Build());

			FriendManager.HandleDecline((((HandlerController) controller).Client), request);
		}
		public override void IgnoreInvitation(IRpcController controller, IgnoreInvitationRequest request, Action<NoData> done)
		{

			//throw new NotImplementedException();
			var response = NoData.CreateBuilder();
			done(response.Build());

			FriendManager.HandleIgnore((((HandlerController) controller).Client), request);

		}
		public override void RemoveFriend(IRpcController controller, RemoveFriendRequest request, Action<NoData> done)
		{
			Logger.Trace("{0} removed friend with id {1}.", (((HandlerController) controller).Client).Account, request.TargetId);


			done(NoData.DefaultInstance);

			FriendManager.HandleRemove((((HandlerController) controller).Client), request);
			FriendManager.Instance.NotifyUpdate();
			((HandlerController) controller).Client.Account.NotifyUpdate();
			((HandlerController) controller).Client.Account.GameAccount.NotifyUpdate();

		}
		public override void ViewFriends(IRpcController controller, ViewFriendsRequest request, Action<ViewFriendsResponse> done)
		{
			Logger.MethodTrace(request.ToString());

			var builder = ViewFriendsResponse.CreateBuilder();
			var targetAccount = AccountManager.GetAccountByPersistentID(request.TargetId.Low);
			if (targetAccount != null)
			{
				foreach (var dbidFriend in targetAccount.FriendsIds) // send friends list.
				{
					var friend = AccountManager.GetAccountByPersistentID(dbidFriend);
					if (friend == null) continue;
					var resp = FriendOfFriend.CreateBuilder()
						.SetAccountId(EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(dbidFriend))
						.SetBattleTag(friend.BattleTagRaw)
						.SetFullName(friend.BattleTagName)
						.SetPrivileges(384)
						.AddRole(1);
					builder.AddFriends(resp.Build());
				}
			}
			done(builder.Build());
		}
		public override void UpdateFriendState(IRpcController controller, UpdateFriendStateRequest request, Action<NoData> done)
		{
			Logger.MethodTrace(request.ToString());
			done(NoData.CreateBuilder().Build());
			if (request.HasTargetId)
				FriendManager.SetFriendAttributes(((HandlerController) controller).Client, request.TargetId.Low, request.AttributeList);
		}
		public override void Unsubscribe(IRpcController controller, UnsubscribeRequest request, Action<NoData> done)
		{
			FriendManager.Instance.RemoveSubscriber((((HandlerController) controller).Client));
			done(NoData.DefaultInstance);
		}
		public override void RevokeAllInvitations(IRpcController controller, RevokeAllInvitationsRequest request, Action<NoData> done)
		{
			var account = (((HandlerController) controller).Client).Account;
			done(NoData.DefaultInstance);
			foreach (var pair in FriendManager.OnGoingInvitations.ToList())
				if (pair.Value.InviterIdentity.AccountId.Low == account.PersistentID)
					FriendManager.RemoveInvitation(pair.Key, InvitationRemoveReason.Revoked);
		}
		public override void GetFriendList(IRpcController controller, GetFriendListRequest request, Action<GetFriendListResponse> done)
		{
			var client = ((HandlerController) controller).Client;
			var builder = GetFriendListResponse.CreateBuilder();
			foreach (var dbidFriend in client.Account.FriendsIds)
			{
				builder.AddFriends(Friend.CreateBuilder()
					.SetAccountId(EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.AccountId).SetLow(dbidFriend))
					.SetPrivileges(384)
					.AddRole(1)
					.AddRangeAttribute(FriendManager.GetFriendAttributes(client.Account.PersistentID, dbidFriend)));
			}
			done(builder.Build());
		}
		public override void CreateFriendship(IRpcController controller, CreateFriendshipRequest request, Action<NoData> done)
		{
			done(NoData.DefaultInstance);
		}
		public override void SetAttribute(IRpcController controller, SetAttributeRequest request, Action<NoData> done)
		{
			done(NoData.DefaultInstance);
			if (request.HasTargetId)
				FriendManager.SetFriendAttributes(((HandlerController) controller).Client, request.TargetId.Id, request.AttributeList);
		}

	}

}
