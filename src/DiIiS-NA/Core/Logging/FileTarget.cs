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
		private int _fileIndex; 
		private ConcurrentQueue<Action> TaskQueue;
		private Thread LoggerThread;

		/// <param name="fileName">Filename of the logfile.</param>
		/// <param name="minLevel">Minimum level of messages to emit</param>
		/// <param name="maxLevel">Maximum level of messages to emit</param>
		/// <param name="includeTimeStamps">Include timestamps in log?</param>
		/// <param name="reset">Reset log file on application startup?</param>
		public FileTarget(string fileName, Logger.Level minLevel, Logger.Level maxLevel, bool includeTimeStamps, string timeStampFormat, bool reset = false)
		{
			MinimumLevel = minLevel;
			MaximumLevel = maxLevel;
			IncludeTimeStamps = includeTimeStamps;
			TimeStampFormat = timeStampFormat;
			_fileName = fileName;
			_fileTimestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm");
			_filePath = $"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}/{_fileName}";
			_fileIndex = 0;

			if (!Directory.Exists(LogConfig.Instance.LoggingRoot)) // create logging directory if it does not exist yet.
				Directory.CreateDirectory(LogConfig.Instance.LoggingRoot);

			if (!Directory.Exists($"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}")) // create logging directory if it does not exist yet.
				Directory.CreateDirectory($"{LogConfig.Instance.LoggingRoot}/{_fileTimestamp}");

			PruneOldSessions(LogConfig.Instance.LoggingRoot, _fileTimestamp);

			_fileStream = new FileStream(_filePath, reset ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read); // init the file stream.
			_logStream = new StreamWriter(_fileStream); // init the stream writer; CheckQueue flushes after each batch.
			TaskQueue = new ConcurrentQueue<Action>();
			LoggerThread = new Thread(CheckQueue) { Name = "Logger", IsBackground = true };
			LoggerThread.Start();
		}

		private static int _pruned;
		private static readonly Regex SessionFolder = new(@"^\d{4}-\d{2}-\d{2}_\d{2}-\d{2}$", RegexOptions.Compiled);

		/// <summary>
		/// Each run logs into a new folder, and a packet dump grows ~330 MB per hour of play: keep only the newest
		/// [Logging] KeepSessions folders. Runs once per process; only touches folders named like a session.
		/// </summary>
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
			catch (Exception) { } // a log folder in use elsewhere or read-only must not stop the server
		}

		public void CheckQueue()
		{
			while (true)
			{
				// write everything queued, then flush once; one entry per sleep fell behind during busy updates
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

		/// <summary>
		/// Replace the colors from AnsiColor so they do not appear in the log file.
		/// </summary>
		/// <param name="message"></param>
		/// <returns></returns>
		private string NoColors(string message) => Regex.Replace(message, @"\$\[\[?([\w\W\d\s_\-\/]+)\]\]?\$", "$1");

		/// <param name="level">Log level.</param>
		/// <param name="logger">Source of the log message.</param>
		/// <param name="message">Log message.</param>
		public override void LogMessage(Logger.Level level, string logger, string message)
		{
			var now = DateTime.Now; // when it was logged, not when the logger thread gets to it
			TaskQueue.Enqueue(() =>
			{
				message = NoColors(message);
				var timeStamp = IncludeTimeStamps ? "[" + now.ToString("dd.MM.yyyy HH:mm:ss.fff") + "] " : "";
				if (!_disposed) // make sure we're not disposed.
				{
					/*
					if (this._fileStream.Length >= 20971520) //20 MB limit
					{
						//System.IO.File.Move(this._filePath, string.Format("{0}.{1}", this._filePath, this._fileIndex));
						//this._fileIndex++;
						this._fileStream = new FileStream(_filePath, FileMode.Create, FileAccess.Write, FileShare.Read); // init the file stream.
						this._logStream = new StreamWriter(this._fileStream) { AutoFlush = true }; // init the stream writer.
					}
					//*/
					_logStream.WriteLine(level > Logger.Level.ChatMessage
						? $"{timeStamp}[{level.ToString(),5}] [{logger}]: {message}"
						: $"{timeStamp}{message}");
				}
			});
		}

		/// <param name="level">Log level.</param>
		/// <param name="logger">Source of the log message.</param>
		/// <param name="message">Log message.</param>
		/// <param name="exception">Exception to be included with log message.</param>
		public override void LogException(Logger.Level level, string logger, string message, Exception exception)
		{
			var now = DateTime.Now;
			TaskQueue.Enqueue(() =>
			{
				message = NoColors(message);
				var timeStamp = IncludeTimeStamps ? "[" + now.ToString("dd.MM.yyyy HH:mm:ss.fff") + "] " : "";
				if (!_disposed) // make sure we're not disposed.
				{
					_logStream.WriteLine(
						$"{timeStamp}[{level.ToString(),5}] [{logger}]: {message} - [Exception] {exception}");
				}
			});
		}

		#region de-ctor

		// IDisposable pattern: http://msdn.microsoft.com/en-us/library/fs2xkftw%28VS.80%29.aspx

		private bool _disposed = false;
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this); // Take object out the finalization queue to prevent finalization code for it from executing (~FileTarget).
		}

		private void Dispose(bool disposing)
		{
			if (_disposed) return; // if already disposed, just return

			if (disposing) // only dispose managed resources if we're called from directly or in-directly from user code.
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

		~FileTarget() { Dispose(false); } // finalizer called by the runtime. we should only dispose unmanaged objects and should NOT reference managed ones.

		#endregion
	}
}
