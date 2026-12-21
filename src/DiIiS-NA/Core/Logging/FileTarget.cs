using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace DiIiS_NA.Core.Logging
{
	public class FileTarget : LogTarget, IDisposable
	{
		private readonly string _fileName;
		private readonly string _filePath;
		private readonly string _fileTimestamp;
		private FileStream _fileStream;
		private StreamWriter _logStream;
		private ConcurrentQueue<Action> TaskQueue;
		private Thread LoggerThread;

		public FileTarget(string fileName, Logger.Level minLevel, Logger.Level maxLevel, bool includeTimeStamps, string timeStampFormat, bool reset = false)
		{
			MinimumLevel = minLevel;
			MaximumLevel = maxLevel;
			IncludeTimeStamps = includeTimeStamps;
			TimeStampFormat = timeStampFormat;
			_fileName = fileName;
			_fileTimestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm");
			_filePath = $"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}/{_fileName}";

			if (!Directory.Exists(LogConfig.Instance.LoggingRoot))
				Directory.CreateDirectory(LogConfig.Instance.LoggingRoot);

			if (!Directory.Exists($"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}"))
				Directory.CreateDirectory($"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}");

			PruneOldSessions(LogConfig.Instance.LoggingRoot, _fileTimestamp);

			_fileStream = new FileStream(_filePath, reset ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read);
			_logStream = new StreamWriter(_fileStream);
			TaskQueue = new ConcurrentQueue<Action>();
			LoggerThread = new Thread(CheckQueue) { Name = "Logger", IsBackground = true };
			LoggerThread.Start();
		}

		private static int _pruned;
		private static readonly Regex SessionFolder = new(@"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}$", RegexOptions.Compiled);

		private static void PruneOldSessions(string root, string current)
		{
			var keep = LogConfig.Instance.KeepSessions;
			if (keep <= 0 || Interlocked.Exchange(ref _pruned, 1) == 1) return;
			try
			{
				var old = new DirectoryInfo(root).GetDirectories()
					.Where(d => SessionFolder.IsMatch(d.Name) && d.Name != current)
					.OrderByDescending(d => d.Name, StringComparer.Ordinal)
					.Skip(keep - 1);
				foreach (var dir in old)
					dir.Delete(true);
			}
			catch (Exception) { }
		}

		public void CheckQueue()
		{
			while (true)
			{
				var wrote = false;
				while (TaskQueue.TryDequeue(out var action))
				{
					action.Invoke();
					wrote = true;
				}
				if (wrote && !_disposed)
					_logStream.Flush();

				Thread.Sleep(10);
			}
		}

		private string NoColors(string message) => Regex.Replace(message, @"\$\[\[?([\w\W\d\s_\-\/]+)\]\]?\$", "$1");

		public override void LogMessage(Logger.Level level, string logger, string message)
		{
			var now = DateTime.Now;
			TaskQueue.Enqueue(() =>
			{
				message = NoColors(message);
				var timeStamp = IncludeTimeStamps ? "[" + now.ToString("dd.MM.yyyy HH:mm:ss.fff") + "] " : "";
				if (!_disposed)
				{
					_logStream.WriteLine(level > Logger.Level.ChatMessage
						? $"{timeStamp}[{level.ToString(),5}] [{logger}]: {message}"
						: $"{timeStamp}{message}");
				}
			});
		}

		public override void LogException(Logger.Level level, string logger, string message, Exception exception)
		{
			var now = DateTime.Now;
			TaskQueue.Enqueue(() =>
			{
				message = NoColors(message);
				var timeStamp = IncludeTimeStamps ? "[" + now.ToString("dd.MM.yyyy HH:mm:ss.fff") + "] " : "";
				if (!_disposed)
				{
					_logStream.WriteLine(
						$"{timeStamp}[{level.ToString(),5}] [{logger}]: {message} - [Exception] {exception}");
				}
			});
		}

		#region de-ctor

		private bool _disposed = false;
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		private void Dispose(bool disposing)
		{
			if (_disposed) return;

			if (disposing)
			{
				_logStream.Close();
				_logStream.Dispose();
				_fileStream.Close();
				_fileStream.Dispose();
			}

			_logStream = null;
			_fileStream = null;

			_disposed = true;
		}

		~FileTarget() { Dispose(false); }

		#endregion
	}
}
