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

		// Depot files these handles point at, shipped in depot/ and served by REST.Depot. The hashes are
		// the files' sha256, sent as the raw 32 bytes: the client fills ${hash} in proto_url only from a
		// 32-byte hash.
		public const string ProfanityFilterHash = "06cd1b9a6ec580e4cff7b042a053190759c3a1454bc79dbb6d3eff2cb4168b61"; // BNet pfty
		public const string RichPresenceHash = "8f9d8409ea441140e5676823ba867ec56cb2d3d4df6fc187ba46cbd2855ef799";   // D3 rprs
		// No longer on Blizzard's depot and never requested by the 2.8.0 client; kept so the answer stays the same.
		const string AvailableActsHash = "bd9e8fc323fe1dbc1ef2e0e95e46355953040488621933d0685feba5e1163a25";
		const string AvailableQuestsHash = "9303df8f917e2db14ec20724c04ea5d2af4e4cb6c72606b67a262178b7e18104";
		const string D3ProfanityFilterHash = "de1862793fdbabb6eb1edec6ad1c95dd99e2fd3fc6ca730ab95091d694318a24";

		/// <summary>The content handle for a program's stream, or null when the stream is unknown.</summary>
		public static ContentHandle Handle(uint program, uint stream)
		{
			if (program == (uint)FieldKeyHelper.Program.BNet)
				return Build(0x5553, 0x70667479, ProfanityFilterHash); // US, pfty - ProfanityFilter
			if (program != (uint)FieldKeyHelper.Program.D3)
				return null;
			var hash = stream switch
			{
				0x61637473 => AvailableActsHash,   // acts - Available Acts
				0x71756573 => AvailableQuestsHash, // ques - Available Quests
				0x72707273 => RichPresenceHash,    // rprs - RichPresence
				0x61706674 => D3ProfanityFilterHash, // apft - ProfanityFilter
				_ => null,
			};
			return hash == null ? null : Build(0x5553, 0x643373, hash); // US, d3s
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
