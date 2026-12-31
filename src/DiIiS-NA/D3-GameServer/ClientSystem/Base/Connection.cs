using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.LoginServer.Battle;

namespace DiIiS_NA.GameServer.ClientSystem.Base
{
	public class Connection : IConnection
	{
		protected static readonly Logger Logger = LogManager.CreateLogger("CN");

		public Server Server { get; set; }

		public int Receive(int start, int count)
		{
			return Socket.Receive(_recvBuffer, start, count, SocketFlags.None);
		}

		public Socket Socket { get; private set; }

		public IClient Client { get; set; }

		public static readonly int BufferSize = 16 * 1024;

		volatile bool _closed;

		private readonly byte[] _recvBuffer = new byte[BufferSize];

		public Connection(Socket socket)
		{
			if (socket == null)
				throw new ArgumentNullException("socket");

			LastKeepAliveTick = DateTime.Now.ToUnixTime();
			socket.SendBufferSize = SendBufferSize;
			Socket = socket;
		}

		#region socket stuff

		public IPEndPoint RemoteEndPoint
		{
			get { return (Socket == null) ? null : Socket.RemoteEndPoint as IPEndPoint; }
		}

		public IPEndPoint LocalEndPoint
		{
			get { return Socket.LocalEndPoint as IPEndPoint; }
		}

		public byte[] RecvBuffer
		{
			get { return _recvBuffer; }
		}

		public void AsyncRead()
		{
			if (!IsOpen())
				return;

			try
			{
				using (var socketEventargs = new SocketAsyncEventArgs())
				{
					socketEventargs.SetBuffer(_recvBuffer, 0, BufferSize);
					socketEventargs.Completed += (sender, args) => ReadCallback(args);
					socketEventargs.SocketFlags = SocketFlags.None;
					socketEventargs.RemoteEndPoint = Socket.RemoteEndPoint;
					socketEventargs.UserToken = this;

					if (!Socket.ReceiveAsync(socketEventargs))
						ReadCallback(socketEventargs);
				}
			}
			catch (Exception ex)
			{
				Logger.ErrorException(ex, "Exception: ");
			}
		}

		void ReadCallback(SocketAsyncEventArgs a)
		{
			if (!IsOpen())
				return;
			var connection = a.UserToken as Connection;
			try
			{
				if (connection.Socket.Available < 0 || connection.Socket == null) return;
			}
			catch
			{
				return;
			}
			try
			{
				if (a.BytesTransferred > 0)
				{
					Server.OnDataReceived(new ConnectionDataEventArgs(connection, connection.RecvBuffer.Enumerate(0, a.BytesTransferred)));

					if (connection.IsOpen())
						connection.AsyncRead();
					else
						Logger.Trace("Connection closed:" + connection.Client);
				}
				else connection.Disconnect();
			}
			catch (SocketException e)
			{
				connection.Disconnect();
				Logger.WarnException(e, "ReceiveCallback");
			}
			catch (Exception e)
			{
				connection.Disconnect();
				Logger.WarnException(e, "ReceiveCallback");
			}
		}

		// Send() runs under Game.UpdateLock, so it only queues. The sender writes whatever is there at once.
		private const int ChunkSize = 64 * 1024;
		// A client that reads too slowly may fall this far behind (1500 fighting monsters send about 109 KB/s) before it is dropped.
		internal const int MaxQueuedBytes = 8 * 1024 * 1024;
		// A full socket takes data again only when about a third of its buffer is free. Linux lets that buffer grow to
		// 4 MB, which a 256 kbit/s client needs more than 40 s for: it would look like one that stopped reading.
		private const int SendBufferSize = 512 * 1024;
		// How long one write may wait for the socket. With the buffer above, a client that reads 8 KB/s stays below it.
		internal static TimeSpan StallTimeout { get; set; } = TimeSpan.FromSeconds(30);
		private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(10);

		private readonly object _sendLock = new();
		private readonly Queue<ArraySegment<byte>> _fullChunks = new();
		private byte[] _tail;
		private int _tailCount;
		private int _queuedBytes;
		private bool _sending;
		private long _writeStarted;
		private TaskCompletionSource _drained;
		private volatile bool _dropped;

		internal int QueuedBytes { get { lock (_sendLock) return _queuedBytes; } }

		internal bool IsStalled => Interlocked.Read(ref _writeStarted) is var started and not 0 && Stopwatch.GetElapsedTime(started) > StallTimeout;

		public int Send(byte[] buffer)
		{
			if (buffer == null) throw new ArgumentNullException("buffer");
			lock (_sendLock)
			{
				if (!IsOpen() || _closing != 0) return 0;
				if (_queuedBytes + buffer.Length <= MaxQueuedBytes)
				{
					Enqueue(buffer);
					if (_sending) return buffer.Length;
					_sending = true;
					Sender.Start(this);
					return buffer.Length;
				}
			}
			Drop("is too far behind");
			return 0;
		}

		private void Enqueue(ReadOnlySpan<byte> data)
		{
			_queuedBytes += data.Length;
			while (data.Length > 0)
			{
				_tail ??= ArrayPool<byte>.Shared.Rent(ChunkSize);
				var part = data[..Math.Min(data.Length, _tail.Length - _tailCount)];
				part.CopyTo(_tail.AsSpan(_tailCount));
				_tailCount += part.Length;
				data = data[part.Length..];
				if (_tailCount == _tail.Length) DetachTail();
			}
		}

		private void DetachTail()
		{
			_fullChunks.Enqueue(new ArraySegment<byte>(_tail, 0, _tailCount));
			_tail = null;
			_tailCount = 0;
		}

		// One thread writes for all connections. The thread pool costs a crowded fight about half as much CPU again, and
		// workers waiting for a game's lock could hold up its messages. A full socket goes on asynchronously instead of blocking it.
		private static class Sender
		{
			private static readonly Queue<Connection> Ready = new();

			static Sender() => new Thread(Run) { Name = "GameSender", IsBackground = true }.Start();

			public static void Start(Connection connection)
			{
				lock (Ready)
				{
					Ready.Enqueue(connection);
					if (Ready.Count == 1) Monitor.Pulse(Ready);
				}
			}

			private static void Run()
			{
				while (true)
				{
					Connection connection;
					lock (Ready)
					{
						while (!Ready.TryDequeue(out connection)) Monitor.Wait(Ready);
					}
					connection.SendQueued();
				}
			}
		}

		private async void SendQueued()
		{
			try
			{
				var socket = Socket;
				while (true)
				{
					ArraySegment<byte> chunk;
					lock (_sendLock)
					{
						if (_fullChunks.Count == 0 && _tailCount > 0) DetachTail();
						if (_dropped || !_fullChunks.TryDequeue(out chunk))
						{
							EndSending();
							return;
						}
					}
					try
					{
						Interlocked.Exchange(ref _writeStarted, Stopwatch.GetTimestamp());
						await socket.SendAsync(chunk.AsMemory(), SocketFlags.None).ConfigureAwait(false);
					}
					finally
					{
						Interlocked.Exchange(ref _writeStarted, 0);
						ArrayPool<byte>.Shared.Return(chunk.Array);
					}
					lock (_sendLock) _queuedBytes -= chunk.Count;
				}
			}
			catch (Exception e)
			{
				Disconnect();
				lock (_sendLock) EndSending();
				if (e is not (SocketException or ObjectDisposedException)) Logger.WarnException(e, "Send");
			}
		}

		private void EndSending()
		{
			_sending = false;
			while (_fullChunks.TryDequeue(out var chunk)) ArrayPool<byte>.Shared.Return(chunk.Array);
			if (_tail != null) ArrayPool<byte>.Shared.Return(_tail);
			_tail = null;
			_tailCount = _queuedBytes = 0;
			_drained?.TrySetResult();
		}

		internal void Drop(string reason)
		{
			if (_dropped) return;
			_dropped = true;
			Disconnect();
			Logger.Warn("{0} {1} ({2} bytes unsent); closing its connection.", this, reason, QueuedBytes);
		}

		private async Task Drain()
		{
			lock (_sendLock)
			{
				if (!_sending) return;
				_drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			}
			await _drained.Task.WaitAsync(DrainTimeout).ConfigureAwait(false);
		}

		private int _closing;
		public void Close()
		{
			if (Interlocked.Exchange(ref _closing, 1) != 0) return;
			Task.Run(async () =>
			{
				try
				{
					Server.OnClientDisconnect(new ConnectionEventArgs(this));
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "Disconnect()");
				}

				var socket = Socket;
				try
				{
					// What was sent before the close still has to arrive, except at a client that does not read.
					if (!_dropped) await Drain().ConfigureAwait(false);
				}
				catch (TimeoutException)
				{
					_dropped = true;
				}
				try
				{
					if (_dropped) socket.LingerState = new LingerOption(true, 0);
					else socket.Shutdown(SocketShutdown.Both);
				}
				catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
				socket.Close();
				Socket = null;
			});
		}

		private bool IsMooNet
		{
			get
			{
				return (Client is BattleClient);
			}
		}

		public void Disconnect()
		{
			_closed = true;
		}

		// Also ends a send that is blocked on a dead link. The network thread then reports the disconnect.
		public void Abort()
		{
			_closed = true;
			try { Socket?.Close(); }
			catch (Exception) { }
		}

		public bool IsOpen() { return !_closed && Socket != null; }
		public uint LastKeepAliveTick { get; set; }

		public override string ToString()
		{
			try
			{
				return Socket is not { } socket ? "No Socket!" : socket.RemoteEndPoint?.ToString() ?? "Not Connected!";
			}
			catch (Exception e) when (e is SocketException or ObjectDisposedException)
			{
				return "Not Connected!";
			}
		}

		#endregion
	}
}
