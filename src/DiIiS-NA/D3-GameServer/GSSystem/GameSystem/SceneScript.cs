using System;
using System.Collections.Generic;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;

namespace DiIiS_NA.GameServer.GSSystem.GameSystem
{
	public class SceneScript
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public const float MaxClientStep = Locomotor.MaxLeg;

		private readonly LinkedList<Func<int?>> _steps = new();
		private readonly Func<bool> _goesOn;
		private readonly Action _closing;
		private int _tick;
		private int _resumeAt;

		public World World { get; }

		public bool IsCinematic { get; init; }

		public bool Finished { get; private set; }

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

		public SceneScript ThenWait(Func<int> action) => Add(() => action());

		public SceneScript Walk(Actor actor, Vector3D to, float speed, int animationTag = -1) =>
			Walk(() => actor, () => to, () => speed, animationTag);

		public SceneScript Walk(Func<Actor> actor, Func<Vector3D> to, Func<float> speed, int animationTag = -1) =>
			AddWalk(actor, to, (_, _) => speed(), animationTag);

		public SceneScript WalkTimed(Actor actor, Vector3D to, int totalTicks, int animationTag = -1) =>
			AddWalk(() => actor, () => to, (walker, length) => length / Math.Max(1, totalTicks), animationTag);

		// The next step waits until the walk ends: it arrives, or finds no way and stands.
		private SceneScript AddWalk(Func<Actor> getActor, Func<Vector3D> getDest, Func<Actor, float, float> getSpeed, int animationTag)
		{
			Actor actor = null;
			var session = 0;
			return Add(() =>
			{
				if (session != 0)
					return actor.World == null || actor.Locomotor.Session != session || !actor.Locomotor.Moving ? 0 : null;
				actor = getActor();
				var dest = getDest();
				if (actor?.World == null || dest == null) return 0;
				var plan = actor.World.Nav.Plan(actor.Position, dest, actor.ActorData.Cylinder.Ax2, actor.World.Game.TickCounter);
				var length = plan?.Length(actor.Position) ?? MovementHelpers.GetDistance(actor.Position, dest);
				if (length < 0.1f) return 0;
				var speed = getSpeed(actor, length);
				if (speed <= 0f) return 0;
				session = actor.Locomotor.Go(dest, speed, animation: animationTag, scripted: true);
				return actor.Locomotor.Moving ? null : 0;
			});
		}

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
					if (Finished) return;
					if (wait == null)
					{
						_resumeAt = tick + 1;
						return;
					}
					_steps.RemoveFirst();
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
