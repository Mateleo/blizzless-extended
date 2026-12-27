using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public class QuestRegistry
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public Game Game { get; private set; }

		protected QuestEvent script = null;

		public struct QuestTrigger
		{
			public DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType TriggerType;
			public int Count;
			public int Counter;
			public QuestEvent QuestEvent;
			public WorldSno? World;
			public int TaskIndex;
			public ConcurrentDictionary<uint, byte> TargetIds;
			public bool Marked;
			// Where an EnterTrigger ends, when not around the actor it leads to.
			public Func<Player, bool> Reached;
		}

		public class Quest
		{
			public bool Completed;
			public Dictionary<int, QuestStep> Steps = new();
			public int NextQuest;
			public bool Saveable;
		}

		public class QuestStep
		{
			public bool Completed;
			public List<Objective> Objectives = new() { Objective.Default() };
			public int NextStep;
			// The steps that can follow instead of NextStep: a save made in one of them is reached through here.
			public int[] Branches = Array.Empty<int>();
			public Action OnAdvance;
			public bool Saveable;
		}

		public class Objective
		{
			public int Limit;
			public int Counter;

			public static Objective Default() => new () { Limit = 1, Counter = 0 };
			public static Objective WithLimit(int limit) => new () { Limit = limit, Counter = 0 };
		}

		public Dictionary<int, QuestTrigger> QuestTriggers { get; set; }
		public Dictionary<int, QuestTrigger> GlobalQuestTriggers { get; set; }
		// Actors a step points at besides its objective's targets: the quest markers carry them until the step ends.
		public List<Actor> Arrows { get; } = new();
		// The same for a place no actor stands for.
		public List<(World World, Vector3D Position)> ArrowSpots { get; } = new();

		// What a step does once, when a hero first comes near a place (the client data's trigger volumes); gone with the step.
		internal List<(World World, Vector3D Place, float Radius, Action Reached)> Approaches { get; } = new();

		public QuestRegistry(Game game)
		{
			Game = game;
			QuestTriggers = new Dictionary<int, QuestTrigger>();
			GlobalQuestTriggers = new Dictionary<int, QuestTrigger>();
		}

		public virtual void SetQuests()
		{

		}

		protected void SetRiftTimer(float duration, World world, QuestEvent qevent, int idSno = 0)
		{
			Game.QuestManager.LaunchRiftQuestTimer(duration, new Action<int>((q) => { qevent.Execute(world); }), idSno);
		}

		protected void SetQuestTimer(int questId, float duration, World world, QuestEvent qevent, int Meterid = 0)
		{
			Game.QuestManager.LaunchQuestTimer(questId, duration, new Action<int>((q) => { qevent.Execute(world); }), Meterid);
		}

		protected void WhenHeroNears(World world, Vector3D place, float radius, Action reached) =>
			Approaches.Add((world, place, radius, reached));

		internal void HeroMoves(Player hero)
		{
			if (Approaches.Count == 0) return;
			foreach (var approach in Approaches.ToArray())
				if (approach.World == hero.World && PowerSystem.PowerMath.Distance2D(hero.Position, approach.Place) <= approach.Radius &&
					Approaches.Remove(approach))
					approach.Reached();
		}

		internal (ActorSno Speaker, int Conversation)? Talk { get; set; }
		internal int Opening { get; set; }

		protected void PlayQuestScene(params int[] conversations)
		{
			Opening = conversations[0];
			ListenForLine(conversations, 0, new QuestEvents.Advance());
		}

		protected void OfferQuestTalk(ActorSno speaker, QuestEvent finish, params int[] conversations)
		{
			Talk = (speaker, conversations[0]);
			ListenForLine(conversations, 0, finish);
		}

		// For a talk offered in the middle of a step: its speaker and the markers only look again when a step begins.
		protected void RefreshTalk(World world)
		{
			foreach (var speaker in world.GetActorsBySNO(Talk.Value.Speaker).OfType<InteractiveNPC>()) speaker.UpdateConversationList();
			Game.QuestManager.AutoSetQuestMarker();
		}

		protected QuestEvent StartQuestDialogue(params int[] conversations) =>
			new ContinueTalk(this, conversations, -1, new QuestEvents.Advance());

		private void ListenForLine(int[] lines, int index, QuestEvent finish)
		{
			ListenConversation(lines[index], index == lines.Length - 1 ? finish : new ContinueTalk(this, lines, index, finish));
		}

		// Only the current line can advance the scene, even if a later line is also in an NPC's list.
		private sealed class ContinueTalk(QuestRegistry registry, int[] lines, int index, QuestEvent finish) : QuestEvent(0)
		{
			public override void Execute(World world)
			{
				registry.Talk = null;
				if (index >= 0) registry.QuestTriggers.Remove(lines[index]);
				registry.ListenForLine(lines, index + 1, finish);
				registry.StartConversation(world, lines[index + 1]);
			}
		}

		protected void ListenConversation(int convId, QuestEvent qevent, WorldSno? world = null)
		{
			QuestTriggers.TryAdd(convId,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.HadConversation, Count = 1, Counter = 0, QuestEvent = qevent, World = world });
		}

		protected void GlobalListenConversation(int convId, QuestEvent qevent)
		{
			GlobalQuestTriggers.TryAdd(convId,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.HadConversation, Count = 1, Counter = 0, QuestEvent = qevent });
		}

		protected void ListenKill(ActorSno monsterSno, int monsterCount, QuestEvent qevent, WorldSno? world = null,
			int taskIndex = 0, ConcurrentDictionary<uint, byte> targetIds = null, bool marked = false)
		{
			QuestTriggers.TryAdd((int)monsterSno,
				new QuestTrigger
				{
					TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.KillMonster,
					Count = monsterCount,
					Counter = 0,
					QuestEvent = qevent,
					World = world,
					TaskIndex = taskIndex,
					TargetIds = targetIds,
					Marked = marked,
				});
		}

		public void ActiveArrow(World world, ActorSno sno, WorldSno destworld = WorldSno.__NONE)
		{
			ActiveArrow(destworld == WorldSno.__NONE
				? world.GetActorBySNO(sno, true)
				: world.GetActorsBySNO(sno).OfType<Portal>().FirstOrDefault(portal => portal.Destination?.WorldSNO == (int)destworld));
		}

		public void ActiveArrow(Actor target)
		{
			if (target == null || Arrows.Contains(target)) return;
			Arrows.Add(target);
			Game.QuestManager.AutoSetQuestMarker();
		}

		public void ActiveArrow(World world, Vector3D spot)
		{
			ArrowSpots.Add((world, spot));
			Game.QuestManager.AutoSetQuestMarker();
		}

		public void DisableArrow(World world, Vector3D spot)
		{
			if (ArrowSpots.Remove((world, spot))) Game.QuestManager.AutoSetQuestMarker();
		}

		public void DisableArrow(World world, Actor target)
		{
			if (Arrows.Remove(target)) Game.QuestManager.AutoSetQuestMarker();
		}

		public void ActivateQuestMonsters(World world, ActorSno sno)
		{
            foreach (var actr in world.Actors.Values.Where(x => x.SNO == sno))
			{
				actr.Attributes[GameAttributes.Quest_Monster] = true;
				actr.Attributes.BroadcastChangedIfRevealed();
			}
		}
		public void DeactivateQuestMonsters(World world, ActorSno sno)
		{
			foreach (var actr in world.Actors.Values.Where(x => x.SNO == sno))
            {
				actr.Attributes[GameAttributes.Quest_Monster] = false;
				actr.Attributes.BroadcastChangedIfRevealed();
            }
        }

		// Step scripts run before OnQuestProgress updates actor visibility, and a Spawner's never changes after it is
		// created, so a marker actor only gives the position: its visibility says nothing about the new step.
		protected static Actor SpawnAt(World world, ActorSno sno, ActorSno marker)
		{
			var place = world.GetActorBySNO(marker, true) ?? world.GetActorBySNO(marker);
			if (place != null) return world.SpawnMonster(sno, place.Position);
			Logger.Error("Quest spawn of {0}: {1} is not in {2}", sno, marker, world.SNO);
			return null;
		}

		protected bool Open(World world, ActorSno sno)
		{
			var doors = world.GetAllDoors(sno);
			if (!doors.Any()) return false;
			foreach (var door in doors)
				door.Open();
            return true;
		}

		protected bool OpenAll(World world)
		{
			var doors = world.GetAllDoors();
			if (!doors.Any()) return false;
			foreach (var door in doors)
				door.Open();
			return true;
		}

		protected void ListenKillBonus(ActorSno monsterSno, int monsterCount, QuestEvent qevent)
		{
			QuestTriggers.TryAdd((int)monsterSno,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.MonsterFromGroup, Count = monsterCount, Counter = 0, QuestEvent = qevent });
		}

		// The world tells apart worlds that share the level area, for the quest marker; the event still has to check it.
		protected void ListenTeleport(int laId, QuestEvent qevent, WorldSno? world = null)
		{
			QuestTriggers.TryAdd(laId,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea, Count = 1, Counter = 0, QuestEvent = qevent, World = world });
		}
		protected void GlobalListenTeleport(int laId, QuestEvent qevent)
		{
			GlobalQuestTriggers.TryAdd(laId,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea, Count = 1, Counter = 0, QuestEvent = qevent });
		}

		protected void ListenProximity(ActorSno actorSno, QuestEvent qevent)
		{
			QuestTriggers.TryAdd((int)actorSno,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger, Count = 1, Counter = 0, QuestEvent = qevent });
		}

		/// <summary>
		/// The same for an area of its own: the quest leads the hero to the actor, and the step ends where <paramref name="reached"/> says.
		/// </summary>
		protected void ListenProximity(ActorSno actorSno, Func<Player, bool> reached, QuestEvent qevent)
		{
			QuestTriggers.TryAdd((int)actorSno, new QuestTrigger
			{
				TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger, Count = 1, QuestEvent = qevent, Reached = reached
			});
		}

		protected void ListenInteract(ActorSno actorSno, int actorCount, QuestEvent qevent, WorldSno? world = null,
			int taskIndex = 0, ConcurrentDictionary<uint, byte> targetIds = null)
		{
			QuestTriggers.TryAdd((int)actorSno,
				new QuestTrigger
				{
					TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor,
					Count = actorCount,
					Counter = 0,
					QuestEvent = qevent,
					World = world,
					TaskIndex = taskIndex,
					TargetIds = targetIds,
				});
		}
		protected void ListenInteractBonus(ActorSno actorSno, int actorCount, int counter, QuestEvent qevent)
		{
			QuestTriggers.TryAdd((int)actorSno,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor, Count = actorCount, Counter = counter, QuestEvent = qevent });
		}
		protected void GlobalListenInteract(ActorSno actorSno, int actorCount, QuestEvent qevent)
		{
			GlobalQuestTriggers.TryAdd((int)actorSno,
				new QuestTrigger { TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor, Count = actorCount, Counter = 0, QuestEvent = qevent });
		}

		// The waypoints of the campaign open by their quest ranges (Game.OpenReachedWaypoints) or when a hero steps on them.
		// Only the second kind needs this, when a save is loaded: the game does not save which ones were stepped on.
		protected void UnlockTeleport(int waypointId)
		{
			Game.UnlockTeleport(waypointId);
		}

		public void UpdateCounter(int dataId)
		{
			var trigger = QuestTriggers[dataId];
			trigger.Counter++;
			QuestTriggers[dataId] = trigger;
			if (trigger.Counter <= trigger.Count)
				if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.MonsterFromGroup)
					Game.QuestManager.NotifyBonus(trigger.Counter, (trigger.Counter >= trigger.Count));
				else if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor && dataId == 3628)
					Game.QuestManager.NotifyBonus(trigger.Counter, (trigger.Counter >= trigger.Count));
				else
					Game.QuestManager.NotifyQuest(trigger.Counter, (trigger.Counter >= trigger.Count), trigger.TaskIndex);
			if (trigger.Counter < trigger.Count &&
				trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor)
				Game.QuestManager.AutoSetQuestMarker();
		}

		public void UpdateSideCounter(int dataId)
		{
			var trigger = QuestTriggers[dataId];
			trigger.Counter++;
			QuestTriggers[dataId] = trigger;
			if (trigger.Counter <= trigger.Count)
				Game.QuestManager.NotifySideQuest(trigger.Counter, (trigger.Counter >= trigger.Count));
		}

		public void UpdateGlobalCounter(int dataId)
		{
			var trigger = GlobalQuestTriggers[dataId];
			trigger.Counter++;
			GlobalQuestTriggers[dataId] = trigger;
		}

		protected bool StartConversation(World world, Int32 conversationId)
		{
			foreach (var plr in world.Players)
				plr.Value.Conversations.StartConversation(conversationId);
			return true;
		}

		public bool HasFollower(ActorSno sno)
		{
			return Game.Players.Values.Any(player => player.HaveFollower(sno));
		}

		protected Minion Follower(ActorSno sno) => Game.Players.Values
			.SelectMany(player => player.Followers.Where(f => f.Value == sno).Select(f => player.World?.GetActorByGlobalId(f.Key)))
			.OfType<Minion>().FirstOrDefault();

		protected void EnsureFollower(World world, ActorSno sno, int questRange, Player leader = null)
		{
			leader ??= world.Players.Values.FirstOrDefault() ?? Game.Players.Values.FirstOrDefault();
			if (leader == null || HasFollower(sno)) return;
			var source = world.GetActorsBySNO(sno).FirstOrDefault(actor => actor is not Minion && actor._questRange?.Header.SNOId == questRange);
			if (source == null) Logger.Warn($"No {sno} with quest range {questRange} in {world.SNO} to follow the party");
			else leader.AddFollower(source);
		}

		public void AddUniqueFollower(World world, ActorSno sno)
		{
			if (!HasFollower(sno))
				AddFollower(world, sno);
		}

		public void AddFollower(World world, ActorSno sno)
		{
			if (Game.Players.Count > 0)
				Game.Players.Values.First().AddFollower(FollowerSource(world, sno));
		}

		private readonly Dictionary<(WorldSno, ActorSno), Actor> _followerSources = new();

		private Actor FollowerSource(World world, ActorSno sno)
		{
			if (_followerSources.TryGetValue((world.SNO, sno), out var known) && known.World == world) return known;
			var source = world.GetActorsBySNO(sno).Where(actor => actor is not Minion)
				.OrderBy(actor => actor.Visible && !actor.Hidden ? 0 : actor.Hidden ? 1 : 2).FirstOrDefault();
			if (source != null) _followerSources[(world.SNO, sno)] = source;
			return source;
		}

		public void DestroyFollower(ActorSno sno)
		{
			foreach (var player in Game.Players.Values)
				player.DestroyFollower(sno);
		}

		// For a companion who walks out of the story in front of the party, with nobody taking their place.
		public void FollowerLeaves(ActorSno sno)
		{
			foreach (var player in Game.Players.Values)
				player.DestroyFollower(sno, fades: true);
		}

		// For a companion who goes on as another actor (in other clothes, or the one another world knows).
		protected void FollowerBecomes(World world, ActorSno from, ActorSno to)
		{
			var leader = Game.Players.Values.FirstOrDefault(player => player.HaveFollower(from)) ?? world.Players.Values.FirstOrDefault();
			if (leader == null || HasFollower(to)) return;
			var place = Follower(from)?.Position ?? leader.Position;
			DestroyFollower(from);
			if (world.GetActorsBySNO(to).FirstOrDefault(actor => actor is not Minion) is { } known)
			{
				leader.AddFollower(known);
				return;
			}
			var source = world.SpawnMonster(to, place);
			leader.AddFollower(source);
			source?.Destroy();
		}

		// For a companion who stops following and stays behind: an NPC takes the escort's place, a step away from the hero
		// it may have arrived on.
		protected InteractiveNPC FollowerWaits(ActorSno sno, ActorSno waiting)
		{
			if (Follower(sno) is not { World: { } world } escort) return null;
			var place = PowerSystem.Implementations.MonsterAffixHelpers.WalkableNear(world, escort.Position, 5f, 8f);
			DestroyFollower(sno);
			return world.SpawnMonster(waiting, place) as InteractiveNPC;
		}

		protected static void RevealStartsHidden(World world, ActorSno sno)
		{
			foreach (var actor in world.GetActorsBySNO(sno).Where(actor => actor is not Minion && StartsHiddenActors.IsTagged(actor.Tags)))
			{
				actor.Hidden = false;
				actor.UpdateQuestRangeVisibility();
			}
		}

		protected void PlayCutscene(Int32 cutsceneId)
		{
			if (!Game.Empty)
				foreach (var player in Game.Players)
				{
					player.Value.PlayCutscene(cutsceneId);
				}
		}

		public static bool SetActorOperable(World world, ActorSno sno, bool status)
		{
			var actor = world.GetActorBySNO(sno);

			if (actor == null)
				return false;

			actor.Attributes[GameAttributes.Team_Override] = (status ? -1 : 2);
			actor.Attributes[GameAttributes.Untargetable] = !status;
			actor.Attributes[GameAttributes.NPC_Is_Operatable] = status;
			actor.Attributes[GameAttributes.Operatable] = status;
			actor.Attributes[GameAttributes.Operatable_Story_Gizmo] = status;
			actor.Attributes[GameAttributes.Disabled] = !status;
			actor.Attributes[GameAttributes.Immunity] = !status;
			actor.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public static bool SetActorVisible(World world, ActorSno sno, bool status)
		{
			var actor = world.GetActorBySNO(sno, true);

			if (actor == null)
				return false;

			actor.Attributes[GameAttributes.NPC_Is_Operatable] = status;
			actor.Attributes[GameAttributes.Operatable] = status;
			actor.Attributes[GameAttributes.Operatable_Story_Gizmo] = status;
			actor.Attributes[GameAttributes.Untargetable] = !status;
			actor.Attributes[GameAttributes.Disabled] = !status;
			actor.Attributes[GameAttributes.Immunity] = !status;
			actor.Attributes[GameAttributes.Hidden] = !status;
			actor.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public void Advance(int questId)
		{
			if (Game.Players.Count > 0)
				Game.QuestManager.Advance();
		}
	}

	public abstract class QuestEvent
	{
		Logger logger = new Logger("Conversation");

		public uint ConversationSNOId { get; set; }

		public QuestEvent(uint conversationSNOId)
		{
			ConversationSNOId = conversationSNOId;
		}

		public virtual bool IsConsumed => false;

		public abstract void Execute(World world);

		public static void AddQuestConversation(Actor actor, int conversation)
		{
			var NPC = actor as InteractiveNPC;
			if (NPC != null)
			{
				NPC.OfferConversation(conversation, force: true);
			}
			else if (actor != null)
			{
				foreach (var N in actor.World.GetActorsBySNO(actor.SNO))
					if (N is InteractiveNPC)
					{
						NPC = N as InteractiveNPC;
						NPC.OfferConversation(conversation, force: true);
					}
			}
		}

		public static void RemoveConversations(Actor actor)
		{
			var NPC = actor as InteractiveNPC;
			if (NPC != null)
			{
				NPC.WithdrawConversations();
			}
		}
	}
}
