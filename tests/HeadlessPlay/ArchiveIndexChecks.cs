using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DiIiS_NA.Core.MPQ;

namespace HeadlessPlay;

// The index of the archives gives what CascLib gives, for every file, and steps aside when it does not fit.
internal static class ArchiveIndexChecks
{
    public static bool Run(Options o)
    {
        var folder = Directory.CreateTempSubdirectory("archive-index-");
        try
        {
            using var native = CascStorage.Open(o.GameDataPath, null);
            var names = new Dictionary<string, (long Size, ulong Key)>(StringComparer.OrdinalIgnoreCase);
            native.FindFiles("*", names);
            native.ReleaseFileIndex();
            var ok = Scenarios.Expect(!native.UsesIndex, "CascLib alone reads the game when there is no folder for an index");

            var first = CascStorage.Open(o.GameDataPath, folder.FullName);
            var file = folder.GetFiles().SingleOrDefault()?.FullName ?? "";
            ok &= Scenarios.Expect(first.UsesIndex && file != "", "the first start saves the index and uses it");
            var saved = File.ReadAllBytes(file);
            var second = CascStorage.Open(o.GameDataPath, folder.FullName);
            ok &= Scenarios.Expect(second.UsesIndex && second.FileCount == native.FileCount, $"the next start uses it too, and counts {second.FileCount} files like CascLib ({native.FileCount})");

            var covered = names.Keys.Where(n => n.StartsWith(@"Base\", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".stl", StringComparison.OrdinalIgnoreCase)).ToList();
            int same = 0, notInstalled = 0;
            var different = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(covered, name =>
            {
                byte[] expected = null;
                try { expected = native.ReadAllBytes(name); } catch (IOException) { }
                var known = second.TryGetFileSize(name, out var size);
                if (expected == null && !known) Interlocked.Increment(ref notInstalled);
                else if (expected != null && known && size == expected.Length && expected.AsSpan().SequenceEqual(second.ReadAllBytes(name))) Interlocked.Increment(ref same);
                else different.Add(name);
            });
            ok &= Scenarios.Expect(same > 90_000 && different.IsEmpty && second.UsesIndex,
                $"{same} files are byte for byte what CascLib reads, {notInstalled} that are not installed are not found (different: {string.Join(", ", different.Take(5))})");
            ok &= Scenarios.Expect(!second.TryGetFileSize(@"Base\Actor\No such file.acr", out _) && !second.TryGetFileSize(@"xxXX\StringList\None.stl", out _) && second.UsesIndex,
                "a file the game does not have is not found, without CascLib");

            var sample = covered.First(n => n.EndsWith(".gam", StringComparison.OrdinalIgnoreCase));
            var text = native.ReadAllBytes(sample);
            bool Reads(CascStorage storage) => storage.ReadAllBytes(sample).AsSpan().SequenceEqual(text);

            var damaged = saved.ToArray();
            damaged[^1] ^= 1;
            File.WriteAllBytes(file, damaged);
            var repaired = CascStorage.Open(o.GameDataPath, folder.FullName);
            ok &= Scenarios.Expect(Reads(repaired) && File.ReadAllBytes(file).AsSpan().SequenceEqual(saved), "a damaged index is written again");

            // Every row points 4 bytes further, under a checksum that is right: only reading the archive can tell.
            var stale = saved.ToArray();
            var rows = MemoryMarshal.Cast<byte, long>(stale.AsSpan(76));
            for (var i = 2; i < rows.Length; i += 4) rows[i] += 4;
            SHA256.HashData(stale.AsSpan(72), stale.AsSpan(40, 32));
            File.WriteAllBytes(file, stale);
            var wrong = CascStorage.Open(o.GameDataPath, folder.FullName);
            ok &= Scenarios.Expect(wrong.UsesIndex, "an index with wrong places looks right at first");
            var reads = 0;
            Parallel.For(0, 32, _ => { if (Reads(wrong)) Interlocked.Increment(ref reads); });
            ok &= Scenarios.Expect(reads == 32 && !wrong.UsesIndex && !File.Exists(file), $"then CascLib takes over ({reads} of 32 readers at once got the file) and the index is deleted");

            var unwritable = CascStorage.Open(o.GameDataPath, Path.Combine(typeof(ArchiveIndexChecks).Assembly.Location, "no-folder"));
            ok &= Scenarios.Expect(unwritable.UsesIndex && Reads(unwritable), "an index that cannot be saved still serves this start");
            foreach (var storage in new[] { first, second, repaired, wrong, unwritable }) storage.Dispose();
            return ok;
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
