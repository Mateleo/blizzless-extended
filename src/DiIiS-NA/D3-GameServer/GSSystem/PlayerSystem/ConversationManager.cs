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

		internal bool Ended => ended;

		// A bark is a bubble over its speaker; the other types are dialogs, which only end by themselves.
		private bool IsBark => IsBarkType(ConversationType);

		internal static bool IsBarkType(ConversationTypes type) => type is ConversationTypes.AmbientFloat
			or ConversationTypes.AmbientGossip or ConversationTypes.GlobalFloat;

		internal bool IsBarkOf(ActorSystem.Actor actor) => IsBark && lineSpeaker == actor;

		internal bool IsDialogOf(ActorSystem.Actor actor) => !IsBark && lineSpeaker == actor;

		private int GetDuration() =>
			currentLineNode.DisplayTime((int)manager.ClientLanguage, player.Toon.VoiceClassId, player.Toon.Gender == 0 ? 0 : 1);

		private ActorSno SpeakerSno(Speaker speaker) => speaker switch
		{
			Speaker.PrimaryNPC => (ActorSno)asset.SNOPrimaryNpc,
			Speaker.AltNPC1 => (ActorSno)asset.SNOAltNpc1,
			Speaker.AltNPC2 => (ActorSno)asset.SNOAltNpc2,
			Speaker.AltNPC3 => (ActorSno)asset.SNOAltNpc3,
			Speaker.AltNPC4 => (ActorSno)asset.SNOAltNpc4,
			Speaker.TemplarFollower => ActorSno._hireling_templar,
			Speaker.ScoundrelFollower => ActorSno._hireling_scoundrel,
			Speaker.EnchantressFollower => ActorSno._hireling_enchantress,
			_ => ActorSno.__NONE
		};

		// The speaker if they are there, else null.
		private ActorSystem.Actor FindSpeaker(Speaker speaker)
		{
			if (speaker == Speaker.Player) return player;
			var sno = SpeakerSno(speaker);
			if ((int)sno <= 0 || player.World == null) return null;
			if (speaker != Speaker.PrimaryNPC) return FindActor(sno);
			// An escort who speaks lines the data gives to an invisible voice on the way (Kulle's spirit).
			if (requirePresentSpeakers && speakerOverride is ActorSystem.Minion { QuestFollower: true } escort && escort.World == player.World)
				return escort;
			var overrideIsHere = speakerOverride != null && speakerOverride.World == player.World;
			if (overrideIsHere && (speakerOverride.SNO == sno ||
				speakerOverride is ActorSystem.InteractiveNPC npc && npc.OffersConversation(SNOId)))
				return speakerOverride;
			return FindActor(sno) ?? (overrideIsHere && requirePresentSpeakers && speakerOverride is not ActorSystem.Gizmo ? speakerOverride : null);
		}

		private static readonly ActorSno[] AdriaAliases = { ActorSno._adria_event47 };
		private static readonly ActorSno[] TyraelAct3Aliases = { ActorSno._tyrael_event47 };
		private static readonly ActorSno[] LeahPartyAliases = { ActorSno._leah_event47 };
		private static readonly ActorSno[] LeahAliases = { ActorSno._leah_adriacellar, ActorSno._leah_event47 };
		private static readonly ActorSno[] CainDungeonAliases = { ActorSno._cain_intro };
		private static readonly ActorSno[] LeahRefugeeCampAliases = { ActorSno._leah_in_caldeum_uprising, ActorSno._leah };
		private static readonly ActorSno[] TemplarNpcAliases = { ActorSno._templarnpc_imprisoned };
		private static readonly ActorSno[] MaghdaAliases = { ActorSno._maghda_nolaugh, ActorSno._maghda_a_tempprojection };
		private static readonly ActorSno[] StrangerAliases = { ActorSno._stranger_crater, ActorSno._stranger_ritual };
		private static readonly ActorSno[] ImperiusVoAliases = { ActorSno._x1_imperius };

		private static ActorSno[] SpeakerAliases(ActorSno sno) => sno switch
		{
			ActorSno._adria => AdriaAliases,
			ActorSno._tyrael_act3 => TyraelAct3Aliases,
			ActorSno._leah_party => LeahPartyAliases,
			ActorSno._leah => LeahAliases,
			ActorSno._caindungeon => CainDungeonAliases,
			ActorSno._leahrefugeecamp => LeahRefugeeCampAliases,
			ActorSno._templarnpc => TemplarNpcAliases,
			ActorSno._maghda => MaghdaAliases,
			ActorSno._stranger => StrangerAliases,
			ActorSno._x1_heaven_imperiusvo => ImperiusVoAliases,
			_ => Array.Empty<ActorSno>()
		};

		private ActorSystem.Actor GetSpeaker(Speaker speaker)
		{
			if (FindSpeaker(speaker) is { } present) return present;
			var sno = SpeakerSno(speaker);
			// Nobody stands in for a follower the hero didn't hire, or for a scene actor whose QuestRange has ended.
			if (requirePresentSpeakers || (int)sno <= 0 || player.World == null || Hireling.IsFollower(sno) || IsExcludedByQuestRange(sno))
				return null;
			foreach (var existing in standIns)
				if (existing.SNO == sno && existing.World == player.World)
					return existing;
			var position = speakerOverride is ActorSystem.Gizmo carrier && carrier.World == player.World && source != "trigger"
				? carrier.Position
				: new Vector3D(player.Position.X, player.Position.Y, player.Position.Z + 150);
			var standIn = ActorSystem.ConversationStandIn.Spawn(player.World, sno, position);
			if (standIn != null) standIns.Add(standIn);
			return standIn;
		}

		// True when the current world holds QuestRange-gated markers for this speaker (or its aliases) and none are active.
		private bool IsExcludedByQuestRange(ActorSno sno)
		{
			var world = player.World;
			if (world?.Game?.QuestManager == null) return false;
			var aliases = SpeakerAliases(sno);
			bool sawGated = false;
			foreach (var actor in world.Actors.Values)
			{
				if (actor is ActorSystem.ConversationStandIn) continue;
				if (actor.SNO != sno && Array.IndexOf(aliases, actor.SNO) < 0) continue;
				if (actor._questRange == null || world.Game.QuestManager.IsInQuestRange(actor._questRange))
					return false;
				sawGated = true;
			}
			return sawGated;
		}

		private ActorSystem.Actor FindActor(ActorSno sno)
		{
			if (player.ActiveHireling is { } hired && hired.IsSameFollower(sno)) return hired.World == player.World ? hired : null;
			// Story scenes sometimes place their own copy of a cast member while the conversation names the usual actor.
			if (Search(sno) is { } direct) return direct;
			foreach (var alias in SpeakerAliases(sno))
				if (Search(alias) is { } match)
					return match;
			return null;

			ActorSystem.Actor Search(ActorSno wanted) => player.World.Actors.Values
				.Where(actor => actor.SNO == wanted && actor is not ActorSystem.ConversationStandIn && actor.IsRevealedToPlayer(player))
				.OrderBy(actor => PowerMath.Distance2D(actor.Position, player.Position)).FirstOrDefault();
		}

		private uint SpeakerId(ActorSystem.Actor speaker) => speaker != null && speaker.TryGetDynamicID(player, out var id) ? id : 0xFFFFFFFF;

		private System.Collections.Generic.IEnumerable<Speaker> Speakers => lines.SelectMany(ConversationTree.LinesOf).Select(line => line.LineSpeaker);

		internal bool HasPresentSpeaker => Speakers.Any(speaker => FindSpeaker(speaker) != null);

		// The followers' talks need one of the followers they are for, except the few whose lines are for a hero or for Leah alone.
		internal bool LacksFollower
		{
			get
			{
				if (ConversationType is not (ConversationTypes.FollowerCallout or ConversationTypes.FollowerBanter or ConversationTypes.FollowerSoundset)) return false;
				var followers = Speakers.Where(speaker => Hireling.IsFollower(SpeakerSno(speaker))).ToArray();
				return lines.Count == 0 || followers.Length > 0 && followers.All(speaker => FindSpeaker(speaker) == null);
			}
		}

		public Conversation(int snoConversation, Player player, ConversationManager manager, ActorSystem.Actor speakerOverride = null, bool requirePresentSpeakers = false, string source = "script")
		{
			this.speakerOverride = speakerOverride;
			this.requirePresentSpeakers = requirePresentSpeakers;
			this.source = source;
			SNOId = snoConversation;
			this.player = player;
			this.manager = manager;
			lines = ConversationTree.Resolve(asset, speaker => FindSpeaker(speaker) != null);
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

					if (currentLineNode != null &&
					    currentLineNode.LineSpeaker != Speaker.Player &&
					    currentLineNode.SpeakerTarget != Speaker.None &&
					    lineSpeaker is { World: not null } speaker1 &&
					    speaker1.World == player.World &&
					    speaker1 is not Player &&
					    speaker1 is not ActorSystem.ConversationStandIn &&
					    !speaker1.IsWalkingScripted)
					{
						var speaker2 = FindSpeaker(currentLineNode.SpeakerTarget);

						if (speaker2 != null && speaker2.Position != speaker1.Position)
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

			// Clean up temporary stand-ins before triggers or piggybacks launch a follow-up conversation.
			foreach (var standIn in standIns)
				if (standIn.World != null) standIn.Destroy();
			standIns.Clear();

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
				currentLineNode = ConversationTree.IsPick(root) ? ConversationTree.PickLine(root.ChildNodes) : root;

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
				Field1 = new[] // by Speaker
				{
					player.DynamicID(player),
					SpeakerId(currentLineNode.LineSpeaker == Speaker.PrimaryNPC ? speaker : FindSpeaker(Speaker.PrimaryNPC)),
					SpeakerId(FindSpeaker(Speaker.AltNPC1)), SpeakerId(FindSpeaker(Speaker.AltNPC2)),
					SpeakerId(FindSpeaker(Speaker.AltNPC3)), SpeakerId(FindSpeaker(Speaker.AltNPC4)),
					SpeakerId(FindSpeaker(Speaker.TemplarFollower)), SpeakerId(FindSpeaker(Speaker.ScoundrelFollower)),
					SpeakerId(FindSpeaker(Speaker.EnchantressFollower))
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

		private readonly ConcurrentDictionary<ActorSystem.Actor, bool> _waitingToBark = new();

		// Nobody barks while the hero is spoken to: the client would show both bubbles and play one voice (#435). Who has to
		// wait gets another try once it is quiet, whether the hero walks or stands.
		internal bool MustWaitToBark(ActorSystem.Actor speaker)
		{
			if (!IsAnythingSaid) return false;
			_waitingToBark[speaker] = true;
			return true;
		}

		private void LetNextBark()
		{
			if (_waitingToBark.IsEmpty || IsAnythingSaid || player.World == null) return;
			var waiting = _waitingToBark.Keys.Where(actor => actor.World == player.World)
				.OrderBy(actor => PowerMath.Distance2D(actor.Position, player.Position)).ToList();
			_waitingToBark.Clear();
			foreach (var actor in waiting) actor.OnPlayerApproaching(player);
		}

		public bool IsOpen(int snoConversation) =>
			openConversations.TryGetValue(snoConversation, out var conversation) && !conversation.Ended;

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
			    assetEntry.Data is not DiIiS_NA.Core.MPQ.FileFormats.Conversation)
			{
				Logger.Warn("Conversation not found: {0}", snoConversation);
				return false;
			}

			if (!openConversations.ContainsKey(snoConversation))
			{
				var newConversation = new Conversation(snoConversation, player, this, speakerOverride, requirePresentSpeakers, source);
				if (newConversation.LacksFollower || requirePresentSpeakers && !newConversation.HasPresentSpeaker) return false;
#if DEBUG
				Logger.Warn("Conversation started: {0}", snoConversation);
#endif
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

			LetNextBark();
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
