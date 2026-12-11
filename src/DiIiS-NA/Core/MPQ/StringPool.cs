using System.Collections.Concurrent;

namespace DiIiS_NA.Core.MPQ
{
	/// <summary>
	/// Deduplicates repeated immutable strings read from game data (asset names, marker names, look links, etc.).
	/// Cleared once startup loading finishes so the table itself does not stay live on the heap.
	/// </summary>
	internal static class StringPool
	{
		private static ConcurrentDictionary<string, string> _pool = new();

		public static string Intern(string value)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;
			var pool = _pool;
			if (pool == null)
				return value;
			return pool.GetOrAdd(value, static s => s);
		}

		public static void Clear()
		{
			_pool = null;
		}
	}
}
