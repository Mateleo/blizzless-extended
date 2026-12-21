using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using System;

namespace DiIiS_NA.GameServer.GSSystem.TickerSystem
{
	public class TickTimer : IUpdateable
	{
		public int TimeoutTick { get; set; }

		public Game Game { get; private set; }

		public Action<int> CompletionAction { get; private set; }

		public TickTimer(Game game, int timeoutTick, Action<int> completionCallback = null)
		{

			Game = game;
			TimeoutTick = timeoutTick;
			CompletionAction = completionCallback;
		}

		public bool TimedOut
		{
			get { return Game == null || !Game.Working || Game.TickCounter >= TimeoutTick; }
		}

		public bool Running
		{
			get { return !TimedOut; }
		}

		public virtual void Update(int tickCounter)
		{
			if (TimeoutTick == -1)
				return;

			if (!TimedOut)
				return;

			if (CompletionAction != null)
				CompletionAction(tickCounter);

			Stop();
		}

		public void Stop()
		{
			TimeoutTick = -1;
		}

		public static TickTimer WaitTicks(Game game, int ticks, Action<int> completionCallback = null)
		{
			return new RelativeTickTimer(game, ticks, completionCallback);
		}

		public static TickTimer WaitSeconds(Game game, float seconds, Action<int> completionCallback = null)
		{
			return new SecondsTickTimer(game, seconds, completionCallback);
		}

		public static TickTimer WaitMiliSeconds(Game game, float miliSeconds, Action<int> completionCallback = null)
		{
			return new MiliSecondsTickTimer(game, miliSeconds, completionCallback);
		}
	}

	public class RelativeTickTimer : TickTimer
	{
		public RelativeTickTimer(Game game, int ticks, Action<int> completionCallback = null)
			: base(game, game.TickCounter + ticks, completionCallback)
		{ }
	}

	public class SecondsTickTimer : RelativeTickTimer
	{
		public SecondsTickTimer(Game game, float seconds, Action<int> completionCallback = null)
			: base(game, (int)(1000f / game.UpdateFrequency * game.TickRate * seconds), completionCallback)
		{ }
	}

	public class MiliSecondsTickTimer : RelativeTickTimer
	{
		public MiliSecondsTickTimer(Game game, float miliSeconds, Action<int> completionCallback = null)
			: base(game, (int)((1000f / game.UpdateFrequency * game.TickRate) / 1000f * miliSeconds), completionCallback)
		{ }
	}
}
