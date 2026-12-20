using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.D3_GameServer.GSSystem.GameSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class InteractiveNPC : NPC, IMessageConsumer
	{

		public static Logger Logger = new Logger("InteractiveNPC");


		/// <summary>How close a hero comes before the NPC calls out, unless its marker says otherwise.</summary>
		private const float BarkDistance = 15f;
		/// <summary>NPCInteractOptionsMessage holds no more entries than this.</summary>
		private const int MaxMenuEntries = 20;
		private const int PlayerSlots = 8;

		/// <summary>Server values of Conversation_Icon; the client shows value - 1.</summary>
		private static class Icons
		{
			public const int None = 0, Quest = 2, QuestTurnIn = 3, Topic = 4, Event = 6;
			/// <summary>Best first.</summary>
			public static readonly int[] ByPriority = { Quest, Event, QuestTurnIn, Topic };
		}

		public List<IInteraction> Interactions { get; private set; }
		/// <summary>Quest conversations and menu topics.</summary>
		public List<ConversationInteraction> Conversations { get; private set; }
		/// <summary>Lines said out loud when a hero talks to an NPC that has nothing for a menu.</summary>
		public List<ConversationInteraction> AmbientGossips { get; private set; } = new();
		/// <summary>Lines called out, once per hero, to a hero who comes near.</summary>
		public List<ConversationInteraction> AmbientFloats { get; private set; } = new();
		/// <summary>A script set <see cref="Conversations"/>: the next click uses them as they are.</summary>
		public bool OverridedConv = false;
		/// <summary>The conversation the current quest step waits for.</summary>
		public int ImportantConversationSNO = -1;
		/// <summary>The conversation a script wants started by the next click.</summary>
		public int ForceConversationSNO = -1;

		private int _questTargetIcon = Icons.Quest;

		/// <summary>Whether heroes can always click the NPC, e.g. for its shop. Null: only when it has something to say or offer.</summary>
		protected virtual bool? AlwaysInteractive => null;

		/// <summary>The icon over the NPC for <paramref name="player"/>, given the one its conversations call for.</summary>
		protected virtual int ConversationIconFor(Player player, int icon) => icon;

		public InteractiveNPC(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.NPC_Is_Operatable] = true;
			Attributes[GameAttributes.MinimapActive] = true;
			Interactions = new List<IInteraction>();
			Conversations = new List<ConversationInteraction>();
			if (sno == ActorSno._x1_lr_nephalem) Interactions.Add(new CloseGreaterRiftInteraction());

			
			World.Game.QuestManager.OnQuestProgress += new QuestManager.QuestProgressDelegate(QuestProgress);
			UpdateConversationList(); // show conversations with no quest dependency
		}

		protected override void QuestProgress() // shadows Actors'Mooege.Core.GS.Actors.InteractiveNPC.quest_OnQuestProgress(Mooege.Core.GS.Games.Quest)'
		{
			if (this is Hireling && (this as Hireling).IsHireling) return;
			// call base classe update range stuff			
			try
			{
				UpdateQuestRangeVisibility();
				UpdateConversationList();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "QuestProgress()");
			}
		}

		protected override bool OnReveal(Player player)
		{
			if (SNO == ActorSno._a1_uniquevendor_armorer) return false;
			if (SNO == ActorSno._tyrael_heaven && World.SNO == WorldSno.trout_town && World.Game.CurrentAct != 3000) return false;
			UpdateConversationIcons(); // for a hero who just joined
			return base.OnReveal(player);
		}

		#region conversation list

		const int HealerBlessing = 181330;
		const int WorthamFerryConversation = 72817;
		static readonly int[] WorthamFerrySteps = { 20, 59, 11, 16, 63, 65, 67 };

		/// <summary>Whether the current quest or side quest step waits for this conversation.</summary>
		private bool IsQuestTrigger(int snoConversation) =>
			IsTrigger(World.Game.QuestProgress, snoConversation, QuestStepObjectiveType.HadConversation) ||
			IsTrigger(World.Game.SideQuestProgress, snoConversation, QuestStepObjectiveType.HadConversation);

		/// <summary>Whether the current quest or side quest step asks to click this NPC.</summary>
		private bool IsQuestTarget =>
			IsTrigger(World.Game.QuestProgress, (int)SNO, QuestStepObjectiveType.InteractWithActor) ||
			IsTrigger(World.Game.SideQuestProgress, (int)SNO, QuestStepObjectiveType.InteractWithActor);

		private static bool IsTrigger(QuestSystem.QuestRegistry quests, int sno, QuestStepObjectiveType type) =>
			quests != null && quests.QuestTriggers.TryGetValue(sno, out var trigger) && trigger.TriggerType == type;

		/// <summary>
		/// Whether the NPC has this conversation now. The list's step numbers are unreliable, so only its quest counts;
		/// conversations that belong to one step (ConditionReqs 1) wait until that step listens for them.
		/// </summary>
		private bool IsEligible(ConversationListEntry entry)
		{
			var game = World.Game;
			if (entry.SNOConversation == HealerBlessing) return true;
			if (entry.SpecialEventFlag != -1 && entry.SpecialEventFlag != game.CurrentAct) return false;

			// The Tristram ferryman's crossing is the only way into Wortham while it is under attack (trout_townattack,
			// The Doom in Wortham steps 20 to 67; its waypoint opens at step 9). The game data offers it at step 34 only,
			// so a hero who left Wortham mid-fight, or rejoined, could never get back.
			if (entry.SNOConversation == WorthamFerryConversation && game.CurrentQuest == 73236 &&
				WorthamFerrySteps.Contains(game.CurrentStep))
				return true;

			if (entry.SNOQuestRange > 0 &&
				DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.QuestRange].TryGetValue(entry.SNOQuestRange, out var range) &&
				!game.QuestManager.IsInQuestRange(range.Data as QuestRange))
				return false;

			if (IsQuestTrigger(entry.SNOConversation)) return true;
			if (entry.SNOQuestRange == -3 && game.CurrentSideQuest == -1 && game.CurrentSideStep == -1) return true;
			if (entry.SNOQuestActive == -1) return true;
			if (entry.ConditionReqs == 1) return false;
			return entry.SNOQuestActive == game.CurrentQuest || entry.SNOQuestActive == game.CurrentSideQuest;
		}

		/// <summary>Brings the NPC's conversations in line with the quest state. Those a script added stay until their quest step is over.</summary>
		public void UpdateConversationList()
		{
			ImportantConversationSNO = -1;
			OverridedConv = false;
			if (World == null) return;

			var topics = new List<int>();
			var gossips = new List<int>();
			var floats = new List<int>();
			if (ConversationList != null)
				foreach (var entry in ConversationList.ConversationListEntries)
				{
					if (!IsEligible(entry)) continue;
					var type = ConversationMetadata.Get(entry.SNOConversation)?.ConversationType;
					if (type == null) continue; // an id the game doesn't have
					if (type == ConversationTypes.AmbientFloat) floats.Add(entry.SNOConversation);
					else if (type == ConversationTypes.AmbientGossip) gossips.Add(entry.SNOConversation);
					else if (ConversationMetadata.IsMenuType(type.Value)) topics.Add(entry.SNOConversation);
				}
			AmbientFloats = Renew(AmbientFloats, floats);
			AmbientGossips = Renew(AmbientGossips, gossips);

			var scripted = Conversations.Where(c => !c.FromList && !IsOver(c)).GroupBy(c => c.ConversationSNO).Select(g => g.Last()).ToList();
			if (ForceConversationSNO > 0 && scripted.All(c => c.ConversationSNO != ForceConversationSNO))
				scripted.Add(new ConversationInteraction(ForceConversationSNO));
			Conversations = scripted.Concat(Renew(Conversations, topics.Where(sno => scripted.All(c => c.ConversationSNO != sno)))).ToList();

			UpdateImportantConversation();
			UpdateConversationIcons();
		}

		/// <summary>The list's interactions for <paramref name="conversations"/>; one the NPC already had remembers who heard it.</summary>
		private static List<ConversationInteraction> Renew(List<ConversationInteraction> current, IEnumerable<int> conversations) =>
			conversations.Distinct().Select(sno => current.FirstOrDefault(c => c.FromList && c.ConversationSNO == sno)
				?? new ConversationInteraction(sno) { FromList = true }).ToList();

		/// <summary>Whether a conversation a script added has had its time.</summary>
		private bool IsOver(ConversationInteraction conversation) =>
			conversation.ConversationSNO != ForceConversationSNO && !IsQuestTrigger(conversation.ConversationSNO) &&
			(conversation.WasQuestTrigger || ConversationList != null && conversation.Read);

		private void UpdateImportantConversation()
		{
			ImportantConversationSNO = -1;
			foreach (var conversation in Conversations)
				if (IsQuestTrigger(conversation.ConversationSNO))
				{
					conversation.WasQuestTrigger = true;
					ImportantConversationSNO = conversation.ConversationSNO;
				}
		}

		/// <summary>Makes a quest conversation the NPC's only one, until its quest step is over.</summary>
		/// <param name="force">Whether the next click starts it, whatever else the NPC offers.</param>
		public void OfferConversation(int snoConversation, bool force = false)
		{
			Conversations = new List<ConversationInteraction> { new(snoConversation) };
			ForceConversationSNO = force ? snoConversation : -1;
			UpdateImportantConversation();
			UpdateConversationIcons();
		}

		/// <summary>Takes the NPC's quest conversations away. Those of its list come back with the next quest progress or click.</summary>
		public void WithdrawConversations()
		{
			Conversations = new List<ConversationInteraction>();
			ForceConversationSNO = -1;
			ImportantConversationSNO = -1;
			UpdateConversationIcons();
		}

		#endregion

		#region icon

		/// <summary>Icon for when the quest asks to click this NPC (1: "!", 2: "?"); without such a quest step it has none.</summary>
		public override void NotifyConversation(int status)
		{
			_questTargetIcon = status > 0 ? status + 1 : Icons.Quest;
			UpdateConversationIcons();
		}

		/// <summary>Sets, for each hero, the icon over the NPC and whether the client lets them click it.</summary>
		public void UpdateConversationIcons()
		{
			if (World == null || this is Hireling { IsHireling: true }) return;

			var players = World.Game.Players.Values.ToArray();
			for (var slot = 0; slot < PlayerSlots; slot++)
			{
				var player = players.FirstOrDefault(p => p.PlayerIndex == slot);
				var icon = ConversationIconFor(player, IconOfConversations(player));
				if (Attributes[GameAttributes.Conversation_Icon, slot] != icon)
					Attributes[GameAttributes.Conversation_Icon, slot] = icon;
				var interactive = AlwaysInteractive ?? (icon != Icons.None || Conversations.Count > 0 || AmbientGossips.Count > 0 ||
					IsQuestTarget || Interactions.Any(i => player == null || i.IsOffered(player)));
				if (Attributes[GameAttributes.NPC_Has_Interact_Options, slot] != interactive)
					Attributes[GameAttributes.NPC_Has_Interact_Options, slot] = interactive;
			}
			Attributes.BroadcastChangedIfRevealed();
		}

		private int IconOfConversations(Player player)
		{
			if (SNO == ActorSno._tyrael_heaven && Tags != null && Tags.ContainsKey(MarkerKeys.QuestRange) && Tags[MarkerKeys.QuestRange].Id == 312431) //TyraelBountyTurnin
				return World.Game.CurrentSideQuest is 356988 or 356994 or 356996 or 356999 or 357001 ? 1 : Icons.QuestTurnIn;

			var best = Icons.ByPriority.Length;
			foreach (var conversation in Conversations)
			{
				var waitedFor = conversation.ConversationSNO == ForceConversationSNO;
				if (!waitedFor && conversation.IsReadBy(player)) continue;
				var activeQuest = waitedFor || conversation.ConversationSNO == ImportantConversationSNO;
				var icon = (conversation.Conversation?.ConversationIcon ?? 0) + 1;
				if (activeQuest && icon != Icons.Event) icon = Icons.Quest;
				else if (!activeQuest && conversation.FromList && icon is Icons.Quest or Icons.Event) icon = Icons.None;
				Consider(icon);
			}
			if (World.Game.QuestProgress != null && World.Game.QuestProgress.QuestTriggers.TryGetValue((int)SNO, out var trigger) &&
				trigger.TriggerType == QuestStepObjectiveType.InteractWithActor && trigger.Counter < trigger.Count)
				Consider(_questTargetIcon);
			return best < Icons.ByPriority.Length ? Icons.ByPriority[best] : Icons.None;

			void Consider(int icon)
			{
				var priority = Array.IndexOf(Icons.ByPriority, icon);
				if (priority >= 0 && priority < best) best = priority;
			}
		}

		#endregion

		private readonly ConcurrentDictionary<(ulong Hero, int Conversation), bool> _barked = new();

		/// <summary>Calls out to a hero who comes near: each line once per hero, heard by that hero alone.</summary>
		public override void OnPlayerApproaching(Player player)
		{
			if (this is Hireling && (this as Hireling).IsHireling) return;
			base.OnPlayerApproaching(player);

			if (AmbientFloats.Count == 0 || !Visible || Hidden) return;
			var distance = Tags != null && Tags.ContainsKey(MarkerKeys.TriggerDistance) && Tags[MarkerKeys.TriggerDistance] > 0
				? Tags[MarkerKeys.TriggerDistance] : BarkDistance;
			if (player.Position.DistanceSquared(ref _position) > distance * distance) return;
			if (!IsRevealedToPlayer(player)) return;
			if (player.PlayerIndex is >= 0 and < PlayerSlots && Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex] == Icons.Quest) return;

			var floats = AmbientFloats;
			if (floats.Any(f => player.Conversations.IsOpen(f.ConversationSNO))) return; // one line at a time
			foreach (var line in floats)
				if (_barked.TryAdd((player.HeroKey, line.ConversationSNO), true))
				{
					player.Conversations.StartConversation(line.ConversationSNO, this);
					return;
				}
		}


		/// <summary>Whether the conversation can be a row of the NPC's menu.</summary>
		private static bool IsTopic(ConversationInteraction conversation) =>
			conversation.Conversation != null && ConversationMetadata.IsMenuType(conversation.Conversation.ConversationType) &&
			ConversationMetadata.HasMenuLabel(conversation.ConversationSNO);

		public override void OnTargeted(Player player, TargetMessage message)
		{
			Logger.Trace(" (OnTargeted) the npc has dynID {0} and Actor snoId {1}", DynamicID(player), SNO);

			player.SelectedNPC = this;
			if (OverridedConv)
				UpdateImportantConversation();
			else
				UpdateConversationList();

			var questEvent = false;
			if (World.Game.QuestProgress.QuestTriggers.ContainsKey((int)SNO))
			{
				var trigger = World.Game.QuestProgress.QuestTriggers[(int)SNO];
				if (trigger.TriggerType == QuestStepObjectiveType.InteractWithActor)
				{
					World.Game.QuestProgress.UpdateCounter((int)SNO);
					if (trigger.Count == World.Game.QuestProgress.QuestTriggers[(int)SNO].Counter)
						try
						{
							questEvent = true;
							trigger.QuestEvent.Execute(World); // launch a questEvent
						}
						catch (Exception e)
						{
							Logger.WarnException(e, "questEvent()");
						}
					UpdateConversationIcons();
				}
			}
			if (World == null) return;

			var interactions = Interactions.Where(i => i.IsOffered(player)).ToList();

			// A quest conversation starts without a menu. One that has no menu text can't start any other way.
			var important = Conversations.FirstOrDefault(c => c.ConversationSNO == (ForceConversationSNO > 0 ? ForceConversationSNO : ImportantConversationSNO));
			if (important != null)
			{
				var topic = IsTopic(important);
				if (!topic || interactions.Count == 0 && (ForceConversationSNO > 0 || !important.IsReadBy(player)))
				{
					Talk(player, important);
					return;
				}
			}

			var topics = Conversations.Where(IsTopic).Take(MaxMenuEntries - interactions.Count).ToList();
			if (topics.Count == 0 && interactions.Count == 0)
			{
				if (Conversations.Count > 0)
					Talk(player, Conversations.MinBy(c => c.PlaysFor(player)));
				else if (!questEvent && !AmbientGossips.Any(c => player.Conversations.IsOpen(c.ConversationSNO)) && AmbientGossips.Count > 0)
					Talk(player, AmbientGossips.MinBy(c => c.PlaysFor(player))); // the ones they haven't heard first, then round again
				return;
			}

			player.InGameClient.SendMessage(new NPCInteractOptionsMessage()
			{
				ActorID = DynamicID(player),
				tNPCInteraction = topics.Concat(interactions).Select(i => i.AsNPCInteraction(this, player)).ToArray(),
				Type = NPCInteractOptionsType.Normal
			});

			// TODO: this has no effect, why is it sent?
			player.InGameClient.SendMessage(new PlayEffectMessage()
			{
				ActorId = DynamicID(player),
				Effect = Effect.Unknown36
			});

			if (OverridedConv)
				UpdateConversationList();
		}

		/// <summary>Starts a conversation between the hero and this NPC.</summary>
		private void Talk(Player player, ConversationInteraction conversation)
		{
			player.Conversations.StartConversation(conversation.ConversationSNO, this);
			conversation.MarkAsRead(player);
			if (ForceConversationSNO == conversation.ConversationSNO) ForceConversationSNO = -1;
			UpdateConversationList();
		}

		public void Consume(GameClient client, GameMessage message)
		{
			if (message is NPCSelectConversationMessage) OnSelectConversation(client.Player, message as NPCSelectConversationMessage);
			if (message is HirelingHireMessage) OnHire(client.Player);
			if (message is HirelingInventoryMessage) OnInventory(client.Player, message as HirelingInventoryMessage);
			if (message is CraftInteractionMessage) OnCraft(client.Player);
			else return;
		}
		public virtual void OnCraft(Player player)
		{
			throw new NotImplementedException();
		}
		public virtual void OnInventory(Player player)
		{
			throw new NotImplementedException();
		}
		public virtual void OnInventory(Player player, HirelingInventoryMessage message)
		{
			throw new NotImplementedException();
		}
		public virtual void OnHire(Player player)
		{
			throw new NotImplementedException();
		}
		private void OnSelectConversation(Player player, NPCSelectConversationMessage message)
		{
			var conversation = Conversations.FirstOrDefault(conv => conv.ConversationSNO == message.ConversationSNO);
			if (conversation != null)
				Talk(player, conversation);
		}
	}
}
