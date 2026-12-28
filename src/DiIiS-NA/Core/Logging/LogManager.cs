using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace DiIiS_NA.Core.Logging
{
	public static class LogManager
	{
		public static bool Enabled { get; set; }

		internal static readonly List<LogTarget> Targets = new();

		internal readonly static ConcurrentDictionary<string, Logger> Loggers = new();

		public static Logger CreateLogger(string name = null, [CallerFilePath] string filePath = "")
		{
			if (name == null)
			{
				var frame = new StackFrame(1, false);
				name = frame.GetMethod()?.DeclaringType?.Name ?? "Unknown";
			}

			return Loggers.GetOrAdd(name, static (key, path) => new Logger(key, path), filePath);
		}

        public static Logger CreateLogger<T>([CallerFilePath] string filePath = "")
        {
            return CreateLogger(typeof(T).Name, filePath);
        }

		public static void AttachLogTarget(LogTarget target)
		{
			Targets.Add(target);
		}

		public static bool IsEnabled(Logger.Level level) =>
			Targets.Count == 0 || Targets.Exists(target => level >= target.MinimumLevel && level <= target.MaximumLevel);
	}
}
