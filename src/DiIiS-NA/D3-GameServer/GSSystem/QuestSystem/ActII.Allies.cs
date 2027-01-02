using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActII
	{
		// For a boss who still has something to say.
		static void HoldBack(Actor boss, bool held)
		{
			if (boss == null) return;
			boss.Disable = held;
			boss.Attributes[GameAttributes.Invulnerable] = held;
			boss.Attributes.BroadcastChangedIfRevealed();
		}

		#region The Enchantress

		// The group tag of the ambush's markers, in the scene of the illusory wall, and the middle of them.
		const int Ambush = -1206770000, IllusoryWall = 31389;
		static readonly Vector3D AmbushPlace = new(190f, 162f, 189f);
		InteractiveNPC _eirenaAtTheBridge;

		void WalkIntoTheAmbush(World town)
		{
			// "There are illusions out there..."
			EscortSays(ActorSno._enchantressnpc, 198467, 5f);

			var ambush = town.GetActorsInGroup(Ambush).Where(a => a.SNO == ActorSno._spawner_triune_cultist_c_immediately).ToList();
			foreach (var other in town.GetActorsBySNO(ActorSno._spawner_triune_cultist_c_immediately).Except(ambush).ToList())
			{
				town.SpawnMonster(ActorSno._triunecultist_c, other.Position);
				other.Destroy();
			}
			var posts = ambush.Select(a => new Vector3D(a.Position)).ToList();
			// One stays until then, for the quest marker.
			foreach (var post in ambush.Skip(1)) post.Destroy();

			var place = PlaceIn(town, IllusoryWall, AmbushPlace);
			ListenProximity(ActorSno._spawner_triune_cultist_c_immediately,
				hero => hero.World == town && PowerMath.Distance2D(hero.Position, place) < 45f, new RunScript(() =>
				{
					QuestTriggers.Remove((int)ActorSno._spawner_triune_cultist_c_immediately);
					// "Be careful... They are very near to us."
					StartConversation(town, 169360);
					Game.Play(new SceneScript(town, () => IsAt(80322, 61)).Wait(4f).Then(() =>
					{
						ambush.FirstOrDefault()?.Destroy();
						SpringTheAmbush(town, posts);
					}));
				}));
		}

		void SpringTheAmbush(World town, List<Vector3D> posts)
		{
			var cultists = posts.Select(post => town.SpawnMonster(ActorSno._triunecultist_c, post)).Where(c => c != null).ToList();
			ListenKill(ActorSno._triunecultist_c, cultists.Count, new Advance(), WorldSno.caout_town, taskIndex: 1,
				targetIds: new ConcurrentDictionary<uint, byte>(cultists.ToDictionary(c => c.GlobalID, _ => (byte)0)));
			foreach (var hero in town.Players.Values)
				hero.Conversations.StartConversation(86460, cultists[0], requirePresentSpeakers: true);
		}

		#endregion
		#region Zoltun Kulle

		const ActorSno KullesSpirit = ActorSno._zoltunkullefollower;
		const int OasisWaypoint = 143181, AqueductGate = 57508, Terminus = 31076, KullesSanctum = 59810;

		bool _kulleHasRisen;

		// His head travels in the hero's bag, from Leah's camp to the ritual that gives him his body back.
		protected override ActorSno? Companion => (Game.CurrentQuest, Game.CurrentStep) switch
		{
			(57335, not -1) => KullesSpirit,
			(57337, -1 or 25 or 39 or 35 or 41 or 0) => KullesSpirit,
			(57337, 3) when !_kulleHasRisen => KullesSpirit,
			_ => null
		};

		void SetOutWithKulle(World town)
		{
			// "We should bring Kulle's head with us."
			EscortSays(KullesSpirit, 204714);
			WhenHeroNears(town, PlaceIn(town, OasisWaypoint, new Vector3D(27.24f, 35.75f, 0.1f)), 40f, () => EscortSays(KullesSpirit, 148643));
			// "I can open this gate for you."
			WhenHeroNears(town, PlaceIn(town, AqueductGate, new Vector3D(144.31f, 90.01f, 8.51f)), 30f, () => EscortSays(KullesSpirit, 155292, 0f));
		}

		void KulleInHisArchives()
		{
			var entered = false;
			foreach (var level in new[] { WorldSno.a2dun_zolt_level01, WorldSno.a2dun_zolt_level02 })
				Game.AddOnLoadWorldAction(level, () =>
				{
					if (entered || !IsAt(57337, 35)) return;
					entered = true;
					EscortSays(KullesSpirit, 148796);
				});
			Game.Play(new SceneScript(null, () => IsAt(57337, 35))
				.WaitUntil(() => QuestTriggers.TryGetValue((int)ActorSno._a2dun_zolt_centerpiece_a, out var locks) && locks.Counter > 0)
				.Then(() => EscortSays(KullesSpirit, 62519)));
		}

		void KulleRises()
		{
			var terminus = Game.GetWorld(WorldSno.a2dun_zolt_lobby);
			_kulleHasRisen = true;
			var kulle = terminus.SpawnMonster(ActorSno._zoltunkulleimage, PlaceIn(terminus, Terminus, new Vector3D(252.85f, 280.74f, -10.01f)));
			PlayCutScene(terminus, 62511, ActorSno._zoltunkulleimage, () =>
			{
				kulle.FadeAway();
				kulle.Destroy();
				Game.QuestManager.Advance();
			});
		}

		void KulleBetraysTheHero()
		{
			var sanctum = Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04);
			var kulle = sanctum.GetActorBySNO(ActorSno._zoltunkulle, true);
			HoldBack(kulle, true);
			PlayScene(sanctum, 179614, () => PlayScene(sanctum, 201414, () => PlayScene(sanctum, 202697, Game.QuestManager.Advance)));
		}

		void TheSoulstoneIsTaken()
		{
			var sanctum = Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04);
			foreach (var (ally, place) in new[]
			         {
				         (ActorSno._leahrefugeecamp, new Vector3D(119.55f, 124.53f, 3.56f)),
				         (ActorSno._adria, new Vector3D(122.35f, 103.36f, 2.18f)),
				         (ActorSno._tyrael, new Vector3D(121.17f, 133.51f, 2.14f)),
			         })
			{
				foreach (var actor in sanctum.GetActorsBySNO(ally).Where(a => StartsHiddenActors.IsTagged(a.Tags)))
					actor.Position = PlaceIn(sanctum, KullesSanctum, place);
				RevealStartsHidden(sanctum, ally);
			}
			// "Five Lords of Hell now reside within this stone. This was your doing, Adria!"
			PlayCutScene(sanctum, 167635, ActorSno._leahrefugeecamp, () =>
			{
				LeaveScene(sanctum, ActorSno._leahrefugeecamp, ActorSno._adria, ActorSno._tyrael);
				Game.QuestManager.Advance();
			});
		}

		#endregion
	}
}
