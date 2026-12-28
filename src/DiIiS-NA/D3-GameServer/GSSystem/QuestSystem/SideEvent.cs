using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	/// <summary>
	/// A side event played at one place, from its markers' coordinates in their scene. It keeps its own step, so that two of
	/// them can run at once, and waits as long as the heroes are away.
	/// </summary>
	internal sealed class SideEvent(Game game, int quest, World world, Vector3D origin)
	{
		private readonly SceneScript _script = new(null, () => true);
		private int _step = -1;

		public World World => world;
		public bool IsOver { get; private set; }

		public Vector3D Spot(float x, float y, float z = 0f) => origin + new Vector3D(x, y, z);

		public bool HeroAt(float x, float y, float radius) => world.Players.Values.Any(hero =>
			!hero.Attributes[GameAttributes.Loading] && !hero.Dead && PowerMath.Distance2D(hero.Position, Spot(x, y)) <= radius);

		public void Play() => game.Play(_script);

		// Another part of the event, beside the main one and no longer than it.
		public void Meanwhile(Action<SceneScript> part)
		{
			var script = new SceneScript(null, () => !IsOver);
			part(script);
			game.Play(script);
		}

		public SideEvent Do(Action action)
		{
			_script.Then(action);
			return this;
		}

		public SideEvent When(Func<bool> condition)
		{
			_script.WaitUntil(condition);
			return this;
		}

		public SideEvent Wait(float seconds)
		{
			_script.Wait(seconds);
			return this;
		}

		public SideEvent Advance() => Do(() =>
		{
			if (game.QuestManager.AdvanceBeside(quest, _step) is { } step) _step = step;
			else IsOver = true;
		});

		public void Count(int taskIndex, int value, bool complete) => game.QuestManager.NotifySideQuest(quest, _step, taskIndex, value, complete);

		// Gives up in time, so that nobody who leaves can hold up the event.
		public SideEvent Say(Func<Actor> speaker, int conversation)
		{
			ActV.Speak(_script, world, speaker, conversation);
			return this;
		}

		public SideEvent HeroesSay(int conversation)
		{
			ActV.HeroesAnswer(_script, world, conversation);
			return this;
		}

		public SideEvent Talk(Func<InteractiveNPC> who, int conversation)
		{
			var heard = 0;
			int Plays() => game.Players.Values.Sum(hero => hero.Conversations.Plays(conversation));
			return Do(() =>
			{
				heard = Plays();
				who()?.OfferConversation(conversation, force: true);
			}).When(() => Plays() > heard && game.Players.Values.All(hero => !hero.Conversations.IsOpen(conversation)))
				.Do(() => who()?.WithdrawConversations());
		}

		public SideEvent Kill(Func<IEnumerable<Actor>> who)
		{
			var foes = new List<Actor>();
			return Do(() =>
			{
				foes.AddRange(who());
				Mark(foes);
			}).When(() => AreDead(foes));
		}

		public static void Mark(IEnumerable<Actor> foes)
		{
			foreach (var foe in foes)
			{
				foe.Attributes[GameAttributes.Quest_Monster] = true;
				foe.Attributes.BroadcastChangedIfRevealed();
			}
		}

		public static bool AreDead(IEnumerable<Actor> foes) => foes.All(foe => foe.Dead || foe.World == null);

		public List<Actor> Group(int hash) => Tagged(MarkerKeys.Group1Hash, hash);

		public List<Actor> Tagged(TagKeyInt key, int value) => world.Actors.Values.Where(actor =>
			actor.Tags != null && actor.Tags.ContainsKey(key) && actor.Tags[key] == value).ToList();

		public List<Actor> Spawn(ActorSno sno, int count, Vector3D place) => Enumerable.Range(0, count)
			.Select(i => (Actor)world.SpawnMonster(sno, i == 0 ? place : PowerSystem.Implementations.MonsterAffixHelpers.WalkableNear(world, place, 3f, 7f)))
			.Where(actor => actor != null).ToList();

		// Many who talk in an event have no conversation list on their marker, or are monsters by their data.
		public InteractiveNPC Speaker(Actor placed)
		{
			if (placed is InteractiveNPC npc) return npc;
			if (placed?.World == null) return null;
			var speaker = new InteractiveNPC(world, placed.SNO, placed.Tags)
			{
				RotationW = placed.RotationW, RotationAxis = placed.RotationAxis, Scale = placed.Scale, AdjustPosition = false
			};
			var place = placed.Position;
			placed.Destroy();
			speaker.EnterWorld(place);
			return speaker;
		}

		// Someone who will fight, but stands among the heroes until then.
		public static void Hold(IEnumerable<Actor> cast, bool held)
		{
			foreach (var actor in cast.Where(actor => actor.World != null && !actor.Dead))
			{
				actor.Attributes[GameAttributes.TeamID] = held ? 2 : 10;
				ActV.Hold(actor, held);
			}
		}
	}
}
