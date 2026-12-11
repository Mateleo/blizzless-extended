using DiIiS_NA.Core.Logging;
using Microsoft.Win32;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DiIiS_NA.Core.MPQ
{
	/// <summary>
	/// Read-only access to an installed Diablo III's CASC storage through CascLib, so the server uses exactly
	/// the game data the player's client has instead of a bundled copy from another patch.
	/// </summary>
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

		/// <summary>
		/// The native <c>CASC_FIND_DATA</c> size, the offset of <c>FileSize</c> and the length of
		/// <c>szFileName</c> for the given OS. Exposed so tests/CascStructOffsets can check them against
		/// CascLib's own headers.
		/// </summary>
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

		private readonly IntPtr _storage;
		private Dictionary<string, long> _files;
		private int _fileCount;

		// Only the 30 SNO groups Data.LoadCatalogs loads need to be indexed in _files; the other ~142k files
		// in Base\* (textures, models, sounds, shaders) are never opened by the server.
		private static readonly HashSet<uint> IndexedExtensions = new()
		{
			ExtKey(".aco"), ExtKey(".act"), ExtKey(".acr"), ExtKey(".adv"), ExtKey(".ams"),
			ExtKey(".ani"), ExtKey(".an2"), ExtKey(".ans"), ExtKey(".bos"), ExtKey(".cnv"),
			ExtKey(".efg"), ExtKey(".enc"), ExtKey(".gam"), ExtKey(".lvl"), ExtKey(".lor"),
			ExtKey(".mrk"), ExtKey(".mon"), ExtKey(".mus"), ExtKey(".obs"), ExtKey(".phm"),
			ExtKey(".pow"), ExtKey(".qst"), ExtKey(".qsr"), ExtKey(".rcp"), ExtKey(".rop"),
			ExtKey(".scn"), ExtKey(".skl"), ExtKey(".tut"), ExtKey(".wth"), ExtKey(".wrl"),
		};

		private static uint ExtKey(string ext) =>
			(uint)ext[0] | ((uint)ext[1] << 8) | ((uint)ext[2] << 16) | ((uint)ext[3] << 24);

		public string GameDirectory { get; }
		public int FileCount => _fileCount;

		private CascStorage(string gameDirectory, IntPtr storage)
		{
			GameDirectory = gameDirectory;
			_storage = storage;
			_files = new Dictionary<string, long>(100_000, StringComparer.OrdinalIgnoreCase);
			IndexFiles(@"Base\*");
		}

		public static CascStorage Open(string gameDirectory)
		{
			var storagePath = ResolveStoragePath(gameDirectory);
			if (!CascOpenStorage(storagePath, LocaleAll, out var storage))
				throw new IOException($"CascLib could not open the game data in {gameDirectory} (error {GetCascError()}).");
			return new CascStorage(gameDirectory, storage);
		}

		/// <summary>
		/// CascLib picks its layout by the name of the build file. ".build.info" means the "local" layout
		/// Battle.net's installer writes (Data/indices/*.idx plus data.### segments), and that is what
		/// `d3off local-store` produces from the CDN archives. Prefer it when it is there; the "versions"
		/// file selects the CDN layout (Data/cdn/xx/yy/hash plus per-archive .index files) that a plain
		/// `d3off fetch` leaves behind. Passing the file explicitly also stops CascLib from searching
		/// upwards and finding the .build.info next to it.
		/// </summary>
		private static string ResolveStoragePath(string gameDirectory)
		{
			var localStore = Path.Combine(gameDirectory, "Data", "data", "data.000");
			if (File.Exists(localStore))
				return gameDirectory;

			var versions = Path.Combine(gameDirectory, "versions");
			return File.Exists(versions) ? versions : gameDirectory;
		}

		/// <summary>
		/// The configured Diablo III folder, or the installed one from the Windows uninstall entries.
		/// </summary>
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

			if (!CascOpenFile(_storage, name, 0, 0, out var file))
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

		/// <summary>
		/// Drops the startup filename->size index once Data.LoadCatalogs has finished wiring up assets,
		/// freeing the dictionary and its path strings. Later TryGetFileSize/GetFile calls fall back to CascLib.
		/// </summary>
		public void ReleaseFileIndex() => _files = null;

		public IAssetFile GetFile(string name) =>
			TryGetFileSize(name, out var size) ? new CascAssetFile(this, name, size) : null;

		/// <summary>
		/// Reads a file from CASC into a newly allocated byte array.
		/// CascLib's file open/read/close is thread-safe for distinct files (atomic refcount, per-storage
		/// stream-open lock, per-data-file read lock, thread-local error, private BLTE decompression buffer).
		/// </summary>
		public byte[] ReadAllBytes(string name)
		{
			if (!CascOpenFile(_storage, name, 0, 0, out var file))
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

		/// <summary>
		/// Reads a file into a pooled buffer from ArrayPool&lt;byte&gt;.Shared. Caller must return the buffer.
		/// </summary>
		public byte[] ReadAllBytesPooled(string name, out int length)
		{
			if (!CascOpenFile(_storage, name, 0, 0, out var file))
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

		/// <summary>
		/// Every asset listed in Base\CoreTOC.dat, as (SNO group, SNO id, name).
		/// </summary>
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
					int names = first + count * 12; // each group's names follow its entries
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

		private void IndexFiles(string mask)
		{
			var findData = new byte[FindDataSize];
			var find = CascFindFirstFile(_storage, mask, findData, null);
			if (find == IntPtr.Zero)
			{
				Logger.Error("CascLib found no files matching {0} (error {1}).", mask, GetCascError());
				return;
			}
			try
			{
				do
				{
					_fileCount++;
					int length = Array.IndexOf(findData, (byte)0, 0, FindDataMaxPath);
					if (length < 0) length = FindDataMaxPath;
					if (length >= 4)
					{
						// Lowercase ASCII 4-byte extension key before allocating a string.
						uint ext =
							(uint)(findData[length - 4] | (findData[length - 4] >= 'A' && findData[length - 4] <= 'Z' ? 0x20 : 0)) |
							((uint)(findData[length - 3] | (findData[length - 3] >= 'A' && findData[length - 3] <= 'Z' ? 0x20 : 0)) << 8) |
							((uint)(findData[length - 2] | (findData[length - 2] >= 'A' && findData[length - 2] <= 'Z' ? 0x20 : 0)) << 16) |
							((uint)(findData[length - 1] | (findData[length - 1] >= 'A' && findData[length - 1] <= 'Z' ? 0x20 : 0)) << 24);
						if (!IndexedExtensions.Contains(ext))
							continue;
					}
					else
					{
						continue;
					}
					var name = Encoding.ASCII.GetString(findData, 0, length);
					_files[name] = BitConverter.ToInt64(findData, FindDataFileSizeOffset);
				} while (CascFindNextFile(find, findData));
			}
			finally
			{
				CascFindClose(find);
			}
		}

		public void Dispose() => CascCloseStorage(_storage);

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
