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
		int Receive(int start, int count);

		byte[] RecvBuffer { get; }

		IPEndPoint RemoteEndPoint { get; }

		IPEndPoint LocalEndPoint { get; }

		IClient Client { get; set; }

		Socket Socket { get; }

		int Send(byte[] buffer);

		void Disconnect();

		bool IsOpen();
	}
}
