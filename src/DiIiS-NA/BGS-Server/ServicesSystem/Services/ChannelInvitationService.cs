using bgs.protocol;
using bgs.protocol.channel.v1;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.ChannelSystem;
using System;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x33, serviceName: "bnet.protocol.channel_invitation.ChannelInvitationService")]
	public class ChannelInvitationService : bgs.protocol.channel.v1.ChannelInvitationService, IServerService
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public readonly ChannelInvitationManager _invitationManager = new ChannelInvitationManager();

		public override void Subscribe(Google.ProtocolBuffers.IRpcController controller, SubscribeRequest request, Action<NoData> done)
		{
			Logger.Trace("Subscribe() {0}", (((HandlerController) controller).Client));

			_invitationManager.AddSubscriber((((HandlerController) controller).Client), request.ObjectId);
			
			done(NoData.DefaultInstance);
		}

		public override void AcceptInvitation(Google.ProtocolBuffers.IRpcController controller, AcceptInvitationRequest request, Action<AcceptInvitationResponse> done)
		{
			var inv = _invitationManager.GetInvitationById(request.InvitationId);
			var channel = inv != null
				? ChannelManager.GetChannelByEntityId(inv.GetExtension(ChannelInvitation.ChannelInvitationProp).ChannelDescription.ChannelId)
				: null;
			if (channel == null)
			{
				((HandlerController) controller).Status = 4;
				done(AcceptInvitationResponse.DefaultInstance);
				return;
			}
			var response = AcceptInvitationResponse.CreateBuilder().SetObjectId(channel.DynamicId).Build();
			done(response);

			_invitationManager.HandleAccept((((HandlerController) controller).Client), request);
		}

		public override void DeclineInvitation(Google.ProtocolBuffers.IRpcController controller, DeclineInvitationRequest request, Action<NoData> done)
		{
			var respone = NoData.CreateBuilder();
			done(respone.Build());

			_invitationManager.HandleDecline((((HandlerController) controller).Client), request);
		}

		public override void RevokeInvitation(Google.ProtocolBuffers.IRpcController controller, RevokeInvitationRequest request, Action<NoData> done)
		{
			var builder = NoData.CreateBuilder();
			done(builder.Build());

			_invitationManager.Revoke((((HandlerController) controller).Client), request);
		}

		public override void SendInvitation(Google.ProtocolBuffers.IRpcController controller, SendInvitationRequest request, Action<NoData> done)
		{
			var inviter = ((HandlerController) controller).Client;
			var invitee = GameAccountManager.GetAccountByPersistentID(request.TargetId.Low);
			if (invitee == null)
			{
				((HandlerController) controller).Status = 4;
				done(NoData.DefaultInstance);
				return;
			}
			
			if (FriendsSystem.UserManager.IsBlocked(invitee.Owner, inviter.Account.PersistentID))
			{
				(((HandlerController) controller).Status) = 403;
				done(NoData.CreateBuilder().Build());
				return;
			}

			ChannelInvitationParams channelInvitationInfo = null;
			if (request.HasParams && request.Params.HasExtension(ChannelInvitationParams.ChannelParams))
			{
				channelInvitationInfo = request.Params.GetExtension(ChannelInvitationParams.ChannelParams);
			}
			else if (request.HasParams && request.Params.UnknownFields.FieldDictionary.TryGetValue(105, out var extField) && extField.LengthDelimitedList.Count > 0)
			{
				channelInvitationInfo = ChannelInvitationParams.ParseFrom(extField.LengthDelimitedList[0].ToByteArray());
			}
			if (channelInvitationInfo == null)
			{
				((HandlerController) controller).Status = 3;
				done(NoData.DefaultInstance);
				return;
			}

			var channel = ChannelManager.GetChannelByEntityId(channelInvitationInfo.ChannelId);
			if (channel == null)
			{
				((HandlerController) controller).Status = 4;
				done(NoData.DefaultInstance);
				return;
			}

			var channelDescription = ChannelDescription.CreateBuilder()
				.SetChannelId(channelInvitationInfo.ChannelId)
				.SetCurrentMembers((uint)channel.Members.Count)
				.SetState(channel.State)
				;

			var channelInvitation = ChannelInvitation.CreateBuilder()
				.SetChannelDescription(channelDescription)
				.SetReserved(false)
				.SetServiceType(1)
				.SetRejoin(false)
				.Build();
			
			var invitation = Invitation.CreateBuilder();
			invitation.SetId(ChannelInvitationManager.InvitationIdCounter++)
				.SetInviterIdentity(Identity.CreateBuilder().SetGameAccountId(((HandlerController) controller).Client.Account.GameAccount.BnetEntityId).Build())
				.SetInviterName(((HandlerController) controller).Client.Account.GameAccount.Owner.BattleTag)
				.SetInviteeIdentity(Identity.CreateBuilder().SetGameAccountId(request.TargetId).Build())
				.SetInviteeName(invitee.Owner.BattleTag)
				.SetInvitationMessage(request.Params.InvitationMessage)
				.SetCreationTime(DateTime.Now.ToExtendedEpoch())
				.SetExpirationTime(DateTime.Now.ToUnixTime() + request.Params.ExpirationTime)
				.SetExtension(ChannelInvitation.ChannelInvitationProp, channelInvitation)
				;

			var respone = NoData.CreateBuilder();
			done(respone.Build());

			// Tell the inviter's party about the pending invitation. This used to be followed by an OnJoin
			// carrying only the invitation (no channel id, no members): the client re-joined a phantom party
			// from it and then ignored the invitee's OnMemberAdded, so the leader never saw the new member
			// (and in game got "You are not in a party", #121).
			var notification = UpdateChannelStateNotification.CreateBuilder()
				.SetAgentId(((HandlerController) controller).Client.Account.GameAccount.BnetEntityId)
				.SetChannelId(channel.ClientChannelId)
				.SetStateChange(ChannelState.CreateBuilder().AddInvitation(invitation.Clone()))
				.Build();
			inviter.MakeTargetedRpc(channel, (lid) => ChannelListener.CreateStub(inviter)
				.OnUpdateChannelState(new HandlerController() { ListenerId = lid }, notification, callback => { }));

			_invitationManager.HandleInvitation(inviter, invitation.Build());
		}

		public override void SuggestInvitation(Google.ProtocolBuffers.IRpcController controller, SuggestInvitationRequest request, Action<NoData> done)
		{
			var hc = (HandlerController)controller;
			var suggester = hc.Client.Account.GameAccount;
			var suggestee = request.HasTargetId ? GameAccountManager.GetAccountByPersistentID(request.TargetId.Low) : suggester;
			var approver = request.HasApprovalId ? GameAccountManager.GetAccountByPersistentID(request.ApprovalId.Low) : null;
			if (suggestee == null || approver == null || approver.LoggedInClient == null)
			{
				hc.Status = 4;
				done(NoData.DefaultInstance);
				return;
			}

			if (FriendsSystem.UserManager.IsBlocked(approver.Owner, suggester.Owner.PersistentID))
			{
				hc.Status = 403;
				done(NoData.DefaultInstance);
				return;
			}

			Logger.Debug("{0} suggested {1} to {2}.", suggester, suggestee, approver);
			done(NoData.DefaultInstance);

			var suggestion = InvitationSuggestion.CreateBuilder()
				.SetChannelId(request.ChannelId)
				.SetSuggesterId(suggester.BnetEntityId)
				.SetSuggesterName(suggester.Owner.BattleTag)
				.SetSuggesteeId(suggestee.BnetEntityId)
				.SetSuggesteeName(suggestee.Owner.BattleTag)
				.Build();

			var notification = SuggestionAddedNotification.CreateBuilder().SetSuggestion(suggestion);

			approver.LoggedInClient.MakeTargetedRpc(_invitationManager, (lid) =>
				ChannelInvitationListener.CreateStub(approver.LoggedInClient).OnReceivedSuggestionAdded(new HandlerController() { ListenerId = lid }, notification.Build(), callback => { }));
		}

		public override void ListChannelCount(Google.ProtocolBuffers.IRpcController controller, ListChannelCountRequest request, Action<ListChannelCountResponse> done)
		{
			var client = ((HandlerController) controller).Client;
			var response = ListChannelCountResponse.CreateBuilder();
			foreach (var ch in client.Channels.Values)
			{
				response.AddChannel(ChannelCount.CreateBuilder()
					.SetChannelId(ch.BnetEntityId)
					.SetChannelType(ch.IsChatChannel ? "chat" : ch.IsGameChannel ? "game" : "party")
					.SetChannelName(ch.Name ?? ""));
			}
			done(response.Build());
		}

	}
}
