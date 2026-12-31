using bgs.protocol;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.ChannelSystem;
using DiIiS_NA.LoginServer.Objects;
using DiIiS_NA.LoginServer.ServicesSystem;
using Google.ProtocolBuffers;
using Google.ProtocolBuffers.DescriptorProtos;
using Google.ProtocolBuffers.Descriptors;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Security;
using System.Threading.Tasks;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;

namespace DiIiS_NA.LoginServer.Battle
{
	public class BattleClient : IRpcChannel
	{
		private static readonly Logger Logger = LogManager.CreateLogger(nameof(BattleClient));

		public Dictionary<uint, uint> Services { get; private set; }
		public IBNetTransport Transport { get; private set; }
		public bool AuthenticationStatus = false;
		public ClientLocale ClientLanguage = ClientLocale.EN_US;
		public IRpcController ListenerController;
		private uint _tokenCounter = 0;
		public static NO_RESPONSE NoResponse = NO_RESPONSE.CreateBuilder().Build();
		private readonly Dictionary<int, RPCCallBack> _pendingResponses = new();
		public bgs.protocol.v2.Attribute AttributeOfServer { get; set; }

		public Account Account { get; set; }
		public const byte SERVICE_REPLY = 0xFE;
		public SslStream Ssl = null;
		private static int _requestServiceId = 0;
		private static int _responseServiceId = 254;
		public readonly object ServiceLock = new();
		public object MessageLock = new();
		private ulong _listenerId;
		private ConcurrentDictionary<ulong, ulong> MappedObjects { get; set; }
		public bool GuildChannelsRevealed = false;
		public string GameTeamTag = "";
		public readonly ulong Cid = 0;

		#region current channel

		public readonly Dictionary<ulong, Channel> Channels = new();

		public readonly List<Channel> ChatChannels = new();
		public Channel PartyChannel;
		public Channel GameChannel;

		public GameClient InGameClient { get; set; }

		private Channel _currentChannel;
		public Channel CurrentChannel
		{
			get => _currentChannel ??= Channels.Values.FirstOrDefault(c => !c.IsChatChannel);
			set
			{
				if (value == null)
				{
					if (_currentChannel != null)
						Channels.Remove(_currentChannel.DynamicId);
					_currentChannel = Channels.FirstOrDefault().Value;
				}
				else if (!Channels.ContainsKey(value.DynamicId))
				{
					Channels.Add(value.DynamicId, value);
					_currentChannel = value;
				}
				else
					_currentChannel = value;
			}
		}

		public void SendServerWhisper(string text)
		{
			if (text.Trim() == string.Empty) return;

			var notification = bgs.protocol.notification.v1.Notification.CreateBuilder()
				.SetTargetId(Account.GameAccount.BnetEntityId)
				.SetType("WHISPER")
				.SetSenderId(Account.GameAccount.BnetEntityId)
				.SetSenderAccountId(Account.BnetEntityId)
				.AddAttribute(bgs.protocol.Attribute.CreateBuilder().SetName("whisper")
				.SetValue(Variant.CreateBuilder().SetStringValue(text).Build()).Build()).Build();

			MakeRpc((lid) => bgs.protocol.notification.v1.NotificationListener.CreateStub(this).
				OnNotificationReceived(new HandlerController()
				{
					ListenerId = lid
				}, notification, callback => { }));
		}

		public void SendServerMessage(string text)
		{
			InGameClient.SendMessage(new BroadcastTextMessage()
			{
				Field0 = text
			});
		}

		public void LeaveAllChannels()
		{
			List<Channel> channels = Channels.Values.ToList();
			foreach (var channel in channels)
			{
				try
				{
					channel.RemoveMember(this, Channel.RemoveReason.Left);
				}
				catch { }
			}
			Channels.Clear();
		}

		#endregion

		public BattleClient(IBNetTransport transport)
		{
			Transport = transport;
			Services = new Dictionary<uint, uint>();
			MappedObjects = new ConcurrentDictionary<ulong, ulong>();
			if (Transport?.Active == true)
				Logger.Trace("Client - $[green]$ {0} $[/]$ - successfully encrypted the connection", Transport.RemoteAddress);
		}

		public void HandlePacket(BNetPacket msg)
		{
			Header header = msg.GetHeader();
			byte[] payload = (byte[])msg.GetPayload();

			if (header.ServiceId == _responseServiceId)
			{
				if (_pendingResponses.Count == 0) return;
				if (_pendingResponses.TryGetValue((int)header.Token, out var done) && done != null)
				{
					_pendingResponses.Remove((int)header.Token);
					var service = Service.GetByID(header.ServiceId);
					if (service != null)
					{
						try
						{
							IMessage message = DescriptorProto.ParseFrom(payload);
							done.Action(message);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, $"RPC response handler threw (serviceId {header.ServiceId}, token {header.Token})");
						}
					}
					else
						Logger.Debug(
							$"Incoming Response: Unable to identify service (id: {header.ServiceId}, hash: 0x{header.ServiceHash:04X})");
				}
			}
			else
			{
				var service = Service.GetByID(Service.GetByHash(header.ServiceHash));
				if (header.ServiceHash != 2119327385)
					if (service != null)
					{
						MethodDescriptor method =
							service.DescriptorForType.Methods.FirstOrDefault(m => GetMethodId(m) == header.MethodId);
						if (method == null)
						{
							Logger.Warn("Unknown RPC method id {0} on service {1}", header.MethodId, service.GetType().Name);
							return;
						}
						var answered = false;
						try
						{
							IMessage proto = service.GetRequestPrototype(method);
							IBuilder builder = proto.WeakCreateBuilderForType();
							IMessage message = builder.WeakMergeFrom(ByteString.CopyFrom(payload)).WeakBuild();
							lock (service)
							{
								HandlerController controller = new()
								{
									Client = this,
									LastCallHeader = header,
									Status = 0,
									ListenerId = 0
								};
								if (!QuietMethods.Contains(method.Name))
									Logger.Debug("RPC call {0}.{1} from {2}", service.GetType().Name, method.Name, Account?.GameAccount?.CurrentToon?.Name ?? Account?.Email);

								service.CallMethod(method, controller, message,
									(IMessage m) =>
									{
										answered = true;
										SendResponse(Transport, (int)header.Token, m, controller.Status);
									});
							}
						}
						catch (NotImplementedException)
						{
							Logger.Warn("Unimplemented service method:$[red]$ {0}.{1} $[/]$", service.GetType().Name, method.Name);
						}
						catch (Exception e)
						{
							Logger.WarnException(e, $"RPC {service.GetType().Name}.{method.Name} threw");
							// The 2.8 client shows the error of the window that asked. Without an answer that window keeps waiting.
							// Only for the game's own requests: what the client does when another service fails is not known.
							if (!answered && method.Name is ("ProcessClientRequest" or "ProcessTask"))
								SendResponse(Transport, (int)header.Token, service.GetResponsePrototype(method), FailedRequest);
						}
					}
					else
					{
						Logger.Warn(
							$"Client is calling unconnected service (id: {header.ServiceId}, hash: {header.ServiceHash}  Method id: {header.MethodId})");
					}
			}
		}

		// The code the 2.8 client itself reports for an internal error (0x493e1).
		private const uint FailedRequest = 300001;

		private static readonly HashSet<string> QuietMethods = new() { "ProcessClientRequest", "Update", "Query" };

		public enum ClientPlatform
		{
			Unknown,
			Invalid,
			Win,
			Mac
		}

		public enum ClientLocale
		{
			Unknown,
			Invalid,
			DE_DE,
			EN_GB,
			EN_SG,
			EN_US,
			ES_ES,
			ES_MX,
			FR_FR,
			IT_IT,
			KO_KR,
			PL_PL,
			PT_PT,
			PT_BR,
			RU_RU,
			TR_TR,
			ZH_CN,
			ZH_TW
		}
		// Outgoing RPCs to one client run one after another, in the order the server issued them. Each used to
		// get its own Task.Run, so a party member could see e.g. OnMemberAdded and the invitation state update in
		// either order, and the client's channel tracker would sometimes drop the new member.
		private readonly object _rpcQueueLock = new();
		private Task _rpcQueue = Task.CompletedTask;

		private void EnqueueRpc(Action send)
		{
			lock (_rpcQueueLock)
				_rpcQueue = _rpcQueue.ContinueWith(_ =>
				{
					try { send(); }
					catch (Exception e) { Logger.WarnException(e, "Outgoing RPC failed"); }
				}, TaskScheduler.Default);
		}

		public virtual void MakeTargetedRpc(RPCObject targetObject, Action<ulong> rpc)
		{
			EnqueueRpc(() =>
			{
				if (Transport == null || !Transport.Active) return;
				var listenerId = GetRemoteObjectId(targetObject.DynamicId);
				Logger.Debug("[$[underline yellow]$RPC: {0}$[/]$] Method: $[underline white]${1}$[/]$ Target: $[underline white]${2}$[/]$ " +
				             "[localId: $[underline white]${3}$[/]$, remoteId: $[underline white]${4}$[/]$].", GetType().Name, rpc.Method.Name,
							 targetObject.ToString(), targetObject.DynamicId, listenerId);

				rpc(listenerId);
			});
		}
		public virtual void MakeRpc(Action<ulong> rpc)
		{
			EnqueueRpc(() =>
			{
				if (Transport == null || !Transport.Active) return;
				Logger.Debug("[$[underline yellow]$RPC: {0}$[/]$] Method: $[underline yellow]${1}$[/]$ Target: $[underline red]$N/A$[/]$", GetType().Name, rpc.Method.Name);
				rpc(0);
			});
		}
		public void CallMethod(MethodDescriptor method, IRpcController controller, IMessage request, IMessage responsePrototype, Action<IMessage> done)
		{
			var serviceName = method.Service.FullName;
			string str = "";

			if (serviceName.ToLower().Contains("gamerequestlistener"))
				str = "bnet.protocol.matchmaking.GameRequestListener";
			else
				str = method.Service.Options.UnknownFields[90000].LengthDelimitedList[0].ToStringUtf8().Remove(0, 2);
			var serviceHash = StringHashHelper.HashIdentity(str);

			if (!Services.ContainsKey(serviceHash))
			{
				Logger.Warn("Service not found for client {0} [$[underline blue]$0x{1}$[/]$].", serviceName, serviceHash.ToString("X8"));
				return;
			}

			uint status = 0;

			if (controller is HandlerController handlerController)
			{
				status = handlerController.Status;
				_listenerId = handlerController.ListenerId;
			}

			var serviceId = Services[serviceHash];
			var token = _tokenCounter++;
			SendRequest(Transport, serviceHash, GetMethodId(method), token, request, (uint)_listenerId, status);
		}
		public static void SendRequest(IBNetTransport transport, uint serviceHash, uint methodId, uint token, IMessage request, uint listenerId, uint status)
		{
			Header.Builder builder = Header.CreateBuilder();
			builder.SetServiceId((uint)_requestServiceId);
			builder.SetServiceHash(serviceHash);
			builder.SetMethodId(methodId);
			if (listenerId != 0)
				builder.SetObjectId(listenerId);
			builder.SetToken(token);
			builder.SetSize((uint)request.SerializedSize);
			builder.SetStatus(status);

			transport?.SendPacket(new BNetPacket(builder.Build(), request));
		}
		public void MapLocalObjectId(ulong localObjectId, ulong remoteObjectId)
		{
			try
			{
				MappedObjects[localObjectId] = remoteObjectId;
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "MapLocalObjectID()");
			}
		}

		public void UnmapLocalObjectId(ulong localObjectId)
		{
			try
			{
				MappedObjects.TryRemove(localObjectId, out _);
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "UnmapLocalObjectID()");
			}
		}
		public ulong GetRemoteObjectId(ulong localObjectId)
		{
			return localObjectId != 0 ? MappedObjects[localObjectId] : 0;
		}
		public static uint GetMethodId(MethodDescriptor method)
		{
			try
			{
				return (uint)method.Options.UnknownFields[90000].LengthDelimitedList[0].ToByteArray()[1];
			}
			catch
			{
				return (uint)(method.Index) + 1;
			}
		}
		public static void SendResponse(IBNetTransport transport, int token, IMessage response, uint status)
		{
			Header.Builder builder = Header.CreateBuilder();
			builder.SetServiceId((uint)_responseServiceId);
			builder.SetToken((uint)token);
			builder.SetStatus(status);
			if (response != null)
				builder.SetSize((uint)response.SerializedSize);

			transport?.SendPacket(new BNetPacket(builder.Build(), response));
		}
		public void SendMotd()
		{
			if (LoginServerConfig.Instance.MotdEnabled)
			{
				if (LoginServerConfig.Instance.MotdEnabledRemote)
				{
					if (string.IsNullOrWhiteSpace(LoginServerConfig.Instance.MotdRemoteUrl))
					{
						Logger.Warn("No Motd remote URL defined, falling back to normal motd.");
					}
					else
					{
						var url = LoginServerConfig.Instance.MotdRemoteUrl.Trim();
						HttpClient client = new();
						var post = client.PostAsJsonAsync(url, new
						{
							GameAccountId = InGameClient.Player?.Toon?.GameAccountId ?? 0,
							ToonName = InGameClient.Player?.Toon?.Name ?? string.Empty,
							WorldGlobalId = InGameClient.Player?.World?.GlobalID ?? 0
						}).Result;
						if (post.IsSuccessStatusCode)
						{
							var text = post.Content.ReadAsStringAsync().Result;
							SendServerWhisper(text);
							Logger.Info("Remote Motd sent successfully.");
							return;
						}

						Logger.Warn("Could not POST to $[red]$" + url + "$[/]$. Please ensure the URL is correct. Falling back to normal MotD if available.");
					}
				}
				if (!string.IsNullOrWhiteSpace(LoginServerConfig.Instance.Motd))
				{
					Logger.Debug($"Motd sent to {Account.BattleTag}.");
					SendServerWhisper(LoginServerConfig.Instance.Motd);
				}
			}
		}

		public void DisconnectClient()
		{
			if (Account != null && Account.GameAccount != null) Account.GameAccount.LoggedInClient = null;
			// A dropped connection leaves its party. Otherwise the party kept a dead member, as its leader if it led,
			// and nobody could invite the player back after they logged in again (#132).
			var party = PartyChannel;
			if (party != null && !party.IsChatChannel && !party.IsGameChannel && party.HasUser(this))
			{
				try { party.RemoveMember(this, DiIiS_NA.LoginServer.ChannelSystem.Channel.RemoveReason.Left, true); }
				catch (Exception e) { Logger.WarnException(e, "DisconnectClient(): leaving the party failed"); }
			}
			PlayerManager.PlayerDisconnected(this);
		}
	}
}
