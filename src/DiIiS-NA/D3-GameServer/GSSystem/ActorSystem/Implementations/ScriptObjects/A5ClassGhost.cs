using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	// The spirit from a hero's past in the Pandemonium Fortress. One per class stands on the same spot, and each hero meets
	// only their own.
	[HandledSNO(
		ActorSno._x1_fortress_spiritbarbarian,
		ActorSno._x1_fortress_spiritcrusadermmaster,
		ActorSno._x1_fortress_spiritcrusaderfmaster,
		ActorSno._x1_fortress_spiritdemonhunter,
		ActorSno._x1_fortress_spiritmonkpatriarch,
		ActorSno._x1_fortress_spiritwitchdoctor,
		ActorSno._x1_fortress_spiritwizard,
		ActorSno._x1_fortress_spiritnecromancerordan
	)]
	public class A5ClassGhost : InteractiveNPC
	{
		private const int AngelOfDeath = 273408, FirstTalk = 12, AfterFirstTalk = 36, AfterSoulGrinder = 3;
		private const float Earshot = 12f;

		// The markers' conversation lists are empty in the database, and Ordan's two are missing.
		private sealed record Story(ToonClass Class, bool? Female, int First, int Reunion, int[] Topics, int Second, int[] LaterTopics);

		private static readonly FrozenDictionary<ActorSno, Story> Stories = new[]
		{
			(ActorSno._x1_fortress_spiritbarbarian, new Story(ToonClass.Barbarian, null, 335174, 308752, [312675, 312684, 312686], 308778, [312705, 314430])),
			(ActorSno._x1_fortress_spiritcrusadermmaster, new Story(ToonClass.Crusader, false, 336672, 314906, [315090, 315098, 334953], 314942, [315094, 315152, 315156])),
			(ActorSno._x1_fortress_spiritcrusaderfmaster, new Story(ToonClass.Crusader, true, 336674, 319523, [319525, 319529, 323562], 319535, [319527, 319537, 319540])),
			(ActorSno._x1_fortress_spiritdemonhunter, new Story(ToonClass.DemonHunter, null, 336676, 314911, [315103, 315107, 315112], 314946, [315161, 315165])),
			(ActorSno._x1_fortress_spiritmonkpatriarch, new Story(ToonClass.Monk, null, 336678, 314915, [315116, 315120, 315122], 314950, [315169, 315173])),
			(ActorSno._x1_fortress_spiritwitchdoctor, new Story(ToonClass.WitchDoctor, null, 336680, 314919, [315124, 315132], 314954, [315177, 315181])),
			(ActorSno._x1_fortress_spiritwizard, new Story(ToonClass.Wizard, null, 336682, 314924, [315140, 315144, 315148], 314958, [315185, 315189, 323631])),
			(ActorSno._x1_fortress_spiritnecromancerordan, new Story(ToonClass.Necromancer, null, 469534, 469542, [469593, 469602], 469645, [469651, 469661, 469669])),
		}.ToFrozenDictionary(x => x.Item1, x => x.Item2);

		internal static IEnumerable<(ActorSno Spirit, int First, int Reunion)> FirstTalks =>
			Stories.Select(story => (story.Key, story.Value.First, story.Value.Reunion));

		public A5ClassGhost(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			CollFlags = 1;
			WalkSpeed = 0;
			Attributes[GameAttributes.Invulnerable] = true;
		}

		internal bool IsMeantFor(Player player) => player?.Toon is { } hero && Stories[SNO] is var story &&
			hero.Class == story.Class && (story.Female is not { } female || hero.Gender != 0 == female);

		protected override void QuestProgress()
		{
			if (World != null) ConversationList = Talks();
			base.QuestProgress();
		}

		private ConversationList Talks()
		{
			var story = Stories[SNO];
			var quests = World.Game.QuestManager;
			var later = World.SNO == WorldSno.x1_fortress_level_02;
			if (!quests.HasReachedStep(AngelOfDeath, later ? AfterSoulGrinder : AfterFirstTalk)) return null;
			var talks = new ConversationList { ConversationListEntries = new() };
			if (later) Add(ConversationTypes.QuestStandard, story.Second);
			foreach (var topic in later ? story.LaterTopics : story.Topics) Add(ConversationTypes.TalkMenuGossip, topic);
			return talks;

			void Add(ConversationTypes type, int conversation) => talks.ConversationListEntries.Add(new(type, 0, AngelOfDeath, conversation, -1, -1));
		}

		protected override bool CanInteract(Player player) => IsMeantFor(player);

		protected override int ConversationIconFor(Player player, int icon) => IsMeantFor(player) ? icon : 0;

		protected override bool OnReveal(Player player) => IsMeantFor(player) && base.OnReveal(player);

		public override void OnPlayerApproaching(Player player)
		{
			if (!IsMeantFor(player) || World.SNO != WorldSno.x1_fortress_level_01 ||
				World.Game.CurrentQuest != AngelOfDeath || World.Game.CurrentStep != FirstTalk ||
				player.Position.DistanceSquared(ref _position) >= Earshot * Earshot) return;
			if (player.Conversations.Plays(Stories[SNO].First) == 0) player.Conversations.StartConversation(Stories[SNO].First, this);
		}
	}
}
