using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.ClientSystem.Base
{
	public interface IConnection
	{
		int _Send(byte[] buffer, int start, int count, SocketFlags flags);

		int Receive(int start, int count);

		byte[] RecvBuffer { get; }

		IPEndPoint RemoteEndPoint { get; }

		IPEndPoint LocalEndPoint { get; }

		IClient Client { get; set; }

		Socket Socket { get; }

		int Send(byte[] buffer);

		int Send(byte[] buffer, SocketFlags flags);

		int Send(byte[] buffer, int start, int count);

		int Send(byte[] buffer, int start, int count, SocketFlags flags);

		int Send(IEnumerable<byte> data);

		int Send(IEnumerable<byte> data, SocketFlags flags);

		void Disconnect();

		bool IsOpen();
	}
}
