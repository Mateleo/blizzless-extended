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
using Game = DiIiS_NA.GameServer.GSSystem.GameSystem.Game;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class InteractiveNPC : NPC, IMessageConsumer
	{

		public static Logger Logger = new Logger("InteractiveNPC");

		private const float BarkDistance = 15f;
		private const int MaxMenuEntries = 20;
		private const int PlayerSlots = 8;

		private static class Icons
		{
			public const int None = 0, Quest = 2, QuestTurnIn = 3, Topic = 4, Event = 6;
			public static readonly int[] ByPriority = { Quest, Event, QuestTurnIn, Topic };
		}

		public List<IInteraction> Interactions { get; private set; }
		public List<ConversationInteraction> Conversations { get; private set; }
		public List<ConversationInteraction> AmbientGossips { get; private set; } = new();
		public List<ConversationInteraction> AmbientFloats { get; private set; } = new();
		public bool OverridedConv = false;
		public int ImportantConversationSNO = -1;
		public int ForceConversationSNO = -1;

		private int _questTargetIcon = Icons.Quest;

		protected virtual float DefaultBarkDistance => BarkDistance;

		protected virtual bool? AlwaysInteractive => null;

		protected virtual bool CanInteract(Player player) => true;

		protected virtual int ConversationIconFor(Player player, int icon) => icon;

		// A conversation every click plays instead of a menu (a healer's blessing), once no quest needs the NPC.
		protected virtual int ClickConversation => -1;

		public InteractiveNPC(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.NPC_Is_Operatable] = true;
			Attributes[GameAttributes.MinimapActive] = true;
			Interactions = new List<IInteraction>();
			Conversations = new List<ConversationInteraction>();
			if (sno == ActorSno._x1_lr_nephalem) Interactions.Add(new CloseGreaterRiftInteraction());

			World.Game.QuestManager.OnQuestProgress += new QuestManager.QuestProgressDelegate(QuestProgress);
			UpdateConversationList();
		}

		protected override void QuestProgress()
		{
			if (this is Hireling && (this as Hireling).IsHireling) return;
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
			UpdateConversationIcons();
			return base.OnReveal(player);
		}

		#region conversation list

		private bool IsQuestTrigger(int snoConversation) => IsQuestTrigger(World.Game, snoConversation);

		private static bool IsQuestTrigger(Game game, int snoConversation) =>
			IsTrigger(game.QuestProgress, snoConversation, QuestStepObjectiveType.HadConversation) ||
			IsTrigger(game.SideQuestProgress, snoConversation, QuestStepObjectiveType.HadConversation);

		private bool IsQuestTarget =>
			IsTrigger(World.Game.QuestProgress, (int)SNO, QuestStepObjectiveType.InteractWithActor) ||
			IsTrigger(World.Game.SideQuestProgress, (int)SNO, QuestStepObjectiveType.InteractWithActor);

		private static bool IsTrigger(QuestSystem.QuestRegistry quests, int sno, QuestStepObjectiveType type) =>
			quests != null && quests.QuestTriggers.TryGetValue(sno, out var trigger) && trigger.TriggerType == type;

		// A marker's own list with nothing but one story talk (Mayor Holus before his cart) lasts as long as the marker's
		// QuestRange; the row's quest is only the one it was captured in (#306).
		private bool IsStandingTalk(ConversationListEntry entry) =>
			_questRange != null && ConversationList.ConversationListEntries.Count == 1 &&
			ConversationMetadata.Get(entry.SNOConversation)?.ConversationType == ConversationTypes.QuestStandard &&
			World.Game.QuestManager.IsInQuestRange(_questRange);

		private ConversationQuestState QuestState(ConversationListEntry entry) => QuestStateOf(World.Game, entry != null && IsStandingTalk(entry));

		internal static ConversationQuestState QuestStateOf(Game game, bool isStandingTalk = false) => new(
				game.CurrentAct,
				game.CurrentQuest,
				game.CurrentStep,
				game.CurrentSideQuest,
				game.CurrentSideStep,
				game.QuestManager.PreviousQuest,
				game.QuestManager.HasReachedStep,
				rangeSno => DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.QuestRange].TryGetValue(rangeSno, out var range) &&
					game.QuestManager.IsInQuestRange(range.Data as QuestRange),
				sno => IsQuestTrigger(game, sno),
				game.QuestManager.IsRecentQuestConversation,
				isStandingTalk);

		internal bool HasConversationList => ConversationList != null;
		internal bool ListedForTalk => _questRange != null && World.Game.QuestManager.IsInQuestRange(_questRange) &&
			ConversationList != null && ConversationList.ConversationListEntries.Any(entry =>
				ConversationMetadata.Get(entry.SNOConversation) is { } c && ConversationMetadata.IsMenuType(c.ConversationType));

		internal bool OffersConversation(int snoConversation) =>
			Conversations.Concat(AmbientGossips).Concat(AmbientFloats).Any(c => c.ConversationSNO == snoConversation);

		public void UpdateConversationList()
		{
			ImportantConversationSNO = -1;
			OverridedConv = false;
			if (World == null) return;

			var topics = new List<int>();
			var gossips = new List<int>();
			var barks = new List<ConversationListEntry>();
			if (ConversationList != null)
				foreach (var entry in ConversationList.ConversationListEntries)
				{
					if (!ConversationEligibility.IsOfferedIn(World.SNO, entry.SNOConversation) ||
						!ConversationEligibility.IsEligible(ConversationListSno, entry, QuestState(entry))) continue;
					var type = ConversationMetadata.Get(entry.SNOConversation)?.ConversationType;
					if (type == null) continue;
					switch (ConversationEligibility.Classify(type.Value))
					{
						case ConversationSlot.AmbientFloat: barks.Add(entry); break;
						case ConversationSlot.AmbientGossip: gossips.Add(entry.SNOConversation); break;
						case ConversationSlot.Menu: topics.Add(entry.SNOConversation); break;
					}
				}
			AmbientFloats = Renew(AmbientFloats, ConversationEligibility.CurrentBarks(barks, QuestState(null)));
			AmbientGossips = Renew(AmbientGossips, gossips);

			var scripted = Conversations.Where(c => !c.FromList && !IsOver(c)).GroupBy(c => c.ConversationSNO).Select(g => g.Last()).ToList();
			if (World.Game.QuestProgress?.Talk is { } talk && talk.Speaker == SNO && ConversationEligibility.IsOfferedIn(World.SNO, talk.Conversation) &&
				scripted.All(c => c.ConversationSNO != talk.Conversation))
				scripted.Add(new ConversationInteraction(talk.Conversation));
			if (ForceConversationSNO > 0 && scripted.All(c => c.ConversationSNO != ForceConversationSNO))
				scripted.Add(new ConversationInteraction(ForceConversationSNO));
			// Quest rows come first. A topic another topic leads to ("Who Are You?", then "The Horadrim") waits until that one was heard.
			Conversations = scripted.Concat(Renew(Conversations, topics
				.Where(sno => scripted.All(c => c.ConversationSNO != sno) && !topics.Any(other => LeadsTo(other, sno) && !WasHeard(other)))
				.OrderBy(sno => ConversationMetadata.Get(sno).ConversationType == ConversationTypes.TalkMenuGossip))).ToList();

			UpdateImportantConversation();
			UpdateConversationIcons();
		}

		private static bool LeadsTo(int topic, int next) => topic != next &&
			ConversationMetadata.Get(topic) is { ConversationType: ConversationTypes.TalkMenuGossip or ConversationTypes.QuestStandard } metadata &&
			metadata.snoConvUnlocks.Contains(next);

		private bool WasHeard(int snoConversation) => Conversations.Any(c => c.ConversationSNO == snoConversation &&
			(c.Read || World.Game.Players.Values.Any(c.IsReadBy)));

		private static List<ConversationInteraction> Renew(List<ConversationInteraction> current, IEnumerable<int> conversations) =>
			conversations.Distinct().Select(sno => current.FirstOrDefault(c => c.FromList && c.ConversationSNO == sno)
				?? new ConversationInteraction(sno) { FromList = true }).ToList();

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

		public void OfferConversation(int snoConversation, bool force = false)
		{
			Conversations = new List<ConversationInteraction> { new(snoConversation) };
			ForceConversationSNO = force ? snoConversation : -1;
			UpdateImportantConversation();
			UpdateConversationIcons();
		}

		public void WithdrawConversations()
		{
			Conversations = new List<ConversationInteraction>();
			ForceConversationSNO = -1;
			ImportantConversationSNO = -1;
			UpdateConversationIcons();
		}

		#endregion

		#region icon

		public override void NotifyConversation(int status)
		{
			_questTargetIcon = status > 0 ? status + 1 : Icons.Quest;
			UpdateConversationIcons();
		}

		public void UpdateConversationIcons()
		{
			if (World == null || this is Hireling { IsHireling: true }) return;

			var locked = World.EncounterLocks.IsLocked((int)SNO);
			var players = World.Game.Players.Values.ToArray();
			for (var slot = 0; slot < PlayerSlots; slot++)
			{
				var player = players.FirstOrDefault(p => p.PlayerIndex == slot);
				var icon = locked ? Icons.None : ConversationIconFor(player, IconOfConversations(player));
				if (Attributes[GameAttributes.Conversation_Icon, slot] != icon)
					Attributes[GameAttributes.Conversation_Icon, slot] = icon;
				var interactive = !locked && CanInteract(player) && (AlwaysInteractive ?? (icon != Icons.None || Conversations.Count > 0 || AmbientGossips.Count > 0 ||
					IsQuestTarget || Interactions.Any(i => player == null || i.IsOffered(player))));
				if (Attributes[GameAttributes.NPC_Has_Interact_Options, slot] != interactive)
					Attributes[GameAttributes.NPC_Has_Interact_Options, slot] = interactive;
			}
			Attributes.BroadcastChangedIfRevealed();
		}

		private int IconOfConversations(Player player)
		{
			if (SNO == ActorSno._tyrael_heaven && Tags != null && Tags.ContainsKey(MarkerKeys.QuestRange) && Tags[MarkerKeys.QuestRange].Id == 312431)
				return World.Game.CurrentSideQuest is 356988 or 356994 or 356996 or 356999 or 357001 ? 1 : Icons.QuestTurnIn;

			var best = Icons.ByPriority.Length;
			foreach (var conversation in Conversations)
			{
				var waitedFor = conversation.ConversationSNO == ForceConversationSNO;
				var activeQuest = waitedFor || conversation.ConversationSNO == ImportantConversationSNO;
				if (!activeQuest && conversation.IsReadBy(player)) continue;
				var icon = (conversation.Conversation?.ConversationIcon ?? 0) + 1;
				if (activeQuest && icon != Icons.Event) icon = Icons.Quest;
				else if (!activeQuest && conversation.FromList && icon is Icons.Quest or Icons.Event) icon = Icons.None;
				Consider(icon);
			}
			if (World.Game.QuestProgress != null && World.Game.QuestProgress.QuestTriggers.TryGetValue((int)SNO, out var trigger) &&
				trigger.TriggerType == QuestStepObjectiveType.InteractWithActor && trigger.Counter < trigger.Count &&
				(trigger.World is not { } triggerWorld || triggerWorld == World.SNO) &&
				(trigger.TargetIds == null || trigger.TargetIds.ContainsKey(GlobalID)))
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
		private readonly ConcurrentDictionary<ulong, bool> _inBarkRange = new();

		public override void OnPlayerApproaching(Player player)
		{
			if (this is Hireling && (this as Hireling).IsHireling) return;
			base.OnPlayerApproaching(player);

			if (AmbientFloats.Count == 0 || !Visible || Hidden) return;
			var distance = Tags != null && Tags.ContainsKey(MarkerKeys.TriggerDistance) && Tags[MarkerKeys.TriggerDistance] > 0
				? Tags[MarkerKeys.TriggerDistance] : DefaultBarkDistance;
			if (player.Position.DistanceSquared(ref _position) > distance * distance || !IsRevealedToPlayer(player))
			{
				_inBarkRange.TryRemove(player.HeroKey, out _);
				return;
			}
			// Fire at most one AmbientFloat per visit so walking away after the first line does not trigger a second one.
			if (_inBarkRange.ContainsKey(player.HeroKey)) return;
			if (!player.Conversations.IsInDialog(this) && player.Conversations.MustWaitToBark(this)) return;
			_inBarkRange.TryAdd(player.HeroKey, true);
			if (player.PlayerIndex is >= 0 and < PlayerSlots && Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex] == Icons.Quest) return;

			if (player.Conversations.IsInDialog(this)) return;

			var floats = AmbientFloats;
			if (floats.Any(f => player.Conversations.IsOpen(f.ConversationSNO))) return;
			foreach (var line in floats)
				if (_barked.TryAdd((player.HeroKey, line.ConversationSNO), true))
				{
					player.Conversations.StartConversation(line.ConversationSNO, this);
					return;
				}
		}

		internal IEnumerable<ConversationInteraction> Topics => Conversations.Where(IsTopic);

		private static bool IsTopic(ConversationInteraction conversation) =>
			conversation.Conversation != null &&
			ConversationEligibility.IsMenuRow(conversation.Conversation.ConversationType, ConversationMetadata.HasMenuLabel(conversation.ConversationSNO));

		public override void OnTargeted(Player player, TargetMessage message)
		{
			Logger.Trace(" (OnTargeted) the npc has dynID {0} and Actor snoId {1}", DynamicID(player), SNO);
			player.SelectedNPC = this;
			_inBarkRange.TryAdd(player.HeroKey, true); // whoever is spoken to has no bark left to say on this visit
			if (OverridedConv)
				UpdateImportantConversation();
			else
				UpdateConversationList();

			var questEvent = CountInteraction(World.Game.QuestProgress, quests => quests.UpdateCounter((int)SNO)) |
				CountInteraction(World.Game.SideQuestProgress, quests => quests.UpdateSideCounter((int)SNO));
			if (World == null || questEvent && player.Conversations.IsInDialog(this)) return;

			var interactions = Interactions.Where(i => i.IsOffered(player)).ToList();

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

			if (ClickConversation > 0)
			{
				player.Conversations.StartConversation(ClickConversation, this);
				return;
			}

			// A story talk the hero hasn't heard plays on the click itself; its menu row is for hearing it again (#306).
			var unheard = interactions.Count > 0 ? null : Topics.FirstOrDefault(c =>
				c.Conversation.ConversationType == ConversationTypes.QuestStandard && !c.IsReadBy(player));
			if (unheard != null)
			{
				Talk(player, unheard);
				return;
			}

			var topics = Topics.Take(MaxMenuEntries - interactions.Count).ToList();
			if (topics.Count == 0 && interactions.Count == 0)
			{
				if (Conversations.Count > 0)
					Talk(player, Conversations.MinBy(c => c.PlaysFor(player)));
				else if (!questEvent && !AmbientGossips.Any(c => player.Conversations.IsOpen(c.ConversationSNO)) && AmbientGossips.Count > 0)
					Talk(player, AmbientGossips.MinBy(c => c.PlaysFor(player)));
				return;
			}

			player.InGameClient.SendMessage(new NPCInteractOptionsMessage()
			{
				ActorID = DynamicID(player),
				tNPCInteraction = topics.Concat(interactions).Select(i => i.AsNPCInteraction(this, player)).ToArray(),
				Type = NPCInteractOptionsType.Normal
			});

			player.InGameClient.SendMessage(new PlayEffectMessage()
			{
				ActorId = DynamicID(player),
				Effect = Effect.Unknown36
			});

			if (OverridedConv)
				UpdateConversationList();
		}

		// Whether the click completed what a quest waited for.
		private bool CountInteraction(QuestSystem.QuestRegistry quests, Action<QuestSystem.QuestRegistry> count)
		{
			if (World == null || !quests.QuestTriggers.TryGetValue((int)SNO, out var trigger) ||
				trigger.TriggerType != QuestStepObjectiveType.InteractWithActor ||
				trigger.World is { } triggerWorld && triggerWorld != World.SNO ||
				trigger.TargetIds != null && !trigger.TargetIds.TryRemove(GlobalID, out _))
				return false;

			count(quests);
			var completed = trigger.Count == quests.QuestTriggers[(int)SNO].Counter;
			if (completed)
				try
				{
					trigger.QuestEvent.Execute(World);
				}
				catch (Exception e)
				{
					Logger.WarnException(e, "questEvent()");
				}
			UpdateConversationIcons();
			return completed;
		}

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
