using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	// "Raise the Catapults" (93684/18): Captain Haile's lift ambush, and the event that raises each catapult.
	public partial class ActIII
	{
		private const int LiftAmbush = 106221, RaisingRecruits = 154195, ProtectAndServe = 154436, ManualOverride = CatapultWinch.ManualOverride;
		private const float EventReach = 250f, WaveSeconds = 45f, LastWaveSeconds = 90f;
		private const int DesertedTicks = 1800;

		private sealed record StonefortEvent(int Quest, ActorSno Host, int Talk, Action<StonefortEvent, InteractiveNPC> Begin);

		private StonefortEvent[] _stonefortEvents;
		private readonly HashSet<int> _wonEvents = new();
		private readonly List<Actor> _attackers = new();
		private SceneScript _stonefortEvent;

		private bool RaisingCatapults => AtStep(93684, 18);

		private World Stonefort => Game.GetWorld(WorldSno.a3dun_rmpt_level02);

		private void RaiseTheCatapults()
		{
			_stonefortEvents ??= new StonefortEvent[]
			{
				new(LiftAmbush, ActorSno._a3_rampart_guard_captain, 106161, HoldTheLift),
				new(RaisingRecruits, ActorSno._bastionskeepguard_melee_a_02_event_injured_catapult_follower, 154150, FreeTheRecruits),
				new(ProtectAndServe, ActorSno._a3_rampart_guard_captain_alt, 108631, ProtectTheSoldiers),
				new(ManualOverride, ActorSno._act3_melee_soldier_manual_captain, 149812, TurnTheWinch)
			};
			_wonEvents.Clear();
			ListenForEvents();
			Game.AddOnLoadWorldAction(WorldSno.a3dun_rmpt_level02, OfferEvents);
		}

		private void ListenForEvents()
		{
			foreach (var e in _stonefortEvents.Where(e => !_wonEvents.Contains(e.Quest)))
				ListenConversation(e.Talk, new RunScript(() => Begin(e)), WorldSno.a3dun_rmpt_level02);
		}

		private void OfferEvents()
		{
			if (!RaisingCatapults || _stonefortEvent is { Finished: false }) return;
			ListenForEvents();
			foreach (var e in _stonefortEvents.Where(e => !_wonEvents.Contains(e.Quest)))
				HostOf(e)?.OfferConversation(e.Talk);
			Game.QuestManager.AutoSetQuestMarker();
		}

		private InteractiveNPC HostOf(StonefortEvent e) => Stonefort.GetActorBySNO(e.Host) as InteractiveNPC;

		// Only one event runs at a time: the other hosts wait for its end.
		private void Begin(StonefortEvent e)
		{
			if (!RaisingCatapults || _stonefortEvent is { Finished: false } || HostOf(e) is not { } host) return;
			foreach (var other in _stonefortEvents)
			{
				QuestTriggers.Remove(other.Talk);
				HostOf(other)?.WithdrawConversations();
			}
			_attackers.Clear();
			Game.QuestManager.LaunchSideQuest(e.Quest, forceAbandon: true);
			e.Begin(e, host);
			Game.QuestManager.AutoSetQuestMarker();
		}

		// An event the heroes walk away from starts over when they come back.
		private SceneScript EventScene(StonefortEvent e, Actor host)
		{
			var attendedAt = Game.TickCounter;
			bool Attended()
			{
				if (Stonefort.Players.Values.Any(hero => PowerMath.Distance2D(hero.Position, host.Position) < EventReach))
					attendedAt = Game.TickCounter;
				return Game.TickCounter - attendedAt < DesertedTicks;
			}
			return new SceneScript(Stonefort, () => RaisingCatapults && Attended(), () => End(e));
		}

		private void End(StonefortEvent e)
		{
			if (!_wonEvents.Contains(e.Quest))
			{
				foreach (var attacker in _attackers.Where(a => a.World != null && !a.Dead).ToList()) attacker.Destroy();
				foreach (var recruit in Stonefort.GetActorsBySNO(ActorSno._bastionskeepguard_melee_a_01_event_catapult_follower).ToList())
					if (recruit.CurrentScene == HostOf(e)?.CurrentScene) recruit.Destroy();
				if (Game.CurrentSideQuest == e.Quest)
				{
					Game.QuestManager.AbandonSideQuest();
					Game.QuestManager.SideQuests[e.Quest].Completed = false;
				}
			}
			// Those the heroes left alive are no longer part of the quest.
			foreach (var attacker in _attackers.Where(a => a.World != null && !a.Dead))
			{
				attacker.Attributes[GameAttributes.Quest_Monster] = false;
				attacker.Attributes.BroadcastChangedIfRevealed();
			}
			_attackers.Clear();
			OfferEvents();
		}

		private void AdvanceEvent(StonefortEvent e)
		{
			if (Game.CurrentSideQuest == e.Quest) Game.QuestManager.SideAdvance();
		}

		private void Win(StonefortEvent e)
		{
			_wonEvents.Add(e.Quest);
			AdvanceEvent(e);
		}

		private void RaiseCatapult(StonefortEvent e, ActorSno catapult, int cheer)
		{
			foreach (var arm in Stonefort.GetActorsBySNO(catapult).OfType<ActIIICatapult>()) arm.Raise();
			StartConversation(Stonefort, cheer);
			Win(e);
			Game.QuestManager.CompleteObjective(0);
		}

		private static List<Actor> InSceneOf(Actor host, params ActorSno[] kinds) =>
			host.World.GetActorsBySNO(kinds).Where(a => a.CurrentScene == host.CurrentScene).ToList();

		#region Demons

		private bool Beaten => _attackers.All(a => a.Dead || a.World == null);

		private void Attack(ActorSno demon, Actor post, AnimationSno arrival)
		{
			var world = post.World;
			var ground = world.NearestWalkable(post.Position.X, post.Position.Y, 0f, 15f);
			var place = ground != null && Math.Abs(ground.Z - post.Position.Z) < 5f ? ground : post.Position;
			if (world.SpawnMonster(demon, new Vector3D(place)) is { } attacker) Enlist(attacker, arrival);
		}

		private void Enlist(Actor attacker, AnimationSno arrival)
		{
			attacker.Attributes[GameAttributes.Quest_Monster] = true;
			attacker.Attributes.BroadcastChangedIfRevealed();
			if (arrival != AnimationSno._NONE) attacker.PlayAnimation(5, arrival);
			_attackers.Add(attacker);
		}

		// The scenes mark where troopers climb over the wall and where flyers come down.
		private void Assault(Actor host, int climbers, int flyers)
		{
			foreach (var post in InSceneOf(host, ActorSno._a3_demon_trooper_climb_spawner, ActorSno._a3_ramparts_ambush_demon_climb_spawner)
				.OrderBy(_ => RandomHelper.Next()).Take(climbers))
				Attack(ActorSno._demontrooper_a, post, AnimationSno.demontrooper_wall_climb_01_short);
			foreach (var post in InSceneOf(host, ActorSno._a3_ramparts_ambush_demon_flyer_spawner, ActorSno._spawner_demonflyer_a)
				.OrderBy(post => PowerMath.Distance2D(post.Position, host.Position)).Take(flyers))
				Attack(ActorSno._demonflyer_a, post, AnimationSno.demonflyer_spawn_01);
		}

		#endregion

		#region Recruits

		private void SendRecruits(Actor host, Vector3D from)
		{
			foreach (var gate in InSceneOf(host, ActorSno._a3dun_rmpt_catapult_follower_event_gate).OfType<Door>())
				if (!gate.isOpened) gate.Open();
			var ropes = InSceneOf(host, ActorSno._a3dun_rmpt_ropeswitch_a);
			var place = 0;
			foreach (var station in InSceneOf(host, ActorSno._spheretrigger).OrderBy(s => PowerMath.Distance2D(s.Position, from)))
			{
				var world = host.World;
				var start = world.NearestWalkable(from.X, from.Y, 2.5f * place, 2.5f * place + 10f) ?? from;
				var recruit = world.SpawnMonster(ActorSno._bastionskeepguard_melee_a_01_event_catapult_follower, start);
				if (recruit == null) continue;
				recruit.Attributes[GameAttributes.Invulnerable] = true;
				recruit.Attributes.BroadcastChangedIfRevealed();
				var rope = ropes.MinBy(r => PowerMath.Distance2D(r.Position, station.Position));
				var run = new SceneScript(world, () => recruit.World != null).Wait(0.5f * place++);
				foreach (var corner in MovementHelpers.WalkablePath(world, start, MovementHelpers.OnGround(world, station.Position)))
					run.Walk(recruit, corner, 0.35f);
				Game.Play(run.Then(() =>
				{
					if (rope == null) return;
					recruit.TranslateFacing(rope.Position);
					recruit.PlayActionAnimation(AnimationSno.omninpc_male_hth_operate_01, ticksToPlay: Actor.UntilReplaced);
					rope.SetIdleAnimation(AnimationSno.a3dun_keep_rope_switch_opening);
				}));
			}
		}

		#endregion

		#region The four events

		private void HoldTheLift(StonefortEvent e, InteractiveNPC haile)
		{
			var guard = InSceneOf(haile, ActorSno._bastionskeepguard_melee_a_01).FirstOrDefault(g => g.Visible);
			_stonefortEvent = Game.Play(EventScene(e, haile)
				.Then(() => Speak(haile, 106180))
				.WaitUntil(() => Silent(Stonefort, 106180), 6f)
				.Then(() => Speak(guard ?? haile, 106184))
				.Then(() => Assault(haile, 4, 0))
				.WaitUntil(() => Silent(Stonefort, 106184), 8f)
				.Then(() => Speak(haile, 106186))
				.WaitUntil(() => Beaten, WaveSeconds)
				.Then(() =>
				{
					foreach (var grate in InSceneOf(haile, ActorSno._a3dun_rmpt_exploding_grate_a_bridgeevent).OfType<DesctructibleLootContainer>()) grate.Die();
					Assault(haile, 4, 3);
				})
				.WaitUntil(() => Beaten, WaveSeconds)
				.Then(() =>
				{
					Speak(haile, 106193);
					foreach (var lift in InSceneOf(haile, ActorSno._a3dun_rmpt_demon_elevator_a).OfType<Door>()) lift.Open();
				})
				.Wait(5f)
				.Then(() =>
				{
					Speak(haile, 106195);
					foreach (var escort in InSceneOf(haile, ActorSno._demontrooper_a).Where(a => a.Hidden && !a.Dead))
					{
						escort.Hidden = false;
						escort.UpdateQuestRangeVisibility();
						Enlist(escort, AnimationSno._NONE);
					}
					foreach (var post in InSceneOf(haile, ActorSno._a3_demon_trooper_ambush_boss))
						Attack(ActorSno._a3_ramp_ambush_boss, post, AnimationSno._NONE);
				})
				.WaitUntil(() => Beaten, LastWaveSeconds)
				.Then(() =>
				{
					Speak(haile, 106238);
					Win(e);
				}));
		}

		private void FreeTheRecruits(StonefortEvent e, InteractiveNPC burroughs)
		{
			var barricade = InSceneOf(burroughs, ActorSno._barricade_breakable_snow_a).FirstOrDefault();
			ActiveArrow(barricade);
			_stonefortEvent = Game.Play(EventScene(e, burroughs)
				.WaitUntil(() => barricade?.World == null)
				.Then(() =>
				{
					if (barricade != null) DisableArrow(Stonefort, barricade);
					if (Game.CurrentSideStep == 6) AdvanceEvent(e);
					SendRecruits(burroughs, burroughs.CurrentScene.Position + new Vector3D(121.85f, 69.4f, 0.02f));
				})
				.Wait(3f)
				.Then(() => Speak(burroughs, 174234))
				.Then(() => Assault(burroughs, 2, 2))
				.Wait(8f)
				.WaitUntil(() => Beaten, WaveSeconds)
				.Then(() => Assault(burroughs, 3, 3))
				.WaitUntil(() => Beaten, WaveSeconds)
				.Then(() => Assault(burroughs, 4, 4))
				.WaitUntil(() => Beaten, LastWaveSeconds)
				.Then(() => RaiseCatapult(e, ActorSno._a3dun_wall_lift_gategizmolong, 191877)));
		}

		private void ProtectTheSoldiers(StonefortEvent e, InteractiveNPC lavail)
		{
			var walls = InSceneOf(lavail, ActorSno._spawner_siege_wallmonster_catapult);
			void Climb(IEnumerable<Actor> posts)
			{
				foreach (var post in posts)
				{
					Attack(ActorSno._siege_wallmonster_catapult, post, AnimationSno.siege_wallmonster_spawn);
					Attack(ActorSno._demontrooper_a_catapult, post, AnimationSno._NONE);
				}
			}

			_stonefortEvent = Game.Play(EventScene(e, lavail)
				.Then(() => SendRecruits(lavail, lavail.CurrentScene.Position + new Vector3D(20.34f, 218.72f, 25.9f)))
				.Wait(2f)
				.Then(() => Speak(lavail, 196396))
				.Wait(4f)
				.Then(() => Climb(walls.Take(2)))
				.Wait(10f)
				.Then(() => Climb(walls.Skip(2)))
				.WaitUntil(() => Beaten, LastWaveSeconds)
				.Then(() => RaiseCatapult(e, ActorSno._a3dun_wall_lift_gategizmorightface, 191890)));
		}

		private void TurnTheWinch(StonefortEvent e, InteractiveNPC clyfton)
		{
			var winch = InSceneOf(clyfton, ActorSno._a3dun_rmpt_ropeswitch_a_multiuse).OfType<CatapultWinch>().First();
			winch.Reset();
			ActiveArrow(winch);
			bool Raised() => winch.Turns >= CatapultWinch.TurnsToRaise;
			_stonefortEvent = Game.Play(EventScene(e, clyfton)
				.Then(() =>
				{
					clyfton.PlayActionAnimation(AnimationSno.omninpc_male_hth_operate_01, ticksToPlay: Actor.UntilReplaced);
					Assault(clyfton, 2, 1);
				})
				.WaitUntil(() => winch.Turns >= 2)
				.Then(() =>
				{
					Speak(clyfton, 150608);
					Assault(clyfton, 3, 1);
				})
				.WaitUntil(() => winch.Turns >= 4)
				.Then(() =>
				{
					Speak(clyfton, 150606);
					Assault(clyfton, 2, 2);
				})
				.WaitUntil(Raised)
				.Wait(3f)
				.Then(() =>
				{
					DisableArrow(Stonefort, winch);
					clyfton.PlayActionAnimation(AnimationSno.omninpc_male_hth_town_idle_01);
					Speak(clyfton, 150850);
					RaiseCatapult(e, ActorSno._a3dun_wall_lift_gategizmo, 191896);
				}));
		}

		#endregion
	}
}
