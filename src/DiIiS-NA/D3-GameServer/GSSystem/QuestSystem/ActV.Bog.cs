using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// Four passages leave the Paths of the Drowned, each under a sigil, and only one leads to the Ruins of Corvus. Every
	// Nephalem Guidestone crosses out a wrong one.
	public partial class ActV
	{
		sealed record Sigil(int ExitScene, ActorSno DoorRune, AnimationSno DoorFades, AnimationSno DoorGone,
			ActorSno StoneRune, AnimationSno StoneFades, AnimationSno StoneGone, int Eliminated, int Step);

		// Wind, Fire, Leaf and Wave, in the order of the quest's objectives. Which rune is which wind is not in the data.
		static readonly Sigil[] Sigils =
		{
			new(265624, ActorSno._x1_bog_beacon_door_rune_a, AnimationSno.x1_bog_beacon_door_rune_a_death, AnimationSno.x1_bog_beacon_door_rune_a_dead,
				ActorSno._x1_bog_beacon_a, AnimationSno.x1_bog_beacon_a_death, AnimationSno.x1_bog_beacon_a_dead, 6, 61),
			new(265655, ActorSno._x1_bog_beacon_door_rune_b, AnimationSno.x1_bog_beacon_door_rune_b_death, AnimationSno.x1_bog_beacon_door_rune_b_dead,
				ActorSno._x1_bog_beacon_b, AnimationSno.x1_bog_beacon_b_death, AnimationSno.x1_bog_beacon_b_dead, 7, 98),
			new(265678, ActorSno._x1_bog_beacon_door_rune_c, AnimationSno.x1_bog_beacon_door_rune_c_death, AnimationSno.x1_bog_beacon_door_rune_c_dead,
				ActorSno._x1_bog_beacon_c, AnimationSno.x1_bog_beacon_c_death, AnimationSno.x1_bog_beacon_c_dead, 8, 101),
			new(265693, ActorSno._x1_bog_beacon_door_rune_d, AnimationSno.x1_bog_beacon_door_rune_d_death, AnimationSno.x1_bog_beacon_door_rune_d_dead,
				ActorSno._x1_bog_beacon_d, AnimationSno.x1_bog_beacon_d_death, AnimationSno.x1_bog_beacon_d_dead, 9, 102),
		};

		static readonly WorldSno[] DeadEnds =
			{ WorldSno.x1_catacombs_fakeentrance_02, WorldSno.x1_catacombs_fakeentrance_03, WorldSno.x1_catacombs_fakeentrance_04 };

		// Retail's two other stones have no marker in the data. One stands on the way to each pair of passages.
		static readonly Vector3D[] OtherStones = { new(420f, 1140f, 0f), new(540f, 420f, 0f) };

		// The stone's marker set (341213) puts its runes this far around it.
		static readonly Vector3D[] RunePlaces = { new(0f, 6f, 0.1f), new(5.9f, 0f, 0.1f), new(-5.7f, 0f, 0.1f), new(0f, -5.8f, 0.1f) };

		const float GreatHallRange = 60f;

		readonly HashSet<Sigil> _eliminated = new();

		sealed class Do(Action action) : QuestEvent(0)
		{
			public override void Execute(World world) => action();
		}

		static bool IsAtTheGreatHall(Player hero) => hero.World?.SNO == WorldSno.x1_catacombs_level02 &&
			hero.World.GetActorBySNO(ActorSno._x1_boss_portal_adria) is { } door &&
			PowerSystem.PowerMath.Distance2D(hero.Position, door.Position) <= GreatHallRange;

		static Portal PassageOf(World bog, Sigil sigil) => bog.GetActorsBySNO(ActorSno._g_portal_square_blue).OfType<Portal>()
			.First(portal => portal.CurrentScene?.SceneSNO.Id == sigil.ExitScene);

		static bool LeadsToCorvus(World bog, Sigil sigil) => PassageOf(bog, sigil).Destination.WorldSNO == (int)WorldSno.x1_catacombs_level01;

		void SearchForThePassage()
		{
			_eliminated.Clear();
			Game.AddOnLoadWorldAction(WorldSno.x1_bog_01, () =>
			{
				if (!At(TheWitch, 73) || _eliminated.Count > 0) return;
				var bog = Game.GetWorld(WorldSno.x1_bog_01);
				foreach (var place in OtherStones)
				{
					bog.SpawnMonster(ActorSno._x1_bog_catacombsportal_beaconloc, place);
					foreach (var (sigil, offset) in Sigils.Zip(RunePlaces)) bog.SpawnMonster(sigil.StoneRune, place + offset);
				}
				EliminateOne(bog);
			});
			// No objective of its own: an arrow or a marker would give the right passage away.
			Game.AddOnLoadWorldAction(WorldSno.x1_catacombs_level01, () =>
			{
				if (At(TheWitch, 73)) Game.QuestManager.Advance();
			});
			ListenForStone();
			WatchDeadEnds();
			AddUniqueFollower(Game.GetWorld(WorldSno.x1_westmarch_hub), Lorath);
			LorathSays(347205, 73);
			LorathMuses(350609, 73);
		}

		void ListenForStone() => ListenInteract(ActorSno._x1_bog_catacombsportal_beaconloc, 1, new Do(UseStone), WorldSno.x1_bog_01, taskIndex: 10);

		void UseStone()
		{
			var bog = Game.GetWorld(WorldSno.x1_bog_01);
			EliminateOne(bog);
			if (_eliminated.Count < Sigils.Length - 1)
			{
				HeroesSay(bog, 351902);
				QuestTriggers.Remove((int)ActorSno._x1_bog_catacombsportal_beaconloc);
				ListenForStone();
				return;
			}
			HeroesSay(bog, 351884);
			Game.QuestManager.Quests[TheWitch].Steps[73].NextStep = Sigils.Single(sigil => !_eliminated.Contains(sigil)).Step;
			Game.QuestManager.Advance();
		}

		void EliminateOne(World bog)
		{
			var wrong = Sigils.Where(sigil => !_eliminated.Contains(sigil) && !LeadsToCorvus(bog, sigil)).ToList();
			if (wrong.Count == 0) return;
			var sigil = wrong.PickRandom();
			_eliminated.Add(sigil);
			FadeRunes(bog, sigil);
			WatchPassages(bog);
			if (_eliminated.Count > 1)
			{
				Game.QuestManager.NotifyQuest(1, true, sigil.Eliminated);
				return;
			}
			// The client takes an objective's counter only once it knows the step.
			Game.Play(new SceneScript(null, () => At(TheWitch, 73)).Wait(0.5f).Then(() => Game.QuestManager.NotifyQuest(1, true, sigil.Eliminated)));
		}

		static void FadeRunes(World bog, Sigil sigil)
		{
			foreach (var (rune, fades, gone) in new[] { (sigil.DoorRune, sigil.DoorFades, sigil.DoorGone), (sigil.StoneRune, sigil.StoneFades, sigil.StoneGone) })
				foreach (var actor in bog.GetActorsBySNO(rune))
				{
					actor.SetIdleAnimation(gone);
					actor.PlayActionAnimation(fades);
				}
		}

		void EnterThePassageOf(Sigil right)
		{
			_eliminated.Clear();
			_eliminated.UnionWith(Sigils.Where(sigil => sigil != right));
			Game.AddOnLoadWorldAction(WorldSno.x1_bog_01, () =>
			{
				if (!At(TheWitch, right.Step)) return;
				var bog = Game.GetWorld(WorldSno.x1_bog_01);
				if (!LeadsToCorvus(bog, right))
				{
					// A resumed game has shuffled the passages again, but the quest has named this one.
					var (named, other) = (PassageOf(bog, right), PassageOf(bog, Sigils.First(sigil => LeadsToCorvus(bog, sigil))));
					(named.Destination, other.Destination) = (other.Destination, named.Destination);
					foreach (var wrong in _eliminated) FadeRunes(bog, wrong);
					Game.QuestManager.AutoSetQuestMarker();
				}
				WatchPassages(bog);
			});
			ListenTeleport(283553, new AdvanceWithNotify());
			WatchDeadEnds();
			AddUniqueFollower(Game.GetWorld(WorldSno.x1_westmarch_hub), Lorath);
		}

		void WatchPassages(World bog)
		{
			Approaches.RemoveAll(approach => approach.World == bog);
			foreach (var sigil in Sigils)
				WhenHeroNears(bog, PassageOf(bog, sigil).Position, 35f, () => HeroesSay(bog,
					_eliminated.Contains(sigil) ? 351834 : _eliminated.Count == Sigils.Length - 1 ? 351869 : 351849));
		}

		void WatchDeadEnds()
		{
			var step = Game.CurrentStep;
			foreach (var sno in DeadEnds)
				Game.AddOnLoadWorldAction(sno, () =>
				{
					var passage = Game.GetWorld(sno);
					if (At(TheWitch, step) && passage.GetActorsBySNO(ActorSno._g_portal_ladder_veryshort_blue).OfType<Portal>()
							.FirstOrDefault(portal => portal.Destination?.WorldSNO == -1) is { } end)
						WhenHeroNears(passage, end.Position, 60f, () => HeroesSay(passage, 341467));
				});
		}
	}
}
