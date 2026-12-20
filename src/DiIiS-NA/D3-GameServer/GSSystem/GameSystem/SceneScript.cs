using System;
using System.Collections.Generic;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.MapSystem;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	/// <summary>
	/// A story scene as a list of steps played on the game's own clock, under the game's update lock. It ends exactly once,
	/// by running out of steps, by <see cref="Finish"/> (a hero skipped it) or because its condition no longer holds (the
	/// party left, the quest moved on); whichever comes first drops the steps left and runs the closing action. A paused
	/// game pauses the scene, and a closed game never plays the rest.
	/// </summary>
	public class SceneScript
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		// A step returns how many ticks to wait before the next one, or null to be asked again on the next update.
		private readonly Queue<Func<int?>> _steps = new();
		private readonly Func<bool> _goesOn;
		private readonly Action _closing;
		private int _tick;
		private int _resumeAt;

		public World World { get; }

		/// <summary>The heroes watch this one through the scripted camera, and can skip it.</summary>
		public bool IsCinematic { get; init; }

		public bool Finished { get; private set; }

		/// <param name="goesOn">Checked before every step; the scene ends as soon as it is false.</param>
		/// <param name="closing">Runs once when the scene ends, however it ends.</param>
		public SceneScript(World world, Func<bool> goesOn, Action closing = null)
		{
			World = world;
			_goesOn = goesOn;
			_closing = closing;
		}

		public SceneScript Wait(float seconds) => Add(() => (int)(seconds * 60f));

		public SceneScript Then(Action action) => Add(() =>
		{
			action();
			return 0;
		});

		/// <summary>Runs an action that returns how many ticks it takes, such as a walk, and waits for it.</summary>
		public SceneScript ThenWait(Func<int> action) => Add(() => action());

		/// <summary>Waits until the condition holds, at most <paramref name="maxSeconds"/> when given.</summary>
		public SceneScript WaitUntil(Func<bool> condition, float? maxSeconds = null)
		{
			int? giveUpAt = null;
			return Add(() =>
			{
				if (maxSeconds is { } seconds) giveUpAt ??= _tick + (int)(seconds * 60f);
				return condition() || _tick >= giveUpAt ? 0 : null;
			});
		}

		private SceneScript Add(Func<int?> step)
		{
			_steps.Enqueue(step);
			return this;
		}

		internal void Start(int tick) => _resumeAt = _tick = tick;

		internal void Update(int tick)
		{
			// The clock runs on while the game is paused; the scene doesn't.
			_resumeAt += Math.Max(0, tick - _tick - 30);
			_tick = tick;
			try
			{
				while (!Finished)
				{
					if (!_goesOn())
					{
						Finish();
						return;
					}
					if (tick < _resumeAt) return;
					if (_steps.Count == 0)
					{
						Finish();
						return;
					}

					var wait = _steps.Peek()();
					if (Finished) return; // the step itself may end the scene
					if (wait == null)
					{
						_resumeAt = tick + 1;
						return;
					}
					_steps.Dequeue();
					// From the planned time rather than from now, so that late updates don't add up.
					_resumeAt += wait.Value;
				}
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "Story scene");
				Finish();
			}
		}

		public void Finish()
		{
			if (Finished) return;
			Finished = true;
			_steps.Clear();
			try
			{
				_closing?.Invoke();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "Story scene ending");
			}
		}
	}
}
