using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.LoginServer.Base
{
	public sealed class BNetServer : IAsyncDisposable
	{
		private static readonly Logger Logger = LogManager.CreateLogger("BlizzLess.Net System");
		private const string SubProtocol = "v1.rpc.battle.net";
		private const string WsMagicGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
		private const int MaxHttpHeaderBytes = 8192;

		private readonly TcpListener _listener;
		private readonly CancellationTokenSource _cts = new();
		private Task _acceptTask;

		public BNetServer(string bindIp, int port)
		{
			var address = string.IsNullOrWhiteSpace(bindIp) || bindIp == "0.0.0.0" ? IPAddress.Any : IPAddress.Parse(bindIp);
			_listener = new TcpListener(address, port);
		}

		public void Start()
		{
			_listener.Start();
			_acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
		}

		private async Task AcceptLoopAsync(CancellationToken ct)
		{
			while (!ct.IsCancellationRequested)
			{
				TcpClient tcp;
				try { tcp = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
				catch (OperationCanceledException) { break; }
				catch (ObjectDisposedException) { break; }
				catch (Exception e)
				{
					Logger.WarnException(e, "BGS accept failed");
					continue;
				}
				_ = Task.Run(() => HandleConnectionAsync(tcp, ct), ct);
			}
		}

		private async Task HandleConnectionAsync(TcpClient tcp, CancellationToken ct)
		{
			var remote = tcp.Client.RemoteEndPoint;
			Logger.Info("Request of new Client - IP: - {0}", remote);
			BattleClient battleClient = null;
			try
			{
				using (tcp)
				await using (var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false))
				{
					using var cert = LocalCertificate.Load();
					await ssl.AuthenticateAsServerAsync(cert, clientCertificateRequired: false, checkCertificateRevocation: false).ConfigureAwait(false);
					Logger.Debug("TLS handshake with {0} completed", remote);

					var request = await ReadHttpRequestAsync(ssl, ct).ConfigureAwait(false);
					if (request == null || !request.Value.Method.Equals("GET", StringComparison.Ordinal))
					{
						await WriteResponseAsync(ssl, "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", ct).ConfigureAwait(false);
						return;
					}

					if (!request.Value.Headers.TryGetValue("Sec-WebSocket-Key", out var wsKey) || string.IsNullOrWhiteSpace(wsKey))
					{
						await WriteResponseAsync(ssl, "HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", ct).ConfigureAwait(false);
						return;
					}

					var selectedProtocol = NegotiateSubProtocol(request.Value.Headers);
					var accept = ComputeAcceptKey(wsKey.Trim());
					var response = new StringBuilder();
					response.Append("HTTP/1.1 101 Switching Protocols\r\n");
					response.Append("Upgrade: websocket\r\n");
					response.Append("Connection: Upgrade\r\n");
					response.Append("Sec-WebSocket-Accept: ").Append(accept).Append("\r\n");
					if (selectedProtocol != null)
						response.Append("Sec-WebSocket-Protocol: ").Append(selectedProtocol).Append("\r\n");
					response.Append("\r\n");
					await WriteResponseAsync(ssl, response.ToString(), ct).ConfigureAwait(false);

					Stream wsStream = request.Value.Leftover.Length > 0 ? new PrefixedStream(ssl, request.Value.Leftover) : ssl;
					using var socket = WebSocket.CreateFromStream(wsStream, isServer: true, selectedProtocol, TimeSpan.FromSeconds(30));
					using var transport = new WebSocketBNetTransport(socket, remote);
					battleClient = new BattleClient(transport);

					await ReadPacketsAsync(socket, battleClient, ct).ConfigureAwait(false);
				}
			}
			catch (OperationCanceledException) { }
			catch (Exception e)
			{
				Logger.ErrorException(e, "Connection error from {0}", remote);
			}
			finally
			{
				battleClient?.DisconnectClient();
			}
		}

		private static async Task ReadPacketsAsync(WebSocket socket, BattleClient client, CancellationToken ct)
		{
			var buffer = new byte[16 * 1024];
			using var messageStream = new MemoryStream();
			while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
			{
				messageStream.SetLength(0);
				WebSocketReceiveResult result;
				do
				{
					result = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
					if (result.MessageType == WebSocketMessageType.Close) return;
					if (result.Count > 0) messageStream.Write(buffer, 0, result.Count);
				}
				while (!result.EndOfMessage);

				if (result.MessageType != WebSocketMessageType.Binary) continue;
				var span = new ReadOnlySpan<byte>(messageStream.GetBuffer(), 0, (int)messageStream.Length);
				var packet = BNetFrameCodec.Decode(span);
				if (packet != null)
					client.HandlePacket(packet);
			}
		}

		private static string NegotiateSubProtocol(Dictionary<string, string> headers)
		{
			if (!headers.TryGetValue("Sec-WebSocket-Protocol", out var offered)) return null;
			foreach (var item in offered.Split(','))
			{
				if (item.Trim().Equals(SubProtocol, StringComparison.OrdinalIgnoreCase))
					return SubProtocol;
			}
			return null;
		}

		private static string ComputeAcceptKey(string key)
		{
			var hash = SHA1.HashData(Encoding.ASCII.GetBytes(key + WsMagicGuid));
			return Convert.ToBase64String(hash);
		}

		private static async Task<(string Method, Dictionary<string, string> Headers, byte[] Leftover)?> ReadHttpRequestAsync(Stream stream, CancellationToken ct)
		{
			var buffer = new byte[MaxHttpHeaderBytes];
			var total = 0;
			var headerEnd = -1;
			while (total < buffer.Length)
			{
				var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
				if (read <= 0) return null;
				total += read;
				headerEnd = FindHeaderEnd(buffer.AsSpan(0, total));
				if (headerEnd >= 0) break;
			}
			if (headerEnd < 0) return null;

			var text = Encoding.ASCII.GetString(buffer, 0, headerEnd);
			var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
			if (lines.Length == 0) return null;
			var first = lines[0].Split(' ');
			if (first.Length < 2) return null;

			var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			for (var i = 1; i < lines.Length; i++)
			{
				var colon = lines[i].IndexOf(':');
				if (colon <= 0) continue;
				headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
			}
			var leftoverStart = headerEnd + 4;
			var leftover = total > leftoverStart ? buffer.AsSpan(leftoverStart, total - leftoverStart).ToArray() : Array.Empty<byte>();
			return (first[0], headers, leftover);
		}

		private sealed class PrefixedStream : Stream
		{
			private readonly Stream _inner;
			private readonly byte[] _prefix;
			private int _offset;

			public PrefixedStream(Stream inner, byte[] prefix)
			{
				_inner = inner;
				_prefix = prefix;
			}

			public override bool CanRead => _inner.CanRead;
			public override bool CanSeek => false;
			public override bool CanWrite => _inner.CanWrite;
			public override long Length => throw new NotSupportedException();
			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override void Flush() => _inner.Flush();
			public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

			public override int Read(byte[] buffer, int offset, int count)
			{
				if (_offset < _prefix.Length)
				{
					var toCopy = Math.Min(count, _prefix.Length - _offset);
					Buffer.BlockCopy(_prefix, _offset, buffer, offset, toCopy);
					_offset += toCopy;
					return toCopy;
				}
				return _inner.Read(buffer, offset, count);
			}

			public override int Read(Span<byte> buffer)
			{
				if (_offset < _prefix.Length)
				{
					var toCopy = Math.Min(buffer.Length, _prefix.Length - _offset);
					_prefix.AsSpan(_offset, toCopy).CopyTo(buffer);
					_offset += toCopy;
					return toCopy;
				}
				return _inner.Read(buffer);
			}

			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			{
				if (_offset < _prefix.Length)
					return Task.FromResult(Read(buffer, offset, count));
				return _inner.ReadAsync(buffer, offset, count, cancellationToken);
			}

			public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			{
				if (_offset < _prefix.Length)
					return ValueTask.FromResult(Read(buffer.Span));
				return _inner.ReadAsync(buffer, cancellationToken);
			}

			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
			public override void SetLength(long value) => throw new NotSupportedException();
			public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);
			public override void Write(ReadOnlySpan<byte> buffer) => _inner.Write(buffer);
			public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _inner.WriteAsync(buffer, offset, count, cancellationToken);
			public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => _inner.WriteAsync(buffer, cancellationToken);
		}

		private static int FindHeaderEnd(ReadOnlySpan<byte> data)
		{
			for (var i = 0; i <= data.Length - 4; i++)
			{
				if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n')
					return i;
			}
			return -1;
		}

		private static async Task WriteResponseAsync(Stream stream, string response, CancellationToken ct)
		{
			var bytes = Encoding.ASCII.GetBytes(response);
			await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
			await stream.FlushAsync(ct).ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			_cts.Cancel();
			_listener.Stop();
			if (_acceptTask != null)
			{
				try { await _acceptTask.ConfigureAwait(false); } catch { }
			}
			_cts.Dispose();
		}
	}
}
