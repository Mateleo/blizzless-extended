using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActIII
	{
		#region Scene helpers

		private bool AtStep(int quest, int step) =>
			Game.CurrentAct == 200 && Game.CurrentQuest == quest && Game.CurrentStep == step;

		private static void Speak(Actor speaker, int conversation)
		{
			if (speaker?.World == null) return;
			foreach (var hero in speaker.World.Players.Values)
			{
				if (!speaker.IsRevealedToPlayer(hero)) speaker.Reveal(hero);
				hero.Conversations.StartConversation(conversation, speaker, requirePresentSpeakers: true);
			}
		}

		private static bool Silent(World world, int conversation) =>
			world.Players.Values.All(hero => !hero.Conversations.IsOpen(conversation));

		private static bool HeroWithin(World world, Vector3D place, float radius) =>
			world.Players.Values.Any(hero => !hero.BetweenWorlds && Math.Abs(hero.Position.Z - place.Z) < 20f &&
				PowerMath.Distance2D(hero.Position, place) <= radius);

		private static float Health(Actor actor) =>
			actor.Attributes[GameAttributes.Hitpoints_Cur] / actor.Attributes[GameAttributes.Hitpoints_Max_Total];

		// A boss who is still talking neither fights nor can be fought.
		private static void HoldBack(Actor boss, bool held)
		{
			if (boss?.World == null) return;
			boss.Attributes[GameAttributes.Untargetable] = held;
			boss.Attributes[GameAttributes.Invulnerable] = held;
			boss.Attributes.BroadcastChangedIfRevealed();
			if (held) (boss as Living)?.Brain?.DeActivate();
			else (boss as Living)?.Brain?.Activate();
		}

		private static void LookAt(Actor actor)
		{
			foreach (var hero in actor.World.Players.Values)
			{
				if (!actor.IsRevealedToPlayer(hero)) actor.Reveal(hero);
				hero.InGameClient.SendMessage(new CameraCriptedSequenceStartMessage { Activate = true });
				hero.InGameClient.SendMessage(new CameraFocusMessage { ActorID = (int)actor.DynamicID(hero), Duration = 1f, Snap = false });
			}
		}

		private static void LookAway(World world) => new EndCutScene().Execute(world);

		private static void Appear(Actor actor)
		{
			actor.Hidden = false;
			actor.UpdateQuestRangeVisibility();
		}

		#endregion

		#region Tyrael and the Siegebreaker

		private bool HuntingSiegebreaker => AtStep(101750, 1) || AtStep(101750, 10);

		// Tyrael goes with the hero from the bridge until the Siegebreaker is dead.
		private void TyraelFollows()
		{
			foreach (var where in new[] { WorldSno.a3_battlefields_02, WorldSno.a3_battlefields_03 })
				Game.AddOnLoadWorldAction(where, () =>
				{
					if (HuntingSiegebreaker) AddUniqueFollower(Game.GetWorld(WorldSno.a3_battlefields_02), ActorSno._tyrael_act3);
				});
		}

		private void TyraelStaysBehind()
		{
			if (!HasFollower(ActorSno._tyrael_act3)) return;
			FollowerLeaves(ActorSno._tyrael_act3);
			foreach (var tyrael in Game.GetWorld(WorldSno.a3_battlefields_02).GetActorsBySNO(ActorSno._tyrael_act3).Where(a => a is not Minion && a.Hidden))
				Appear(tyrael);
		}

		private void SiegebreakerWaits() => Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_03, () =>
		{
			if (!AtStep(101750, 10)) return;
			var arena = Game.GetWorld(WorldSno.a3_battlefields_03);
			var marker = arena.GetActorBySNO(ActorSno._siegebreakerdemon);
			var lair = new Vector3D(marker?.Position ?? new Vector3D(293.62f, 363.11f, 0f));
			marker?.Destroy();
			var gate = arena.GetAllDoors(ActorSno._a3_battlefield_siegebreakergate_a).First(door => door.Visible);
			Game.Play(new SceneScript(arena, () => AtStep(101750, 10))
				.WaitUntil(() => HeroWithin(arena, gate.Position, 100f))
				.Then(() => SiegebreakerBreaksThrough(gate, lair)));
		});

		private void SiegebreakerBreaksThrough(Door gate, Vector3D lair)
		{
			var arena = gate.World;
			var tyrael = Follower(ActorSno._tyrael_act3) is { } follower && follower.World == arena ? follower : null;
			var atTheGate = new Vector3D(gate.Position.X + 10f, gate.Position.Y, gate.Position.Z);
			var inTheArena = new Vector3D(gate.Position.X + 35f, gate.Position.Y, gate.Position.Z);
			Actor beast = null;

			var scene = new SceneScript(arena, () => AtStep(101750, 10), () =>
			{
				LookAway(arena);
				tyrael?.Brain?.Activate();
				if (!AtStep(101750, 10)) return;
				if (!gate.isOpened) gate.Open();
				beast ??= arena.SpawnMonster(ActorSno._siegebreakerdemon, inTheArena);
				HoldBack(beast, false);
			}) { IsCinematic = true };
			scene.Then(() =>
			{
				tyrael?.Brain?.DeActivate();
				LookAt((Actor)tyrael ?? gate);
			});
			if (tyrael != null)
				foreach (var corner in MovementHelpers.WalkablePath(arena, tyrael.Position, atTheGate))
					scene.Walk(tyrael, corner, 0.4f);
			scene.Then(() =>
				{
					tyrael?.TranslateFacing(gate.Position);
					Speak(tyrael, 157904);
				})
				.WaitUntil(() => Silent(arena, 157904), 8f)
				.Then(() => tyrael?.PlayActionAnimation(AnimationSno.omninpc_stranger_1hs_attack_gate_01))
				.Wait(2f)
				.Then(() =>
				{
					gate.Open();
					beast = arena.SpawnMonster(ActorSno._siegebreakerdemon, lair);
					HoldBack(beast, true);
				})
				.Wait(1f)
				.Then(() =>
				{
					tyrael?.Brain?.Activate();
					LookAt(beast);
				})
				.Walk(() => beast, () => inTheArena, () => 0.45f)
				.Then(() => beast.PlayActionAnimation(AnimationSno.assaultbeast_land_idle_roar))
				.Wait(2.5f);
			Game.Play(scene);
		}

		#endregion

		#region Cydaea

		// She only plays with the heroes in the first tower and leaves them to her daughters at half health.
		internal static bool IsFirstCydaeaFight(Actor cydaea) =>
			cydaea.World.SNO == WorldSno.a3dun_crater_st_level04 && cydaea.World.Game.QuestProgress is ActIII act && act.AtStep(101758, 41);

		private SceneScript _cydaeaScene;

		private void MeetCydaea() => Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04, () =>
		{
			if (!AtStep(101758, 41) || _cydaeaScene is { Finished: false }) return;
			var tower = Game.GetWorld(WorldSno.a3dun_crater_st_level04);
			var lair = new Vector3D(348.79f, 495.65f, -50f);
			var daughters = tower.GetActorsBySNO(ActorSno._succubus_daughterofpain).Where(d => d.Visible && !d.Hidden).ToList();
			foreach (var daughter in daughters) daughter.HideFromPlayers();
			SetActorOperable(tower, ActorSno._a3dun_crater_st_giantdemonheart_mob, false);
			ActiveArrow(tower, lair);
			Actor cydaea = null;

			_cydaeaScene = Game.Play(new SceneScript(tower, () => AtStep(101758, 41), () =>
				{
					if (cydaea?.World != null) cydaea.Destroy();
					foreach (var daughter in daughters.Where(d => d.World != null)) Appear(daughter);
				})
				.WaitUntil(() => HeroWithin(tower, lair, 75f))
				.Then(() =>
				{
					DisableArrow(tower, lair);
					cydaea = tower.SpawnMonster(ActorSno._mistressofpain, lair);
					HoldBack(cydaea, true);
					cydaea.PlayAnimation(5, AnimationSno.mistressofpain_climb_down);
				})
				.Wait(1.5f)
				.Then(() => Speak(cydaea, 195471))
				.WaitUntil(() => Silent(tower, 195471), 12f)
				.Then(() => HoldBack(cydaea, false))
				.WaitUntil(() => Health(cydaea) <= 0.5f)
				.Then(() =>
				{
					HoldBack(cydaea, true);
					Speak(cydaea, 204172);
				})
				.WaitUntil(() => Silent(tower, 204172), 10f)
				.Then(() => cydaea.PlayAnimation(5, AnimationSno.mistressofpain_climb_up))
				.Wait(2.5f)
				.Then(() =>
				{
					cydaea.Destroy();
					foreach (var daughter in daughters) Appear(daughter);
					Game.QuestManager.Advance();
					Speak(daughters.FirstOrDefault(), 152541);
				}));
		});

		private void CydaeaTaunts() => Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04b, () =>
		{
			if (!AtStep(101758, 23)) return;
			var tower = Game.GetWorld(WorldSno.a3dun_crater_st_level04b);
			var cydaea = tower.GetActorBySNO(ActorSno._mistressofpain, true);
			if (cydaea == null) return;
			Game.Play(new SceneScript(tower, () => AtStep(101758, 23) && cydaea.World != null && !cydaea.Dead)
				.WaitUntil(() => HeroWithin(tower, cydaea.Position, 60f))
				.Then(() => Speak(cydaea, 195505))
				.WaitUntil(() => Health(cydaea) <= 0.66f)
				.Then(() => Speak(cydaea, 203282))
				.WaitUntil(() => Health(cydaea) <= 0.33f)
				.Then(() => Speak(cydaea, 203287)));
		});

		#endregion

		#region Azmodan

		private static readonly Vector3D AzmodansPlace = new(395.553f, 394.966f, 0.1f);

		private void AzmodanWaits() => Game.AddOnLoadWorldAction(WorldSno.a3dun_azmodan_arena, () =>
		{
			var arena = Game.GetWorld(WorldSno.a3dun_azmodan_arena);
			if (!AtStep(101758, 1)) return;
			Open(arena, ActorSno._a3dun_crater_st_demon_chainpylon_fire_azmodan);
			arena.GetActorBySNO(ActorSno._azmodan)?.Destroy();
			var azmodan = arena.SpawnMonster(ActorSno._azmodan, AzmodansPlace);
			HoldBack(azmodan, true);
			bool Alive() => AtStep(101758, 1) && azmodan.World != null && !azmodan.Dead;
			Game.Play(new SceneScript(arena, Alive)
				.WaitUntil(() => HeroWithin(arena, AzmodansPlace, 150f))
				.Then(() => Game.Play(new SceneScript(arena, Alive, () =>
					{
						LookAway(arena);
						HoldBack(azmodan, false);
						Game.Play(new SceneScript(arena, Alive)
							.Then(() => Speak(azmodan, 123931))
							.WaitUntil(() => Health(azmodan) <= 0.75f)
							.Then(() => Speak(azmodan, 123966)));
					}) { IsCinematic = true }
					.Then(() =>
					{
						LookAt(azmodan);
						Speak(azmodan, 123833);
						azmodan.PlayActionAnimation(AnimationSno.azmodan_taunt);
					})
					.WaitUntil(() => Silent(arena, 123833), 20f))));
		});

		private void AzmodansSoul()
		{
			ListenInteract(ActorSno._azmodan_bss_soulremnants, 1, new RunScript(TrapTheSoul), WorldSno.a3dun_azmodan_arena);
			Game.AddOnLoadWorldAction(WorldSno.a3dun_azmodan_arena, () =>
			{
				if (!AtStep(101758, 32)) return;
				var arena = Game.GetWorld(WorldSno.a3dun_azmodan_arena);
				if (arena.GetActorBySNO(ActorSno._azmodan_bss_soulremnants) != null) return;
				arena.SpawnMonster(ActorSno._azmodan_bss_soulremnants, new Vector3D(387.5f, 387.37f, 0.65f));
				SetActorOperable(arena, ActorSno._azmodan_bss_soulremnants, true);
				Game.QuestManager.AutoSetQuestMarker();
			});
		}

		// Adria has Leah bind the soul into the Black Soulstone. The arena's scene marks where everyone stands.
		private void TrapTheSoul()
		{
			var arena = Game.GetWorld(WorldSno.a3dun_azmodan_arena);
			var remnants = arena.GetActorBySNO(ActorSno._azmodan_bss_soulremnants);
			var atTheStone = new Vector3D(395.21f, 400.32f, 1.8f);
			var soul = arena.SpawnMonster(ActorSno._azmodan_bss_soul, new Vector3D(remnants.Position));
			remnants.Destroy();
			var adria = arena.SpawnMonster(ActorSno._adria_azmodan_bss, new Vector3D(401.25f, 427.4f, 0f));
			var leah = arena.SpawnMonster(ActorSno._leah, new Vector3D(412.53f, 419.57f, 0f));
			var tyrael = arena.SpawnMonster(ActorSno._tyrael_act3, new Vector3D(434.63f, 416.09f, 0f));
			var cast = new[] { adria, leah, tyrael };
			Actor stone = null;
			void Goes(Actor who, float x, float y) => Game.Play(new SceneScript(arena, () => AtStep(101758, 32) && who.World != null)
				.Walk(who, MovementHelpers.OnGround(arena, new Vector3D(x, y, 2f)), 0.2f)
				.Then(() => who.TranslateFacing(atTheStone)));

			Game.Play(new SceneScript(arena, () => AtStep(101758, 32), () =>
				{
					LookAway(arena);
					if (soul?.World != null) soul.Destroy();
					stone?.Destroy();
					foreach (var actor in cast.Where(a => a.World != null)) actor.FadeAway();
					if (AtStep(101758, 32)) Game.QuestManager.Advance();
				}) { IsCinematic = true }
				.Then(() =>
				{
					LookAt(soul);
					Goes(adria, 396.98f, 406.4f);
					Goes(leah, 397.38f, 398.13f);
					Goes(tyrael, 407.89f, 394.11f);
					Speak(adria, 193537);
				})
				.Wait(2.5f)
				.Then(() =>
				{
					stone = arena.SpawnMonster(ActorSno._azmodan_bss_black_soulstone, atTheStone);
					stone.PlayAnimation(5, AnimationSno.a2dun_zolt_black_soulstone_appear);
				})
				.WaitUntil(() => Silent(arena, 193537), 10f)
				.Then(() =>
				{
					leah.PlayActionAnimation(AnimationSno.leah_channel_01, ticksToPlay: Actor.UntilReplaced);
					stone.SetIdleAnimation(AnimationSno.a2dun_zolt_black_soulstone_activating_idle);
					soul.PlayAnimation(5, AnimationSno.azmodan_bss_soul_activate_01);
				})
				.Wait(3f)
				.Walk(soul, atTheStone, 0.1f)
				.Then(() =>
				{
					soul.PlayAnimation(5, AnimationSno.azmodan_bss_soul_merge_01);
					stone.PlayAnimation(5, AnimationSno.a2dun_zolt_black_soulstone_combine);
				})
				.Wait(0.9f)
				.Then(() =>
				{
					soul.Destroy();
					stone.SetIdleAnimation(AnimationSno.a2dun_zolt_black_soulstone_idle_offset);
					leah.PlayActionAnimation(AnimationSno.leah_bss_event_recover);
					Speak(leah, 193542);
				})
				.WaitUntil(() => Silent(arena, 193542), 45f));
		}

		#endregion
	}
}
