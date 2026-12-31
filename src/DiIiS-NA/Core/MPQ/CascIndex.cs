using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace DiIiS_NA.Core.MPQ
{
	// Where the files the server reads lie in the installed archives. While CascLib is open it holds the names of all 715,550
	// files of the game, about 300 MB, and it takes over a second to open. So it opens the game once, and later starts read the
	// archives through this index. Whatever looks wrong here throws or gives null, and CascStorage goes back to CascLib.
	public sealed class CascIndex
	{
		// Name and Key are hashes: of the file's name, and the first 8 bytes of its encoding key, which the archive repeats in
		// front of the file. Place is the archive number and 30 bits of offset.
		private readonly record struct Entry(ulong Name, ulong Key, long Place, int Size, int Encoded);

		private const ulong Magic = 0x0001_5844_4933_4400; // "\0D3IDX" and the version of this format
		private const int HeaderSize = 8 + 32 + 32 + 4;
		private const int EnvelopeSize = 30;

		private readonly string _data;
		private readonly Entry[] _entries;
		private readonly SafeFileHandle[] _archives = new SafeFileHandle[1024];

		// How many files the whole game has, for the log.
		public int GameFiles { get; }

		private CascIndex(string game, Entry[] entries, int gameFiles)
		{
			_data = Path.Combine(game, "Data", "data");
			_entries = entries;
			GameFiles = gameFiles;
		}

		public static CascIndex Build(string game, IReadOnlyDictionary<string, (long Size, ulong Key)> files, int gameFiles)
		{
			var places = InstalledPlaces(Path.Combine(game, "Data", "data"));
			var entries = new List<Entry>(files.Count);
			foreach (var (name, (size, key)) in files)
			{
				if (places.TryGetValue(key, out var at))
					entries.Add(new Entry(HashOf(name), key, at.Place, checked((int)size), at.Encoded));
				// Languages that are not installed have names too. Anything else means a download that has not finished.
				else if (name.StartsWith(@"Base\", StringComparison.OrdinalIgnoreCase))
					throw new IOException($"{name} is not installed");
			}
			entries.Sort(static (a, b) => a.Name.CompareTo(b.Name));
			for (var i = 1; i < entries.Count; i++)
				if (entries[i].Name == entries[i - 1].Name) throw new IOException("two file names have the same hash");
			return new CascIndex(game, entries.ToArray(), gameFiles);
		}

		public void Save(string path, byte[] stamp)
		{
			var payload = MemoryMarshal.AsBytes(_entries.AsSpan());
			var file = new byte[HeaderSize + payload.Length];
			BinaryPrimitives.WriteUInt64LittleEndian(file, Magic);
			stamp.CopyTo(file, 8);
			BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(72), GameFiles);
			payload.CopyTo(file.AsSpan(HeaderSize));
			SHA256.HashData(file.AsSpan(72), file.AsSpan(40, 32));

			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			var temporary = $"{path}.{Environment.ProcessId}";
			try
			{
				File.WriteAllBytes(temporary, file);
				File.Move(temporary, path, true);
			}
			finally
			{
				File.Delete(temporary);
			}
		}

		// Null when there is no index, or it is damaged, of another version, or of another state of the game.
		public static CascIndex Load(string game, string path, byte[] stamp)
		{
			if (!File.Exists(path)) return null;
			var file = File.ReadAllBytes(path);
			if (file.Length < HeaderSize || (file.Length - HeaderSize) % Marshal.SizeOf<Entry>() != 0 ||
			    BinaryPrimitives.ReadUInt64LittleEndian(file) != Magic || !file.AsSpan(8, 32).SequenceEqual(stamp) ||
			    !file.AsSpan(40, 32).SequenceEqual(SHA256.HashData(file.AsSpan(72))))
				return null;
			return new CascIndex(game, MemoryMarshal.Cast<byte, Entry>(file.AsSpan(HeaderSize)).ToArray(), BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(72)));
		}

		// Installing, patching and repairing the game rewrite .build.info or the archives' own .idx files.
		public static byte[] StampOf(string game, string contents)
		{
			var text = new StringBuilder(contents).Append(File.ReadAllText(Path.Combine(game, ".build.info")));
			foreach (var file in new DirectoryInfo(Path.Combine(game, "Data", "data")).GetFiles("*.idx").OrderBy(f => f.Name, StringComparer.Ordinal))
				text.Append('\n').Append(file.Name).Append(' ').Append(file.Length).Append(' ').Append(file.LastWriteTimeUtc.Ticks);
			return SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
		}

		public bool TryGetSize(string name, out long size)
		{
			var found = Find(name);
			size = found < 0 ? 0 : _entries[found].Size;
			return found >= 0;
		}

		// Fills into, which must have the file's size, with the unpacked file.
		public void Read(string name, Span<byte> into)
		{
			var entry = _entries[Find(name)];
			var raw = ArrayPool<byte>.Shared.Rent(entry.Encoded);
			try
			{
				var packed = raw.AsSpan(0, entry.Encoded);
				if (RandomAccess.Read(Archive((int)(entry.Place >> 30)), packed, entry.Place & 0x3FFFFFFF) != packed.Length)
					throw new IOException($"the archive ends inside {name}");
				// The archive stores the key back to front.
				if (BinaryPrimitives.ReadUInt64LittleEndian(packed[8..]) != entry.Key)
					throw new IOException($"{name} is no longer where it was");
				Unpack(raw, entry.Encoded, into);
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(raw);
			}
		}

		// BLTE: a header that lists the frames (or none: one frame up to the end), then the frames, each with a type byte.
		private static void Unpack(byte[] raw, int length, Span<byte> into)
		{
			var blte = raw.AsSpan(EnvelopeSize, length - EnvelopeSize);
			if (!blte.StartsWith("BLTE"u8)) throw new IOException("a packed file has no BLTE header");
			var header = BinaryPrimitives.ReadInt32BigEndian(blte[4..]);
			if (header == 0)
			{
				UnpackFrame(raw, EnvelopeSize + 8, length - EnvelopeSize - 8, into);
				return;
			}
			var frames = blte[9] << 16 | blte[10] << 8 | blte[11];
			var at = EnvelopeSize + header;
			for (var i = 0; i < frames; i++)
			{
				var packed = BinaryPrimitives.ReadInt32BigEndian(blte[(12 + i * 24)..]);
				var unpacked = BinaryPrimitives.ReadInt32BigEndian(blte[(16 + i * 24)..]);
				if (at + packed > length) throw new IOException("a packed file ends inside a frame");
				UnpackFrame(raw, at, packed, into[..unpacked]);
				at += packed;
				into = into[unpacked..];
			}
			if (into.Length != 0) throw new IOException("a packed file is shorter than its size");
		}

		private static void UnpackFrame(byte[] raw, int at, int length, Span<byte> into)
		{
			switch (raw[at])
			{
				case (byte)'N' when length - 1 == into.Length:
					raw.AsSpan(at + 1, length - 1).CopyTo(into);
					return;
				case (byte)'Z':
					using (var zlib = new ZLibStream(new MemoryStream(raw, at + 1, length - 1, false), CompressionMode.Decompress))
						zlib.ReadExactly(into);
					return;
				default:
					throw new IOException($"unknown frame type {raw[at]}");
			}
		}

		private SafeFileHandle Archive(int number)
		{
			if (Volatile.Read(ref _archives[number]) is { } open) return open;
			var file = File.OpenHandle(Path.Combine(_data, $"data.{number:000}"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (Interlocked.CompareExchange(ref _archives[number], file, null) is not { } other) return file;
			file.Dispose();
			return other;
		}

		private int Find(string name)
		{
			var hash = HashOf(name);
			int low = 0, high = _entries.Length - 1;
			while (low <= high)
			{
				var middle = (low + high) / 2;
				if (_entries[middle].Name == hash) return middle;
				if (_entries[middle].Name < hash) low = middle + 1;
				else high = middle - 1;
			}
			return -1;
		}

		// FNV-1a, blind to case like CascLib's own lookup.
		public static ulong HashOf(string name)
		{
			var hash = 14695981039346656037;
			foreach (var c in name) hash = (hash ^ char.ToUpperInvariant(c)) * 1099511628211;
			return hash;
		}

		// The newest .idx file of each of the 16 buckets lists 18-byte rows: 9 bytes of key, 5 of place, 4 of packed size.
		private static Dictionary<ulong, (long Place, int Encoded)> InstalledPlaces(string data)
		{
			var places = new Dictionary<ulong, (long, int)>(300_000);
			foreach (var bucket in Directory.GetFiles(data, "??????????.idx").GroupBy(f => Path.GetFileName(f)[..2].ToLowerInvariant()))
			{
				var index = File.ReadAllBytes(bucket.Max(StringComparer.OrdinalIgnoreCase));
				if (BitConverter.ToUInt16(index, 8) != 7 || !index.AsSpan(12, 4).SequenceEqual(new byte[] { 4, 5, 9, 30 }))
					throw new IOException("unknown archive index format");
				var rows = index.AsSpan(0x28, BitConverter.ToInt32(index, 0x20));
				for (; rows.Length >= 18; rows = rows[18..])
					places.TryAdd(BinaryPrimitives.ReadUInt64BigEndian(rows),
						((long)rows[9] << 32 | BinaryPrimitives.ReadUInt32BigEndian(rows[10..]), BinaryPrimitives.ReadInt32LittleEndian(rows[14..])));
			}
			return places;
		}
	}
}
