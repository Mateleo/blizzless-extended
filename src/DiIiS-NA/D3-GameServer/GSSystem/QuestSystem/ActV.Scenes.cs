using System;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActV
	{
		const int SoulsOfTheDead = 284683, TheHarbinger = 285098, TheWitch = 257120;
		const ActorSno Myriam = ActorSno._pt_mystic_novendor_nonglobalfollower, Lorath = ActorSno._x1_npc_lorathnahr;

		bool At(int quest, int step) => Game.CurrentQuest == quest && Game.CurrentStep == step;

		static void HeroesSay(World world, int conversation)
		{
			foreach (var hero in world.Players.Values) hero.Conversations.StartConversation(conversation);
		}

		// Waits until the heroes around see the speaker and nothing else is being said.
		static SceneScript Say(SceneScript scene, Func<Actor> speaker, int conversation) => scene
			.WaitUntil(() => speaker() is { World: { } world } actor && world.Players.Values.Any(hero => !hero.Attributes[GameAttributes.Loading] &&
				actor.IsRevealedToPlayer(hero) && !hero.Conversations.IsAnythingSaid))
			.Then(() =>
			{
				var actor = speaker();
				foreach (var hero in actor.World.Players.Values) hero.Conversations.StartConversation(conversation, actor, requirePresentSpeakers: true);
			});

		void Say(Func<Actor> speaker, int conversation, Func<bool> goesOn) => Game.Play(Say(new SceneScript(null, goesOn), speaker, conversation));

		void LorathSays(int conversation, int step) => Say(() => Follower(Lorath), conversation, () => At(TheWitch, step));

		void MyriamJoins(World court)
		{
			if (!At(SoulsOfTheDead, 32)) return;
			Say(() => Follower(Myriam), 305820, () => At(SoulsOfTheDead, 32));
			// "Malthael! He's watching you.": the data's MysticTalk trigger lies before his spirit, whose own line comes first.
			if (court.GetActorBySNO(ActorSno._x1_malthael_deathorbevent) is { } malthael)
				WhenHeroNears(court, malthael.Position, 40f, () => Say(() => Follower(Myriam), 351567, () => At(SoulsOfTheDead, 32)));
		}

		// Seconds from one line to the next, as heard on retail. The data ties none of them to a place.
		static readonly (int Conversation, float After)[] RoadTalk = { (307395, 1f), (273981, 140f), (275908, 70f), (308292, 50f) };
		internal static float RoadTalkPace = 1f;

		void MyriamTalksOnTheRoad()
		{
			bool OnTheRoad() => At(SoulsOfTheDead, 55);
			var talk = new SceneScript(null, OnTheRoad);
			foreach (var (conversation, after) in RoadTalk) Say(talk.Wait(after * RoadTalkPace), () => Follower(Myriam), conversation);
			Game.Play(talk);

			Game.AddOnLoadWorldAction(WorldSno.x1_westm_deathorb_kerwinsrow, () =>
			{
				var rest = Game.GetWorld(WorldSno.x1_westm_deathorb_kerwinsrow);
				if (OnTheRoad() && rest.GetActorBySNO(ActorSno._x1_death_orb_master_monster) is { } crucible)
					WhenHeroNears(rest, crucible.Position, MasterCrucibleRange + 35f, () => Say(() => Follower(Myriam), 327931, OnTheRoad));
			});
		}

		void UrzaelCriesOut()
		{
			var crucibleBroke = !Game.Empty;
			Game.AddOnLoadWorldAction(WorldSno.x1_westm_deathorb_kerwinsrow, () =>
			{
				var rest = Game.GetWorld(WorldSno.x1_westm_deathorb_kerwinsrow);
				if (rest.GetActorBySNO(ActorSno._x1_urzael_invisible) is not { } urzael) return;
				if (crucibleBroke)
					foreach (var hero in rest.Players.Values) hero.Conversations.StartConversation(346287, urzael);
				Game.Play(new SceneScript(null, () => true)
					.WaitUntil(() => rest.Players.Values.All(hero => !hero.Conversations.IsOpen(346287)), 10f)
					.Then(urzael.HideFromPlayers));
			});
		}

		// Each hero hears only the spirit of their own past.
		sealed class SpiritTalks(ActorSno spirit, int conversation) : QuestEvent(0)
		{
			public override void Execute(World world)
			{
				foreach (var hero in world.Players.Values)
					if (world.GetActorsBySNO(spirit).OfType<A5ClassGhost>().Where(ghost => ghost.IsMeantFor(hero))
							.MinBy(ghost => PowerSystem.PowerMath.Distance2D(ghost.Position, hero.Position)) is { } own)
						hero.Conversations.StartConversation(conversation, own);
			}
		}

		void RevealClassSpirits() => Game.AddOnLoadWorldAction(WorldSno.x1_fortress_level_02, () =>
		{
			foreach (var spirit in StartsHiddenActors.ClassSpirits) RevealStartsHidden(Game.GetWorld(WorldSno.x1_fortress_level_02), spirit);
		});
	}
}
