using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace DiIiS_NA.Core.Diagnostics
{
	public static class ServerTrace
	{
		private static readonly JsonSerializerOptions JsonOptions = new()
		{
			IncludeFields = true,
			Converters = { new JsonStringEnumConverter() }
		};

		private static readonly ConcurrentDictionary<string, object> ModelLocks = new(StringComparer.Ordinal);
		private static long _nextInstanceId;
		private static string _traceDir = NormalizeDir(Environment.GetEnvironmentVariable("DIIIS_TLA_TRACE"));

		public static bool Enabled => _traceDir != null;

		public static string ResolveInstance(string instance) =>
			!string.IsNullOrEmpty(instance) ? instance
			: Enabled ? Interlocked.Increment(ref _nextInstanceId).ToString(CultureInfo.InvariantCulture)
			: "";

		internal static void SetDirectory(string dir) => _traceDir = NormalizeDir(dir);

		public static void RecordInit(string model, string instance, object after)
		{
			var dir = _traceDir;
			if (dir == null) return;
			WriteLine(dir, model, new
			{
				model,
				instance,
				action = "Init",
				after
			});
		}

		public static void Record(string model, string instance, string action, object args, object before, object after)
		{
			var dir = _traceDir;
			if (dir == null) return;
			WriteLine(dir, model, new
			{
				model,
				instance,
				action,
				args,
				before,
				after
			});
		}

		private static string NormalizeDir(string dir) => string.IsNullOrWhiteSpace(dir) ? null : dir;

		private static void WriteLine(string dir, string model, object payload)
		{
			var gate = ModelLocks.GetOrAdd(model, _ => new object());
			var line = JsonSerializer.Serialize(payload, JsonOptions) + Environment.NewLine;
			lock (gate)
			{
				Directory.CreateDirectory(dir);
				File.AppendAllText(Path.Combine(dir, $"{model}.jsonl"), line);
			}
		}
	}
}
