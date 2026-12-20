using System;
using System.Reflection;
using bgs.protocol;
using bgs.protocol.resources.v1;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Helpers;
using Google.ProtocolBuffers;

namespace DiIiS_NA.LoginServer.ServicesSystem.Services
{
    [Service(serviceID: 0x3d, serviceName: "bnet.protocol.resources.Resources")]
    public class ResourceService : ResourcesService, IServerService
    {
		private static readonly Logger Logger = LogManager.CreateLogger();

		public const string ProfanityFilterHash = "06cd1b9a6ec580e4cff7b042a053190759c3a1454bc79dbb6d3eff2cb4168b61";
		public const string RichPresenceHash = "060ab239a47be6943a3583bb7b5b00197e866701e260329ec2eb6fea3c241f6c";
		public const string DifficultyHash = "9d2d6d6f39ce243fcdb00510957d6d22e87252cfe25347b22b4d190024fcdd9e";
		public const string ActsHash = "0a802e65a99fc3b81fd4e9eabd3a13ed5a4f7613efa6fcc5503bf8a551c561ec";
		public const string QuestsHash = "c442d67f4bf003675a51295687959ff096d5b353cd1c7f719b1f19682e1f6b98";
		public const string RiftLevelsHash = "fa4451795dd5ff2fcae95b6eaa75d2c87aa6a12d2f042df46e4c86084bb8076a";
		// No longer on Blizzard's depot and never requested by the 2.8.0 client; kept so the answer stays the same.
		const string D3ProfanityFilterHash = "de1862793fdbabb6eb1edec6ad1c95dd99e2fd3fc6ca730ab95091d694318a24";

		public static ContentHandle Handle(uint program, uint stream)
		{
			if (program == (uint)FieldKeyHelper.Program.BNet)
				return Build(0x5553, 0x70667479, ProfanityFilterHash);
			if (program != (uint)FieldKeyHelper.Program.D3)
				return null;
			var hash = stream switch
			{
				0x72707273 => RichPresenceHash,
				0x686C766C => DifficultyHash,
				0x61637473 => ActsHash,
				0x71756573 => QuestsHash,
				0x726C766C => RiftLevelsHash,
				0x61706674 => D3ProfanityFilterHash,
				_ => null,
			};
			return hash == null ? null : Build(0x5553, 0x643373, hash);
		}

		static ContentHandle Build(uint region, uint usage, string sha256) =>
			ContentHandle.CreateBuilder()
				.SetRegion(region)
				.SetUsage(usage)
				.SetHash(ByteString.CopyFrom(Convert.FromHexString(sha256)))
				.SetProtoUrl(REST.Depot.ProtoUrl)
				.Build();

		public override void GetContentHandle(IRpcController controller, ContentHandleRequest request, Action<ContentHandle> done)
        {
			Logger.MethodTrace($"ProgramId: 0x{request.Program:X8} StreamId: 0x{request.Stream:X8}");
			var handle = Handle(request.Program, request.Stream);
			if (handle == null)
			{
				Logger.Warn("Unknown content handle: program 0x{0:X8}, stream 0x{1:X8}", request.Program, request.Stream);
				handle = ContentHandle.CreateBuilder().SetRegion(0x5553).SetUsage(0x643373).SetHash(ByteString.Empty).Build();
				((HandlerController) controller).Status = 4;
			}
			done(handle);
		}
    }
}
