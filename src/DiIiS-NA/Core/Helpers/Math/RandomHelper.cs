using System;
using System.Linq;
using System.Collections.Generic;

namespace DiIiS_NA.Core.Helpers.Math;

public static class RandomHelper
{
	// Shared by game loops, world generation and network threads: System.Random is not thread-safe, Random.Shared is.
	private static Random Random => _seeded ?? Random.Shared;

	[ThreadStatic] private static Random _seeded;

	/// <summary>
	/// Until disposed, this thread's RandomHelper and FastRandom.Instance draw from generators seeded with
	/// <paramref name="seed"/>: the same code run in a seeded scope gives the same rolls (a Challenge Rift's floor
	/// and the hero's gear). Scopes nest; other threads are not affected.
	/// </summary>
	public static IDisposable Seeded(int seed) => new SeedScope(seed);

	private sealed class SeedScope : IDisposable
	{
		private readonly Random _outer = _seeded;
		private readonly FastRandom _outerFast;
		private bool _done;

		public SeedScope(int seed)
		{
			_outerFast = FastRandom.SetScoped(new FastRandom(seed));
			_seeded = new Random(seed);
		}

		public void Dispose()
		{
			if (_done) return;
			_done = true;
			_seeded = _outer;
			FastRandom.SetScoped(_outerFast);
		}
	}

	public static int Next()
	{
		return Random.Next();
	}

	public static int Next(int maxValue)
	{
		return Random.Next(maxValue);
	}

	public static int Next(int minValue, int maxValue)
	{
		return Random.Next(minValue, maxValue);
	}

	public static float NextFloat()
	{
        return (float)Random.NextDouble();
    }

	public static float NextFloat(float min, float max)
	{
        return min + (float)Random.NextDouble() * (max - min);
    }

	public static float NextFloat(float max)
	{
        return (float)Random.NextDouble() * max;
    }

	public static void NextBytes(byte[] buffer)
	{
		Random.NextBytes(buffer);
	}

	public static double NextDouble()
	{
		return Random.NextDouble();
	}

	public static T RandomItem<T>(IEnumerable<T> source)
	{
		var collection = source as IReadOnlyCollection<T> ?? source?.ToArray();
		if (collection == null || collection.Count == 0)
		{
			throw new ArgumentException("Cannot be null or empty", nameof(source));
		}

		var randomIndex = Next(collection.Count);
		return collection.ElementAt(randomIndex);
	}
	
	public static bool TryGetRandomItem<T>(IEnumerable<T> source, out T randomItem)
	{
		var collection = source as IReadOnlyCollection<T> ?? source?.ToArray();
		if (collection == null)
		{
			throw new ArgumentException("Cannot be null", nameof(source));
		}

		if (collection.Count == 0)
		{
			randomItem = default;
			return false;
		}
		
		var randomIndex = Next(collection.Count);
		randomItem = collection.ElementAt(randomIndex);

		return true;
	}

	/// <summary>
	/// Picks a random item from a list
	/// </summary>
	/// <typeparam name="T"></typeparam>
	/// <param name="source"></param>
	/// <param name="probability">A function that assigns each item a probability. If the probabilities dont sum up to 1, they are normalized</param>
	/// <returns></returns>
	public static T RandomItem<T>(IEnumerable<T> source, Func<T, float> probability)
	{
		var collection = source as IReadOnlyCollection<T> ?? source.ToArray();
		int cumulative = (int)collection.Select(probability).Sum();

		int randomRoll = Next(cumulative);
		float cumulativePercentages = 0;

		foreach (T element in collection)
		{
			cumulativePercentages += probability(element);
			if (cumulativePercentages > randomRoll)
				return element;
		}

		return collection.First();
	}
}

public class ItemRandomHelper
{
	uint _a;
	uint _b;
	public ItemRandomHelper(int seed)
	{
		_a = (uint)seed;
		_b = 666;
	}

	public void ReinitSeed()
	{
		_b = 666;
	}

	public uint Next()
	{
		ulong temp = 1791398085UL * _a + _b;
		_a = (uint)temp;
		_b = (uint)(temp >> 32);

		return _a;
	}

	public float Next(float min, float max)
	{
		return min + (Next() % (uint)(max - min + 1));
	}
}