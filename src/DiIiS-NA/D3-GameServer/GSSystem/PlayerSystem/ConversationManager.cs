using System;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using System.Collections.Concurrent;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Platinum;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	public class Conversation
	{
		Logger Logger = new Logger("Conversation");
		public event EventHandler ConversationEnded;

		public int ConvPiggyBack
		{
			get { return asset.snoConvPiggyback; }
		}

		public int SNOId = -1;

		public ConversationTypes ConversationType
		{
			get { return asset.ConversationType; }
		}

		private DiIiS_NA.Core.MPQ.FileFormats.Conversation asset
		{
			get
			{
				return (DiIiS_NA.Core.MPQ.FileFormats.Conversation)MPQStorage.Data.Assets[SNOGroup.Conversation][SNOId]
					.Data;
			}
		}

		private readonly System.Collections.Generic.List<ConversationTreeNode> lines;
		private int LineIndex = 0;
		private Player player;
		private ConversationManager manager;
		private readonly ActorSystem.Actor speakerOverride;
		private readonly bool requirePresentSpeakers;
		private readonly string source;
		private int currentUniqueLineID;
		private int startTick = 0;
		private ConversationTreeNode currentLineNode = null;
		private readonly System.Collections.Generic.List<ActorSystem.Actor> standIns = new();
		private int endTick = 0;
		private ActorSystem.Actor lineSpeaker;
		private bool ended;

		// A bark is a bubble over its speaker; the other types are dialogs, which only end by themselves.
		private bool IsBark => ConversationType is ConversationTypes.AmbientFloat or ConversationTypes.AmbientGossip
			or ConversationTypes.GlobalFloat;

		internal bool IsBarkOf(ActorSystem.Actor actor) => IsBark && lineSpeaker == actor;

		internal bool IsDialogOf(ActorSystem.Actor actor) => !IsBark && lineSpeaker == actor;

		private int GetDuration() =>
			currentLineNode.DisplayTime((int)manager.ClientLanguage, player.Toon.VoiceClassId, player.Toon.Gender == 0 ? 0 : 1);

		private ActorSystem.Actor GetSpeaker(Speaker speaker)
		{
			switch (speaker)
			{
				case Speaker.AltNPC1:
					return GetActorBySNO((ActorSno)asset.SNOAltNpc1);
				case Speaker.AltNPC2:
					return GetActorBySNO((ActorSno)asset.SNOAltNpc2);
				case Speaker.AltNPC3:
					return GetActorBySNO((ActorSno)asset.SNOAltNpc3);
				case Speaker.AltNPC4:
					return GetActorBySNO((ActorSno)asset.SNOAltNpc4);
				case Speaker.Player:
					return player;
				case Speaker.PrimaryNPC:
					// An escort who speaks lines the data gives to an invisible voice on the way (Kulle's spirit).
					if (requirePresentSpeakers && speakerOverride is ActorSystem.Minion { QuestFollower: true } escort && escort.World == player.World)
						return escort;
					if (speakerOverride != null && speakerOverride.World == player.World &&
						(speakerOverride.SNO == (ActorSno)asset.SNOPrimaryNpc ||
						 speakerOverride is ActorSystem.InteractiveNPC npc && npc.OffersConversation(SNOId)))
						return speakerOverride;
					return GetActorBySNO((ActorSno)asset.SNOPrimaryNpc)
						?? (requirePresentSpeakers && speakerOverride is not (null or ActorSystem.Gizmo) && speakerOverride.World == player.World ? speakerOverride : null);
				case Speaker.EnchantressFollower:
					return player.ActiveHireling is Enchantress en && en.World == player.World ? en : null;
				case Speaker.ScoundrelFollower:
					return player.ActiveHireling is Scoundrel sc && sc.World == player.World ? sc : null;
				case Speaker.TemplarFollower:
					return player.ActiveHireling is Templar tm && tm.World == player.World ? tm : null;
				case Speaker.None:
					return null;
			}

			return null;
		}

		private ActorSystem.Actor SearchFunc(ActorSno sno) => player.World.Actors.Values
			.Where(actor => actor.SNO == sno && actor.IsRevealedToPlayer(player))
			.OrderBy((actor) => PowerMath.Distance2D(actor.Position, player.Position)).FirstOrDefault();

		// The betrayal has its own copies of the cast, and its lines name the usual ones.
		private ActorSystem.Actor Performing(ActorSno sno) => SearchFunc(sno) ?? sno switch
		{
			ActorSno._adria => SearchFunc(ActorSno._adria_event47),
			ActorSno._tyrael_act3 => SearchFunc(ActorSno._tyrael_event47),
			ActorSno._leah_party => SearchFunc(ActorSno._leah_event47),
			ActorSno._leah => SearchFunc(ActorSno._leah_adriacellar) ?? SearchFunc(ActorSno._leah_event47),
			ActorSno._caindungeon => SearchFunc(ActorSno._cain_intro),
			ActorSno._leahrefugeecamp => SearchFunc(ActorSno._leah_in_caldeum_uprising) ?? SearchFunc(ActorSno._leah),
			_ => null
		};

		private uint AltNpcId(int sno) =>
			sno > 0 && Performing((ActorSno)sno) is { } npc ? npc.DynamicID(player) : 0xFFFFFFFF;

		private ActorSystem.Actor GetActorBySNO(ActorSno sno)
		{
			var result = Performing(sno);

			if (result != null)
			{
				return result;
			}

			if (sno == ActorSno._templarnpc)
			{
				return SearchFunc(ActorSno._templarnpc_imprisoned);
			}
			else
			{
				if (requirePresentSpeakers) return null;
				result = SearchFunc(sno);
				if (result == null)
				{
					var standIn = player.World.SpawnMonster(sno,
						new Vector3D(player.Position.X, player.Position.Y, player.Position.Z + 150));
					if (standIn != null) standIns.Add(standIn);
					return standIn;
				}
				else
				{
					result.Reveal(player);
					return result;
				}
			}
		}

		public Conversation(int snoConversation, Player player, ConversationManager manager, ActorSystem.Actor speakerOverride = null, bool requirePresentSpeakers = false, string source = "script",
			System.Collections.Generic.List<ConversationTreeNode> lines = null)
		{
			this.speakerOverride = speakerOverride;
			this.requirePresentSpeakers = requirePresentSpeakers;
			this.source = source;
			SNOId = snoConversation;
			this.lines = lines ?? ConversationTree.Resolve(asset);
			this.player = player;
			this.manager = manager;
		}

		public void Start()
		{
			try
			{
				PlayLine(LineIndex);
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "Conversation {0} failed to start", SNOId);
			}
		}

		public void Stop()
		{
			if (ended) return;
			StopLine(true);
			EndConversation();
		}

		public void UpdateAdvance(int endTick)
		{
			this.endTick = endTick;
		}

		public void Interrupt()
		{
			PlayNextLine(true);
		}

		public void Update(int tickCounter)
		{
			if (ended) return;
			if (endTick > 0 && currentLineNode == null)
				PlayNextLine(false);
			else
			{
				try
				{

					if (currentLineNode != null)
						if (currentLineNode.LineSpeaker != Speaker.Player &&
						    currentLineNode.SpeakerTarget != Speaker.None &&
						    GetSpeaker(currentLineNode.LineSpeaker) is not { IsWalkingScripted: true })
						{
							var speaker1 = GetSpeaker(currentLineNode.LineSpeaker);
							var speaker2 = GetSpeaker(currentLineNode.SpeakerTarget);

							if (speaker1 != null && speaker2 != null && !(speaker1 is Player) && speaker2.Position != speaker1.Position)
							{
								Vector3D translation = speaker2.Position - speaker1.Position;
								Vector2F flatTranslation = new Vector2F(translation.X, translation.Y);

								float facingAngle = flatTranslation.Rotation();
								speaker1.SetFacingRotation(facingAngle);

								player.World.BroadcastIfRevealed(plr => new ACDTranslateFacingMessage
								{
									ActorId = speaker1.DynamicID(plr),
									Angle = facingAngle,
									TurnImmediately = false
								}, speaker1);
							}
						}

					if (tickCounter > endTick)
						PlayNextLine(false);
				}
				catch
				{
					Logger.Trace("Conv error");
					EndConversation();
				}
			}
		}

		public void PlayNextLine(bool interrupt)
		{
			if (ended) return;
			StopLine(interrupt);

			if (lines.Count > LineIndex + 1)
				PlayLine(++LineIndex);
			else
				EndConversation();
		}

		private void EndConversation()
		{
			// An end trigger can start a line that cuts this conversation off while it is still ending.
			if (ended) return;
			ended = true;
			StopGestures();

			player.InGameClient.SendMessage(new EndConversationMessage()
			{
				SNOConversation = asset.Header.SNOId,
				ActorId = player.DynamicID(player),
				Field2 = -1
			});

			if (asset.ConversationType != ConversationTypes.AmbientFloat &&
			    asset.ConversationType != ConversationTypes.GlobalFloat)
				player.CheckConversationCriteria(asset.Header.SNOId);

			Logger.Debug("Handling conversation for Conversation: {0}", SNOId);
			if (player.World.Game.QuestProgress.QuestTriggers.ContainsKey(SNOId))
			{
				var trigger = player.World.Game.QuestProgress.QuestTriggers[SNOId];
				if (trigger.TriggerType == QuestStepObjectiveType.HadConversation)
				{
					try
					{
						trigger.QuestEvent.Execute(player.World);
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			if (player.World.Game.SideQuestProgress.QuestTriggers.ContainsKey(SNOId))
			{
				var trigger = player.World.Game.SideQuestProgress.QuestTriggers[SNOId];
				if (trigger.TriggerType == QuestStepObjectiveType.HadConversation)
				{
					try
					{
						trigger.QuestEvent.Execute(player.World);
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			if (player.World.Game.SideQuestProgress.GlobalQuestTriggers.ContainsKey(SNOId))
			{
				var trigger = player.World.Game.SideQuestProgress.GlobalQuestTriggers[SNOId];
				if (trigger.TriggerType == QuestStepObjectiveType.HadConversation)
				{
					try
					{
						trigger.QuestEvent.Execute(player.World);
						player.World.Game.SideQuestProgress.GlobalQuestTriggers.Remove(SNOId);
					}
					catch (Exception e)
					{
						Logger.WarnException(e, "questEvent()");
					}
				}
			}

			(lineSpeaker as VisionOfAzmodan)?.Fade(player);

			foreach (var standIn in standIns)
				if (standIn.World != null) standIn.Destroy();
			standIns.Clear();

			if (ConversationEnded != null)
				ConversationEnded(this, null);

			if (SNOId == 72817)
			{
				var world = player.World.Game.GetWorld(WorldSno.trout_townattack);
				player.ChangeWorld(world, world.GetStartingPointById(116).Position);
			}

			else if (SNOId == 208400)
			{
				var portal = player.World.Game.GetWorld(WorldSno.trout_town)
					.GetActorBySNO(ActorSno._g_portal_tentacle_trist);
				(portal as WhimsyshirePortal).Open();
			}

			else if (SNOId == 275450)
			{
				player.ShowConfirmation(player.DynamicID(player), (() =>
				{
					var world = player.World.Game.GetWorld(WorldSno.pvp_duel_small_multi);
					player.ChangeWorld(world, world.GetStartingPointById(288).Position);
				}));
			}
			else if (SNOId == 340878)
			{
				var game = player.World.Game;
				if (!game.ActiveNephalemPortal || !game.ActiveNephalemKilledBoss) return;
				game.ActiveNephalemKilledBoss = false;
				var participants = game.Players.Values.Where(p => !game.NephalemGreater ||
					game.RiftHeroes.Contains((long)p.Toon.PersistentID)).ToArray();
				foreach (var plr in participants)
				{
					if (player.InGameClient.Game.NephalemGreater)
					{
						var personalBest = plr.RecordGreaterRift();
						plr.Attributes[GameAttributes.Jewel_Upgrades_Max] = 0;
						plr.Attributes[GameAttributes.Jewel_Upgrades_Bonus] = 0;
						plr.Attributes[GameAttributes.Jewel_Upgrades_Used] = 0;
						plr.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] = -1;
						plr.Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] = false;
						plr.Attributes.BroadcastChangedIfRevealed();

						plr.InGameClient.SendMessage(new QuestCounterMessage()
						{
							snoQuest = 0x00052654,
							snoLevelArea = 0x000466E2,
							StepID = 46,
							TaskIndex = 0,
							Checked = 1,
							Counter = 1
						});
						plr.InGameClient.SendMessage(new QuestUpdateMessage()
						{
							snoQuest = 0x00052654,
							snoLevelArea = 0x000466E2,
							StepID = 5,
							DisplayButton = true,
							Failed = false
						});

						plr.InGameClient.SendMessage(new DungeonFinderClosingMessage()
						{
							Field0 = 26396,
							Field1 = 0
						});
						var rewards = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19741].Data).Experience[plr.Level - 1];
						var xp = (long)(rewards.QuestRewardTier7 * game.GreaterRiftRow.XPMod);
						var gold = (int)(rewards.QuestRewardGoldTier6 * game.GreaterRiftRow.GoldMod);
						plr.InGameClient.SendMessage(new GenericBlobMessage(Opcodes.RiftEndScreenInfoBlobMessage)
						{
							Data = D3.GameMessage.RiftEndScreenInfo.CreateBuilder()
								.SetNewPersonalBest(personalBest)
								.SetSuccess(game.GreaterRiftTimed)
								.SetIsFromCheat(false)
								.SetRiftTier(plr.InGameClient.Game.NephalemGreaterLevel + 1)
								.AddRangeParticipantGameAccounts(participants.Select(p => D3.OnlineService.GameAccountHandle.CreateBuilder()
									.SetId((uint)p.Toon.GameAccount.BnetEntityId.Low).SetProgram(17459).SetRegion(1).Build()))
								.SetGoldReward(gold)
								.SetXpReward(xp)
								.SetCompletionTimeMs(900 * 1000 - plr.InGameClient.Game.LastTieredRiftTimeout * 1000)
								.SetBannerConfiguration(plr.Toon.GameAccount.BannerConfigurationField.Value)
								.Build().ToByteArray()

						});

						plr.InGameClient.SendMessage(new PlatinumAwardedMessage
						{
							CurrentPlatinum = plr.InGameClient.BnetClient.Account.GameAccount.Platinum,
							PlatinumIncrement = 5
						});

						plr.InGameClient.BnetClient.Account.GameAccount.Platinum += 5;
						plr.UpdateExp(xp);
						plr.Inventory.AddGoldAmount(gold);
						plr.Toon.TotalRifts++;

					}
					else
					{
						plr.InGameClient.SendMessage(new QuestCounterMessage()
						{
							snoQuest = 0x00052654,
							snoLevelArea = 0x000466E2,
							StepID = 10,
							TaskIndex = 0,
							Checked = 1,
							Counter = 1
						});
						plr.InGameClient.SendMessage(new QuestUpdateMessage()
						{
							snoQuest = 0x00052654,
							snoLevelArea = 0x000466E2,
							StepID = 5,
							DisplayButton = true,
							Failed = false
						});
						GameSystem.QuestRewards.Grant(plr, 0x00052654, 10, true, platinum: 1);

						plr.InGameClient.SendMessage(new PlatinumAwardedMessage
						{
							CurrentPlatinum = plr.InGameClient.BnetClient.Account.GameAccount.Platinum,
							PlatinumIncrement = 1
						});
						plr.InGameClient.BnetClient.Account.GameAccount.Platinum += 1;

						plr.Toon.TotalRifts++;

						plr.GrantCriteria(74987243379080);
						if (plr.InGameClient.Game.Difficulty >= 2)
						{
							plr.GrantCriteria(74987250579270);
							if (plr.InGameClient.Game.Difficulty >= 3)
								plr.GrantCriteria(74987247265988);
						}
					}

					plr.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage)
					{
						Field0 = 0
					});

					plr.InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent)
					{
						Field0 = 0
					});
				}

				GameSystem.Rifts.Reset(game, participants);
			}

		}

		private void StopLine(bool interrupted)
		{
			player.InGameClient.SendMessage(new StopConvLineMessage()
			{
				PlayLineParamsId = currentUniqueLineID,
				Interrupt = interrupted,
			});
		}

		private void PlayLine(int lineIndex)
		{
			while (lineIndex < lines.Count)
			{
				var root = lines[lineIndex];
				if (root.ConvNodeType == 6)
				{
					if (GetSpeaker(root.LineSpeaker) == null || root.ChildNodes == null || root.ChildNodes.Count == 0)
					{
						lineIndex++;
						LineIndex = lineIndex;
						continue;
					}
					var child = root.ChildNodes.FirstOrDefault(c => c.ConvNodeType == 3) ?? root.ChildNodes[0];
					currentLineNode = child.ConvNodeType == 4 ? ConversationTree.PickLine(child.ChildNodes) : child;
				}
				else if (root.ConvNodeType == 4)
					currentLineNode = ConversationTree.PickLine(root.ChildNodes);
				else
					currentLineNode = root;

				var speaker = GetSpeaker(currentLineNode.LineSpeaker);
				if (speaker == null)
				{
					Logger.Debug("Conversation {0}: no {1} to say line {2}.", SNOId, currentLineNode.LineSpeaker, currentLineNode.LineID);
					lineIndex++;
					LineIndex = lineIndex;
					continue;
				}
				PlayResolvedLine(lineIndex, speaker);
				return;
			}

			currentLineNode = null;
			EndConversation();
		}

		private void PlayResolvedLine(int lineIndex, ActorSystem.Actor speaker)
		{
			// The client stacks a speaker's bubbles, so the old bark has to end before its speaker's next line.
			manager.EndBarks(speaker, this);
			if (ended) return; // by an end trigger of the bark just cut off
			var beginsToSpeak = lineSpeaker != speaker;
			if (beginsToSpeak) StopGestures();
			lineSpeaker = speaker;

			currentUniqueLineID = manager.GetNextUniqueLineID();
			if (!speaker.IsRevealedToPlayer(player))
				speaker.Reveal(player);

			var duration = GetDuration();
			startTick = player.World.Game.TickCounter;
			endTick = startTick + duration;

			GameSystem.PilotTrace.OnConversation(player, SNOId, speaker, asset.ConversationType.ToString(), source);

			player.InGameClient.SendMessage(new PlayConvLineMessage()
			{
				ActorID = speaker.DynamicID(player),
				Field1 = new[]
				{
					player.DynamicID(player),
					asset.SNOPrimaryNpc != -1
						? GetSpeaker(Speaker.PrimaryNPC)?.DynamicID(player) ?? 0xFFFFFFFF
						: 0xFFFFFFFF,
					AltNpcId(asset.SNOAltNpc1), AltNpcId(asset.SNOAltNpc2), AltNpcId(asset.SNOAltNpc3), AltNpcId(asset.SNOAltNpc4),
					0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF
				},

				PlayLineParams = new PlayLineParams()
				{
					SNOConversation = asset.Header.SNOId,
					SpeakingPlayerIndex = player.PlayerIndex,
					Zoom = false,
					FirstLine = lineIndex == 0,
					Hostiile = false,
					PlayerInitiated = true,
					LineID = currentLineNode.LineID,
					Speaker = currentLineNode.LineSpeaker,
					LineGender = -1,
					AudioClass = (GameBalance.Class)player.Toon.VoiceClassId,
					Gender = (player.Toon.Gender == 0) ? VoiceGender.Male : VoiceGender.Female,
					TextClass = currentLineNode.LineSpeaker == Speaker.Player
						? (GameBalance.Class)player.Toon.VoiceClassId
						: GameBalance.Class.None,
					SNOSpeakerActor = (int)speaker.SNO,
					LineFlags = 0x00000000,
					AnimationTag = currentLineNode.AnimationTag,
					Duration = duration,
					Id = currentUniqueLineID,
					Priority = 0x00000000
				},
				Duration = duration,
			});
			// A hero only plays what a line names.
			speaker.GestureTo(player, currentLineNode.AnimationTag, beginsToSpeak && speaker is not Player);
		}

		private void StopGestures()
		{
			if (lineSpeaker is not (null or Player)) lineSpeaker.StopGesturingTo(player);
		}
	}

	public class ConversationManager
	{
		Logger Logger = new Logger("ConversationManager");

		internal enum Language
		{
			Invalid,
			Global,
			enUS,
			enGB,
			enSG,
			esES,
			esMX,
			frFR,
			itIT,
			deDE,
			koKR,
			ptBR,
			ruRU,
			zhCN,
			zTW,
			trTR,
			plPL,
			ptPT
		}

		private Player player;

		private ConcurrentDictionary<int, Conversation> openConversations =
			new ConcurrentDictionary<int, Conversation>();

		private int linesPlayedTotal = 0;

		private readonly ConcurrentDictionary<int, int> _plays = new();

		public int Plays(int snoConversation) => _plays.TryGetValue(snoConversation, out var plays) ? plays : 0;

		internal Language ClientLanguage
		{
			get { return Language.enUS; }
		}

		internal int GetNextUniqueLineID()
		{
			return linesPlayedTotal++;
		}

		public ConversationManager(Player player)
		{
			this.player = player;
		}

		public bool IsAnythingSaid => !openConversations.IsEmpty;

		public bool IsOpen(int snoConversation) => openConversations.ContainsKey(snoConversation);

		public bool IsInDialog(ActorSystem.Actor speaker) => openConversations.Values.Any(c => c.IsDialogOf(speaker));

		internal void EndBarks(ActorSystem.Actor speaker, Conversation next)
		{
			foreach (var pair in openConversations)
				if (pair.Value != next && pair.Value.IsBarkOf(speaker))
					pair.Value.Stop();
		}

		public void StopAll()
		{
			foreach (var pair in openConversations)
				pair.Value.Stop();
		}

		public void Stop(int snoConversation)
		{
			if (openConversations.TryGetValue(snoConversation, out var conversation)) conversation.Stop();
		}

		private readonly struct ScheduledConversation
		{
			public readonly int ConversationSNO;
			public readonly int TriggerTick;
			public readonly Func<bool> Guard;
			public readonly string Source;

			public ScheduledConversation(int conversationSno, int triggerTick, Func<bool> guard, string source)
			{
				ConversationSNO = conversationSno;
				TriggerTick = triggerTick;
				Guard = guard;
				Source = source;
			}
		}

		private readonly ConcurrentQueue<ScheduledConversation> _scheduledQueue = new();
		private readonly System.Collections.Generic.List<ScheduledConversation> _scheduled = new();

		public void Schedule(int snoConversation, int delayTicks, Func<bool> guard = null, string source = "scheduled")
		{
			var now = player.World?.Game?.TickCounter ?? 0;
			_scheduledQueue.Enqueue(new ScheduledConversation(snoConversation, now + Math.Max(0, delayTicks), guard, source));
		}

		public bool StartConversation(int snoConversation, ActorSystem.Actor speakerOverride = null) =>
			StartConversation(snoConversation, speakerOverride, requirePresentSpeakers: false, source: "script");

		public bool StartConversation(int snoConversation, ActorSystem.Actor speakerOverride, bool requirePresentSpeakers, string source = "script")
		{
			if (!MPQStorage.Data.Assets[SNOGroup.Conversation].TryGetValue(snoConversation, out var assetEntry) ||
			    assetEntry.Data is not DiIiS_NA.Core.MPQ.FileFormats.Conversation asset)
			{
				Logger.Warn("Conversation not found: {0}", snoConversation);
				return false;
			}

			var lines = ConversationTree.Resolve(asset);
			if (asset.ConversationType == ConversationTypes.FollowerCallout && !HasAvailableFollowerSpeaker(lines) &&
				!(requirePresentSpeakers && !lines.Any(CallsForFollower)))
				return false;

			if (requirePresentSpeakers && !HasPlayableRootSpeaker(asset, lines, speakerOverride))
				return false;

			if (snoConversation != 131349 && !openConversations.ContainsKey(snoConversation))
			{
#if DEBUG
				Logger.Warn("Conversation started: {0}", snoConversation);
#endif
				Conversation newConversation = new Conversation(snoConversation, player, this, speakerOverride, requirePresentSpeakers, source, lines);
				newConversation.ConversationEnded += new EventHandler(ConversationEnded);
				if (!openConversations.TryAdd(snoConversation, newConversation))
					return false;
				_plays.AddOrUpdate(snoConversation, 1, (_, plays) => plays + 1);

				newConversation.Start();

				#region Conversation start events

				switch (snoConversation)
				{
					case 198199:

						break;
				}

				#endregion
				return true;
			}

			return false;
		}

		private bool HasActiveFollower(Speaker speaker) => speaker switch
		{
			Speaker.TemplarFollower => player.ActiveHireling is Templar t && t.World == player.World,
			Speaker.ScoundrelFollower => player.ActiveHireling is Scoundrel s && s.World == player.World,
			Speaker.EnchantressFollower => player.ActiveHireling is Enchantress e && e.World == player.World,
			_ => false
		};

		private static bool CallsForFollower(ConversationTreeNode node) =>
			node.LineSpeaker is Speaker.TemplarFollower or Speaker.ScoundrelFollower or Speaker.EnchantressFollower ||
			node.ChildNodes != null && node.ChildNodes.Any(CallsForFollower);

		private bool HasAvailableFollowerSpeaker(System.Collections.Generic.List<ConversationTreeNode> lines)
		{
			foreach (var node in lines)
			{
				if (HasActiveFollower(node.LineSpeaker)) return true;
				if (node.ChildNodes != null && node.ChildNodes.Any(c => HasActiveFollower(c.LineSpeaker))) return true;
			}

			return false;
		}

		private bool HasPlayableRootSpeaker(DiIiS_NA.Core.MPQ.FileFormats.Conversation asset,
			System.Collections.Generic.List<ConversationTreeNode> lines, ActorSystem.Actor speakerOverride)
		{
			if (player.World == null)
				return false;

			bool IsAvailable(Speaker sp) => sp switch
			{
				Speaker.Player => true,
				Speaker.TemplarFollower or Speaker.ScoundrelFollower or Speaker.EnchantressFollower => HasActiveFollower(sp),
				Speaker.PrimaryNPC => HasNpcInWorld(asset.SNOPrimaryNpc, speakerOverride),
				Speaker.AltNPC1 => HasNpcInWorld(asset.SNOAltNpc1, null),
				Speaker.AltNPC2 => HasNpcInWorld(asset.SNOAltNpc2, null),
				Speaker.AltNPC3 => HasNpcInWorld(asset.SNOAltNpc3, null),
				Speaker.AltNPC4 => HasNpcInWorld(asset.SNOAltNpc4, null),
				_ => false
			};

			foreach (var node in lines)
			{
				if (node.ConvNodeType == 4 && node.ChildNodes != null)
				{
					if (node.ChildNodes.Any(c => IsAvailable(c.LineSpeaker))) return true;
					continue;
				}
				if (node.ConvNodeType == 6 && node.ChildNodes is not { Count: > 0 }) continue;
				if (IsAvailable(node.LineSpeaker)) return true;
			}

			return false;
		}

		private bool HasNpcInWorld(int snoNpc, ActorSystem.Actor speakerOverride)
		{
			if (speakerOverride != null && speakerOverride.World == player.World &&
			    (speakerOverride.SNO == (ActorSno)snoNpc || speakerOverride is not ActorSystem.Gizmo))
				return true;
			if (snoNpc <= 0 || player.World == null) return false;
			var target = (ActorSno)snoNpc;
			return player.World.Actors.Values.Any(a => a.SNO == target && a.IsRevealedToPlayer(player));
		}

		void ConversationEnded(object sender, EventArgs e)
		{
			Conversation conversation = sender as Conversation;
			Logger.Debug(" (ConversationEnded) Sending a notify with type {0} and value {1}",
				conversation.ConversationType, conversation.SNOId);

			if (player.PlayerIndex == 0)
				switch (conversation.SNOId)
				{
					#region Events after Dialogs

					#region A1-Q3

					case 198292:
						var blacksmithQuest = player.InGameClient.Game.GetWorld(WorldSno.trout_town)
							.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor, true);
						blacksmithQuest.WalkSpeed = 0.33f;
						Vector3D firstPoint = new Vector3D(2905.856f, 2584.807f, 0.5997877f);
						Vector3D secondPoint = new Vector3D(2790.396f, 2611.313f, 0.5997864f);

						var firstfacingAngle =
							ActorSystem.Movement.MovementHelpers.GetFacingAngle(blacksmithQuest, firstPoint);

						var secondfacingAngle =
							ActorSystem.Movement.MovementHelpers.GetFacingAngle(blacksmithQuest, secondPoint);

						blacksmithQuest.Move(firstPoint, firstfacingAngle);

						var listenerKingSkeletons = Task.Delay(3000).ContinueWith(delegate
						{
							blacksmithQuest.Move(secondPoint, secondfacingAngle);
						});
						break;

					#endregion

					#region A1-Q4

					case 168282:
						var wrld = player.InGameClient.Game.GetWorld(WorldSno.a1trdun_level05_templar);
						foreach (var wall in wrld.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door))
							if (wall.Position.Z > -23f)
							{
								wall.PlayAnimation(11, AnimationSno.trdun_cath_bonewall_a_death);
								wall.Attributes[GameAttributes.Deleted_On_Server] = true;
								wall.Attributes[GameAttributes.Could_Have_Ragdolled] = true;
								wall.Attributes.BroadcastChangedIfRevealed();
								wall.Destroy();
							}

						break;
					case 17921:
						var cryptwrld = player.InGameClient.Game.GetWorld(WorldSno.a1trdun_level07);
						foreach (var ghost in cryptwrld.GetActorsBySNO(ActorSno._skeletonking_ghost))
							ghost.Destroy();
						break;

					#endregion

					#region A1-Q4 Event_DoK

					case 139823:
						var leoricGhost = player.World.GetActorBySNO(ActorSno._skeletonking_leoricghost);
						var lachdananGhost = player.World.GetActorBySNO(ActorSno._ghostknight3);
						var swordPlace =
							player.World.GetActorBySNO(ActorSno._trdun_crypt_deathoftheking_sword_clickable);

						lachdananGhost.Move(swordPlace.Position,
							ActorSystem.Movement.MovementHelpers.GetFacingAngle(lachdananGhost, swordPlace.Position));

						var listenerA1Q4Event1 = Task.Delay(4000).ContinueWith(delegate { StartConversation(139825); });
						break;
					case 139825:
						var leoricGhost1 = player.World.GetActorBySNO(ActorSno._skeletonking_leoricghost);
						var ghostKnights1 = player.World.GetActorsBySNO(ActorSno._ghostknight2);
						var lachdananGhost1 = player.World.GetActorBySNO(ActorSno._ghostknight3);

						var listenerA1Q4Event2 = Task.Delay(10000).ContinueWith(delegate
						{
							player.World.Leave(leoricGhost1);
							player.World.Leave(lachdananGhost1);
							foreach (var gk in ghostKnights1)
							{
								player.World.Leave(gk);
							}
						});
						break;

					#endregion

					#region A1-SQ-Farmer

					case 60179:
						player.InGameClient.Game.QuestManager.LaunchSideQuest(81925);
						var nearActors = player.CurrentScene.Actors;
						int foundCount = 0;
						foreach (var actor in nearActors)
							if (actor.SNO == ActorSno._fleshpitflyerspawner_b_event_farmambush)
							{
								foundCount++;
							}

						if (foundCount == 4)
						{
							Logger.Debug("All the flies are dead, the farmer can continue his work.");
						}
						else
						{
							Logger.Debug("There are still flies, kill them.");
							var oldPit = player.World.GetActorsBySNO(ActorSno._fleshpitflyerspawner_b_event_farmambush);
							foreach (var actor in oldPit)
								player.World.Leave(actor);
							var spawnerOfPits =
								player.World.GetActorsBySNO(ActorSno._spawner_fleshpitflyer_b_immediate);
							foreach (var actor in spawnerOfPits)
								player.World.SpawnMonster(ActorSno._fleshpitflyerspawner_b_event_farmambush,
									actor.Position);

							var newPits =
								player.World.GetActorsBySNO(ActorSno._fleshpitflyerspawner_b_event_farmambush);
							Logger.Debug("The flies are dead. The farmer can continue his work.");
						}

						break;

					#endregion

					#region A5

					case 308393:
						var npc =
							player.World.GetActorBySNO(ActorSno._x1_npc_westmarch_introguy) as
								ActorSystem.InteractiveNPC;
						npc?.WithdrawConversations();
						break;

					#endregion

					#endregion
				}

			openConversations.TryRemove(conversation.SNOId, out _);

			if (conversation.ConvPiggyBack != -1)
				StartConversation(conversation.ConvPiggyBack);

			_conversationTrigger = true;
		}

		private bool _conversationTrigger = false;

		public bool ConversationRunning()
		{
			var status = _conversationTrigger;
			_conversationTrigger = false;
			return status;
		}

		public void Update(int tickCounter)
		{
			while (_scheduledQueue.TryDequeue(out var pending))
				_scheduled.Add(pending);

			for (int i = _scheduled.Count - 1; i >= 0; i--)
			{
				var item = _scheduled[i];
				if (tickCounter < item.TriggerTick) continue;
				_scheduled.RemoveAt(i);
				if (item.Guard == null || item.Guard())
					StartConversation(item.ConversationSNO, null, requirePresentSpeakers: false, source: item.Source);
			}

			foreach (var pair in openConversations)
				pair.Value.Update(tickCounter);
		}

		public void Consume(GameClient client, GameMessage message)
		{
			if (message is not (RequestCloseConversationWindowMessage or UpdateConvAutoAdvanceMessage or AdvanceConvMessage))
				Logger.Warn("Conversations: no handler for {0} (opcode {1}).", message.GetType().Name, message.Id);
			if (message is RequestCloseConversationWindowMessage)
			{
				foreach (var pair in openConversations)
					pair.Value.Interrupt();
			}

			if (message is UpdateConvAutoAdvanceMessage tmpMessage)
			{
				if (openConversations.ContainsKey(tmpMessage.SNOConversation))
					openConversations[tmpMessage.SNOConversation].UpdateAdvance(tmpMessage.EndTick);
			}

			if (message is AdvanceConvMessage convMessage)
			{
				if (openConversations.ContainsKey(convMessage.SNOConversation))
				{
					openConversations[convMessage.SNOConversation].PlayNextLine(true);
				}
			}
		}
	}
}
