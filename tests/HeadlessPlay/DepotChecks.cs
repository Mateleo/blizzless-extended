using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.ServicesSystem.Services;
using DiIiS_NA.REST;
using DiIiS_NA.REST.Manager;

namespace HeadlessPlay;

/// <summary>
/// Depot files behind content handles (#104). The client builds a handle's download URL only from its
/// proto_url, so every handle the server gives out must carry one, and the REST listener must answer
/// that URL with the file whose sha256 is the handle's hash. Expands the URL the way the 2.8.0 client
/// does (bgs-sdk 6.5.1 in Diablo III64.exe) and fetches it from a REST listener on a private port.
/// </summary>
internal static class DepotChecks
{
    const uint RichPresence = 0x72707273;  // rprs
    const uint ProfanityFilter = 0x61706674; // apft

    public static bool Run(Options o)
    {
        var port = o.Port + 3;
        var rest = new SocketManager<RestSession>();
        // Like Login.Run: the listener stays open until the harness exits.
        if (!Scenarios.Expect(rest.StartNetwork("127.0.0.1", port), $"the REST listener starts on port {port}")) return false;

        // The achievements handle is a D3 one: strings, which the client turns into a bgs handle by
        // hex-decoding the hash and packing usage and region into fourccs.
        var ach = AchievementManager.ContentHandle();
        var ok = Fetches(port, "achievements", ach.ProtoUrl, Convert.FromHexString(ach.Hash), FourCC(ach.Usage), FourCC(ach.Region));
        ok &= Scenarios.Expect(AchievementManager.TotalAchievements > 0,
            $"the server's achievement table is the file it hands out ({AchievementManager.TotalAchievements} achievements)");

        foreach (var (name, program, stream) in new[]
                 {
                     ("rich presence", (uint)FieldKeyHelper.Program.D3, RichPresence),
                     ("profanity filter", (uint)FieldKeyHelper.Program.BNet, ProfanityFilter),
                 })
        {
            var h = ResourceService.Handle(program, stream);
            ok &= Scenarios.Expect(h != null, $"{name}: the resource service has a handle");
            if (h != null) ok &= Fetches(port, name, h.ProtoUrl, h.Hash.ToByteArray(), h.Usage, h.Region);
        }

        ok &= Scenarios.Expect(Get(port, "/depot/" + new string('0', 64) + ".achu").Status == 404, "an unknown depot file is answered with 404");
        ok &= Scenarios.Expect(Get(port, "/depot/../config.ini").Status == 404, "a depot path outside the folder is answered with 404");
        return ok;
    }

    static bool Fetches(int port, string name, string protoUrl, byte[] hash, uint usage, uint region)
    {
        // ${hash} is the hash in hex, and only for a 32-byte hash: any other length leaves it empty.
        var url = protoUrl
            .Replace("${hash}", hash.Length == 32 ? Convert.ToHexString(hash).ToLowerInvariant() : "")
            .Replace("${usage}", FourCCText(usage))
            .Replace("${region}", FourCCText(region));
        if (!Scenarios.Expect(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "http" &&
                              uri.AbsolutePath.StartsWith(Depot.Route) && hash.Length == 32,
                $"{name}: proto_url gives a depot URL ({url})"))
            return false;
        var (status, body) = Get(port, uri.PathAndQuery);
        var matches = status == 200 && SHA256.HashData(body).AsSpan().SequenceEqual(hash);
        return Scenarios.Expect(matches, $"{name}: GET {uri.AbsolutePath} answers {status} with {body.Length} bytes whose sha256 is the handle's hash");
    }

    // A string's fourcc keeps its last four characters (".achu" is "achu"); as text, leading zero bytes are dropped.
    static uint FourCC(string s) => Encoding.ASCII.GetBytes(s).Aggregate(0u, (v, c) => v << 8 | c);

    static string FourCCText(uint v) =>
        Encoding.ASCII.GetString(BitConverter.GetBytes(v).Reverse().SkipWhile(b => b == 0).ToArray());

    static (int Status, byte[] Body) Get(int port, string path)
    {
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        client.ReceiveTimeout = 5000;
        var stream = client.GetStream();
        var request = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: 127.0.0.1\r\nUser-Agent: Blizzard Web Client\r\n\r\n");
        stream.Write(request, 0, request.Length);
        using var response = new MemoryStream();
        try { stream.CopyTo(response); } catch (IOException) { }
        var bytes = response.ToArray();
        var end = bytes.AsSpan().IndexOf("\r\n\r\n"u8);
        if (end < 0) return (0, Array.Empty<byte>());
        var head = Encoding.ASCII.GetString(bytes, 0, end);
        var status = int.TryParse(head.Split(' ').ElementAtOrDefault(1), out var code) ? code : 0;
        return (status, bytes[(end + 4)..]);
    }
}
