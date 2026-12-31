using System;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	internal sealed class GameUpdateSchedule
	{
		// A longer pause stops the game's clock: cooldowns, buffs and rift time go on where they were. The clients follow the
		// clock they are sent. The heaviest updates of a crowded game (0.9 s) stay well below it and are made up for in full.
		private const int LongestCatchUpMilliseconds = 2000;

		private readonly long _intervalMilliseconds;
		private readonly int _ticksPerUpdate;
		private long _nextUpdateMilliseconds;

		internal GameUpdateSchedule(long intervalMilliseconds, int ticksPerUpdate)
		{
			_intervalMilliseconds = intervalMilliseconds;
			_ticksPerUpdate = ticksPerUpdate;
		}

		internal int Advance(long elapsedMilliseconds)
		{
			long updates = 1 + Math.Max(0, elapsedMilliseconds - _nextUpdateMilliseconds) / _intervalMilliseconds;
			_nextUpdateMilliseconds += updates * _intervalMilliseconds;
			return (int)(Math.Min(updates, LongestCatchUpMilliseconds / _intervalMilliseconds) * _ticksPerUpdate);
		}

		internal int Delay(long elapsedMilliseconds)
		{
			return (int)Math.Max(0, _nextUpdateMilliseconds - elapsedMilliseconds);
		}
	}
}
