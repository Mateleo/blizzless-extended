using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DiIiS_NA.Core.MPQ;

// CascIndex against a small game folder made here: one archive, one .idx file, packed files of every kind the game has.
internal static class IndexChecks
{
    private const string Version = "extensions";

    public static void Run(Action<string, bool, string> check)
    {
        var game = Directory.CreateTempSubdirectory("casc-index-").FullName;
        try
        {
            var data = Directory.CreateDirectory(Path.Combine(game, "Data", "data")).FullName;
            var idx = Path.Combine(data, "0000000001.idx");
            File.WriteAllText(Path.Combine(game, ".build.info"), "build 1");
            var plain = Encoding.ASCII.GetBytes("stored as it is");
            var zipped = Enumerable.Range(0, 5000).Select(i => (byte)(i / 50)).ToArray();
            var files = new Dictionary<string, (byte[] Content, byte[] Packed)>
            {
                [@"Base\Actor\Plain.acr"] = (plain, Blte(('N', plain, plain.Length))),
                [@"Base\Actor\Zipped.acr"] = (zipped, Blte(('Z', Zip(zipped), zipped.Length))),
                [@"Base\Actor\Frames.acr"] = (zipped.Concat(plain).ToArray(), Blte(('Z', Zip(zipped), zipped.Length), ('N', plain, plain.Length))),
                [@"Base\Actor\Encrypted.acr"] = (plain, Blte(('E', plain, plain.Length))),
            };
            var names = WriteArchive(data, idx, files);
            names[@"xxXX\StringList\Other language.stl"] = (10, 99);

            var path = Path.Combine(game, "server", "index.idx");
            byte[] Stamp() => CascIndex.StampOf(game, Version);
            CascIndex Load() => CascIndex.Load(game, path, Stamp());
            check("no index yet", Load() == null, "");
            CascIndex.Build(game, names, 1234).Save(path, Stamp());
            var index = Load();
            check("the saved index loads", index?.GameFiles == 1234, "");
            foreach (var name in new[] { "Plain", "Zipped", "Frames" })
                check($"{name} is read from the archive", Reads(index, $@"base\actor\{name.ToUpperInvariant()}.acr", files[$@"Base\Actor\{name}.acr"].Content), "");
            check("a file that is not installed is not found", !index.TryGetSize(@"xxXX\StringList\Other language.stl", out _) && !index.TryGetSize("nothing", out _), "");
            check("an unknown kind of frame is refused", Refuses(index, @"Base\Actor\Encrypted.acr", plain.Length), "");

            var saved = File.ReadAllBytes(path);
            foreach (var (what, at) in new[] { ("another version", 6), ("another checksum", 45), ("a damaged row", saved.Length - 3) })
            {
                var bad = saved.ToArray();
                bad[at] ^= 1;
                File.WriteAllBytes(path, bad);
                check($"an index with {what} is not used", Load() == null, "");
            }
            foreach (var length in new[] { 0, 50, saved.Length - 32, saved.Length - 1 })
            {
                File.WriteAllBytes(path, saved[..length]);
                check($"an index cut to {length} bytes is not used", Load() == null, "");
            }
            File.WriteAllBytes(path, saved);
            check("the index is used again once it is whole", Load() != null, "");

            check("an index of other file kinds is not used", CascIndex.Load(game, path, CascIndex.StampOf(game, Version + " more")) == null, "");
            File.WriteAllText(Path.Combine(game, ".build.info"), "build 2");
            check("an index of another build is not used", Load() == null, "");
            File.WriteAllText(Path.Combine(game, ".build.info"), "build 1");
            var written = File.GetLastWriteTimeUtc(idx);
            File.SetLastWriteTimeUtc(idx, written.AddSeconds(1));
            check("an index of patched archives is not used", Load() == null, "");
            File.SetLastWriteTimeUtc(idx, written);
            File.Copy(idx, Path.Combine(data, "0000000002.idx"));
            check("an index from before a new .idx file is not used", Load() == null, "");
            File.Delete(Path.Combine(data, "0000000002.idx"));

            // The same .idx files over other archive contents: only reading can tell.
            var archive = Path.Combine(data, "data.000");
            var original = File.ReadAllBytes(archive);
            var moved = new byte[7].Concat(original).ToArray();
            File.WriteAllBytes(archive, moved);
            check("a file that moved is refused", Refuses(Load(), @"Base\Actor\Plain.acr", plain.Length), "");
            File.WriteAllBytes(archive, original[..40]);
            check("an archive that was cut is refused", Refuses(Load(), @"Base\Actor\Frames.acr", zipped.Length + plain.Length), "");
            File.Delete(archive);
            check("a missing archive is refused", Refuses(Load(), @"Base\Actor\Plain.acr", plain.Length), "");

            names[@"Base\Actor\Not downloaded.acr"] = (10, 98);
            check("an unfinished download is not indexed", Throws(() => CascIndex.Build(game, names, 1)), "");
        }
        finally { Directory.Delete(game, true); }
    }

    private static bool Reads(CascIndex index, string name, byte[] expected)
    {
        if (!index.TryGetSize(name, out var size) || size != expected.Length) return false;
        var buffer = new byte[size];
        index.Read(name, buffer);
        return buffer.AsSpan().SequenceEqual(expected);
    }

    private static bool Refuses(CascIndex index, string name, int size) => Throws(() => index.Read(name, new byte[size]));

    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (IOException) { return true; }
    }

    private static byte[] Zip(byte[] content)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal)) zlib.Write(content);
        return packed.ToArray();
    }

    // One frame goes without a frame list, as in the game.
    private static byte[] Blte(params (char Type, byte[] Data, int Size)[] frames)
    {
        var header = frames.Length == 1 ? 0 : 12 + frames.Length * 24;
        var file = new byte[Math.Max(8, header)];
        "BLTE"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(4), header);
        if (header != 0)
        {
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(8), 0x0F << 24 | frames.Length);
            for (var i = 0; i < frames.Length; i++)
            {
                BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(12 + i * 24), frames[i].Data.Length + 1);
                BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16 + i * 24), frames[i].Size);
            }
        }
        return file.Concat(frames.SelectMany(f => f.Data.Prepend((byte)f.Type))).ToArray();
    }

    private static Dictionary<string, (long Size, ulong Key)> WriteArchive(string data, string idx, Dictionary<string, (byte[] Content, byte[] Packed)> files)
    {
        var names = new Dictionary<string, (long, ulong)>();
        using var archive = new MemoryStream();
        using var rows = new MemoryStream();
        foreach (var (name, (content, packed)) in files)
        {
            var key = MD5.HashData(packed);
            var row = new byte[18];
            key.AsSpan(0, 9).CopyTo(row);
            BinaryPrimitives.WriteUInt32BigEndian(row.AsSpan(10), (uint)archive.Position);
            BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(14), 30 + packed.Length);
            rows.Write(row);
            archive.Write(key.Reverse().ToArray());
            archive.Write(new byte[14]);
            archive.Write(packed);
            names[name] = (content.Length, BinaryPrimitives.ReadUInt64BigEndian(key));
        }
        File.WriteAllBytes(Path.Combine(data, "data.000"), archive.ToArray());
        var header = new byte[0x28];
        header[8] = 7;
        new byte[] { 4, 5, 9, 30 }.CopyTo(header, 12);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x20), (int)rows.Length);
        File.WriteAllBytes(idx, header.Concat(rows.ToArray()).ToArray());
        return names;
    }
}
