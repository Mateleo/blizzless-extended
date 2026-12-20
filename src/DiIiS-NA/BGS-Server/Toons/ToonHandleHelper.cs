using DiIiS_NA.LoginServer.Helpers;
using Google.ProtocolBuffers;
using System;
using System.Collections.Generic;
using System.Text;

namespace DiIiS_NA.LoginServer.Toons
{
	public class ToonHandleHelper
	{
		public ulong ID { get; private set; }

		public ToonHandleHelper(ulong id)
		{
			this.ID = id;
		}

		public ToonHandleHelper(D3.OnlineService.EntityId entityID)
		{
			var stream = CodedInputStream.CreateInstance(entityID.ToByteArray());
			ulong tmp = 0;
			stream.ReadUInt64(ref tmp);
			this.ID = tmp;
		}

		public D3.OnlineService.EntityId ToD3EntityID()
		{
			return D3.OnlineService.EntityId.CreateBuilder().SetIdHigh((ulong)EntityIdHelper.HighIdType.ToonId).SetIdLow(this.ID).Build();
		}

		public bgs.protocol.EntityId ToBnetEntityID()
		{
			return bgs.protocol.EntityId.CreateBuilder().SetHigh((ulong)EntityIdHelper.HighIdType.ToonId).SetLow(this.ID).Build();
		}
	}
}
