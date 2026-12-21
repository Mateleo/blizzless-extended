using DiIiS_NA.Core.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.ClientSystem.Base
{
	public class Server
	{
		public bool IsListening { get; private set; }
		public int Port { get; private set; }

		protected AsyncAcceptor Acceptor;
		NetworkThread NetThread;

		public delegate void ConnectionEventHandler(object sender, ConnectionEventArgs e);
		public delegate void ConnectionDataEventHandler(object sender, ConnectionDataEventArgs e);

		public event ConnectionEventHandler OnConnect;
		public event ConnectionEventHandler OnDisconnect;
		public event ConnectionDataEventHandler DataReceived;

		protected static readonly Logger Logger = LogManager.CreateLogger();
		private static bool _disposed = false;

		public virtual void Run() { }

		#region listener

		public virtual bool Listen(string bindIP, int port)
		{
			if (_disposed) throw new ObjectDisposedException(GetType().Name, "Server has been disposed.");

			if (IsListening) throw new InvalidOperationException("Server is already listening.");
			Port = port;

			Acceptor = new AsyncAcceptor();
			if (!Acceptor.Start(bindIP, port))
			{
				Logger.Fatal("Listen failed to Start AsyncAcceptor on {0}:{1}", bindIP, port);
				return false;
			}

			NetThread = new NetworkThread();
			NetThread.Start();

			IsListening = true;

			Acceptor.AsyncAcceptSocket(OnSocketOpen);
			return true;
		}

		public virtual void OnSocketOpen(Socket sock)
		{
			try
			{
				sock.NoDelay = true;
				var conn = new Connection(sock);
				conn.Server = this;
				NetThread.AddSocket(conn);

				OnClientConnection(new ConnectionEventArgs(conn));
				conn.AsyncRead();
			}
			catch (Exception err)
			{
				Logger.ErrorException(err, "Exception: ");
			}
		}

		#endregion

		#region events

		public virtual void OnClientConnection(ConnectionEventArgs e)
		{
			var handler = OnConnect;
			if (handler != null) handler(this, e);
		}

		public virtual void OnClientDisconnect(ConnectionEventArgs e)
		{
			var handler = OnDisconnect;
			if (handler != null) handler(this, e);
		}

		public virtual void OnDataReceived(ConnectionDataEventArgs e)
		{
			var handler = DataReceived;
			if (handler != null) handler(this, e);
		}

		#endregion
	}
}
