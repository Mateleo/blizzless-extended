using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// Lines the story says on the way, which no step waits for and no trigger of the client data starts. Each one is
	// said once a game, to every hero in its world, when they have nothing else to listen to.
	public sealed partial class StoryLines
	{
		private const int AnyQuest = 0;
		private const int LookEvery = 30, GiveUpAfter = 20 * 60;

		private sealed class Line
		{
			public int Conversation, Quest;
			public int[] Steps;
			public WorldSno[] Worlds;
			public Func<Player, bool> When;
			public float Delay;
			// Who says it in the place of the actor the data names, when the fight has only their like.
			public ActorSno Speaker = ActorSno.__NONE;
			// The voice of someone the heroes never see.
			public bool OnlyAVoice;
			public ActorSno Prey = ActorSno.__NONE;
			public int Killed;

			public bool Over;
			public int? ReadyAt;
			public readonly HashSet<Player> Heard = new();

			public bool IsHeardIn(World world) => Worlds.Length == 0 || Worlds.Contains(world.SNO);

			public Line After(float seconds)
			{
				Delay = seconds;
				return this;
			}

			public Line By(ActorSno speaker)
			{
				Speaker = speaker;
				return this;
			}

			public Line Voice()
			{
				OnlyAVoice = true;
				return this;
			}

			public Line Killing(ActorSno prey, int count)
			{
				Prey = prey;
				var also = When;
				When = hero => Killed >= count && (also == null || also(hero));
				return this;
			}
		}

		private readonly Game _game;
		private readonly List<Line> _lines = new();
		private int _lookAt;

		public StoryLines(Game game)
		{
			_game = game;
			ActOne();
			ActTwo();
			ActThree();
		}

		private Line Say(int conversation, int quest, int[] steps, WorldSno[] worlds, Func<Player, bool> when = null)
		{
			var line = new Line { Conversation = conversation, Quest = quest, Steps = steps, Worlds = worlds, When = when };
			_lines.Add(line);
			return line;
		}

		private bool InItsSteps(Line line) =>
			line.Quest == AnyQuest || line.Quest == _game.CurrentQuest && line.Steps.Contains(_game.CurrentStep);

		internal void OnKill(Actor prey)
		{
			foreach (var line in _lines)
				if (!line.Over && line.Prey == prey.SNO && line.IsHeardIn(prey.World) && InItsSteps(line)) line.Killed++;
		}

		internal void Update()
		{
			if (_game.TickCounter < _lookAt || _game.CurrentAct == 3000) return;
			_lookAt = _game.TickCounter + LookEvery;
			foreach (var hero in _game.Players.Values)
			{
				if (hero.World is not { } world || hero.BetweenWorlds || hero.Dead) continue;
				foreach (var line in _lines)
				{
					if (line.Over || !line.IsHeardIn(world)) continue;
					if (line.ReadyAt == null && InItsSteps(line) && (line.When == null || line.When(hero)))
						line.ReadyAt = _game.TickCounter + (int)(line.Delay * 60f);
					if (line.ReadyAt <= _game.TickCounter && !line.Heard.Contains(hero) && !hero.Conversations.IsAnythingSaid && Start(line, hero))
						line.Heard.Add(hero);
				}
			}
			foreach (var line in _lines)
			{
				if (line.Over || line.ReadyAt is not { } ready) continue;
				if (line.Heard.Count > 0 && _game.Players.Values.All(hero => hero.World == null || !line.IsHeardIn(hero.World) || line.Heard.Contains(hero)))
					line.Over = true;
				else if (_game.TickCounter > ready + GiveUpAfter)
				{
					line.Over = line.Heard.Count > 0;
					line.ReadyAt = null;
				}
			}
		}

		private static bool Start(Line line, Player hero)
		{
			if (line.OnlyAVoice) return hero.Conversations.StartConversation(line.Conversation);
			var speaker = line.Speaker == ActorSno.__NONE ? null : Present(hero, line.Speaker).MinBy(a => PowerMath.Distance2D(a.Position, hero.Position));
			return hero.Conversations.StartConversation(line.Conversation, speaker, requirePresentSpeakers: true);
		}

		private static IEnumerable<Actor> Present(Player hero, params ActorSno[] who) =>
			hero.World.GetActorsBySNO(who).Where(actor => !actor.Dead && actor.IsRevealedToPlayer(hero));

		private static Func<Player, bool> Near(ActorSno who, float radius) => hero =>
			Present(hero, who).Any(actor => PowerMath.Distance2D(actor.Position, hero.Position) <= radius);

		private static Func<Player, bool> NearSpot(int scene, float x, float y, float radius) => hero =>
			hero.World.Scenes.Values.Any(s => s.SceneSNO.Id == scene &&
				PowerMath.Distance2D(s.Position + new Vector3D(x, y, 0f), hero.Position) <= radius);

		private static Func<Player, bool> NearPortal(Func<ResolvedPortalDestination, bool> leads, float radius) => hero =>
			hero.World.Portals.Any(portal => portal.Destination is { } destination && leads(destination) &&
				PowerMath.Distance2D(portal.Position, hero.Position) <= radius);

		private static Func<Player, bool> AfterTalk(int conversation) => hero =>
			hero.Conversations.Plays(conversation) > 0 && !hero.Conversations.IsOpen(conversation);

		private static Func<Player, bool> Both(Func<Player, bool> one, Func<Player, bool> other) => hero => one(hero) && other(hero);

		private bool IsDone(int quest, int step, int objective) =>
			_game.QuestManager.Quests[quest].Steps[step].Objectives[objective] is var goal && goal.Counter >= goal.Limit;

		private static int[] At(params int[] steps) => steps;
		private static WorldSno[] In(params WorldSno[] worlds) => worlds;
	}
}
