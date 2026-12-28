using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// The side events of the campaign. Their conductors are not in the client data: cast, places, groups and steps are the
	// data's, the order of the lines is retail's.
	public partial class ActV
	{
		const int LastStand = 322261, ShamefulDeath = 321939, RebelliousRabble = 336583, LostPatrol = 357198, NobleDeaths = 361550,
			MagicMisfire = 356582, TrueSonOfTheWolf = 356212, WalkInThePark = 348273, ResearchProblems = 343103, LostTreasure = 338054,
			TheHive = 353677, WarThatTimeForgot = 301058;

		internal static readonly (int Quest, int[] Steps)[] SideEventSteps =
		{
			(LastStand, new[] { -1, 1, 3, 5 }),
			(ShamefulDeath, new[] { -1, 1, 4, 6, 8, 10 }),
			(RebelliousRabble, new[] { -1, 6, 1, 3, 5 }),
			(LostPatrol, new[] { -1, 1, 3, 5, 7, 9 }),
			(NobleDeaths, new[] { -1, 1, 6, 3, 5 }),
			(MagicMisfire, new[] { -1, 1, 6, 3, 5 }),
			(TrueSonOfTheWolf, new[] { -1, 1, 3, 5, 7 }),
			(WalkInThePark, new[] { -1, 1, 3, 6 }),
			(ResearchProblems, new[] { -1, 3, 6, 8, 10 }),
			(LostTreasure, new[] { -1, 3, 6, 11, 5 }),
			(TheHive, new[] { -1, 1, 3, 5, 7 }),
			(WarThatTimeForgot, new[] { -1, 7, 2, 1 }),
		};

		void PlaceSideEvents()
		{
			foreach (var street in WestmarchHouses.Streets) InWorld(street, WestmarchHouses.OpenDoors);

			InHouse(WorldSno.x1_westm_int_rescue_guards_01, LastStand, TheLastStand);
			InHouse(WorldSno.x1_westm_int_gen_a_01_captainstokely, ShamefulDeath, AShamefulDeath);
			InHouse(WorldSno.x1_westm_int_gen_a_03_kingevent01, RebelliousRabble, TheRebelliousRabble);
			InHouse(WorldSno.x1_westm_int_rescue_guards_02, LostPatrol, TheLostPatrol);
			InHouse(WorldSno.x1_westm_int_gen_b_02_kingevent02, NobleDeaths, NoblesDie);
			InHouse(WorldSno.x1_westm_int_gen_a_01zombiesorcerer, MagicMisfire, AMagicMisfire);
			InHouse(WorldSno.x1_westm_int_gen_a_04_kingevent03, TrueSonOfTheWolf, TheTrueSonOfTheWolf);

			InScene(WorldSno.x1_westm_zone_01, WalkInThePark, WalkIntoTheTrap, 289135);
			InScene(WorldSno.x1_bog_01, ResearchProblems, HelpTheResearcher, 341531, 306986);
			InScene(WorldSno.x1_catacombs_level02, LostTreasure, OpenTheTreasureRoom, 256956);
			InScene(WorldSno.x1_pand_ext_2_battlefields, TheHive, DestroyTheHive, 352998);
			InScene(WorldSno.x1_pand_ext_2_battlefields, WarThatTimeForgot, EndTheForgottenWar, 300692);
		}

		void InWorld(WorldSno sno, Action<World> prepare) => Game.AddOnLoadWorldAction(sno, () => prepare(Game.GetWorld(sno)));

		void InHouse(WorldSno sno, int quest, Action<SideEvent> direct) => InWorld(sno, house =>
			Direct(new SideEvent(Game, quest, house, new Vector3D(0f, 0f, 0f)), direct));

		// A map can hold several copies of a scene, but the event plays once: at the first one a hero comes to.
		void InScene(WorldSno sno, int quest, Action<SideEvent> direct, params int[] scenes) => InWorld(sno, world =>
		{
			foreach (var scene in world.Scenes.Values.Where(scene => scenes.Contains(scene.SceneSNO.Id)))
				Direct(new SideEvent(Game, quest, world, scene.Position), direct);
		});

		static void Direct(SideEvent story, Action<SideEvent> direct)
		{
			direct(story);
			story.Play();
		}

		bool HasBegun(int quest) => Game.QuestManager.SideQuests[quest].Steps[-1].Completed;

		static Actor Nearest(SideEvent story, ActorSno sno, float x, float y) =>
			story.World.GetActorsBySNO(sno).Where(actor => !actor.Dead).MinBy(actor => PowerMath.Distance2D(actor.Position, story.Spot(x, y)));

		#region Houses of Westmarch
		void TheLastStand(SideEvent story)
		{
			const int reapers = 1956459343;
			InteractiveNPC Captain() => story.World.GetActorBySNO(ActorSno._x1_survivorcaptain_rescue_guards) as InteractiveNPC;
			story.Meanwhile(part => Speak(part.WaitUntil(() => story.HeroAt(155f, 190f, 45f)), story.World,
				() => Nearest(story, ActorSno._x1_westmhub_guard, 155f, 190f), 303779));
			story.Advance().Kill(() => story.Group(reapers)).Advance().Talk(Captain, 310716).Advance();
		}

		static IEnumerable<Actor> Raise(SideEvent story, IEnumerable<Actor> corpses) => corpses.ToList().Select(corpse =>
		{
			var archer = corpse.SNO.ToString().Contains("skeletonarcher");
			var place = corpse.Position;
			corpse.PlayEffectGroup(295060);
			corpse.Destroy();
			return (Actor)story.World.SpawnMonster(archer ? ActorSno._x1_skeletonarcher_westmarch_a : ActorSno._x1_skeleton_westmarch_ghost_a, place);
		}).Where(risen => risen != null);

		static List<Actor> Corpses(SideEvent story, int group)
		{
			var corpses = story.Group(group);
			foreach (var corpse in corpses.OfType<ActorSystem.Implementations.Spawners.x1_Skeleton_Westmarch_CorpseSpawn>()) corpse.WaitsForEvent = true;
			return corpses;
		}

		void AShamefulDeath(SideEvent story)
		{
			var soldiers = Corpses(story, 2089994253);
			InteractiveNPC body = null, soul = null;
			Actor GhostAt(float x, float y) => Nearest(story, ActorSno._x1_temp_westm_ghostsoldier_01, x, y);
			void Appear(InteractiveNPC ghost, Vector3D place = null)
			{
				if (place != null) ghost.Teleport(place);
				Show(ghost);
			}
			story.Do(() =>
				{
					(body, soul) = (story.Speaker(GhostAt(96f, 177f)), story.Speaker(GhostAt(80f, 136f)));
					body.HideFromPlayers();
					soul.HideFromPlayers();
				})
				.When(() => story.HeroAt(95f, 180f, 25f)).Do(() => Appear(body)).Say(() => body, 321935).Advance()
				.Kill(() => Raise(story, soldiers).ToList()).Do(() =>
				{
					body.FadeAway();
					Appear(soul);
				}).Advance()
				.Talk(() => soul, 321941).Advance()
				.Do(() =>
				{
					Open(story.World, ActorSno._x1_westm_door_wide_locked);
					foreach (var wall in story.World.GetActorsBySNO(ActorSno._door_invisible_collision)) wall.Destroy();
				})
				.Kill(() => story.Spawn(ActorSno._x1_westmarchbrute_a_unique_captainstokely, 1, story.Spot(74f, 58f, 10f)))
				.Do(() => Appear(soul, story.Spot(74f, 72f, 10f))).Advance()
				.Talk(() => soul, 321943).Advance()
				.Wait(3f).Do(() => soul.FadeAway());
		}

		void TheRebelliousRabble(SideEvent story)
		{
			const int entrance = 817626048, house = 817626052;
			const ActorSno severin = ActorSno._x1_npc_westmarch_male_a_severin;
			var rooms = new[] { 817626051, 817626049, 817626050 }.Select(story.Group).ToList();
			var reapers = story.Tagged(MarkerKeys.Group2Hash, house);
			var source = story.World.GetActorBySNO(severin);
			InteractiveNPC waiting = null;
			var saved = 0;

			// He goes through the house with the heroes, and does not leave it.
			story.Meanwhile(part => part.WaitUntil(() =>
			{
				if (waiting != null) return true;
				var inside = story.World.Players.Values.FirstOrDefault(hero => !hero.BetweenWorlds);
				if (HasFollower(severin) && Follower(severin)?.World != story.World) DestroyFollower(severin);
				if (inside != null && !HasFollower(severin)) inside.AddFollower(source);
				return false;
			}));
			story.Meanwhile(part =>
			{
				Speak(part.WaitUntil(() => Follower(severin) != null).Wait(1f), story.World, () => Follower(severin), 336502);
				Speak(part.WaitUntil(() => Game.QuestManager.SideQuests[RebelliousRabble].Steps[6].Completed),
					story.World, () => Follower(severin), 336530);
				Speak(part.WaitUntil(() => story.HeroAt(215f, 152.8f, 21.7f) || saved > 0), story.World, () => Follower(severin), 336534);
			});
			story.Advance().Do(() => SideEvent.Mark(reapers))
				.When(() => SideEvent.AreDead(story.Group(entrance)) || story.HeroAt(145.2f, 186.1f, 12f)).Advance()
				.When(() =>
				{
					var free = rooms.Count(room => SideEvent.AreDead(room));
					if (free > saved) story.Count(1, saved = free, free == rooms.Count);
					return SideEvent.AreDead(reapers);
				}).Advance()
				.Do(() =>
				{
					var hero = story.World.Players.Values.FirstOrDefault();
					waiting = FollowerWaits(severin, severin) ?? story.Speaker(story.World.SpawnMonster(severin, hero?.Position ?? source.Position));
				})
				.Talk(() => waiting, 336510).Advance();
		}

		void TheLostPatrol(SideEvent story)
		{
			InteractiveNPC Chief() => story.World.GetActorBySNO(ActorSno._x1_survivorcaptain_rescue_guards_02) as InteractiveNPC;
			story.Advance().Talk(Chief, 306927).Advance()
				.Do(() => Open(story.World, ActorSno._x1_westm_door_wide_clicky))
				.Kill(() => story.Spawn(ActorSno._x1_shield_skeleton_westmarch_a, 3, story.Spot(104.6f, 66.6f, 10f))
					.Concat(story.Spawn(ActorSno._x1_skeletonarcher_westmarch_a, 5, story.Spot(93.4f, 74.5f, 10f)))).Advance()
				.Kill(() => story.Spawn(ActorSno._x1_floaterangel_unique_03, 1, story.Spot(95.8f, 68f, 10.3f))).Advance()
				.Talk(Chief, 351830).Advance();
		}

		void NoblesDie(SideEvent story)
		{
			var conspirators = story.World.GetActorsBySNO(ActorSno._x1_westmarch_male_event_kingevent2);
			var gorrel = story.Speaker(story.World.GetActorBySNO(ActorSno._x1_npc_westmarch_gorrel_nonunique));
			SideEvent.Hold(conspirators, true);
			story.Meanwhile(part =>
			{
				HeroesAnswer(part.WaitUntil(() => story.HeroAt(91.6f, 140.5f, 49f)), story.World, 344958);
				HeroesAnswer(part.WaitUntil(() => story.HeroAt(167f, 112.2f, 15f)), story.World, 344976);
			});
			story.Advance().When(() => story.HeroAt(190.4f, 25.1f, 38f)).Say(() => gorrel, 336857).Advance()
				.Talk(() => gorrel, 336638).Advance()
				.Kill(() =>
				{
					var place = gorrel.Position;
					gorrel.Destroy();
					SideEvent.Hold(conspirators, false);
					return conspirators.Concat(story.Spawn(ActorSno._x1_npc_westmarch_gorrel, 1, place));
				}).Advance();
		}

		void AMagicMisfire(SideEvent story)
		{
			(float X, float Y)[] piles = { (146f, 167f), (86f, 166.5f), (105f, 196.5f), (115f, 193.5f), (121.5f, 155f) };
			InteractiveNPC Sorcerer() => story.World.GetActorBySNO(ActorSno._x1_npc_zombiecellar_male_a) as InteractiveNPC;
			var risen = new List<Actor>();
			story.Talk(Sorcerer, 283067).Advance().Say(Sorcerer, 283083)
				.Do(() =>
				{
					foreach (var (x, y) in piles)
						risen.AddRange(story.Spawn(ActorSno._x1_zombieskinny_a, 2, story.Spot(x, y)).Concat(story.Spawn(ActorSno._x1_zombie_a, 1, story.Spot(x, y))));
				})
				.Say(Sorcerer, 283254).Kill(() => risen).Advance()
				.Kill(() => story.Spawn(ActorSno._x1_floaterangel_a_zombiesorcerer_unique, 1, story.Spot(108f, 155.7f, 0.8f))).Advance()
				.HeroesSay(300797).Talk(Sorcerer, 300813).Advance();
		}

		void TheTrueSonOfTheWolf(SideEvent story)
		{
			const int rebels = -216585917;
			var guards = story.Group(rebels).OfType<Monster>().Cast<Actor>().ToList();
			var reserves = story.Group(rebels).OfType<Spawner>().Select(spawner => (spawner.Position,
				Sno: spawner.Tags.ContainsKey(MarkerKeys.SpawnActor) ? (ActorSno)spawner.Tags[MarkerKeys.SpawnActor].Id : ActorSno._x1_westmarchguard_melee_event_kingevent3)).ToList();
			SideEvent.Hold(guards, true);
			var aldritch = story.World.GetActorBySNO(ActorSno._x1_npc_westmarch_aldritch) as InteractiveNPC;
			var usurper = new List<Actor>();
			story.Meanwhile(part =>
			{
				part.WaitUntil(() => usurper.Count > 0);
				for (var wave = 0; wave < 3; wave++)
					part.Wait(7f).Then(() =>
					{
						if (SideEvent.AreDead(usurper)) return;
						foreach (var (place, sno) in reserves) story.Spawn(sno, 1, place);
					});
			});
			story.Advance().When(() => story.HeroAt(117.6f, 151.7f, 22f)).Advance()
				.Talk(() => aldritch, 336713).Advance()
				.Say(() => aldritch, 336725)
				.Kill(() =>
				{
					var place = aldritch.Position;
					aldritch.Destroy();
					usurper.AddRange(story.Spawn(ActorSno._x1_npc_westmarch_aldritch, 1, place));
					SideEvent.Hold(guards, false);
					return usurper;
				}).Advance();
		}
		#endregion

		#region Scenes of the maps
		void WalkIntoTheTrap(SideEvent story)
		{
			var (within, around) = (Corpses(story, 29220800), Corpses(story, 29220801));
			List<Door> GatesAt(params (float X, float Y)[] spots) => spots.Select(spot => Nearest(story, ActorSno._x1_westm_door_gate_soul, spot.X, spot.Y))
				.OfType<Door>().Distinct().ToList();
			var inner = GatesAt((138f, 82f), (175f, 97f));
			var outer = GatesAt((108f, 93f), (142f, 136f), (194f, 137f));
			var held = new List<Door>();
			void Bar(List<Door> gates, bool barred)
			{
				foreach (var gate in gates)
					if (barred) gate.Close();
					else gate.Open();
				if (barred) held.AddRange(gates);
				else held.RemoveAll(gates.Contains);
			}
			// Nobody can close the way for those who died or left.
			story.Meanwhile(part => part.WaitUntil(() =>
			{
				if (held.Count > 0 && !story.HeroAt(162.5f, 77.5f, 90f)) Bar(held.ToList(), false);
				return false;
			}));
			story.When(() => story.HeroAt(162.5f, 60f, 28f)).Do(() => Bar(inner.Concat(outer).ToList(), true)).Advance()
				.Kill(() => Raise(story, within).ToList()).Do(() => Bar(inner, false)).Advance()
				.Kill(() => Raise(story, around).ToList()).Do(() => Bar(outer, false)).Advance();
		}

		void HelpTheResearcher(SideEvent story)
		{
			const int terrors = 1204817457, first = 1204817458, second = 1204817459;
			bool Here(Actor actor) => PowerMath.Distance2D(actor.Position, story.Spot(60f, 60f)) < 90f;
			List<Actor> Bogans(int group) => story.Group(group).OfType<Spawner>().Where(Here).ToList().SelectMany(spawner => spawner.SNO switch
			{
				ActorSno._x1_bog_spawner_bogmelee_a_3bears => story.Spawn(ActorSno._x1_bogfamily_melee_a, 3, spawner.Position),
				ActorSno._x1_spawner_bogfamily_melee_a_jump20unit_immediate => story.Spawn(ActorSno._x1_bogfamily_melee_a, 2, spawner.Position),
				ActorSno._x1_bog_spawner_bogranged_a => story.Spawn(ActorSno._x1_bogfamily_ranged_a, 1, spawner.Position),
				_ => new List<Actor>()
			}).ToList();
			InteractiveNPC researcher = null;
			story.When(() => !HasBegun(ResearchProblems) && story.HeroAt(66f, 59.2f, 45f)).Do(() =>
					researcher = story.Speaker(Nearest(story, ActorSno._omninpc_tristram_male_e_angrybatsevent, 60f, 60f)))
				.Advance().Kill(() => story.Group(terrors).Where(Here)).Advance()
				.Talk(() => researcher, 343142).Advance()
				.Do(() => story.Meanwhile(part => Speak(part.Wait(4f), story.World, () => researcher, 343157)))
				.Kill(() => Bogans(first)).Kill(() => Bogans(second)).Advance()
				.Say(() => researcher, 343417);
		}

		void OpenTheTreasureRoom(SideEvent story)
		{
			bool Here(Actor actor) => PowerMath.Distance2D(actor.Position, story.Spot(120f, 120f)) < 120f;
			List<T> All<T>(ActorSno sno) where T : Actor => story.World.GetActorsBySNO(sno).OfType<T>().Where(Here).ToList();
			var switches = All<NephalemSwitch>(ActorSno._x1_catacombs_nephalem_event_switch);
			var doors = All<Door>(ActorSno._x1_catacombs_door_a);
			var chest = All<Actor>(ActorSno._x1_catacombs_chest_rare_treasureroom).FirstOrDefault();
			if (switches.Count < 3 || chest == null) return;
			(ActorSno Sno, int Count, float X, float Y)[] guards =
			{
				(ActorSno._x1_monstrosity_scorpionbug_a, 2, 107f, 101f), (ActorSno._x1_monstrosity_scorpionbug_a, 2, 112f, 118f), (ActorSno._x1_monstrosity_scorpionbug_a, 2, 101f, 128f),
				(ActorSno._x1_ghost_a, 1, 147.6f, 137.6f), (ActorSno._x1_ghost_a, 1, 111f, 54f), (ActorSno._x1_ghost_a, 2, 60.5f, 117f),
				(ActorSno._x1_demonmelee_a, 1, 145f, 117.7f), (ActorSno._x1_demonmelee_a, 1, 107.5f, 164.9f),
			};
			void Ward(bool warded)
			{
				foreach (var door in doors)
				{
					door.Attributes[GameAttributes.Disabled] = warded;
					door.Attributes.BroadcastChangedIfRevealed();
				}
			}
			int Activated() => switches.Count(gizmo => gizmo.IsActivated);
			var shown = 0;
			Ward(true);
			story.When(() => !HasBegun(LostTreasure) && (Activated() > 0 || story.HeroAt(106.5f, 111.7f, 50f))).Advance()
				.When(() => Activated() > 0).Advance()
				.When(() =>
				{
					var more = Activated() - 1;
					if (more > shown) story.Count(0, shown = more, more == 2);
					return more >= 2;
				})
				.Do(() =>
				{
					foreach (var (sno, count, x, y) in guards) SideEvent.Mark(story.Spawn(sno, count, story.Spot(x, y)));
					Ward(false);
					foreach (var door in doors) door.Open();
				}).Advance()
				.When(() => chest.World == null || chest.Attributes[GameAttributes.Gizmo_Has_Been_Operated]).Advance();
		}

		void DestroyTheHive(SideEvent story)
		{
			var clusters = story.World.GetActorsBySNO(ActorSno._x1_pand_ext_event_hive_blocker);
			story.When(() => story.HeroAt(111.2f, 126.1f, 77f) || clusters.Any(cluster => cluster.Dead)).Advance()
				.Do(() => SideEvent.Mark(clusters)).When(() => clusters.Any(cluster => cluster.Dead)).Advance()
				.When(() => SideEvent.AreDead(clusters)).Advance()
				.Kill(() => story.Spawn(ActorSno._x1_rockling_event_rockhive_queen, 1, story.Spot(86.2f, 94.9f, -17.4f))).Advance();
		}

		// Volux can fall at any time, for his siege rune (SiegeRunes); the event then goes on from there.
		void EndTheForgottenWar(SideEvent story)
		{
			var prison = story.World.GetActorBySNO(ActorSno._x1_pandext_time_activator);
			var volux = story.World.GetActorBySNO(ActorSno._x1_bigred_chronodemon_event_forgottenwar);
			var erelus = story.World.GetActorBySNO(ActorSno._x1_angel_trooperboss_event_forgottenwar);
			if (prison == null || volux == null || erelus == null) return;
			var leaders = new[] { volux, erelus };
			var fallen = new bool[leaders.Length];
			bool Fighting() => leaders.Any(leader => leader.Dead);
			bool IsOpen() => prison.World == null || prison.Attributes[GameAttributes.Gizmo_Has_Been_Operated];

			story.Meanwhile(part => Speak(part.WaitUntil(() => IsOpen() && story.HeroAt(139.9f, 106.4f, 60f)), story.World,
				() => Nearest(story, ActorSno._x1_angel_trooper_event_forgottenwar, 139.9f, 106.4f), 301090));
			foreach (var (leader, line) in new[] { (volux, 301094), (erelus, 301097) })
				story.Meanwhile(part => Speak(part.WaitUntil(() => HeroNear(story.World, leader.Position, 40f)), story.World,
					() => leader.Dead ? null : leader, line));
			story.When(() => story.HeroAt(168.5f, 32.3f, 35f) || IsOpen() || Fighting()).Advance()
				.When(() => IsOpen() || Fighting()).Do(() =>
				{
					foreach (var bubble in story.World.GetActorsBySNO(ActorSno._x1_pand_ext_forgottenwar_chrono_bubble)) bubble.FadeAway();
					SideEvent.Mark(leaders.Where(leader => !leader.Dead));
				}).Advance()
				.When(() =>
				{
					for (var i = 0; i < leaders.Length; i++)
						if (leaders[i].Dead && !fallen[i]) story.Count(i, 1, fallen[i] = true);
					return SideEvent.AreDead(leaders);
				}).Advance();
		}
		#endregion
	}
}
