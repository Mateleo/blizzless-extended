using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using D3.Quests;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using Spectre.Console;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace DiIiS_NA.D3_GameServer.GSSystem.GameSystem
{
	public class QuestManager
	{
		private static readonly Logger Logger = new(nameof(QuestManager));

		public readonly Dictionary<int, QuestRegistry.Quest> Quests = new();

		public readonly Dictionary<int, QuestRegistry.Quest> SideQuests = new();

		public readonly List<Bounty> Bounties = new();

		public Game Game { get; set; }

		public int CurrentAct => Game.CurrentAct;

		public delegate void QuestProgressDelegate();
		public event QuestProgressDelegate OnQuestProgress = delegate { };

		public QuestManager(Game game)
		{
			Game = game;
		}

		public void SetQuests()
		{
			Game.QuestProgress.SetQuests();
			Game.SideQuestProgress.SetQuests();
			Game.QuestSetup = true;
		}

		public void ClearQuests()
		{
			Quests.Clear();
			SideQuests.Clear();
		}

		public void ReloadQuests()
		{
			Quests.Clear();
			Game.QuestProgress.SetQuests();
		}

		public void SetBounties()
		{
			Bounties.Clear();

			var actToKillBossBounties = ItemGenerator.Bounties.Values
				.Where(bounty => bounty.BountyData0.Type == BountyData.BountyType.KillBoss)
				.Where(bounty => !Bounties.Select(b => b.LevelArea).Contains(bounty.BountyData0.LeveAreaSNO0))
				.OrderBy(_ => FastRandom.Instance.Next())
				.Select(bounty =>
				{
					var stepObjectives = bounty.QuestSteps
						.SelectMany(s => s.StepObjectiveSets)
						.SelectMany(s => s.StepObjectives)
						.ToArray();
					var killMonsterObjectiveIndex = stepObjectives
						.FindIndex(o => o.ObjectiveType == QuestStepObjectiveType.KillMonster);
					var levelAreaChecks = stepObjectives
						.Where(o => o.ObjectiveType == QuestStepObjectiveType.EnterLevelArea)
						.Select(o => o.SNOName1.Id)
						.ToList();

					return new Bounty
					{
						QuestManager = this,
						BountySNOid = bounty.Header.SNOId,
						Act = bounty.BountyData0.ActData,
						Type = bounty.BountyData0.Type,
						LevelArea = bounty.BountyData0.LeveAreaSNO0,
						World = WorldSno.__NONE,
						Target = stepObjectives[killMonsterObjectiveIndex].SNOName1.Id,
						TargetTaskId = killMonsterObjectiveIndex,
						AdditionalTaskId = 0,
						AdditionalTargetCounter = 0,
						AdditionalTargetNeed = 0,
						LevelAreaChecks = levelAreaChecks
					};
				})
				.ToLookup(bounty => bounty.Act);

			Bounties.AddRange(actToKillBossBounties[BountyData.ActT.A1].Take(1));
			Bounties.AddRange(actToKillBossBounties[BountyData.ActT.A2].Take(1));
			Bounties.AddRange(actToKillBossBounties[BountyData.ActT.A3].Take(1));
			Bounties.AddRange(actToKillBossBounties[BountyData.ActT.A4].Take(1));
			Bounties.AddRange(actToKillBossBounties[BountyData.ActT.A5].Take(1));

			var actToKillUniqueBounties = ItemGenerator.Bounties.Values
				.Where(bounty => bounty.BountyData0.Type == BountyData.BountyType.KillUnique)
				.Where(bounty => !Bounties.Select(b => b.LevelArea).Contains(bounty.BountyData0.LeveAreaSNO0))
				.OrderBy(_ => FastRandom.Instance.Next())
				.GroupBy(bounty => bounty.BountyData0.LeveAreaSNO0)
				.Select(group => group.First())
				.Select(bounty =>
				{
					var stepObjectives = bounty.QuestSteps
						.SelectMany(s => s.StepObjectiveSets)
						.SelectMany(s => s.StepObjectives)
						.ToArray();
					var killMonsterObjectiveIndex = stepObjectives.FindIndex(o => o.ObjectiveType == QuestStepObjectiveType.KillMonster);
					var killAnyObjectiveIndex = stepObjectives.FindIndex(o => o.ObjectiveType == QuestStepObjectiveType.KillAny);
					var levelAreaChecks = stepObjectives
						.Where(o => o.ObjectiveType == QuestStepObjectiveType.EnterLevelArea)
						.Select(o => o.SNOName1.Id)
						.ToList();

					return new Bounty
					{
						QuestManager = this,
						BountySNOid = bounty.Header.SNOId,
						Act = bounty.BountyData0.ActData,
						Type = bounty.BountyData0.Type,
						LevelArea = stepObjectives[killAnyObjectiveIndex].SNOName1.Id,
						World = WorldSno.__NONE,
						Target = stepObjectives[killMonsterObjectiveIndex].SNOName1.Id,
						TargetTaskId = killMonsterObjectiveIndex,
						AdditionalTaskId = killAnyObjectiveIndex,
						AdditionalTargetCounter = 0,
						AdditionalTargetNeed = stepObjectives[killAnyObjectiveIndex].CounterTarget,
						LevelAreaChecks = levelAreaChecks
					};
				})
				.ToLookup(bounty => bounty.Act);

			Bounties.AddRange(actToKillUniqueBounties[BountyData.ActT.A1].Take(4));
			Bounties.AddRange(actToKillUniqueBounties[BountyData.ActT.A2].Take(4));
			Bounties.AddRange(actToKillUniqueBounties[BountyData.ActT.A3].Take(4));
			Bounties.AddRange(actToKillUniqueBounties[BountyData.ActT.A4].Take(4));
			Bounties.AddRange(actToKillUniqueBounties[BountyData.ActT.A5].Take(4));
		}

		public void Advance()
		{
			int oldQuest = Game.CurrentQuest;
			int oldStep = Game.CurrentStep;
			var questCompleted = false;
			PlaythroughWatch.OnStepComplete(Game, oldQuest, oldStep, Quests[oldQuest].Steps[oldStep].NextStep);
			Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Completed = true;
			Game.CurrentStep = Quests[Game.CurrentQuest].Steps[Game.CurrentStep].NextStep;
			Game.QuestProgress.QuestTriggers.Clear();
			Game.QuestProgress.Talk = null;
			Game.QuestProgress.Opening = 0;
			Game.QuestProgress.Arrows.Clear();
			Game.QuestProgress.ArrowSpots.Clear();
			Game.QuestProgress.Approaches.Clear();
			Game.QuestProgress.EndTimedEvent();
			ClearQuestMarker();
			try
			{
				Game.OpenReachedWaypoints();
				Quests[Game.CurrentQuest].Steps[Game.CurrentStep].OnAdvance.Invoke();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "Advance() exception caught:");
			}

			if (Quests[Game.CurrentQuest].Steps[Game.CurrentStep].NextStep != -1)
			{
				Logger.QuestInfo(
					$"{Emoji.Known.RightArrow} Step Advance ".StyleAnsi("deeppink4") +
					$"Game #{Game.GameId.StyleAnsi("underline")} " +
					$"from quest {oldQuest}/" +
					$"step {oldStep.StyleAnsi("deeppink4")}" +
					$"to quest {Game.CurrentQuest}'s " +
					$"step {Game.CurrentStep.StyleAnsi("deeppink4")}");
			}
			else
			{
				questCompleted = true;
				Quests[Game.CurrentQuest].Completed = true;
				if (!Game.Empty)
				{
					SaveQuestProgress(true);
					RevealQuestProgress(); // The completion step takes the finished objectives off the client's tracker.
					Logger.QuestInfo(
						$"{Emoji.Known.NextTrackButton} Quest Advance ".StyleAnsi("white") +
						$"Game #{Game.GameId.StyleAnsi("underline")} " +
						$"from quest {oldQuest.StyleAnsi("turquoise2")}/" +
						$"step {oldStep.StyleAnsi("deeppink4")}" +
						$"to quest {Game.CurrentQuest.StyleAnsi("turquoise2")}/" +
						$"step {Game.CurrentStep.StyleAnsi("deeppink4")}");
					Game.BroadcastPlayers((client, player) =>
					{
						if (Game.IsCurrentOpenWorld) return;
						QuestRewards.Grant(player, oldQuest, oldStep, true);
						player.CheckQuestCriteria(oldQuest);
					});
				}

				if (Quests[Game.CurrentQuest].NextQuest == -1) return;
				Game.CurrentQuest = Quests[Game.CurrentQuest].NextQuest;
				Game.CurrentStep = -1;
				try
				{
					Game.OpenReachedWaypoints();
					Quests[Game.CurrentQuest].Steps[Game.CurrentStep].OnAdvance.Invoke();
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "Advance() exception caught:");
				}

				// A quest opens on its unassigned step, where retail waits for the conversation that assigns it. A script
				// that listens for one stays here, which also leaves the reward window of the finished quest on screen:
				// the client closes it as soon as a conversation starts (#251).
				if (Game.QuestProgress.QuestTriggers.Count == 0)
				{
					Advance();
					return; // The nested advance already published and saved the new objective.
				}
			}

			if (!Game.Empty)
			{
				RevealQuestProgress();
				if (!questCompleted && !Game.IsCurrentOpenWorld)
					Game.BroadcastPlayers((client, player) => QuestRewards.Grant(player, oldQuest, oldStep, false));
				if ((Game.CurrentActEnum != ActEnum.OpenWorld && GameModsConfig.Instance.Quest.AutoSave) ||
				    Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Saveable)
					SaveQuestProgress(false);
			}

			OnQuestProgress();
			AutoSetQuestMarker();
			if (Game.QuestProgress.Opening > 0 && !Game.Empty)
				foreach (var player in Game.Players.Values)
					PlayOpening(player);
			Logger.Trace(
				$"$[white]$(Advance)$[/]$ Game {Game.GameId} Advanced to quest $[underline white]${Game.CurrentQuest}$[/]$, step $[underline white]${Game.CurrentStep}$[/]$");
		}

		// The step can start while the hero is still on the way into its world. An opening waits for them, and shows its
		// speaker first: one not revealed yet would be voiced by an unseen stand-in (Leah in the sewers, 78264/9).
		internal void PlayOpening(Player player, bool awaited = false)
		{
			var progress = Game.QuestProgress;
			var opening = progress.Opening;
			if (player.BetweenWorlds || player.Attributes[GameAttributes.Loading])
			{
				player.AddTimedAction(0.1f, _ =>
				{
					if (Game.QuestProgress == progress && progress.Opening == opening) PlayOpening(player, awaited);
				});
				return;
			}
			if (player.World != null && ConversationMetadata.Get(opening) is { } conversation)
			{
				var speakers = player.World.GetActorsBySNO((ActorSno)conversation.SNOPrimaryNpc).Where(speaker => speaker.Visible && !speaker.Hidden).ToList();
				var around = speakers.Where(speaker => PowerMath.Distance2D(speaker.Position, player.Position) < 100f).ToList();
				// A comment no step waits for keeps until the hero is in earshot of the one who makes it.
				if (around.Count == 0 && (speakers.Count > 0 || awaited) && !progress.QuestTriggers.ContainsKey(opening))
				{
					player.AddTimedAction(0.5f, _ =>
					{
						if (Game.QuestProgress == progress && progress.Opening == opening) PlayOpening(player, awaited: true);
					});
					return;
				}
				foreach (var speaker in around.Where(speaker => !speaker.IsRevealedToPlayer(player))) speaker.Reveal(player);
			}
			player.Conversations.StartConversation(opening);
		}

		// The first step of an act starts before the heroes enter its world, as in a new game: an NPC offers what the step
		// waits for from its creation on. Those created earlier have to be told.
		public void BeginAct()
		{
			var existing = OnQuestProgress;
			try
			{
				Quests[Game.CurrentQuest].Steps[Game.CurrentStep].OnAdvance.Invoke();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "BeginAct() exception caught:");
			}
			existing();
		}

		public void PublishStep()
		{
			RevealQuestProgress();
			AutoSetQuestMarker();
		}

		public void SideAdvance()
		{
			if (Game.CurrentSideQuest == -1) return;

			var (quest, step) = (Game.CurrentSideQuest, Game.CurrentSideStep);
			Game.QuestTimer = null;
			SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep].Completed = true;
			Game.CurrentSideStep = SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep].NextStep;
			Game.SideQuestProgress.QuestTriggers.Clear();
			try
			{
				 SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep].OnAdvance.Invoke();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "SideAdvance() exception caught:");
			}

			var next = SideQuests[quest].Steps[step].NextStep;
			var isOver = SideQuests[quest].Steps[next].NextStep == -1;
			// A step that is over as it starts has already advanced, and published, what comes after it.
			var isCurrent = Game.CurrentSideQuest == quest && Game.CurrentSideStep == next;
			if (isCurrent) RevealSideQuestProgress();
			foreach (var player in Game.Players.Values) QuestRewards.Grant(player, quest, step, isOver);
			if (!isCurrent) return;

			if (SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep].NextStep == -1 &&
				SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep] == SideQuests[Game.CurrentSideQuest].Steps.Last().Value)
			{
				SideQuests[Game.CurrentSideQuest].Completed = true;
				Logger.Trace($"$[white]$(Side-Advance)$[/]$ Game {Game.GameId} Side-Advanced to quest {Game.CurrentSideQuest} completed: {SideQuests[Game.CurrentSideQuest].Completed}");

				foreach (var player in Game.Players.Values)
				{
					player.RecordEventReward(quest);
					int chance = Game.IsHardcore ? 6 : 2;
					if (FastRandom.Instance.Next(100) < chance && Game.MonsterLevel >= 70)
					{
						player.World.SpawnRandomEquip(player, player, LootManager.Epic, player.Attributes[GameAttributes.Level]);
					}
					var toon = player.Toon.DbToon;
					toon.EventsCompleted++;
					Game.GameDbSession.SessionUpdate(toon);
					player.CheckQuestCriteria(Game.CurrentSideQuest);
				};

				Game.CurrentSideQuest = -1;
				Game.CurrentSideStep = -1;
			}

			OnQuestProgress();
			Logger.Trace($"$[white]$(Side-Advance)$[/]$ Game {Game.GameId} Side-Advanced to side-quest {Game.CurrentSideQuest} completed: {Game.CurrentSideStep}");
		}

		// For an event with a script of its own, which goes on beside any other that is running. Gives the step it is at now,
		// null once it is over.
		public int? AdvanceBeside(int quest, int step)
		{
			if (SideQuests[quest].Completed) return null;
			var (otherQuest, otherStep, timer) = (Game.CurrentSideQuest, Game.CurrentSideStep, Game.QuestTimer);
			var triggers = Game.SideQuestProgress.QuestTriggers.ToArray();
			(Game.CurrentSideQuest, Game.CurrentSideStep) = (quest, step);
			SideAdvance();
			int? now = Game.CurrentSideQuest == quest ? Game.CurrentSideStep : null;
			if (otherQuest == -1 || otherQuest == quest) return now;
			(Game.CurrentSideQuest, Game.CurrentSideStep, Game.QuestTimer) = (otherQuest, otherStep, timer);
			foreach (var (sno, trigger) in triggers) Game.SideQuestProgress.QuestTriggers[sno] = trigger;
			return now;
		}

		public void LaunchSideQuest(int questId, bool forceAbandon = false)
		{
			if (!SideQuests.ContainsKey(questId)) return;
			if (SideQuests[questId].Completed) return;

			if (Game.CurrentSideQuest != -1 && !forceAbandon) return;

			Game.CurrentSideQuest = questId;
			Game.CurrentSideStep = -1;
			SideAdvance();
		}

		public void AbandonSideQuest()
		{
			if (!SideQuests.ContainsKey(Game.CurrentSideQuest)) return;
			if (SideQuests[Game.CurrentSideQuest].Completed) return;

			SideQuests[Game.CurrentSideQuest].Completed = true;

			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentSideQuest,
					snoLevelArea = -1,
					StepID = -1,
					TaskIndex = 0,
					Counter = 0,
					Checked = 0,
				});

			if (Game.CurrentSideQuest == 120396)
			{
				foreach (var plr in Game.Players.Values)
				{
					if (plr.World.SNO == WorldSno.a2dun_zolt_timed01_level01)
					{
						var world = plr.World.Game.GetWorld(WorldSno.caout_town);
						plr.ChangeWorld(world, world.GetStartingPointById(63));
					}
				}
			}

			Game.CurrentSideQuest = -1;
			Game.CurrentSideStep = -1;
		}

		public void AdvanceTo(int snoQuest, int stepId)
		{
			var quest = Quests[snoQuest];
			if (quest.NextQuest != -1 && quest.Steps.TryGetValue(stepId, out var step) && step.NextStep == -1 &&
				Quests.ContainsKey(quest.NextQuest))
			{
				snoQuest = quest.NextQuest;
				stepId = -1;
			}
			int cycle = 0;
			// Step -1 is the start of the quest: its unassigned step, or its first objective when nothing assigns it.
			while (!(Game.CurrentQuest == snoQuest && (stepId == -1 || Game.CurrentStep == stepId)) && Game.Working)
			{
				if (Game.CurrentQuest == snoQuest && quest.Steps[Game.CurrentStep] is { } fork && fork.Branches.Contains(stepId))
					fork.NextStep = stepId;
				Advance();
				cycle++;
				if (cycle > 200) break;
			}
		}
		public void AdvanceToFirstStep(int snoQuest)
		{
			var quest = Quests[snoQuest].Steps.OrderBy(s => s.Key).FirstOrDefault();
			if (quest.Value != null)
			{
				AdvanceTo(snoQuest, quest.Key == -1 ? quest.Value.NextStep : quest.Key);
			}
			else
			{
				Logger.Error("AdvanceToNext: quest {0} not found", snoQuest);
			}
		}

		public float QuestTimerEstimate = 0f;

		public void LaunchRiftQuestTimer(float duration, Action<int> onDone, int idSno = 0)
		{
			QuestTimerEstimate = duration;

			Game.QuestTimer = SteppedTickTimer.WaitSecondsStepped(Game, 1f, duration, new Action<int>((q) =>
			{
				QuestTimerEstimate -= 1f;

			}),
			onDone);
		}

		public void LaunchQuestTimer(int questId, float duration, Action<int> onDone)
		{
			Game.BroadcastPlayers((client, player) =>
			{
				player.InGameClient.SendMessage(new QuestMeterMessage()
				{
					snoQuest = questId,
					flMeter = 1f
				});
			});

			QuestTimerEstimate = duration;

			Game.QuestTimer = SteppedTickTimer.WaitSecondsStepped(Game, 1f, duration, new Action<int>((q) =>
			{
				QuestTimerEstimate -= 1f;
				foreach (var player in Game.Players.Values)
				{
					player.InGameClient.SendMessage(new QuestMeterMessage()
					{
						snoQuest = questId,
						flMeter = (QuestTimerEstimate / duration)
					});
				};
			}),
			onDone);
		}

		public void CompleteObjective(int objId)
		{
			if (Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Objectives[objId].Counter >= Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Objectives[objId].Limit)
				return;

			Logger.Trace("(CompleteObjective) Completing objective through quest manager");
			Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Objectives[objId].Counter++;

			var objective = Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Objectives[objId];
			Game.BroadcastPlayers((client, player) =>
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentStep,
					TaskIndex = objId,
					Counter = objective.Counter,
					Checked = objective.Counter < objective.Limit ? 0 : 1,
				}));

			if (!Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Objectives.Any(obj => obj.Counter < obj.Limit))
				Advance();
		}

		public void NotifyQuest(int value, bool complete, int taskIndex = 0)
		{
			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentStep,
					TaskIndex = taskIndex,
					Counter = value,
					Checked = complete ? 1 : 0,
				});
		}

		public void NotifySideQuest(int value, bool complete, int taskIndex = 0) =>
			NotifySideQuest(Game.CurrentSideQuest, Game.CurrentSideStep, taskIndex, value, complete);

		public void NotifySideQuest(int quest, int step, int taskIndex, int value, bool complete)
		{
			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = quest,
					snoLevelArea = -1,
					StepID = step,
					TaskIndex = taskIndex,
					Counter = value,
					Checked = complete ? 1 : 0,
				});
		}

		public void NotifyBonus(int value, bool complete)
		{
			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentStep,
					TaskIndex = 1,
					Counter = value,
					Checked = complete ? 1 : 0,
				});
		}

		const int MaxQuestMarkers = 8;
		static readonly int[] QuestMarkerHashes = Enumerable.Range(0, MaxQuestMarkers)
			.Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToArray();

		internal IEnumerable<Actor> QuestMarkerTargets(DiIiS_NA.GameServer.GSSystem.MapSystem.World world) =>
			Game.QuestProgress.Arrows.Where(a => a.World == world).Concat(TriggerTargets(world)).Distinct();

		private readonly HashSet<Actor> _questDots = new();

		// The gold dot in the ring: something other than a way out or an NPC, which have icons of their own, that the
		// objective wants used or reached. The client draws it (MarkerQuestDot) for a gizmo with Quest_Monster.
		private void SetQuestDots()
		{
			lock (_questDots)
			{
				var wanted = Game.Worlds.SelectMany(world => TriggerTargets(world,
						QuestStepObjectiveType.InteractWithActor, QuestStepObjectiveType.EnterTrigger))
					.Where(actor => actor is Gizmo and not Waypoint && (_questDots.Contains(actor) || !actor.Attributes[GameAttributes.MinimapActive]))
					.ToHashSet();
				foreach (var done in _questDots.Where(actor => !wanted.Contains(actor)).ToList())
				{
					_questDots.Remove(done);
					if (done.World != null) Mark(done, false);
				}
				foreach (var actor in wanted)
					if (_questDots.Add(actor)) Mark(actor, true);
			}

			static void Mark(Actor actor, bool dot)
			{
				actor.Attributes[GameAttributes.Quest_Monster] = dot;
				actor.Attributes.BroadcastChangedIfRevealed();
				if (!dot) return;
				foreach (var player in actor.World.Players.Values)
					if (actor.TryGetDynamicID(player, out var id)) player.InGameClient.SendMessage(new ACDCreateActorMessage(id));
			}
		}

		IEnumerable<Actor> TriggerTargets(DiIiS_NA.GameServer.GSSystem.MapSystem.World world, params QuestStepObjectiveType[] types)
		{
			foreach (var (sno, trigger) in Game.QuestProgress.QuestTriggers.ToArray())
			{
				if (types.Length > 0 && !types.Contains(trigger.TriggerType)) continue;
				IEnumerable<Actor> targets = trigger.TriggerType switch
				{
					QuestStepObjectiveType.InteractWithActor => world.GetActorsBySNO((ActorSno)sno)
						.Where(a => a.Visible && !a.Attributes[GameAttributes.Disabled] && !a.Attributes[GameAttributes.Gizmo_Has_Been_Operated] &&
							(trigger.World is not { } triggerWorld || triggerWorld == world.SNO) &&
							(trigger.TargetIds == null || trigger.TargetIds.ContainsKey(a.GlobalID))),
					QuestStepObjectiveType.KillMonster when trigger.Marked => world.GetActorsBySNO((ActorSno)sno).Where(a => !a.Dead).Take(1),
					QuestStepObjectiveType.HadConversation when !ConversationEligibility.IsOfferedIn(world.SNO, sno) => Enumerable.Empty<Actor>(),
					QuestStepObjectiveType.HadConversation when Game.QuestProgress.Talk is { } talk && talk.Conversation == sno =>
						world.GetActorsBySNO(talk.Speaker).Where(a => a.Visible && !a.Hidden && a is InteractiveNPC or Minion { QuestFollower: true }).Take(1),
					QuestStepObjectiveType.HadConversation => world.Actors.Values.Where(a => a.Visible && a is InteractiveNPC npc
						&& npc.Conversations.Any(c => c.ConversationSNO == sno)).Take(1),
					// A step that ends by walking up to something; a proximity bark without a quest icon is not marked.
					QuestStepObjectiveType.EnterTrigger when trigger.QuestEvent is not (LaunchConversation { HasNoIcon: true } or AskBossEncounter or LaunchConversationWithCutScene) =>
						world.GetActorsBySNO((ActorSno)sno).Where(a => a.Visible && !a.Hidden),
					QuestStepObjectiveType.EnterLevelArea => world.Portals.Where(p => p.Destination?.DestLevelAreaSNO == sno && !p.Hidden &&
						(trigger.World is not { } entered || p.Destination.WorldSNO == (int)entered) &&
						(p.Visible || world.Actors.Values.Any(a => a is DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Door { isOpened: false } d && d.Hides(p))))
						.Concat<Actor>(world.Actors.Values.OfType<BossPortal>().Where(p => p.Destination.DestLevelAreaSNO == sno && p.Visible && !p.Hidden &&
							(trigger.World is not { } entered || p.Destination.WorldSNO == (int)entered))),
					_ => Enumerable.Empty<Actor>()
				};
				foreach (var actor in targets) yield return actor;
			}
		}

		const int GizmoNames = 52003, MonsterNames = 52021;

		// The ring's hover label. The client reads it from a string list and nowhere else (FUN_14035f6e0): snoKnownActorOverride
		// shows no text. The label's hash is case-sensitive (FUN_140189a90). A gizmo is listed under its actor's name, a monster
		// under its monster's.
		static (int Actor, int List, int Label) MarkerName(Actor actor) => actor switch
		{
			Monster monster => ((int)actor.SNO, MonsterNames, StringHashHelper.HashNormal(monster.Monster.Name ?? "")),
			DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Door => ((int)actor.SNO, GizmoNames, StringHashHelper.HashNormal(actor.Name)),
			_ => Unnamed
		};

		static readonly (int Actor, int List, int Label) Unnamed = (-1, -1, -1);

		static MapMarkerInfoMessage QuestMarker(int index, DiIiS_NA.GameServer.Core.Types.Math.Vector3D position, uint worldId, bool active, (int Actor, int List, int Label) name) => new()
		{
			HashedName = QuestMarkerHashes[index],
			Place = new WorldPlace { Position = position, WorldID = worldId },
			ImageInfo = active ? 81058 : -1,
			Label = name.Label,
			snoStringList = name.List,
			snoKnownActorOverride = name.Actor,
			snoQuestSource = -1,
			Image = -1,
			Active = active,
			CanBecomeArrow = true,
			RespectsFoW = false,
			IsPing = true,
			PlayerUseFlags = 0
		};

		public void SetQuestMarkers(Player player)
		{
			if (player.World == null || player.InGameClient == null) return;
			SetQuestDots();
			var world = player.World;
			var i = 0;
			foreach (var (position, name) in QuestMarkerTargets(world).Select(actor => (actor.Position, MarkerName(actor)))
				.Concat(Game.QuestProgress.ArrowSpots.Where(spot => spot.World == world).Select(spot => (spot.Position, Unnamed)))
				.Take(MaxQuestMarkers))
				player.InGameClient.SendMessage(QuestMarker(i++, position, world.GlobalID, true, name));
			for (; i < MaxQuestMarkers; i++)
				player.InGameClient.SendMessage(QuestMarker(i, player.Position, world.GlobalID, false, Unnamed));
		}

		public void AutoSetQuestMarker()
		{
			Logger.MethodTrace(
				$"{Game.QuestProgress.QuestTriggers.Count} triggers found on {Game.CurrentActEnum.ToString()} - quest {Game.CurrentQuest} step {Game.CurrentStep}");
			foreach (var plr in Game.Players.Values) SetQuestMarkers(plr);
		}

		public void SetBountyMarker(Player player)
		{
			foreach (var bounty in Bounties.Where(b => !b.Finished && b.Type == BountyData.BountyType.KillUnique))
			{
				var unique = player.World.GetActorsBySNO((ActorSno)bounty.Target).FirstOrDefault(u => !u.Dead);
				if (unique == null) continue;
				player.InGameClient.SendMessage(new MapMarkerInfoMessage
				{
					HashedName = StringHashHelper.HashItemName("BountyMarker"),
					Place = new WorldPlace { Position = unique.Position, WorldID = player.World.GlobalID },
					ImageInfo = 81058,
					Label = -1,
					snoStringList = -1,
					snoKnownActorOverride = -1,
					snoQuestSource = -1,
					Image = -1,
					Active = true,
					CanBecomeArrow = true,
					RespectsFoW = false,
					IsPing = true,
					MaxDislpayRangeSq = 1000000f,
					MinDislpayRangeSq = 0f,
					DiscoveryRangeSq = 1000000f,
					PlayerUseFlags = 0
				});
			}
		}

		public void UnsetBountyMarker(Player player)
		{
			player.InGameClient.SendMessage(new MapMarkerInfoMessage
			{
				HashedName = StringHashHelper.HashItemName("BountyMarker"),
				Place = new WorldPlace { Position = player.Position, WorldID = player.World.GlobalID },
				ImageInfo = -1,
				Label = -1,
				snoStringList = -1,
				snoKnownActorOverride = -1,
				snoQuestSource = -1,
				Image = -1,
				Active = false,
				CanBecomeArrow = true,
				RespectsFoW = false,
				IsPing = true,
				MaxDislpayRangeSq = 100000f,
				MinDislpayRangeSq = 0f,
				DiscoveryRangeSq = 100000f,
				PlayerUseFlags = 0
			});
		}

		public void ClearQuestMarker()
		{
			foreach (var plr in Game.Players.Values)
			{
				if (plr.World == null || plr.InGameClient == null) continue;
				for (var i = 0; i < MaxQuestMarkers; i++)
					plr.InGameClient.SendMessage(QuestMarker(i, plr.Position, plr.World.GlobalID, false, Unnamed));
			}
		}

		public bool HasCurrentQuest(int snoQuest, int Step, bool strictFilter)
		{
			if (!Quests.ContainsKey(snoQuest) && !SideQuests.ContainsKey(snoQuest)) return false;
			if (strictFilter)
			{
				if ((Game.CurrentQuest == snoQuest) && (Game.CurrentStep == Step) ||
				    (Game.CurrentSideQuest == snoQuest) && (Game.CurrentSideStep == Step))
					return true;
			}
			else
			{
				if ((Game.CurrentQuest == snoQuest || snoQuest == -1) &&
				    (Game.CurrentStep == Step || Step == -1 || Step == 0) ||
				    (Game.CurrentSideQuest == snoQuest || snoQuest == -1) &&
				    (Game.CurrentSideStep == Step || Step == -1 || Step == 0))
					return true;
			}

			return false;
		}

		public bool HasQuest(int snoQuest) => Quests.ContainsKey(snoQuest);

		public void SetQuestsForJoined(Player joinedPlayer)
		{

			joinedPlayer.InGameClient.SendMessage(new QuestUpdateMessage()
			{
				snoQuest = Game.CurrentQuest,
				snoLevelArea = -1,
				StepID = Game.CurrentStep,
				DisplayButton = true,
				Failed = false
			});
			Game.QuestProgress.ShowTimedEvent(joinedPlayer);
			Game.SideQuestProgress.ShowTimedEvent(joinedPlayer);
		}

		public bool IsDone(int snoQuest) => Quests.ContainsKey(snoQuest) && Quests[snoQuest].Completed;

		public void UnlockArtisansForJoined(Player player)
		{
			if (!player.BlacksmithUnlocked && HasReached(72221, 35))
			{
				player.BlacksmithUnlocked = true;
				player.GrantAchievement(74987243307766);
			}
			if (!player.JewelerUnlocked && HasReached(57335, 44))
			{
				player.JewelerUnlocked = true;
				player.GrantAchievement(74987243307780);
			}
			if (!player.MysticUnlocked && HasReached(284683, 42))
			{
				player.MysticUnlocked = true;
				player.GrantAchievement(74987247205955);
			}
		}

		bool HasReached(int snoQuest, int step) =>
			Quests.TryGetValue(snoQuest, out var quest) && (quest.Completed ||
				quest.Steps.TryGetValue(step, out var questStep) && questStep.Completed ||
				Game.CurrentQuest == snoQuest && Game.CurrentStep == step);

		// Adventure Mode sits after Act V: open-ended ranges (-1) and ranges spanning to an act finale (-3) stay active,
		// while mid-act ranges (e.g. Mayor Holus blocking cart 91615) and pre-finale blockers (263283) do not.
		public bool IsOpenInAdventureMode(QuestRange range) =>
			range != null && (range.Header.SNOId is 312431 or 214766 || range.Enitys.Any(e => e != null && (
				e.End.SNOQuest == -1 ||
				e.End.StepID == -3 && Game.IsFinalQuestOfAct(e.End.SNOQuest))));

		const int TristramWagonBlock = 91615;

		public bool IsInQuestRange(QuestRange range)
		{
			if (range.Header.SNOId == 312431) return (Game.CurrentAct == 3000);
			if (range.Header.SNOId == 214766) return true;
			if (range.Header.SNOId == TristramWagonBlock && Game.CurrentAct == 3000) return false;

			foreach (var rangeEntry in range.Enitys)
				if (rangeEntry != null && RangeStarted(rangeEntry.Start.SNOQuest, rangeEntry.Start.StepID) &&
				    !RangeEnded(rangeEntry.End.SNOQuest, rangeEntry.End.StepID))
					return true;

			return false;
		}

		/// <summary>Whether the game stands in this quest range; Adventure Mode counts the whole campaign as done.</summary>
		public bool IsInQuestRange(int rangeSno) =>
			rangeSno > 0 && DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.QuestRange].TryGetValue(rangeSno, out var asset) && asset.Data is QuestRange range &&
			(Game.CurrentAct == 3000 ? IsOpenInAdventureMode(range) : IsInQuestRange(range));

		public bool HasReachedStep(int questSno, int step) => RangeStarted(questSno, step);

		public int PreviousQuest => Game.CurrentQuest == -1 ? -1
			: Quests.Where(quest => quest.Value.NextQuest == Game.CurrentQuest).Select(quest => quest.Key).FirstOrDefault(-1);

		// Whether the current quest has already waited for this conversation, or, until the current quest begins, the previous one.
		public bool IsRecentQuestConversation(int snoConversation) =>
			HasWaitedFor(Game.CurrentQuest, snoConversation) || Game.CurrentStep == -1 && HasWaitedFor(PreviousQuest, snoConversation);

		private bool HasWaitedFor(int questSno, int snoConversation)
		{
			if (!DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(questSno, out var asset) || asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.Quest quest) return false;
			return RangeEnded(questSno, -1) && WaitsFor(quest.QuestUnassignedStep) ||
				quest.QuestSteps.Any(step => RangeEnded(questSno, step.ID) && WaitsFor(step));

			bool WaitsFor(IQuestStep step) => step.StepObjectiveSets.Any(set => set.StepObjectives.Any(objective =>
				objective.ObjectiveType == QuestStepObjectiveType.HadConversation && objective.SNOName1.Id == snoConversation));
		}

		/// <summary>As HasReachedStep; a step our script leaves out counts from the first step after it in the game data.</summary>
		public bool HasReachedDataStep(int questSno, int step) => HasReachedStep(questSno, step) ||
			step > 0 && Quests.TryGetValue(questSno, out var quest) && !quest.Steps.ContainsKey(step) &&
			DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(questSno, out var asset) &&
			asset.Data is DiIiS_NA.Core.MPQ.FileFormats.Quest data &&
			data.QuestSteps.SkipWhile(s => s.ID != step).Skip(1).Any(s => HasReachedStep(questSno, s.ID));

		private bool RangeStarted(int questSno, int step)
		{
			if (questSno == -1) return true;
			if (Quests.TryGetValue(questSno, out var quest))
				return step switch
				{
					-3 => quest.Completed,
					-1 => quest.Completed || Game.CurrentQuest == questSno || quest.Steps.Values.Any(s => s.Completed),
					_ => HasCompletedStep(quest, step) || IsCurrentStep(questSno, step),
				};

			return (step == -1 || step == -3 && Game.CurrentAct != 3000) &&
				(Game.ActOfCampaignQuest(questSno) is not { } act || act < Game.CurrentAct);
		}

		private bool RangeEnded(int questSno, int step)
		{
			if (questSno == -1) return false;
			if (Quests.TryGetValue(questSno, out var quest))
				return step switch
				{
					-3 => quest.Completed && quest.NextQuest != -1,
					-1 => quest.Completed || quest.Steps.TryGetValue(-1, out var unassigned) && unassigned.Completed,
					_ => HasCompletedStep(quest, step),
				};

			return Game.CurrentAct != 3000 && Game.ActOfCampaignQuest(questSno) is { } act && act < Game.CurrentAct;
		}

		private static bool HasCompletedStep(QuestRegistry.Quest quest, int step) =>
			quest.Steps.TryGetValue(step, out var questStep) && (quest.Completed || questStep.Completed);

		private bool IsCurrentStep(int questSno, int step) => Game.CurrentQuest == questSno && Game.CurrentStep == step &&
			Quests[questSno].Steps.ContainsKey(step);

		public void RevealQuestProgress()
		{
			foreach (var player in Game.Players.Values)
			{
				player.InGameClient.SendMessage(new QuestUpdateMessage()
				{
					snoQuest = Game.CurrentQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentStep,
					DisplayButton = true,
					Failed = false
				});
			}
		}

		public void RevealSideQuestProgress()
		{
			foreach (var player in Game.Players.Values)
			{
				player.InGameClient.SendMessage(new QuestUpdateMessage()
				{
					snoQuest = Game.CurrentSideQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentSideStep,
					DisplayButton = true,
					Failed = false
				});
			}
		}

		public void SaveQuestProgress(bool questCompleted)
		{
			if (Game.CurrentActEnum == ActEnum.OpenWorld) return;
			int act = CurrentAct, quest = Game.CurrentQuest, step = Game.CurrentStep;
			var completedSteps = Quests[quest].Steps.Where(s => s.Value.Completed).Select(s => s.Key).ToHashSet();
			int savedQuest = quest, savedStep = step;
			if (questCompleted && Quests[quest].NextQuest != -1 && Quests.ContainsKey(Quests[quest].NextQuest))
			{
				savedQuest = Quests[quest].NextQuest;
				savedStep = -1;
			}
			Game.BroadcastPlayers((client, player) =>
			{
				var dbToon = player.Toon.DbToon;
				// Queued under the lock: ResetCampaignProgress holds it while it writes out the queue and deletes the history.
				lock (dbToon)
				{
					dbToon.CurrentAct = act;
					dbToon.CurrentQuestId = savedQuest;
					dbToon.CurrentQuestStepId = savedStep;
					Game.GameDbSession.SessionUpdate(dbToon);
					Game.GameDbSession.Enqueue(session =>
					{
						var history = session.QueryOver<DBQuestHistory>()
							.Where(h => h.DBToon.Id == dbToon.Id && h.QuestId == quest).List().FirstOrDefault();
						if (history == null)
							session.Insert(new DBQuestHistory
								{ DBToon = dbToon, QuestId = quest, QuestStep = step, isCompleted = questCompleted });
						else if (questCompleted || completedSteps.Contains(history.QuestStep))
						{
							history.QuestStep = step;
							if (questCompleted) history.isCompleted = true;
							session.Update(history);
						}
					}, null, typeof(DBQuestHistory));
				}
			});
		}
	}

	public class Bounty
	{
		public QuestManager QuestManager { get; set; }
		public int BountySNOid { get; set; }
		public BountyData.ActT Act { get; set; }
		public BountyData.BountyType Type { get; set; }
		public int LevelArea { get; set; }
		public WorldSno World { get; set; }
		public bool PortalSpawned = false;
		public bool SubsceneSpawned = false;
		public int Target { get; set; }
		public bool TargetKilled = false;
		public bool TargetSpawned = false;
		public int TargetTaskId { get; set; }
		public int AdditionalTaskId { get; set; }
		public int AdditionalTargetCounter { get; set; }
		public int AdditionalTargetNeed { get; set; }
		public List<int> LevelAreaChecks { get; set; }
		public bool Finished = false;

		public static Dictionary<int, int> LevelAreaOverrides = new()
		{
			{338602, 377700},
			{271234, 370512},
			{360494, 366169},
			{261758, 368269},
			{93632, 344169},
			{19940, 344169},
			{19941, 344170},
			{1199, 344170},
			{19943, 344170},
			{83264, 154588},
			{19835, 368276},
			{19825, 368276},
			{175330, 53834},
		};
		public void CheckKillMonster(int levelArea)
		{
			if (Finished) return;
			if (levelArea == 19943) levelArea = 19780;
			if (Type == BountyData.BountyType.KillUnique && LevelArea == levelArea && AdditionalTargetNeed != AdditionalTargetCounter)
			{
				var Quest = DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[GameServer.Core.Types.SNO.SNOGroup.Quest][BountySNOid];
				AdditionalTargetCounter++;

				foreach (var player in QuestManager.Game.Players.Values)
					player.InGameClient.SendMessage(new QuestCounterMessage()
					{
						snoQuest = BountySNOid,
						snoLevelArea = LevelArea,
						StepID = 4,
						TaskIndex = 0,
						Counter = AdditionalTargetCounter,
						Checked = AdditionalTargetNeed == AdditionalTargetCounter ? 1 : 0,
					});
			}
		}
		public void CheckKill(int snoId, int levelArea, WorldSno world)
		{

			if (Finished) return;
			if (Type == BountyData.BountyType.KillBoss && Target == snoId)
			{
				Complete();
			}
			if (Type == BountyData.BountyType.KillUnique && (LevelArea == levelArea || (LevelAreaOverrides.ContainsKey(levelArea) && LevelAreaOverrides[levelArea] == LevelArea)))
			{
				AdditionalTargetCounter++;
				foreach (var player in QuestManager.Game.Players.Values)
				{
					List<GameServer.GSSystem.MapSystem.Scene> scenes = new List<GameServer.GSSystem.MapSystem.Scene>();
					int monsterCount = 0;
					foreach (var scene in QuestManager.Game.GetWorld(world).Scenes.Values)
						if (!scene.SceneSNO.Name.ToLower().Contains("filler"))
							if (scene.Specification.SNOLevelAreas[0] == LevelArea || scene.Specification.SNOLevelAreas[0] == levelArea)
							{
								scenes.Add(scene);
								foreach (var act in scene.Actors)
									if (act is Monster)
										monsterCount++;
							}

					player.InGameClient.SendMessage(new QuestCounterMessage()
					{
						snoQuest = BountySNOid,
						snoLevelArea = LevelArea,
						StepID = 4,
						TaskIndex = AdditionalTaskId,
						Counter = AdditionalTargetCounter,
						Checked = (AdditionalTargetNeed <= AdditionalTargetCounter) ? 1 : 0
					});
					if (monsterCount < AdditionalTargetCounter + 20 && scenes.Count > 0 &&
					    GameServer.GSSystem.GeneratorsSystem.SpawnGenerator.Spawns.TryGetValue(LevelArea, out var spawns) && spawns.Melee.Count > 0)
					{
						while (monsterCount < AdditionalTargetCounter + 20)
						{
							GameServer.Core.Types.Math.Vector3D scenePoint = scenes.PickRandom().Position;
							GameServer.Core.Types.Math.Vector3D point = null;
							for (var attempt = 0; attempt < 50 && point == null; attempt++)
							{
								var candidate = new GameServer.Core.Types.Math.Vector3D(scenePoint.X + RandomHelper.Next(0, 240), scenePoint.Y + RandomHelper.Next(0, 240), scenePoint.Z);
								if (QuestManager.Game.GetWorld(world).CheckLocationForFlag(candidate, Scene.NavCellFlags.AllowWalk))
									point = candidate;
							}
							if (point != null)
								QuestManager.Game.GetWorld(world).SpawnMonster((ActorSno)spawns.Melee.PickRandom(), point);
							monsterCount++;
						}
					}
				}
				if (Target == snoId)
				{
					TargetKilled = true;
					foreach (var player in QuestManager.Game.Players.Values)
						player.InGameClient.SendMessage(new QuestCounterMessage()
						{
							snoQuest = BountySNOid,
							snoLevelArea = LevelArea,
							StepID = 4,
							TaskIndex = TargetTaskId,
							Counter = 1,
							Checked = 1
						});
				}
				if (!TargetSpawned)
					if (QuestManager.Game.GetWorld(world).GetActorBySNO((ActorSno)Target) == null)
					{
						List<GameServer.GSSystem.MapSystem.Scene> scenes = new List<GameServer.GSSystem.MapSystem.Scene>();
						foreach (var scene in QuestManager.Game.GetWorld(world).Scenes.Values)
						{
							if (!scene.SceneSNO.Name.ToLower().Contains("filler"))
								if (scene.Specification.SNOLevelAreas[0] == LevelArea)
									scenes.Add(scene);
						}

						// Some scenes have no walkable ground. If no spot is found, the next kill tries again.
						GameServer.Core.Types.Math.Vector3D point = null;
						for (var attempt = 0; attempt < 200 && point == null && scenes.Count > 0; attempt++)
						{
							var corner = scenes.PickRandom().Position;
							var candidate = new GameServer.Core.Types.Math.Vector3D(corner.X + RandomHelper.Next(0, 240), corner.Y + RandomHelper.Next(0, 240), corner.Z);
							if (QuestManager.Game.GetWorld(world).CheckLocationForFlag(candidate, Scene.NavCellFlags.AllowWalk))
								point = candidate;
						}
						if (point != null)
						{
							QuestManager.Game.GetWorld(world).SpawnMonster((ActorSno)Target, point);
							TargetSpawned = true;
						}
					}

				if (AdditionalTargetNeed <= AdditionalTargetCounter && TargetKilled)
					Complete();
			}
			if (Type == BountyData.BountyType.ClearDungeon && World == world)
			{
				if (QuestManager.Game.WorldCleared(world))
					Complete();
			}
		}

		public void CheckLevelArea(int snoId)
		{
			if (Finished) return;
			if (LevelAreaChecks.Contains(snoId))
			{
				foreach (var player in QuestManager.Game.Players.Values)
					player.InGameClient.SendMessage(new QuestCounterMessage()
					{
						snoQuest = BountySNOid,
						snoLevelArea = LevelArea,
						StepID = 4,
						TaskIndex = LevelAreaChecks.IndexOf(snoId),
						Counter = 1,
						Checked = 1
					});
			}
		}

		public void Complete()
		{
			var rewardStep = QuestRewards.BountyStep(BountySNOid);
			foreach (var player in QuestManager.Game.Players.Values)
			{
				player.InGameClient.SendMessage(new QuestUpdateMessage()
				{
					snoQuest = BountySNOid,
					snoLevelArea = LevelArea,
					StepID = 3,
					DisplayButton = true,
					Failed = false
				});
				QuestRewards.Grant(player, BountySNOid, rewardStep, true);
				player.RecordEventReward(BountySNOid);
				GameServer.ClientSystem.GameServer.GSBackend.GrantCriteria(player.Toon.GameAccount.PersistentID, 3367569);
				player.Toon.TotalBounties++;
				player.UpdateAchievementCounter(412, 1);
			}
			Finished = true;
			if (++QuestManager.Game.BountiesCompleted[Act] == 5)
			{
				switch (Act)
				{
					case BountyData.ActT.A1:
						QuestManager.LaunchSideQuest(356988, true);
						break;
					case BountyData.ActT.A2:
						QuestManager.LaunchSideQuest(356994, true);
						break;
					case BountyData.ActT.A3:
						QuestManager.LaunchSideQuest(356996, true);
						break;
					case BountyData.ActT.A4:
						QuestManager.LaunchSideQuest(356999, true);
						break;
					case BountyData.ActT.A5:
						QuestManager.LaunchSideQuest(357001, true);
						break;
				}
			}
		}
	}
}
