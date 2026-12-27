using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System.Linq;
using System;
using System.Collections.Generic;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using System.Threading.Tasks;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public class ActIII : QuestRegistry
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public ActIII(Game game) : base(game)
		{
		}

		private const int BastionsKeep = 92945;

		// Azmodan taunts the heroes who bring the quest this far. One resumed here has heard him.
		private void PlaySceneAfterVision(WorldSno where, int vision, int scene)
		{
			if (Game.Empty)
			{
				PlayQuestScene(scene);
				return;
			}
			VisionOfAzmodan.Appear(Game.GetWorld(where), vision);
			PlayQuestScene(vision, scene);
		}

		public override void SetQuests()
		{
			#region Siege of the Bastion
			Game.QuestManager.Quests.Add(93595, new Quest { Completed = false, Saveable = true, NextQuest = 93684, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[93595].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 8,
				OnAdvance = new Action(() => {
					Game.GetWorld(WorldSno.a3dun_hub_adria_tower_intro).GetActorBySNO(ActorSno._tyrael_act3, true).NotifyConversation(1);
					ListenInteract(ActorSno._tyrael_act3, 1, new LaunchConversation(204905));
					ListenConversation(204905, new Advance());
				})
			});

			Game.QuestManager.Quests[93595].Steps.Add(8, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 26,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a3dun_hub_adria_tower_intro);
					ListenInteract(ActorSno._a3dunrmpt_interactives_signal_fire_a, 5, new Advance());
					StartConversation(world, 204915);
					world.GetActorBySNO(ActorSno._tyrael_act3, true).NotifyConversation(0);
				})
			});

			Game.QuestManager.Quests[93595].Steps.Add(26, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._bastionskeepguard_melee_b_02_sgt_dalen, hero => !hero.Conversations.IsOpen(202570) &&
						hero.World.GetActorsBySNO(ActorSno._bastionskeepguard_melee_b_02_sgt_dalen).Any(dalen => dalen.Visible &&
							PowerSystem.PowerMath.Distance2D(dalen.Position, hero.Position) < 20f), new LaunchConversation(196152));
					ListenConversation(196152, new Advance());
					if (Game.Empty) UnlockTeleport(1);
				})
			});

			Game.QuestManager.Quests[93595].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Raise the catapults
			Game.QuestManager.Quests.Add(93684, new Quest { Completed = false, Saveable = true, NextQuest = 93697, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[93684].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 18,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[93684].Steps.Add(18, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 20,
				Objectives = new List<Objective> { new Objective { Limit = 3, Counter = 0 } },
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3dun_rmpt_level02, () =>
					{
						var world = Game.GetWorld(WorldSno.a3dun_rmpt_level02);
						if (Game.CurrentQuest == 93684 && Game.CurrentStep == 18)
						{
						}
						world.GetActorBySNO(ActorSno._bastionskeepguard_melee_a_02_event_injured_catapult_follower).NotifyConversation(2);
						world.GetActorBySNO(ActorSno._a3_rampart_guard_captain_alt).NotifyConversation(2);
						world.GetActorBySNO(ActorSno._act3_melee_soldier_manual_captain).NotifyConversation(2);
					});
					ListenInteract(ActorSno._bastionskeepguard_melee_a_02_event_injured_catapult_follower, 1, new FirstCatapult());
					ListenInteract(ActorSno._a3_rampart_guard_captain_alt, 1, new SecondCatapult());
					ListenInteract(ActorSno._act3_melee_soldier_manual_captain, 1, new LastCatapult());
				})
			});

			Game.QuestManager.Quests[93684].Steps.Add(20, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 2,
				OnAdvance = new Action(() => {
					ListenTeleport(BastionsKeep, new Advance());
				})
			});

			Game.QuestManager.Quests[93684].Steps.Add(2, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Bastion breach
			Game.QuestManager.Quests.Add(93697, new Quest { Completed = false, Saveable = true, NextQuest = 203595, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[93697].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 20,
				OnAdvance = new Action(() => {
					PlaySceneAfterVision(WorldSno.a3dun_hub_keep, 202785, 134311);
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(20, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 18,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3dun_hub_keep, () =>
					{
						if (Game.CurrentQuest == 93697 && Game.CurrentStep == 20)
							RevealStartsHidden(Game.GetWorld(WorldSno.a3dun_hub_keep), ActorSno._demontrooper_a);
					});
					ListenTeleport(93103, new Advance());
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(18, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 22,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3dun_hub_keep, () =>
					{
						foreach (var demon in Game.GetWorld(WorldSno.a3dun_hub_keep).GetActorsBySNO(ActorSno._demontrooper_a))
							demon.Destroy();
					});

					ListenTeleport(136448, new AzmodanInTheBreach());
					ListenConversation(149010, new Advance());
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(22, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					ListenTeleport(111232, new Advance());
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 16,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.gluttony_boss, () =>
					{
						if (Game.CurrentQuest == 93697)
						{
							var world = Game.GetWorld(WorldSno.gluttony_boss);
							ActII.DisableEveryone(world, true);
							foreach (var plr in world.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });
							foreach (var plr in world.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)world.GetActorBySNO(ActorSno._gluttony).DynamicID(plr), Duration = 1f, Snap = false });
							StartConversation(world, 137018);
						}
					});
					ListenConversation(137018, new EndCutScene());
					ListenKill(ActorSno._gluttony, 1, new Advance(), WorldSno.gluttony_boss);
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(16, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					ListenTeleport(BastionsKeep, new Advance());
				})
			});

			Game.QuestManager.Quests[93697].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Stone shake
			Game.QuestManager.Quests.Add(203595, new Quest { Completed = false, Saveable = true, NextQuest = 101756, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[203595].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					var Tyrael = Game.GetWorld(WorldSno.a3dun_hub_keep).GetActorBySNO(ActorSno._tyrael_act3);
					(Tyrael as InteractiveNPC).OfferConversation(183792);
					ListenConversation(183792, new Advance());
				})
			});

			Game.QuestManager.Quests[203595].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 4,
				OnAdvance = new Action(() => {
					var Tyrael = Game.GetWorld(WorldSno.a3dun_hub_keep).GetActorBySNO(ActorSno._tyrael_act3);
					(Tyrael as InteractiveNPC).WithdrawConversations();
					ListenTeleport(185228, new Advance());
				})
			});

			Game.QuestManager.Quests[203595].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 6,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3dun_keep_hub_inn, () =>
					{
						var world = Game.GetWorld(WorldSno.a3dun_keep_hub_inn);
						bool Activated = false;
						var NStone = world.GetActorBySNO(ActorSno._a2dun_zolt_black_soulstone);
						NStone.Attributes[GameAttributes.Team_Override] = (Activated ? -1 : 2);
						NStone.Attributes[GameAttributes.Untargetable] = !Activated;
						NStone.Attributes[GameAttributes.NPC_Is_Operatable] = Activated;
						NStone.Attributes[GameAttributes.Operatable] = Activated;
						NStone.Attributes[GameAttributes.Operatable_Story_Gizmo] = Activated;
						NStone.Attributes[GameAttributes.Disabled] = !Activated;
						NStone.Attributes[GameAttributes.Immunity] = !Activated;
						NStone.Attributes.BroadcastChangedIfRevealed();
						NStone.PlayEffectGroup(205460);
						foreach (var atr in world.GetActorsBySNO(ActorSno._leah))
						{
							float facingAngle = MovementHelpers.GetFacingAngle(atr, NStone);

							atr.PlayActionAnimation(AnimationSno.leah_channel_01);

							atr.SetFacingRotation(facingAngle);
						}
						if (Game.CurrentQuest == 203595)
						{
							ActII.DisableEveryone(world, true);
							foreach (var plr in world.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });
							foreach (var plr in world.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)world.GetActorBySNO(ActorSno._a2dun_zolt_black_soulstone).DynamicID(plr), Duration = 1f, Snap = false });
							StartConversation(world, 134282);
						}
					});
					ListenConversation(134282, new SpawnShadows());
					ListenKill(ActorSno._shadowvermin_soulstoneevent, 8, new Advance(), WorldSno.a3dun_keep_hub_inn);
				})
			});

			Game.QuestManager.Quests[203595].Steps.Add(6, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 8,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._leah, new LaunchConversation(134266));
					ListenConversation(134266, new Advance());
					try
					{
						Game.GetWorld(WorldSno.a3dun_hub_keep).FindActorAt(ActorSno._a3dun_hub_drawbridge_01, new Vector3D { X = 127.121f, Y = 353.211f, Z = 0.22f }, 25f).Hidden = true;
						var world = Game.GetWorld(WorldSno.a3dun_keep_hub_inn);
						var NStone = world.GetActorBySNO(ActorSno._a2dun_zolt_black_soulstone);
						foreach (var atr in world.GetActorsBySNO(ActorSno._leah))
						{
							float facingAngle = MovementHelpers.GetFacingAngle(atr, NStone);
							atr.SetFacingRotation(facingAngle);
						}
					}
					catch { }
				})
			});

			Game.QuestManager.Quests[203595].Steps.Add(8, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					PlayCutscene(1);
				})
			});

			#endregion
			#region Machines of War
			Game.QuestManager.Quests.Add(101756, new Quest { Completed = false, Saveable = true, NextQuest = 101750, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[101756].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 4,
				OnAdvance = new Action(() => {
					PlayQuestScene(134423);
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 6,
				OnAdvance = new Action(() => {
					ListenTeleport(154644, new Advance());
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(6, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 9,
				OnAdvance = new Action(() => {
					var Serge = Game.GetWorld(WorldSno.a3_battlefields_02).GetActorBySNO(ActorSno._a3_battlefield_guard_sargeant);
					(Serge as InteractiveNPC).OfferConversation(170486);
					ListenConversation(170486, new Advance());
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(9, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 1,
				OnAdvance = new Action(() => {
					ListenTeleport(112565, new Advance());
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 18,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_02, () =>
					{
						Open(Game.GetWorld(WorldSno.a3_battlefields_02), ActorSno._a3_battlefield_guardcatapult_door);
					});
					ListenKill(ActorSno._a3_battlefield_demonic_ballista, 2, new CompleteObjective(0), WorldSno.a3_battlefields_02);
					ListenKill(ActorSno._a3battlefield_demon_trebuchetdevice, 1, new CompleteObjective(1), WorldSno.a3_battlefields_02, taskIndex: 1);
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(18, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 21,
				OnAdvance = new Action(() => {
					StartConversation(Game.GetWorld(WorldSno.a3_battlefields_02), 134723);
					ListenProximity(ActorSno._tyrael_act3, new Advance());
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(21, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_02, () =>
					{
						if (Game.CurrentQuest == 101756 && Game.CurrentStep == 21)
						{
							var Tyrael = Game.GetWorld(WorldSno.a3_battlefields_02).GetActorBySNO(ActorSno._tyrael_act3);
							(Tyrael as InteractiveNPC).OfferConversation(209125);
						}
					});
					ListenConversation(209125, new Advance());
				})
			});

			Game.QuestManager.Quests[101756].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Assault Beast
			Game.QuestManager.Quests.Add(101750, new Quest { Completed = false, Saveable = true, NextQuest = 101758, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[101750].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					PlaySceneAfterVision(WorldSno.a3_battlefields_02, 203707, 203711);
				})
			});

			Game.QuestManager.Quests[101750].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(5);
					ListenProximity(ActorSno._a3dun_crater_st_demon_chainpylon_fire_azmodan, new Advance());
					ListenTeleport(112580, new Advance());
				})
			});

			Game.QuestManager.Quests[101750].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 17,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_03, () =>
					{
						var world = Game.GetWorld(WorldSno.a3_battlefields_03);
						try { world.GetActorBySNO(ActorSno._siegebreakerdemon).Destroy(); } catch { }
						SpawnAt(world, ActorSno._siegebreakerdemon, ActorSno._adria);
					});
					ListenKill(ActorSno._siegebreakerdemon, 1, new Advance(), WorldSno.a3_battlefields_03);
				})
			});

			Game.QuestManager.Quests[101750].Steps.Add(17, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					OfferQuestTalk(ActorSno._adria, new Advance(), 196366);
					if (Game.Empty) UnlockTeleport(6);
				})
			});

			Game.QuestManager.Quests[101750].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					PlayCutscene(3);
				})
			});

			#endregion
			#region Heart of Sin
			Game.QuestManager.Quests.Add(101758, new Quest { Completed = false, Saveable = true, NextQuest = -1, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[101758].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 41,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_03, () =>
					{
						Open(Game.GetWorld(WorldSno.a3_battlefields_03), ActorSno._a3_battlefield_siegebreakergate_a);
					});
					Game.AddOnLoadWorldAction(WorldSno.a3_battlefields_02, () =>
					{
						Open(Game.GetWorld(WorldSno.a3_battlefields_02), ActorSno._a3_battlefield_siegebreakergate_a);
					});
					ListenTeleport(80791, new Advance());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(41, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 25,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(7);
					ListenTeleport(85202, new Advance());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(25, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 14,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._succubus_daughterofpain, 3, new RunScript(() =>
					{
						var tower = Game.GetWorld(WorldSno.a3dun_crater_st_level04);
						SetActorOperable(tower, ActorSno._a3dun_crater_st_giantdemonheart_mob, true);
						tower.GetActorBySNO(ActorSno._a3dun_crater_st_giantdemonheart_shield)?.FadeAway();
						Game.QuestManager.CompleteObjective(0);
					}), WorldSno.a3dun_crater_st_level04);
					ListenKill(ActorSno._a3dun_crater_st_giantdemonheart_mob, 1, new CompleteObjective(1), WorldSno.a3dun_crater_st_level04, taskIndex: 1);
					Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04, () =>
					{
						if (Game.CurrentQuest == 101758 && Game.CurrentStep == 25 && Game.QuestProgress.QuestTriggers[(int)ActorSno._succubus_daughterofpain].Counter < 3)
							SetActorOperable(Game.GetWorld(WorldSno.a3dun_crater_st_level04), ActorSno._a3dun_crater_st_giantdemonheart_mob, false);
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(14, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 29,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04, () =>
					{
						Open(Game.GetWorld(WorldSno.a3dun_crater_st_level04), ActorSno._a3dun_battlefield_demon_chainpylon_locked);
					});
					ListenTeleport(119653, new Advance());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(29, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 23,
				OnAdvance = new Action(() => {
					ListenTeleport(119656, new Advance());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(23, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 27,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._mistressofpain, 1, new Advance(), WorldSno.a3dun_crater_st_level04b);
					Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04b, () =>
					{
						try
						{
							var world = Game.GetWorld(WorldSno.a3dun_crater_st_level04b);
							(world.FindActorAt(ActorSno._a3dun_crater_st_demon_chainpylon_fire_mistressofpain, new Vector3D { X = 457.04f, Y = 359.03f, Z = 0.39f }, 20f) as Door).Open();
							(world.FindActorAt(ActorSno._a3dun_crater_st_demon_chainpylon_fire_mistressofpain, new Vector3D { X = 356.04f, Y = 267.03f, Z = 0.28f }, 20f) as Door).Open();
							SetActorOperable(world, ActorSno._a3dun_crater_st_giantdemonheart_mob, false);
						}
						catch { }
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(27, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					ListenKill(ActorSno._a3dun_crater_st_giantdemonheart_mob, 1, new Advance(), WorldSno.a3dun_crater_st_level04b);
					Game.AddOnLoadWorldAction(WorldSno.a3dun_crater_st_level04b, () =>
					{
						try
						{
							SetActorOperable(Game.GetWorld(WorldSno.a3dun_crater_st_level04b), ActorSno._a3dun_crater_st_giantdemonheart_mob, true);
						}
						catch { }
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 32,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._azmodan, 1, new Advance(), WorldSno.a3dun_azmodan_arena);
					Game.AddOnLoadWorldAction(WorldSno.a3dun_azmodan_arena, () =>
					{
						var world = Game.GetWorld(WorldSno.a3dun_azmodan_arena);
						Open(world, ActorSno._a3dun_crater_st_demon_chainpylon_fire_azmodan);
						try { world.GetActorBySNO(ActorSno._azmodan).Destroy(); } catch { };
						world.SpawnMonster(ActorSno._azmodan, new Vector3D { X = 395.553f, Y = 394.966f, Z = 0.1f });
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(32, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 5,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					ListenProximity(ActorSno._azmodan_bss_soulremnants, new Advance());
					Game.AddOnLoadWorldAction(WorldSno.a3dun_azmodan_arena, () =>
					{
						Game.GetWorld(WorldSno.a3dun_azmodan_arena).SpawnMonster(ActorSno._azmodan_bss_soulremnants, new Vector3D { X = 395.553f, Y = 394.966f, Z = 0.1f });
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(5, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 39,
				OnAdvance = new Action(() => {
					ListenTeleport(BastionsKeep, new Advance());
					Game.AddOnLoadWorldAction(WorldSno.a3dun_azmodan_arena, () =>
					{
						Game.GetWorld(WorldSno.a3dun_azmodan_arena).GetActorBySNO(ActorSno._azmodan_bss_soulremnants).Destroy();
					});
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(39, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 46,
				OnAdvance = new Action(() => {
					OfferQuestTalk(ActorSno._a3_rampart_guard_captain_alt, new Advance(), 160644);
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(46, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 34,
				OnAdvance = new Action(() => {
					ListenTeleport(185228, new Advance());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(34, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 36,
				OnAdvance = new Action(() =>
				{
					var World = Game.GetWorld(WorldSno.a3dun_hub_adria_tower);
					var Guardian = World.GetActorBySNO(ActorSno._bastionskeepguard_event47, true);
					var Leah = World.GetActorBySNO(ActorSno._leah_event47, true);
					var Tyrael = World.GetActorBySNO(ActorSno._tyrael_event47, true);
					var Adria = World.GetActorBySNO(ActorSno._adria_event47, true);

					foreach (var actor in World.GetActorsBySNO(ActorSno._tyrael_event47)) if (actor.GlobalID != Tyrael.GlobalID) actor.Destroy();
					foreach (var actor in World.GetActorsBySNO(ActorSno._leah_event47)) if (actor.GlobalID != Leah.GlobalID) actor.Destroy();

					Game.AddOnLoadWorldAction(WorldSno.a3dun_hub_adria_tower, () =>
					{
						var portal = World.GetActorBySNO(ActorSno._townportal_red);
						var Bportal = World.GetActorBySNO(ActorSno._event47_bigportal);

						foreach (var plr in World.Players.Values) { Bportal.Unreveal(plr); portal.Unreveal(plr); }
						portal.SetVisible(false); portal.Hidden = true;
						Bportal.SetVisible(false); Bportal.Hidden = true;

						bool Activated = false;
						var NStone = World.GetActorBySNO(ActorSno._a2dun_zolt_black_soulstone);
						NStone.Attributes[GameAttributes.Team_Override] = (Activated ? -1 : 2);
						NStone.Attributes[GameAttributes.Untargetable] = !Activated;
						NStone.Attributes[GameAttributes.NPC_Is_Operatable] = Activated;
						NStone.Attributes[GameAttributes.Operatable] = Activated;
						NStone.Attributes[GameAttributes.Operatable_Story_Gizmo] = Activated;
						NStone.Attributes[GameAttributes.Disabled] = !Activated;
						NStone.Attributes[GameAttributes.Immunity] = !Activated;
						NStone.Attributes.BroadcastChangedIfRevealed();
						foreach (var plr in World.Players.Values)
						{
							Guardian.Reveal(plr);
							Leah.Reveal(plr);
							Tyrael.Reveal(plr);
							Adria.Reveal(plr);
						}

						script = new LeahTransformation_Line1();
						Task.Run(async () =>
						{
							while (!World.Players.Values.Any(p => p.Position.Y < 140))
							{
								if (!Game.Working) return;
								await Task.Delay(100);
							}
							script.Execute(World);
						});
						#region Script definition
						#endregion
					});
					ListenConversation(195719, new LeahTransformation_Line2());
					Guardian.PlayActionAnimation(AnimationSno.omninpc_stranger_bss_event_crouching_knockback_intro);
					Guardian.PlayActionAnimation(AnimationSno.omninpc_male_hth_crawl_event47_death_01, ticksToPlay: Actor.UntilReplaced);
					ListenConversation(195721, new LeahTransformation_Line3());
					ListenConversation(195723, new LaunchConversation(195725));
					ListenConversation(195725, new LaunchConversation(195739));
					ListenConversation(195739, new LeahTransformation_Line6());
					ListenConversation(195741, new LeahTransformation_Line7());
					ListenConversation(195743, new LeahTransformation_Line8());
					ListenConversation(195745, new LeahTransformation_Ritual());
					ListenConversation(195749, new LeahTransformation_Line10());
					ListenConversation(195764, new LeahTransformation_Line11());
					ListenConversation(195767, new LeahTransformation_Line12());
					ListenConversation(195769, new LeahTransformation_Line13());
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(36, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 4,
				OnAdvance = new Action(() => {
					ListenInteract(ActorSno._event47_bigportal, 1, new ChangeAct(300));
				})
			});

			Game.QuestManager.Quests[101758].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
				})
			});

			#endregion
		}
	}
}
