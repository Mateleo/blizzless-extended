using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using bgs.protocol;
using Google.ProtocolBuffers;

namespace DiIiS_NA.LoginServer.Base
{
	public interface IBNetTransport
	{
		bool Active { get; }
		EndPoint RemoteAddress { get; }
		void SendPacket(BNetPacket packet);
		Task CloseAsync();
	}

	public static class BNetFrameCodec
	{
		public static BNetPacket Decode(ReadOnlySpan<byte> frame)
		{
			if (frame.Length < 2) return null;
			var headerSize = BinaryPrimitives.ReadUInt16BigEndian(frame);
			if (frame.Length < 2 + headerSize) return null;

			var header = Header.ParseFrom(frame.Slice(2, headerSize).ToArray());
			var remaining = frame.Length - (2 + headerSize);
			var payloadSize = header.HasSize ? (int)header.Size : remaining;
			if (remaining < payloadSize || payloadSize < 0) return null;

			var payload = payloadSize > 0 ? frame.Slice(2 + headerSize, payloadSize).ToArray() : Array.Empty<byte>();
			return new BNetPacket(header, payload);
		}

		public static byte[] Encode(BNetPacket packet)
		{
			var header = packet.GetHeader();
			var payload = packet.GetPayload() as IMessage;
			var headerBytes = header.ToByteArray();
			var payloadSize = payload?.SerializedSize ?? 0;
			var buffer = new byte[2 + headerBytes.Length + payloadSize];
			BinaryPrimitives.WriteUInt16BigEndian(buffer, (ushort)headerBytes.Length);
			Buffer.BlockCopy(headerBytes, 0, buffer, 2, headerBytes.Length);
			if (payload != null)
			{
				var payloadBytes = payload.ToByteArray();
				Buffer.BlockCopy(payloadBytes, 0, buffer, 2 + headerBytes.Length, payloadBytes.Length);
			}
			return buffer;
		}
	}

	public sealed class WebSocketBNetTransport : IBNetTransport, IDisposable
	{
		private readonly WebSocket _socket;
		private readonly Channel<byte[]> _sendChannel = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions
		{
			SingleReader = true,
			SingleWriter = false
		});
		private readonly Task _writerTask;
		private int _closed;

		public EndPoint RemoteAddress { get; }
		public bool Active => Volatile.Read(ref _closed) == 0 && _socket.State == WebSocketState.Open;

		public WebSocketBNetTransport(WebSocket socket, EndPoint remoteAddress)
		{
			_socket = socket;
			RemoteAddress = remoteAddress;
			_writerTask = Task.Run(WriteLoopAsync);
		}

		public void SendPacket(BNetPacket packet)
		{
			if (!Active) return;
			var bytes = BNetFrameCodec.Encode(packet);
			_sendChannel.Writer.TryWrite(bytes);
		}

		private async Task WriteLoopAsync()
		{
			try
			{
				var reader = _sendChannel.Reader;
				while (await reader.WaitToReadAsync().ConfigureAwait(false))
				{
					while (reader.TryRead(out var bytes))
					{
						if (_socket.State != WebSocketState.Open) return;
						await _socket.SendAsync(bytes, WebSocketMessageType.Binary, endOfMessage: true, CancellationToken.None).ConfigureAwait(false);
					}
				}
			}
			catch
			{
				Volatile.Write(ref _closed, 1);
				_sendChannel.Writer.TryComplete();
			}
		}

		public async Task CloseAsync()
		{
			if (Interlocked.Exchange(ref _closed, 1) != 0) return;
			_sendChannel.Writer.TryComplete();
			try { await _writerTask.ConfigureAwait(false); } catch { }
			try
			{
				if (_socket.State == WebSocketState.Open)
					await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None).ConfigureAwait(false);
			}
			catch { }
		}

		public void Dispose()
		{
			Volatile.Write(ref _closed, 1);
			_sendChannel.Writer.TryComplete();
			_socket.Dispose();
		}
	}
}
