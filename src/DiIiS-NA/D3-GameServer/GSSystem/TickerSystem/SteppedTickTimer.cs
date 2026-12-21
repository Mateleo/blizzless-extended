using System;
using DiIiS_NA.GameServer.GSSystem.GameSystem;

namespace DiIiS_NA.GameServer.GSSystem.TickerSystem
{
	public class SteppedTickTimer : TickTimer
	{
		public int TicksPerStep { get; private set; }

		public Action<int> StepAction { get; private set; }

		public int LastStepTick { get; private set; }

		public SteppedTickTimer(Game game, int ticksPerStep, int timeoutTick, Action<int> stepCallback, Action<int> completionCallback = null)
			: base(game, timeoutTick, completionCallback)
		{
			if (ticksPerStep < game.TickRate)
				throw new ArgumentOutOfRangeException("ticksPerStep", string.Format("ticksPerStep value ({0}) can not be less then timer's belonging game's TickRate ({1}).", ticksPerStep, game.TickRate));

			TicksPerStep = ticksPerStep;
			StepAction = stepCallback;
			LastStepTick = game.TickCounter;
		}

		public override void Update(int tickCounter)
		{
			if (TimeoutTick == -1)
				return;

			if (!TimedOut)
			{
				if ((tickCounter - LastStepTick) >= TicksPerStep)
				{
					LastStepTick = tickCounter;
					StepAction(tickCounter);
				}
			}
			else
			{
				if (CompletionAction != null)
					CompletionAction(tickCounter);

				Stop();
			}
		}

		public static SteppedTickTimer WaitTicksStepped(Game game, int ticksPerStep, int ticks, Action<int> stepCallback, Action<int> completionCallback)
		{
			return new SteppedRelativeTickTimer(game, ticksPerStep, ticks, stepCallback, completionCallback);
		}

		public static SteppedTickTimer WaitSecondsStepped(Game game, float secondsPerStep, float seconds, Action<int> stepCallback, Action<int> completionCallback)
		{
			return new SteppedSecondsTickTimer(game, secondsPerStep, seconds, stepCallback, completionCallback);
		}

		public static SteppedTickTimer WaitMiliSecondsStepped(Game game, float miliSecondsPerStep, float miliSeconds, Action<int> stepCallback, Action<int> completionCallback)
		{
			return new SteppedMiliSecondsTickTimer(game, miliSecondsPerStep, miliSeconds, stepCallback, completionCallback);
		}
	}

	public class SteppedRelativeTickTimer : SteppedTickTimer
	{
		public SteppedRelativeTickTimer(Game game, int ticksPerStep, int ticks, Action<int> stepCallback, Action<int> completionCallback)
			: base(game, ticksPerStep, game.TickCounter + ticks, stepCallback, completionCallback)
		{ }
	}

	public class SteppedSecondsTickTimer : SteppedRelativeTickTimer
	{
		public SteppedSecondsTickTimer(Game game, float secondsPerStep, float seconds, Action<int> stepCallback, Action<int> completionCallback)
			: base(game, (int)(1000f / game.UpdateFrequency * game.TickRate * secondsPerStep), (int)(1000f / game.UpdateFrequency * game.TickRate * seconds), stepCallback, completionCallback)
		{ }
	}

	public class SteppedMiliSecondsTickTimer : SteppedRelativeTickTimer
	{
		public SteppedMiliSecondsTickTimer(Game game, float miliSecondsPerStep, float miliSeconds, Action<int> stepCallback, Action<int> completionCallback)
			: base(game, (int)((1000f / game.UpdateFrequency * game.TickRate) / 1000f * miliSecondsPerStep), (int)((1000f / game.UpdateFrequency * game.TickRate) / 1000f * miliSeconds), stepCallback, completionCallback)
		{ }
	}
}
