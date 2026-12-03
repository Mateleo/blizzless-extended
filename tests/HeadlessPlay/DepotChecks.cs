using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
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
/// The rich presence streams must also hold what the client looks up in them to draw a friend's status line (#107).
/// </summary>
internal static class DepotChecks
{
    const uint RichPresence = 0x72707273;  // rprs
    const uint Difficulty = 0x686C766C;    // hlvl
    const uint Acts = 0x61637473;          // acts
    const uint Quests = 0x71756573;        // ques
    const uint RiftLevels = 0x726C766C;    // rlvl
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

        var tables = new Dictionary<uint, Dictionary<long, string>>();
        foreach (var (name, program, stream) in new[]
                 {
                     ("rich presence", (uint)FieldKeyHelper.Program.D3, RichPresence),
                     ("difficulties", (uint)FieldKeyHelper.Program.D3, Difficulty),
                     ("acts", (uint)FieldKeyHelper.Program.D3, Acts),
                     ("quests", (uint)FieldKeyHelper.Program.D3, Quests),
                     ("rift levels", (uint)FieldKeyHelper.Program.D3, RiftLevels),
                     ("profanity filter", (uint)FieldKeyHelper.Program.BNet, ProfanityFilter),
                 })
        {
            var h = ResourceService.Handle(program, stream);
            ok &= Scenarios.Expect(h != null, $"{name}: the resource service has a handle");
            if (h == null) continue;
            ok &= Fetches(port, name, h.ProtoUrl, h.Hash.ToByteArray(), h.Usage, h.Region, out var body);
            if (program == (uint)FieldKeyHelper.Program.D3 && body != null) tables[stream] = Strings(body);
        }
        ok &= PresenceLines(tables);

        ok &= Scenarios.Expect(Get(port, "/depot/" + new string('0', 64) + ".achu").Status == 404, "an unknown depot file is answered with 404");
        ok &= Scenarios.Expect(Get(port, "/depot/../config.ini").Status == 404, "a depot path outside the folder is answered with 404");
        return ok;
    }

    /// <summary>
    /// Draws status lines the way the client does: the line from rprs, each $0x7000N replaced by the value of
    /// that field looked up in its stream. The values are the ones a 2.8.0 client sent (#107).
    /// </summary>
    static bool PresenceLines(Dictionary<uint, Dictionary<long, string>> t)
    {
        if (!Scenarios.Expect(new[] { RichPresence, Difficulty, Acts, Quests, RiftLevels }.All(t.ContainsKey),
                "every rich presence stream is a ZpmC locale table")) return false;
        string Line(int line, params (uint Stream, string Field, long Value)[] values)
        {
            if (!t[RichPresence].TryGetValue(line, out var text)) return null;
            foreach (var (stream, field, value) in values)
                text = t[stream].TryGetValue(value, out var v) ? text.Replace(field, v) : text;
            return text.Contains('$') ? null : text;
        }
        var ok = true;
        foreach (var (expected, actual) in new[]
                 {
                     ("In Menus", Line(0)),
                     // A quest arrives as (short)sno: 87700 is 22164, and 273408 is 11264.
                     ("Torment I - Act I - The Fallen Star", Line(1, (Difficulty, "$0x70005", 4), (Acts, "$0x70001", 0), (Quests, "$0x70002", 22164))),
                     ("Torment XVI - Act V - Angel of Death", Line(1, (Difficulty, "$0x70005", 19), (Acts, "$0x70001", 400), (Quests, "$0x70002", 11264))),
                     // 117779 is negative as a short (the field carries it as 4294954003); the stream id is the signed value.
                     ("Normal - Act I - Sword of the Stranger", Line(1, (Difficulty, "$0x70005", 0), (Acts, "$0x70001", 0), (Quests, "$0x70002", -13293))),
                     ("Master - In Town", Line(101, (Difficulty, "$0x70005", 3))),
                     ("Expert - Adventure Mode", Line(100, (Difficulty, "$0x70005", 2))),
                     ("Torment VI - Nephalem Rift", Line(102, (Difficulty, "$0x70005", 9))),
                     ("Greater Rift Level 70", Line(104, (RiftLevels, "$0x70006", 70))),
                 })
            ok &= Scenarios.Expect(actual == expected, $"rich presence draws \"{expected}\" (got \"{actual}\")");
        var missing = Enumerable.Range(0, 20).Where(d => !t[Difficulty].ContainsKey(d)).ToList();
        ok &= Scenarios.Expect(missing.Count == 0, $"every difficulty from Normal to Torment XVI has a name (missing: {string.Join(", ", missing.DefaultIfEmpty(-1))})");
        ok &= Scenarios.Expect(t[Quests].Count >= 39, $"the quest stream names the 39 campaign quests ({t[Quests].Count})");
        return ok;
    }

    // A ZpmC container: magic, u32 0, u64 uncompressed size, zlib stream of a <Locale><e id="N">text</e> table.
    static Dictionary<long, string> Strings(byte[] file)
    {
        try
        {
            if (file.Length < 16 || Encoding.ASCII.GetString(file, 0, 4) != "ZpmC") return new();
            using var z = new ZLibStream(new MemoryStream(file, 16, file.Length - 16), CompressionMode.Decompress);
            return XDocument.Load(z).Root!.Elements("e").ToDictionary(e => (long)e.Attribute("id")!, e => e.Value);
        }
        catch (Exception) { return new(); }
    }

    static bool Fetches(int port, string name, string protoUrl, byte[] hash, uint usage, uint region) =>
        Fetches(port, name, protoUrl, hash, usage, region, out _);

    static bool Fetches(int port, string name, string protoUrl, byte[] hash, uint usage, uint region, out byte[] file)
    {
        file = null;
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
        if (matches) file = body;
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
