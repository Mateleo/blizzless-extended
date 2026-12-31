using DiIiS_NA.Core.Logging;
using Microsoft.Win32;
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DiIiS_NA.Core.MPQ
{
	public sealed class CascStorage : IDisposable
	{
		private static readonly Logger Logger = LogManager.CreateLogger("CascStorage");

		private const string Library = "CascLib";
		private const uint LocaleAll = 0xFFFFFFFF;
		private const int TocGroups = 70;

		// CASC_FIND_DATA is a native struct whose first field is char szFileName[MAX_PATH]. MAX_PATH is 260
		// on Windows but 1024 in CascLib's Linux port (src/CascPort.h), so both the struct size and the
		// offset of FileSize differ per OS. Mirror the C layout field by field and let the marshaller
		// compute both; tests/CascStructOffsets checks the numbers against offsetof() in C.
		private const int WindowsMaxPath = 260;
		private const int UnixMaxPath = 1024;

		[StructLayout(LayoutKind.Sequential)]
		private struct CascFindDataWindows
		{
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = WindowsMaxPath)] public byte[] szFileName;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] CKey;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] EKey;
			public ulong TagBitMask;
			public ulong FileSize;
			public IntPtr szPlainName;
			public uint dwFileDataId;
			public uint dwLocaleFlags;
			public uint dwContentFlags;
			public uint dwSpanCount;
			public uint bFileAvailable;
			public int NameType;
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct CascFindDataUnix
		{
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = UnixMaxPath)] public byte[] szFileName;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] CKey;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] EKey;
			public ulong TagBitMask;
			public ulong FileSize;
			public IntPtr szPlainName;
			public uint dwFileDataId;
			public uint dwLocaleFlags;
			public uint dwContentFlags;
			public uint dwSpanCount;
			public uint bFileAvailable;
			public int NameType;
		}

		internal static readonly int FindDataSize = FindDataLayout(OperatingSystem.IsWindows()).Size;
		internal static readonly int FindDataFileSizeOffset = FindDataLayout(OperatingSystem.IsWindows()).FileSizeOffset;
		internal static readonly int FindDataMaxPath = OperatingSystem.IsWindows() ? WindowsMaxPath : UnixMaxPath;

		// The native CASC_FIND_DATA size, the offset of FileSize and the length of
		// szFileName for the given OS. Exposed so tests/CascStructOffsets can check them against
		// CascLib's own headers.
		public static (int Size, int FileSizeOffset, int MaxPath) FindDataLayout(bool windows)
		{
			var type = windows ? typeof(CascFindDataWindows) : typeof(CascFindDataUnix);
			return (Marshal.SizeOf(type), (int)Marshal.OffsetOf(type, nameof(CascFindDataWindows.FileSize)),
				windows ? WindowsMaxPath : UnixMaxPath);
		}

		[DllImport(Library, CharSet = CharSet.Ansi)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascOpenStorage(string szParams, uint dwLocaleMask, out IntPtr phStorage);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascCloseStorage(IntPtr hStorage);

		[DllImport(Library, CharSet = CharSet.Ansi)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascOpenFile(IntPtr hStorage, string szFileName, uint dwLocaleFlags, uint dwOpenFlags, out IntPtr phFile);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascGetFileSize64(IntPtr hFile, out ulong pFileSize);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascReadFile(IntPtr hFile, byte[] lpBuffer, uint dwToRead, out uint pdwRead);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascCloseFile(IntPtr hFile);

		[DllImport(Library, CharSet = CharSet.Ansi)]
		private static extern IntPtr CascFindFirstFile(IntPtr hStorage, string szMask, byte[] pFindData, string szListFile);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascFindNextFile(IntPtr hFind, byte[] pFindData);

		[DllImport(Library)]
		[return: MarshalAs(UnmanagedType.I1)]
		private static extern bool CascFindClose(IntPtr hFind);

		[DllImport(Library)]
		private static extern uint GetCascError();

		private readonly object _lock = new();
		private IntPtr _storage;
		private volatile CascIndex _index;
		private string _indexPath;
		private Dictionary<string, long> _files;

		private static readonly HashSet<uint> IndexedExtensions = new()
		{
			ExtKey(".aco"), ExtKey(".act"), ExtKey(".acr"), ExtKey(".adv"), ExtKey(".ams"),
			ExtKey(".ani"), ExtKey(".an2"), ExtKey(".ans"), ExtKey(".bos"), ExtKey(".cnv"),
			ExtKey(".efg"), ExtKey(".enc"), ExtKey(".gam"), ExtKey(".lvl"), ExtKey(".lor"),
			ExtKey(".mrk"), ExtKey(".mon"), ExtKey(".mus"), ExtKey(".obs"), ExtKey(".phm"),
			ExtKey(".pow"), ExtKey(".qst"), ExtKey(".qsr"), ExtKey(".rcp"), ExtKey(".rop"),
			ExtKey(".scn"), ExtKey(".skl"), ExtKey(".tut"), ExtKey(".wth"), ExtKey(".wrl"),
		};

		// The table of contents is Base\CoreTOC.dat. String lists lie in a folder for each language, not in Base.
		private static readonly uint TocExtension = ExtKey(".dat"), StringListExtension = ExtKey(".stl");

		private static uint ExtKey(string ext) =>
			(uint)ext[0] | ((uint)ext[1] << 8) | ((uint)ext[2] << 16) | ((uint)ext[3] << 24);

		public string GameDirectory { get; }
		public int FileCount { get; private set; }
		public bool UsesIndex => _index != null;

		private CascStorage(string gameDirectory) => GameDirectory = gameDirectory;

		// The index lives beside the server's certificate, in a folder of its own data. The game's folder is never written to.
		public static CascStorage Open(string gameDirectory) => Open(gameDirectory, LoginServer.Base.LocalCertificate.Folder);

		public static CascStorage Open(string gameDirectory, string indexFolder)
		{
			var storage = new CascStorage(gameDirectory);
			byte[] stamp = null;
			string problem = null;
			try
			{
				if (indexFolder != null)
				{
					storage._indexPath = Path.Combine(indexFolder, $"game-files-{CascIndex.HashOf(Path.GetFullPath(gameDirectory)):x16}.idx");
					stamp = CascIndex.StampOf(gameDirectory, string.Join(' ', IndexedExtensions));
					storage._index = CascIndex.Load(gameDirectory, storage._indexPath, stamp);
				}
			}
			catch (Exception e) when (IsIndexFailure(e))
			{
				stamp = null;
				problem = $"CascLib reads the game data, without an index: {e.Message}";
			}
			if (storage._index is { } index)
			{
				storage.FileCount = index.GameFiles;
				return storage;
			}

			var found = new Dictionary<string, (long Size, ulong Key)>(100_000, StringComparer.OrdinalIgnoreCase);
			storage.FileCount = storage.FindFiles(@"Base\*", found);
			if (stamp != null)
				problem = storage.SwitchToIndex(found, stamp);
			if (storage._index == null)
				storage._files = found.Where(f => IsAsset(f.Key)).ToDictionary(f => f.Key, f => f.Value.Size, StringComparer.OrdinalIgnoreCase);
			if (problem != null)
				Logger.Warn("{0}", problem);
			return storage;
		}

		private static bool IsIndexFailure(Exception e) =>
			e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or OverflowException;

		private static bool IsAsset(string name) =>
			name.StartsWith(@"Base\", StringComparison.OrdinalIgnoreCase) && IndexedExtensions.Contains(ExtensionOf(name));

		// Closes CascLib once the index can take over. Returns what went wrong, if anything did.
		private string SwitchToIndex(Dictionary<string, (long Size, ulong Key)> found, byte[] stamp)
		{
			CascIndex index;
			try
			{
				FindFiles("*.stl", found);
				index = CascIndex.Build(GameDirectory, found, FileCount);
			}
			catch (Exception e) when (IsIndexFailure(e))
			{
				return $"CascLib reads the game data, without an index: {e.Message}";
			}
			string problem = null;
			try
			{
				index.Save(_indexPath, stamp);
			}
			catch (Exception e) when (IsIndexFailure(e))
			{
				problem = $"The index of the game data could not be saved, so the next start takes longer: {e.Message}";
			}
			_index = index;
			Dispose();
			return problem;
		}

		// CascLib, opened when it is first needed.
		private IntPtr Storage
		{
			get
			{
				lock (_lock)
				{
					if (_storage == IntPtr.Zero && !CascOpenStorage(ResolveStoragePath(GameDirectory), LocaleAll, out _storage))
						throw new IOException($"CascLib could not open the game data in {GameDirectory} (error {GetCascError()}).");
					return _storage;
				}
			}
		}

		// False when CascLib has to read the file: it is not in the index, or the archives no longer match the index.
		private bool ReadIndexed(string name, bool pooled, out byte[] buffer, out int length)
		{
			buffer = null;
			length = 0;
			if (_index is not { } index || !index.TryGetSize(name, out var size)) return false;

			length = (int)size;
			buffer = pooled ? ArrayPool<byte>.Shared.Rent(length) : new byte[length];
			try
			{
				index.Read(name, buffer.AsSpan(0, length));
				return true;
			}
			catch (Exception e) when (IsIndexFailure(e))
			{
				if (pooled) ArrayPool<byte>.Shared.Return(buffer);
				lock (_lock)
				{
					if (_index == null) return false;
					_index = null;
				}
				Logger.Warn("CascLib reads the game data from now on, the index does not fit it: {0}", e.Message);
				try { File.Delete(_indexPath); }
				catch (Exception notDeleted) when (IsIndexFailure(notDeleted)) { }
				return false;
			}
		}

		private static string ResolveStoragePath(string gameDirectory)
		{
			var localStore = Path.Combine(gameDirectory, "Data", "data", "data.000");
			if (File.Exists(localStore))
				return gameDirectory;

			var versions = Path.Combine(gameDirectory, "versions");
			return File.Exists(versions) ? versions : gameDirectory;
		}

		public static string FindGameDirectory(string configured)
		{
			if (!string.IsNullOrWhiteSpace(configured))
				return Directory.Exists(configured) ? configured : null;
			if (!OperatingSystem.IsWindows())
				return null;

			foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
			foreach (var path in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" })
			{
				using var uninstall = root.OpenSubKey(path);
				if (uninstall == null) continue;
				foreach (var name in uninstall.GetSubKeyNames())
				{
					using var app = uninstall.OpenSubKey(name);
					if (app?.GetValue("DisplayName") as string == "Diablo III" &&
					    app.GetValue("InstallLocation") is string dir && Directory.Exists(dir))
						return dir;
				}
			}
			return null;
		}

		public bool TryGetFileSize(string name, out long size)
		{
			var files = _files;
			if (files != null)
				return files.TryGetValue(name, out size);
			if (_index is { } index && (IsAsset(name) || ExtensionOf(name) == StringListExtension))
				return index.TryGetSize(name, out size);

			if (!CascOpenFile(Storage, name, 0, 0, out var file))
			{
				size = 0;
				return false;
			}
			try
			{
				CascGetFileSize64(file, out var sz);
				size = (long)sz;
				return true;
			}
			finally
			{
				CascCloseFile(file);
			}
		}

		public void ReleaseFileIndex() => _files = null;

		public IAssetFile GetFile(string name) =>
			TryGetFileSize(name, out var size) ? new CascAssetFile(this, name, size) : null;

		// Reads a file from CASC into a newly allocated byte array.
		// CascLib's file open/read/close is thread-safe for distinct files (atomic refcount, per-storage
		// stream-open lock, per-data-file read lock, thread-local error, private BLTE decompression buffer).
		public byte[] ReadAllBytes(string name)
		{
			if (ReadIndexed(name, false, out var indexed, out _)) return indexed;
			if (!CascOpenFile(Storage, name, 0, 0, out var file))
				throw new FileNotFoundException($"CascLib could not open {name} (error {GetCascError()}).");
			try
			{
				CascGetFileSize64(file, out var size);
				var buffer = new byte[size];
				if (!CascReadFile(file, buffer, (uint)size, out var read) || read != size)
					throw new IOException($"CascLib could not read {name} (error {GetCascError()}).");
				return buffer;
			}
			finally
			{
				CascCloseFile(file);
			}
		}

		public byte[] ReadAllBytesPooled(string name, out int length)
		{
			if (ReadIndexed(name, true, out var indexed, out length)) return indexed;
			if (!CascOpenFile(Storage, name, 0, 0, out var file))
				throw new FileNotFoundException($"CascLib could not open {name} (error {GetCascError()}).");
			try
			{
				CascGetFileSize64(file, out var size);
				length = (int)size;
				var buffer = ArrayPool<byte>.Shared.Rent(length);
				try
				{
					if (!CascReadFile(file, buffer, (uint)size, out var read) || read != size)
						throw new IOException($"CascLib could not read {name} (error {GetCascError()}).");
					return buffer;
				}
				catch
				{
					ArrayPool<byte>.Shared.Return(buffer);
					throw;
				}
			}
			finally
			{
				CascCloseFile(file);
			}
		}

		public Stream OpenStream(string name)
		{
			var buffer = ReadAllBytesPooled(name, out var length);
			return new PooledMemoryStream(buffer, length);
		}

		public List<(int Group, int SnoId, string Name)> ReadCoreToc()
		{
			const int headerSize = TocGroups * 3 * 4 + 4;
			var toc = ReadAllBytesPooled(@"Base\CoreTOC.dat", out _);
			try
			{
				int total = 0;
				for (int g = 0; g < TocGroups; g++)
					total += BitConverter.ToInt32(toc, g * 4);
				var entries = new List<(int, int, string)>(total);
				for (int g = 0; g < TocGroups; g++)
				{
					int count = BitConverter.ToInt32(toc, g * 4);
					int first = headerSize + BitConverter.ToInt32(toc, (TocGroups + g) * 4);
					int names = first + count * 12;
					for (int i = 0; i < count; i++)
					{
						int entry = first + i * 12;
						int nameStart = names + BitConverter.ToInt32(toc, entry + 8);
						int nameEnd = Array.IndexOf(toc, (byte)0, nameStart);
						entries.Add((BitConverter.ToInt32(toc, entry), BitConverter.ToInt32(toc, entry + 4),
							StringPool.Intern(Encoding.ASCII.GetString(toc, nameStart, nameEnd - nameStart))));
					}
				}
				return entries;
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(toc);
			}
		}

		private static uint ExtensionOf(string name) => name.Length < 4 ? 0 : ExtKey(name[^4..].ToLowerInvariant());

		// Adds the files that match and that the server can read, with their size and the start of their encoding key, and
		// returns how many files match in all.
		internal int FindFiles(string mask, Dictionary<string, (long Size, ulong Key)> found)
		{
			var count = 0;
			var findData = new byte[FindDataSize];
			var find = CascFindFirstFile(Storage, mask, findData, null);
			if (find == IntPtr.Zero)
			{
				Logger.Error("CascLib found no files matching {0} (error {1}).", mask, GetCascError());
				return 0;
			}
			try
			{
				do
				{
					count++;
					int length = Array.IndexOf(findData, (byte)0, 0, FindDataMaxPath);
					if (length < 0) length = FindDataMaxPath;
					if (length < 4) continue;
					var ext = BitConverter.ToUInt32(findData, length - 4) | 0x20202000;
					if (!IndexedExtensions.Contains(ext) && ext != StringListExtension && ext != TocExtension)
						continue;
					found[Encoding.ASCII.GetString(findData, 0, length)] =
						(BitConverter.ToInt64(findData, FindDataFileSizeOffset), BinaryPrimitives.ReadUInt64BigEndian(findData.AsSpan(FindDataMaxPath + 16)));
				} while (CascFindNextFile(find, findData));
			}
			finally
			{
				CascFindClose(find);
			}
			return count;
		}

		public void Dispose()
		{
			lock (_lock)
			{
				if (_storage != IntPtr.Zero) CascCloseStorage(_storage);
				_storage = IntPtr.Zero;
			}
		}

		private sealed class PooledMemoryStream : MemoryStream
		{
			private byte[] _buffer;

			public PooledMemoryStream(byte[] buffer, int length)
				: base(buffer, 0, length, writable: false, publiclyVisible: true)
			{
				_buffer = buffer;
			}

			protected override void Dispose(bool disposing)
			{
				base.Dispose(disposing);
				var buf = Interlocked.Exchange(ref _buffer, null);
				if (buf != null)
					ArrayPool<byte>.Shared.Return(buf);
			}
		}
	}

	internal sealed class CascAssetFile : IAssetFile
	{
		private readonly CascStorage _storage;

		public CascAssetFile(CascStorage storage, string name, long size)
		{
			_storage = storage;
			Name = name;
			Size = size;
		}

		public string Name { get; }
		public long Size { get; }
		public Stream Open() => _storage.OpenStream(Name);
	}
}
