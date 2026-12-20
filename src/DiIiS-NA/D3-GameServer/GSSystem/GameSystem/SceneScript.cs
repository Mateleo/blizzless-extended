using System;
using System.Collections.Generic;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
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

		// The 2.8.0 client (FUN_1407eb7f0) warps a remote actor straight to dest whenever its remaining distance
		// is >= 15 units and client collision triggers. Keep every scripted leg comfortably below that threshold.
		public const float MaxClientStep = 12f;

		// A step returns how many ticks to wait before the next one, or null to be asked again on the next update.
		private readonly LinkedList<Func<int?>> _steps = new();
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

		/// <summary>Walks an actor in sub-legs of at most <see cref="MaxClientStep"/> units at <paramref name="speed"/> units/tick.</summary>
		public SceneScript Walk(Actor actor, Vector3D to, float speed, int animationTag = -1) =>
			Walk(() => actor, () => to, () => speed, animationTag);

		/// <summary>Walks an actor (resolved at step time) in sub-legs of at most <see cref="MaxClientStep"/> units.</summary>
		public SceneScript Walk(Func<Actor> actor, Func<Vector3D> to, Func<float> speed, int animationTag = -1) =>
			AddWalk(actor, to, dist =>
			{
				var s = speed();
				return s > 0f ? Math.Max(1, (int)Math.Ceiling(dist / s)) : 0;
			}, animationTag);

		/// <summary>Walks an actor to <paramref name="to"/> over <paramref name="totalTicks"/>, split into sub-legs of at most <see cref="MaxClientStep"/> units.</summary>
		public SceneScript WalkTimed(Actor actor, Vector3D to, int totalTicks, int animationTag = -1) =>
			AddWalk(() => actor, () => to, _ => Math.Max(1, totalTicks), animationTag);

		private SceneScript AddWalk(Func<Actor> getActor, Func<Vector3D> getDest, Func<float, int> getTicks, int animationTag)
		{
			return Add(() =>
			{
				var actor = getActor();
				var dest = getDest();
				if (actor?.World == null || dest == null) return 0;
				var start = actor.Position;
				var dist = MovementHelpers.GetDistance(start, dest);
				if (dist < 0.1f) return 0;
				var totalTicks = getTicks(dist);
				if (totalTicks <= 0) return 0;

				var segments = Math.Max(1, (int)Math.Ceiling(dist / MaxClientStep));
				var remaining = totalTicks;
				var firstTicks = 0;
				LinkedListNode<Func<int?>> after = _steps.First;
				for (var i = 1; i <= segments; i++)
				{
					var t = (float)i / segments;
					var segEnd = i == segments
						? dest
						: new Vector3D(start.X + (dest.X - start.X) * t, start.Y + (dest.Y - start.Y) * t, start.Z + (dest.Z - start.Z) * t);
					var segTicks = i == segments ? Math.Max(1, remaining) : Math.Max(1, (int)Math.Round((float)remaining / (segments - i + 1)));
					remaining -= segTicks;
					if (i == 1)
					{
						var segSpeed = MovementHelpers.GetDistance(actor.Position, segEnd) / segTicks;
						firstTicks = actor.MoveScripted(segEnd, segSpeed, animationTag);
					}
					else
					{
						var capturedEnd = segEnd;
						var capturedTicks = segTicks;
						after = _steps.AddAfter(after, () =>
						{
							if (actor.World == null) return 0;
							var segDist = MovementHelpers.GetDistance(actor.Position, capturedEnd);
							if (segDist < 0.1f) return 0;
							return actor.MoveScripted(capturedEnd, segDist / capturedTicks, animationTag);
						});
					}
				}
				return firstTicks;
			});
		}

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
			_steps.AddLast(step);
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

					var wait = _steps.First.Value();
					if (Finished) return; // the step itself may end the scene
					if (wait == null)
					{
						_resumeAt = tick + 1;
						return;
					}
					_steps.RemoveFirst();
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
