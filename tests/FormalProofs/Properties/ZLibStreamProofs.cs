using System.IO.Compression;
using CsCheck;
using DiIiS_NA.REST.JSON;

namespace FormalProofs.Properties;

public static class ZLibStreamProofs
{
    public static void Run()
    {
        Gen.Byte.Array[0, 2048].Sample(data =>
        {
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
                zlib.Write(data, 0, data.Length);
            compressed.Position = 0;
            using var decompressed = new MemoryStream();
            using (var inflate = new ZLibStream(compressed, CompressionMode.Decompress))
                inflate.CopyTo(decompressed);
            if (!data.AsSpan().SequenceEqual(decompressed.ToArray()))
                throw new InvalidOperationException($"ZLibStream round-trip mismatch for len={data.Length}");
        }, iter: 200);

        var framed = Json.Deflate("Test", "hello-world");
        int expectedLen = BitConverter.ToInt32(framed, 0);
        using var body = new MemoryStream(framed, 4, framed.Length - 4);
        using var outMs = new MemoryStream();
        using (var inf = new ZLibStream(body, CompressionMode.Decompress))
            inf.CopyTo(outMs);
        var bytes = outMs.ToArray();
        if (bytes.Length != expectedLen || !System.Text.Encoding.UTF8.GetString(bytes).StartsWith("Test:", StringComparison.Ordinal))
            throw new InvalidOperationException("Json.Deflate RFC1950 header/payload mismatch");

        Console.WriteLine("PASS CsCheck ZLibStream RFC1950 (200 samples + Json.Deflate)");
    }
}
