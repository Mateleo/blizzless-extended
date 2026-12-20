using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using D3.Quests;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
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

		/// <summary>
		/// Creates a new QuestManager and attaches it to a game. Quests are are share among all players in a game
		/// </summary>
		/// <param name="game">The game is used to broadcast game messages to</param>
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
				.GroupBy(bounty => bounty.BountyData0.LeveAreaSNO0)//b.QuestSteps.SelectMany(s => s.StepObjectiveSets).SelectMany(s => s.StepObjectives).Single(o => o.ObjectiveType == Mooege.Common.MPQ.FileFormats.QuestStepObjectiveType.KillAny).SNOName1.Id)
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

		private readonly struct Rewards
		{
			public int Experience { get; }
			public int Gold { get; }

			public Rewards(int experience, int gold)
			{
				Experience = experience;
				Gold = gold;
			}
			
			public Rewards(float experience, float gold) : this((int) Math.Floor(experience), (int) Math.Floor(gold)) {}
		}

		private Rewards GetCurrentQuestRewards() =>
			new Rewards(Quests[Game.CurrentQuest].RewardXp, Quests[Game.CurrentQuest].RewardGold);
		/// <summary>
		/// Advances a quest by a step
		/// </summary>
		/// <param name="snoQuest">snoID of the quest to advance</param>                               
		public void Advance()
		{
			int oldQuest = Game.CurrentQuest;
			int oldStep = Game.CurrentStep;
			Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Completed = true;
			Game.CurrentStep = Quests[Game.CurrentQuest].Steps[Game.CurrentStep].NextStep;
			Game.QuestProgress.QuestTriggers.Clear();
			ClearQuestMarker();
			try
			{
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
				Quests[Game.CurrentQuest].Completed = true;
				if (!Game.Empty)
				{
					SaveQuestProgress(true);
					Logger.QuestInfo(
						$"{Emoji.Known.NextTrackButton} Quest Advance ".StyleAnsi("white") + 
						$"Game #{Game.GameId.StyleAnsi("underline")} " +
						$"from quest {oldQuest.StyleAnsi("turquoise2")}/" +
						$"step {oldStep.StyleAnsi("deeppink4")}" +
						$"to quest {Game.CurrentQuest.StyleAnsi("turquoise2")}/" +
						$"step {Game.CurrentStep.StyleAnsi("deeppink4")}");
					Game.BroadcastPlayers((client, player) =>
					{
						if (Game.IsCurrentOpenWorld) return; // open world quest

						var rewards = GetCurrentQuestRewards();
						player.InGameClient.SendMessage(new QuestStepCompleteMessage()
						{
							QuestStepComplete = QuestStepComplete.CreateBuilder()

								.SetReward(QuestReward.CreateBuilder()
									.SetGoldGranted(rewards.Gold)
									.SetXpGranted((ulong)rewards.Experience)
									.SetSnoQuest(Game.CurrentQuest)
								)
								.SetIsQuestComplete(true)
								.Build()
						});
						player.InGameClient.SendMessage(
							new GameServer.MessageSystem.Message.Definitions.Base.
								FloatingAmountMessage()
								{
									Place = new WorldPlace()
									{
										Position = player.Position,
										WorldID = player.World.DynamicID(player),
									},

									Amount = rewards.Experience,
									Type = GameServer.MessageSystem.Message.Definitions.Base
										.FloatingAmountMessage.FloatType.Experience,
								});
						player.InGameClient.SendMessage(
							new GameServer.MessageSystem.Message.Definitions.Base.
								FloatingAmountMessage()
								{
									Place = new WorldPlace()
									{
										Position = player.Position,
										WorldID = player.World.DynamicID(player),
									},

									Amount = rewards.Gold,
									Type = GameServer.MessageSystem.Message.Definitions.Base
										.FloatingAmountMessage.FloatType.Gold,
								});
						player.UpdateExp(rewards.Experience);
						player.Inventory.AddGoldAmount(rewards.Gold);
						player.AddAchievementCounter(74987243307173, (uint)rewards.Gold);
						player.CheckQuestCriteria(Game.CurrentQuest);
					});
				}

				if (Quests[Game.CurrentQuest].NextQuest == -1) return;
				Game.CurrentQuest = Quests[Game.CurrentQuest].NextQuest;
				Game.CurrentStep = -1;
				try
				{
					Quests[Game.CurrentQuest].Steps[Game.CurrentStep].OnAdvance.Invoke();
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "Advance() exception caught:");
				}

				//Пока только для одного квеста
				//	if (this.Game.CurrentQuest != 72221)
				//		if (this.Game.CurrentStep != -1)
				Advance();
			}

			if (!Game.Empty)
			{
				RevealQuestProgress();
				if ((Game.CurrentActEnum != ActEnum.OpenWorld && GameModsConfig.Instance.Quest.AutoSave) ||
				    Quests[Game.CurrentQuest].Steps[Game.CurrentStep].Saveable)
					SaveQuestProgress(false);
			}

			OnQuestProgress();
			AutoSetQuestMarker();
			Logger.Trace(
				$"$[white]$(Advance)$[/]$ Game {Game.GameId} Advanced to quest $[underline white]${Game.CurrentQuest}$[/]$, step $[underline white]${Game.CurrentStep}$[/]$");
		}

		public void SideAdvance()
		{
			if (Game.CurrentSideQuest == -1) return;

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

			RevealSideQuestProgress();

			if (SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep].NextStep == -1 &&
				SideQuests[Game.CurrentSideQuest].Steps[Game.CurrentSideStep] == SideQuests[Game.CurrentSideQuest].Steps.Last().Value)
			{
				SideQuests[Game.CurrentSideQuest].Completed = true;
				Logger.Trace($"$[white]$(Side-Advance)$[/]$ Game {Game.GameId} Side-Advanced to quest {Game.CurrentSideQuest} completed: {SideQuests[Game.CurrentSideQuest].Completed}");

				foreach (var player in Game.Players.Values)
				{
					int xpReward = (int)(SideQuests[Game.CurrentSideQuest].RewardXp * Game.XpModifier);
					int goldReward = (int)(SideQuests[Game.CurrentSideQuest].RewardGold * Game.GoldModifier);

					player.InGameClient.SendMessage(new QuestStepCompleteMessage()
					{
						QuestStepComplete = QuestStepComplete.CreateBuilder()
							
							.SetReward(QuestReward.CreateBuilder()
								.SetGoldGranted(goldReward)
								.SetXpGranted((ulong)xpReward)
								.SetSnoQuest(Game.CurrentSideQuest)
								)
							.SetIsQuestComplete(true)
							.Build()
						//snoQuest = this.Game.CurrentSideQuest,
						//isQuestComplete = true,
						//rewardXp = xpReward,
						//rewardGold = goldReward
					}) ;
					player.UpdateExp(xpReward);
					player.Inventory.AddGoldAmount(goldReward);

					player.AddAchievementCounter(74987243307173, (uint)goldReward);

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
			if (stepId == -1)
				stepId = quest.Steps[-1].NextStep;
			// Saves made at quest completion can name the terminal step, which Advance
			// immediately replaces with the next quest's first playable step.
			if (quest.NextQuest != -1 && quest.Steps.TryGetValue(stepId, out var step) && step.NextStep == -1 &&
				Quests.TryGetValue(quest.NextQuest, out var nextQuest))
			{
				snoQuest = quest.NextQuest;
				stepId = nextQuest.Steps[-1].NextStep;
			}
			int cycle = 0;
			while (!(Game.CurrentQuest == snoQuest && Game.CurrentStep == stepId) && Game.Working) //adjusting completed quests
			{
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

		public void LaunchQuestTimer(int questId, float duration, Action<int> onDone, int masterId = 0)
		{
			Game.BroadcastPlayers((client, player) =>
			{
				player.InGameClient.SendMessage(new QuestMeterMessage()
				{
					snoQuest = questId,
					annMeter = masterId,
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
						annMeter = masterId,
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


		/// <summary>
		/// Call this, to trigger quest progress if a certain event has occured
		/// </summary>
		/// 
		public void NotifyQuest(int value, bool complete)
		{
			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentStep,
					TaskIndex = 0,
					Counter = value,
					Checked = complete ? 1 : 0,
				});
		}

		public void NotifySideQuest(int value, bool complete)
		{
			foreach (var player in Game.Players.Values)
				player.InGameClient.SendMessage(new QuestCounterMessage()
				{
					snoQuest = Game.CurrentSideQuest,
					snoLevelArea = -1,
					StepID = Game.CurrentSideStep,
					TaskIndex = 0,
					Counter = value,
					Checked = complete ? 1 : 0,
				});
		}

		/// <summary>
		/// Call this, to trigger quest progress in bonus objectives for certain event occured
		/// </summary>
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

		/// <summary>Actors in <paramref name="world"/> that the current step's triggers point at:
		/// actors to use, NPCs to talk to, and portals into a level area the step asks to enter.</summary>
		IEnumerable<Actor> QuestMarkerTargets(DiIiS_NA.GameServer.GSSystem.MapSystem.World world)
		{
			foreach (var (sno, trigger) in Game.QuestProgress.QuestTriggers.ToArray())
			{
				IEnumerable<Actor> targets = trigger.TriggerType switch
				{
					QuestStepObjectiveType.InteractWithActor => world.GetActorsBySNO((ActorSno)sno).Where(a => a.Visible),
					QuestStepObjectiveType.HadConversation => world.Actors.Values.Where(a => a.Visible && a is InteractiveNPC npc
						&& npc.Conversations.Any(c => c.ConversationSNO == sno)).Take(1),
					// A closed door hides the portal behind it until it opens (the Ancient Waterway grate): mark it anyway.
					QuestStepObjectiveType.EnterLevelArea => world.Portals.Where(p => p.Destination?.DestLevelAreaSNO == sno && !p.Hidden &&
						(p.Visible || world.Actors.Values.Any(a => a is DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Door { isOpened: false } d && d.Hides(p)))),
					_ => Enumerable.Empty<Actor>()
				};
				foreach (var actor in targets) yield return actor;
			}
		}

		static MapMarkerInfoMessage QuestMarker(int index, DiIiS_NA.GameServer.Core.Types.Math.Vector3D position, uint worldId, bool active) => new()
		{
			HashedName = QuestMarkerHashes[index],
			Place = new WorldPlace { Position = position, WorldID = worldId },
			ImageInfo = active ? 81058 : -1,
			Label = -1,
			snoStringList = -1,
			snoKnownActorOverride = -1,
			snoQuestSource = -1,
			Image = -1,
			Active = active,
			CanBecomeArrow = true,
			RespectsFoW = false,
			IsPing = true,
			PlayerUseFlags = 0
		};

		/// <summary>Shows <paramref name="player"/> the current step's markers in their world and clears the rest.</summary>
		public void SetQuestMarkers(Player player)
		{
			if (player.World == null || player.InGameClient == null) return;
			var world = player.World;
			var i = 0;
			foreach (var actor in QuestMarkerTargets(world).Take(MaxQuestMarkers))
				player.InGameClient.SendMessage(QuestMarker(i++, actor.Position, world.GlobalID, true));
			for (; i < MaxQuestMarkers; i++)
				player.InGameClient.SendMessage(QuestMarker(i, player.Position, world.GlobalID, false));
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
					plr.InGameClient.SendMessage(QuestMarker(i, plr.Position, plr.World.GlobalID, false));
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
			//this.Game.CurrentQuest;
			//this.Game.CurrentStep;

			joinedPlayer.InGameClient.SendMessage(new QuestUpdateMessage()
			{
				snoQuest = Game.CurrentQuest,
				snoLevelArea = -1,
				StepID = Game.CurrentStep,
				DisplayButton = true,
				Failed = false
			});
		}

		public bool IsDone(int snoQuest) => Quests.ContainsKey(snoQuest) && Quests[snoQuest].Completed;

		/// <summary>
		/// Artisans are unlocked for the players present when the campaign reaches their step. A player who joins
		/// later, or a game started past that step, would otherwise never see them (#69).
		/// </summary>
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

		public bool IsInQuestRange(QuestRange range)
		{
			if (range.Header.SNOId == 312431) return (Game.CurrentAct == 3000);
			if (range.Header.SNOId == 214766) return true; 

			foreach (var rangeEntry in range.Enitys)
				if (rangeEntry != null && RangeStarted(rangeEntry.Start.SNOQuest, rangeEntry.Start.StepID) &&
				    !RangeEnded(rangeEntry.End.SNOQuest, rangeEntry.End.StepID))
					return true;

			return false;
		}

		/// <summary>
		/// Whether the start of a quest range is behind us. No quest means always. Step -1 is the quest's unassigned
		/// step, so it means the quest has started, not that the range always has.
		/// </summary>
		private bool RangeStarted(int questSno, int step)
		{
			if (questSno == -1) return true;
			if (Quests.TryGetValue(questSno, out var quest))
				return step == -1
					? quest.Completed || Game.CurrentQuest == questSno || quest.Steps.Values.Any(s => s.Completed)
					: HasCompletedStep(quest, step) || IsCurrentStep(questSno, step);

			// Quests holds the current act only: the quests of an earlier act are done, those of a later one unknown.
			// Adventure Mode (act 3000) has the whole campaign behind it.
			return step == -1 && (Game.ActOfCampaignQuest(questSno) is not { } act || act < Game.CurrentAct);
		}

		/// <summary>
		/// Whether the end of a quest range is behind us. No quest means never. Step -3 is the quest's completion and
		/// step -1 its unassigned step, which ends when the quest gives its first objective.
		/// </summary>
		private bool RangeEnded(int questSno, int step)
		{
			if (questSno == -1) return false;
			if (Quests.TryGetValue(questSno, out var quest))
				return step switch
				{
					// The last quest of an act completes while the hero still stands in that act: its hub stays open.
					-3 => quest.Completed && quest.NextQuest != -1,
					-1 => quest.Completed || quest.Steps.TryGetValue(-1, out var unassigned) && unassigned.Completed,
					_ => HasCompletedStep(quest, step),
				};

			return step is -3 or -1 && Game.CurrentAct != 3000 && Game.ActOfCampaignQuest(questSno) is { } act && act < Game.CurrentAct;
		}

		private static bool HasCompletedStep(QuestRegistry.Quest quest, int step) =>
			quest.Steps.TryGetValue(step, out var questStep) && (quest.Completed || questStep.Completed);

		// Rumford's conversation needs the current step, not only the finished ones.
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
			// Adventure mode runs the open-world quest (312429). Saving it replaced the hero's campaign position, and
			// Game Settings > Campaign then showed "!!Missing!! - 312430" instead of the hero's campaign quest.
			if (Game.CurrentActEnum == ActEnum.OpenWorld) return;
			int act = CurrentAct, quest = Game.CurrentQuest, step = Game.CurrentStep;
			var completedSteps = Quests[quest].Steps.Where(s => s.Value.Completed).Select(s => s.Key).ToHashSet();
			// A finished quest is saved at its last step until the next quest saves its own first step. Leaving in
			// between left the hero menu reading every quest as done and offering Act V (#133): name the next quest
			// of this act instead (Quests holds only the current act, so a quest that changes act keeps the old save).
			int savedQuest = quest, savedStep = step;
			if (questCompleted && Quests[quest].NextQuest != -1 && Quests.ContainsKey(Quests[quest].NextQuest))
			{
				savedQuest = Quests[quest].NextQuest;
				savedStep = -1;
			}
			Game.BroadcastPlayers((client, player) =>
			{
				var dbToon = player.Toon.DbToon;
				int campaignResetCount;
				lock (dbToon)
				{
					dbToon.CurrentAct = act;
					dbToon.CurrentQuestId = savedQuest;
					dbToon.CurrentQuestStepId = savedStep;
					campaignResetCount = dbToon.CampaignResetCount;
				}

				Game.GameDbSession.Enqueue(session =>
				{
					lock (dbToon)
					{
						// A save queued before Reset Quests must not recreate old history.
						if (dbToon.CampaignResetCount != campaignResetCount) return;

						session.Update(dbToon);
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
					}
				});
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

		public static Dictionary<int, int> LevelAreaOverrides = new() //first is in-game, second is in-data
		{
			{338602, 377700}, //battlefields of eterntity
			{271234, 370512}, //x1 fortress lv1
			{360494, 366169}, //x1 fortress lv2
			{261758, 368269}, //westm commons
			{93632, 344169}, //southern highlands (bridge)
			{19940, 344169}, //southern highlands
			{19941, 344170}, //northern highlands
			{1199, 344170}, //leoric's hunting grounds
			{19943, 344170}, //leoric's manor courtyard
			{83264, 154588}, //defiled crypt
			{19835, 368276}, //road to Alcarnus
			{19825, 368276}, //Alcarnus
			{175330, 53834}, //ancient path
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
			//435868
			//220789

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
							// the kill can be in an override level area, in a world without the bounty's own level area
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
							// bounded so a scene without walkable ground can't hang the game loop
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
					} // Need additional monster spawn, there are few of them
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

						GameServer.Core.Types.Math.Vector3D scenePoint = scenes.PickRandom().Position;
						GameServer.Core.Types.Math.Vector3D point = null;
						while (true)
						{
							point = new GameServer.Core.Types.Math.Vector3D(scenePoint.X + RandomHelper.Next(0, 240), scenePoint.Y + RandomHelper.Next(0, 240), scenePoint.Z);
							if (QuestManager.Game.GetWorld(world).CheckLocationForFlag(point, Scene.NavCellFlags.AllowWalk))
								break;
						}
						QuestManager.Game.GetWorld(world).SpawnMonster((ActorSno)Target, point);
						TargetSpawned = true;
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
			foreach (var player in QuestManager.Game.Players.Values)
			{
				var xpReward = 1000 * player.Level * (1 + (player.Level / 7)) * QuestManager.Game.XpModifier;
				if (Type == BountyData.BountyType.KillUnique)
					xpReward *= 1.8f;
				if (Type == BountyData.BountyType.ClearDungeon)
					xpReward *= 5f;
				var goldReward = 10000 * QuestManager.Game.GoldModifier;
				player.InGameClient.SendMessage(new QuestUpdateMessage()
				{
					snoQuest = BountySNOid,
					snoLevelArea = LevelArea,
					StepID = 3,
					DisplayButton = true,
					Failed = false
				});
				player.InGameClient.SendMessage(new QuestStepCompleteMessage()
				{
					QuestStepComplete = QuestStepComplete.CreateBuilder()
						.SetIsQuestComplete(true)
						.SetReward(QuestReward.CreateBuilder()
							.SetSnoQuest(BountySNOid)
							.SetXpGranted((ulong)xpReward)
							.SetGoldGranted((int)goldReward)
							.Build()
							).Build()
				});
				// The bounty criteria counts every bounty, so it skips Player.GrantCriteria, which reports a criteria once a game (#23).
				GameServer.ClientSystem.GameServer.GSBackend.GrantCriteria(player.Toon.GameAccount.PersistentID, 3367569);
				// Increase for the completion of the assignment.
				player.UpdateExp((int)xpReward);
				player.Inventory.AddGoldAmount((int)goldReward);
				player.Toon.TotalBounties++;
				player.UpdateAchievementCounter(412, 1);
			}
			Finished = true;
			if (++QuestManager.Game.BountiesCompleted[Act] == 5)
			{
				switch (Act)
				{
					case BountyData.ActT.A1:
						QuestManager.LaunchSideQuest(356988, true); //x1_AdventureMode_BountyTurnin_A1
						break;
					case BountyData.ActT.A2:
						QuestManager.LaunchSideQuest(356994, true); //x1_AdventureMode_BountyTurnin_A2
						break;
					case BountyData.ActT.A3:
						QuestManager.LaunchSideQuest(356996, true); //x1_AdventureMode_BountyTurnin_A3
						break;
					case BountyData.ActT.A4:
						QuestManager.LaunchSideQuest(356999, true); //x1_AdventureMode_BountyTurnin_A4
						break;
					case BountyData.ActT.A5:
						QuestManager.LaunchSideQuest(357001, true); //x1_AdventureMode_BountyTurnin_A5
						break;
				}
			}
		}
	}
}
