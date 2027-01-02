using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using System;
using System.Collections.Generic;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations;
using System.Linq;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActII : QuestRegistry
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public ActII(Game game) : base(game)
		{
		}

		public override void SetQuests()
		{
			#region Shadows in the Desert
			Game.QuestManager.Quests.Add(80322, new Quest { Completed = false, Saveable = true, NextQuest = 93396, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[80322].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 82,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					ListenConversation(57401, new Advance());
					world.GetActorBySNO(ActorSno._caout_stingingwinds_khamsin_gate).SetUsable(false);
					world.GetActorBySNO(ActorSno._bezir).Hidden = true;
					world.ShowOnlyNumNPC(ActorSno._kadin, 1);
					world.ShowOnlyNumNPC(ActorSno._aleser, 1);
					world.ShowOnlyNumNPC(ActorSno._caliem, 1);
					world.ShowOnlyNumNPC(ActorSno._davyd, -1);
					foreach (var Door in world.GetActorsBySNO(ActorSno._caout_stingingwinds_khamsin_gate))
						Door.SetUsable(false);

				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(82, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 85,
				OnAdvance = new Action(() => {
					ListenTeleport(55313, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(85, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 50,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					world.GetActorBySNO(ActorSno._a2duncald_deco_sewer_lid).SetUsable(false);
					world.ShowOnlyNumNPC(ActorSno._asheara, 2);
					ListenConversation(201085, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(50, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 61,
				OnAdvance = new Action(() => {
					try
					{
						Door TDoor = (Game.GetWorld(WorldSno.caout_town).FindActorAt(ActorSno._a2dun_cald_exit_gate, new Vector3D { X = 2905.62f, Y = 1568.82f, Z = 250.75f }, 6.0f) as Door);
						TDoor.Open();
					} catch { }
					ListenConversation(169197, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(61, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 52,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					AddFollower(world, ActorSno._enchantressnpc);
					WalkIntoTheAmbush(world);
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(52, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 102,
				OnAdvance = new Action(() => {
					var stopped = Follower(ActorSno._enchantressnpc)?.Position;
					DestroyFollower(ActorSno._enchantressnpc);
					var EnchNPC = (Game.GetWorld(WorldSno.caout_town).GetActorBySNO(ActorSno._enchantressnpc) as InteractiveNPC);
					if (stopped != null) EnchNPC.Position = MonsterAffixHelpers.WalkableNear(EnchNPC.World, stopped, 5f, 8f);
					EnchNPC.Hidden = false;
					EnchNPC.SetVisible(true);
					EnchNPC.OfferConversation(85832);
					ListenConversation(85832, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(102, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 106,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					AddFollower(world, ActorSno._enchantressnpc);
					Open(world, ActorSno._caoutstingingwinds_illusion_rocks);
					ListenKill(ActorSno._lacunifemale_a, 5, new Advance(), WorldSno.caout_town);
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(106, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 91,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					AddUniqueFollower(world, ActorSno._enchantressnpc);
					var Leader = (world.GetActorBySNO(ActorSno._caldeumguard_cleaver_a_jarulf) as InteractiveNPC);
					Leader.OfferConversation(164197);
					ListenConversation(164197, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(91, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 58,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					AddUniqueFollower(world, ActorSno._enchantressnpc);
					var Leader = (world.GetActorBySNO(ActorSno._caldeumguard_cleaver_a_jarulf) as InteractiveNPC);
					Leader.WithdrawConversations();
					// The Enchantress lifts the illusion over the cultists' footprints.
					StartConversation(world, 169938);
					foreach (var print in new[] { ActorSno._scryingarrow_a, ActorSno._scryingarrow_b, ActorSno._scryingarrow_c, ActorSno._scryingarrow_d })
						RevealStartsHidden(world, print);
					// The group tags of the cultists' markers: the Hidden Conclave in the west, the Secret Altar in the east.
					ListenRitual(ActorSno._caldeumtortured_poor_male_a_ritualvictim, WorldSno.caout_interior_d, 464983918, 0);
					ListenRitual(ActorSno._caldeumtortured_poor_male_a, WorldSno.caout_interior_f, -1039654281, 1);
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(58, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 117,
				OnAdvance = new Action(() => {
					AddUniqueFollower(Game.GetWorld(WorldSno.caout_town), ActorSno._enchantressnpc);
					// Not by its ropes: a ruined mine that some maps have along the way hangs the same ones.
					ListenProximity(ActorSno._caoutstingingwinds_illusion_bridge, hero => hero.World.SNO == WorldSno.caout_town &&
						hero.World.GetActorBySNO(ActorSno._caoutstingingwinds_illusion_bridge) is { } bridge &&
						PowerSystem.PowerMath.Distance2D(bridge.Position, hero.Position) < 45f, new Advance());
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(117, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 10,
				OnAdvance = new Action(() => {
					AddUniqueFollower(Game.GetWorld(WorldSno.caout_town), ActorSno._enchantressnpc);
					_eirenaAtTheBridge = OfferQuestTalk(ActorSno._enchantressnpc, new Advance(), 145343);
					// "I think it is time for you to know my true tale."
					SaysWhenQuiet(() => _eirenaAtTheBridge, 198579);
				})
			});

			Game.QuestManager.Quests[80322].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					DestroyFollower(ActorSno._enchantressnpc);
					_eirenaAtTheBridge?.Destroy();
					_eirenaAtTheBridge = null;
					Open(Game.GetWorld(WorldSno.caout_town), ActorSno._caoutstingingwinds_illusion_bridge);
					if (!Game.Empty)
						foreach (var plr in Game.Players.Values)
						{
							if (!plr.HirelingEnchantressUnlocked)
							{
								plr.HirelingEnchantressUnlocked = true;
								plr.InGameClient.SendMessage(new HirelingNewUnlocked() { NewClass = 3 });
								plr.GrantAchievement(74987243307145);
							}
							plr.OfferFollower(3);
						}
				})
			});

			#endregion
			#region Road to Alcarnus
			Game.QuestManager.Quests.Add(93396, new Quest { Completed = false, Saveable = true, NextQuest = 74128, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[93396].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 76,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(76, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 58,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._waypoint, new Advance());

				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(58, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 46,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					ListenProximity(ActorSno._lore_belial_guardsorders, new Advance());
					world.GetActorBySNO(ActorSno._bezir).Hidden = true;
					world.ShowOnlyNumNPC(ActorSno._kadin, 0);
					world.ShowOnlyNumNPC(ActorSno._aleser, 0);
					world.ShowOnlyNumNPC(ActorSno._caliem, 0);
					world.ShowOnlyNumNPC(ActorSno._davyd, -1);

				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(46, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 74,
				OnAdvance = new Action(() => {
					ListenConversation(201369, new Advance());
				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(74, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 30,
				OnAdvance = new Action(() => {
					ListenTeleport(61066, new Advance());
				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(30, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 4,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.caout_khamsin_mine, () =>
					{
						if ((Game.CurrentQuest == 93396 & Game.CurrentStep == 30) || (Game.CurrentQuest == 93396 & Game.CurrentStep == 74))
						{
							var world = Game.GetWorld(WorldSno.caout_khamsin_mine);
							DisableEveryone(world, true);

							StartConversation(world, 195060);
							ListenConversation(195060, new LaunchConversation(195062));
							ListenConversation(195062, new KhasimHQ());

							ListenKill(ActorSno._snakeman_melee_c, 6, new CompleteObjective(0), WorldSno.caout_khamsin_mine);
							ListenInteract(ActorSno._caout_cage_noscript, 1, new CompleteObjective(1), taskIndex: 1);
						}
					});

				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 48,
				OnAdvance = new Action(() => {
					script = new SpawnSnakemans();
					script.Execute(Game.GetWorld(WorldSno.caout_town));
					ListenKill(ActorSno._khamsin_snakeman_melee, 3, new Advance(), WorldSno.caout_town);
				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(48, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
					Game.GetWorld(WorldSno.caout_town).ShowOnlyNumNPC(ActorSno._davyd, 1);
					ListenConversation(81351, new Advance());
				})
			});

			Game.QuestManager.Quests[93396].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					Open(Game.GetWorld(WorldSno.caout_town), ActorSno._caout_stingingwinds_khamsin_gate);
				})
			});

			#endregion
			#region City on Blood
			Game.QuestManager.Quests.Add(74128, new Quest { Completed = false, Saveable = true, NextQuest = 57331, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[74128].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 5,
				OnAdvance = new Action(() => {
					// The Iron Wolves freed from the mine, in place of the demons that posed as them (#399).
					var town = Game.GetWorld(WorldSno.caout_town);
					foreach (var wolf in new[] { ActorSno._kadin, ActorSno._aleser, ActorSno._caliem })
						town.ShowOnlyNumNPC(wolf, 1);
				})
			});

			Game.QuestManager.Quests[74128].Steps.Add(5, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 54,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._davyd, new CompleteObjective(0));
					ListenProximity(ActorSno._body_hangedc_caout_gore, new CompleteObjective(1));
				})
			});

			Game.QuestManager.Quests[74128].Steps.Add(54, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 26,
				OnAdvance = new Action(() => {
					var encW = Game.GetWorld(WorldSno.caout_town);
					encW.SpawnMonster(ActorSno._caout_cage, new Vector3D(528.7084f,	 1469.1945f, 197.2559f));
					encW.SpawnMonster(ActorSno._caout_cage, new Vector3D(475.812f,	 1554.7146f, 197.25589f));
					encW.SpawnMonster(ActorSno._caout_cage, new Vector3D(463.88342f, 1542.4092f, 197.25587f));
					encW.SpawnMonster(ActorSno._caout_cage, new Vector3D(399.93198f, 1485.7723f, 197.38196f));
					encW.SpawnMonster(ActorSno._caout_cage, new Vector3D(509.43765f, 1254.6984f, 197.31921f));
					ListenInteract(ActorSno._caout_cage, 8, new Dummy());
					ListenTeleport(195268, new Advance());
				})
			});

			Game.QuestManager.Quests[74128].Steps.Add(26, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 9,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._maghda, 1, new Advance(), WorldSno.caout_cellar_alcarnus_main);
					Game.AddOnLoadWorldAction(WorldSno.caout_cellar_alcarnus_main, () =>
					{
						var arena = Game.GetWorld(WorldSno.caout_cellar_alcarnus_main);
						if (!IsAt(74128, 26) || arena.GetActorBySNO(ActorSno._maghda, true) is not { Dead: false } maghda) return;
						HoldBack(maghda, true);
						PlayCutScene(arena, 201387, ActorSno._maghda, () => HoldBack(maghda, false));
					});
				})
			});

			Game.QuestManager.Quests[74128].Steps.Add(9, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					StartConversation(Game.GetWorld(WorldSno.caout_cellar_alcarnus_main), 81414);
					Game.AddOnLoadWorldAction(WorldSno.caout_cellar_alcarnus_main, () =>
					{
						Open(Game.GetWorld(WorldSno.caout_cellar_alcarnus_main), ActorSno._caout_stingingwinds_arena_bridge);
					});
					ListenProximity(ActorSno._hearthportal, new Advance());
					ListenTeleport(168314, new Advance());
				})
			});

			Game.QuestManager.Quests[74128].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					PlayCutscene(1);
				})
			});

			#endregion
			#region Audience with Emperor
			Game.QuestManager.Quests.Add(57331, new Quest { Completed = false, Saveable = true, NextQuest = 78264, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[57331].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					PlayQuestScene(213860);
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 38,
				OnAdvance = new Action(() => {
					Game.GetWorld(WorldSno.caout_town).ShowOnlyNumNPC(ActorSno._asheara, 0);
					ListenConversation(201285, new Advance());
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(38, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 18,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._caldeumguard_captain_b_ravd, new AskBossEncounter(162231));
					ListenTeleport(81178, new Advance());
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(18, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 21,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_intro, () =>
					{
						var world = Game.GetWorld(WorldSno.a2_belial_room_intro);
						foreach (var plr in Game.Players.Values)
						{
							plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });
							plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)(world.GetActorBySNO(ActorSno._belialboyemperor, true) ?? world.GetActorBySNO(ActorSno._belialboyemperor)).DynamicID(plr), Duration = 1f, Snap = false });
						}
						foreach (var leah in world.GetActorsBySNO(ActorSno._leah))
							if (leah is TownLeah)
								(leah as TownLeah).Brain.DeActivate();
						SetActorOperable(world, ActorSno._a2dun_cald_belial_room_gate_a, false);
						DisableEveryone(world, true);
						StartConversation(world, 160894);
					});
					ListenConversation(160894, new LaunchConversation(160896));
					ListenConversation(160896, new LaunchConversation(116036));
					ListenConversation(116036, new EndCutSceneWithAdvance());
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(21, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 2,
				OnAdvance = new Action(() => {
					int snakes = 0;
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_intro, () =>
					{
						if (Game.CurrentQuest == 57331 && Game.CurrentStep == 21)
						{
							var world = Game.GetWorld(WorldSno.a2_belial_room_intro);
							DisableEveryone(world, false);
							AddFollower(world, ActorSno._leah);
							foreach (var leah in world.GetActorsBySNO(ActorSno._leah))
								if (leah is TownLeah)
									(leah as TownLeah).Brain.Activate();
							script = new SpawnSnakemanGuards();
							script.Execute(world);

							foreach (var snake in world.GetActorsBySNO(ActorSno._khamsin_snakeman_melee))
								snakes++;
						}
					});

					ListenKill(ActorSno._khamsin_snakeman_melee, snakes, new Advance(), WorldSno.a2_belial_room_intro);
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(2, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 31,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_intro, () =>
					{
						if (Game.CurrentQuest == 57331 && Game.CurrentStep == 2)
						{
							var world = Game.GetWorld(WorldSno.a2_belial_room_intro);
							AddUniqueFollower(world, ActorSno._leah);
							Open(world, ActorSno._a2dun_cald_belial_room_gate_a);
						}
					});
					ListenTeleport(102964, new Advance());
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(31, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 34,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_cald, () =>
					{
						if (Game.CurrentQuest == 57331 && Game.CurrentStep == 31)
						{
							var world = Game.GetWorld(WorldSno.a2dun_cald);
							// Asheara stays at the gate, to cover the escape.
							world.ShowOnlyNumNPC(ActorSno._leah, -1);
							world.ShowOnlyNumNPC(ActorSno._adria, -1);
							AddUniqueFollower(Game.GetWorld(WorldSno.a2_belial_room_intro), ActorSno._leah);
							script = new SpawnSnakemanDefenders();
							script.Execute(world);

						}
					});
					ListenKill(ActorSno._a2dun_cald_belial_summoningmachine_node_monster, 4, new Advance(), WorldSno.a2dun_cald);
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(34, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 7,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_cald, () =>
					{
						if (Game.CurrentQuest == 57331 && Game.CurrentStep == 34)
						{
							AddUniqueFollower(Game.GetWorld(WorldSno.a2_belial_room_intro), ActorSno._leah);

							foreach (var act in Game.GetWorld(WorldSno.a2dun_cald).GetActorsBySNO(ActorSno._temp_snakeportal_center))
								act.Destroy();
						}
					});
					ListenTeleport(19791, new Advance());
				})
			});

			Game.QuestManager.Quests[57331].Steps.Add(7, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = -1,
				OnAdvance = new Action(() => {
					// The Leah of the sewers (_leahsewer) takes over.
					DestroyFollower(ActorSno._leah);
					Game.CurrentEncounter.Activated = false;
				})
			});

			#endregion
			#region Unexpected Help (Rescue Adria)
			Game.QuestManager.Quests.Add(78264, new Quest { Completed = false, Saveable = true, NextQuest = 78266, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[78264].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 9,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[78264].Steps.Add(9, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 2,
				OnAdvance = new Action(() => {
					// The data's unassigned step waits for no talk: Leah, shown from this step on, speaks with the objective already up.
					Opening = 57608;
					ListenTeleport(58494, new Advance());
				})
			});

			Game.QuestManager.Quests[78264].Steps.Add(2, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 15,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_swr_adria_level01, () =>
					{
						if (Game.CurrentQuest == 78264 && Game.CurrentStep == 2)
						{
							var world = Game.GetWorld(WorldSno.a2dun_swr_adria_level01);
							StartConversation(world, 81197);
							foreach (var plr in Game.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });
							foreach (var plr in Game.Players.Values)
								plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)world.GetActorBySNO(ActorSno._adria, true).DynamicID(plr), Duration = 1f, Snap = false });
							ListenConversation(81197, new EndCutScene());
						}
					});
					ListenKill(ActorSno._snakeman_caster_a_adriatorturer, 1, new Advance(), WorldSno.a2dun_swr_adria_level01);
				})
			});

			Game.QuestManager.Quests[78264].Steps.Add(15, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 21,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_swr_adria_level01, () =>
					{
						AddQuestConversation(Game.GetWorld(WorldSno.a2dun_swr_adria_level01).GetActorBySNO(ActorSno._adria, true), 81674);
						ListenConversation(81674, new Advance());
					});
				})
			});

			Game.QuestManager.Quests[78264].Steps.Add(21, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 8,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a2dun_swr_adria_level01);
					Game.CurrentEncounter.Activated = false;
					RemoveConversations(world.GetActorBySNO(ActorSno._adria, true));

					var Adria = world.ShowOnlyNumNPC(ActorSno._adria, 0);
					var Portal = world.GetActorBySNO(ActorSno._adria_town_portal);
					// Its quest range only opens it once the quest is over.
					Portal.SetScriptVisibility(true);
					Adria.Move(Portal.Position, ActorSystem.Movement.MovementHelpers.GetFacingAngle(Adria, Portal));
					Game.Players.Values.FirstOrDefault()?.AddTimedAction(3f, _ => Adria.FadeAway());

					AddQuestConversation(Game.GetWorld(WorldSno.caout_refugeecamp).GetActorBySNO(ActorSno._adria), 58139);

					ListenConversation(58139, new Advance());
				})
			});

			Game.QuestManager.Quests[78264].Steps.Add(8, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = -1,
				OnAdvance = new Action(() => {
					PlayCutscene(2);
					Game.GetWorld(WorldSno.caout_town).GetActorBySNO(ActorSno._a2duncald_deco_sewer_lid).SetUsable(true);

				})
			});

			#endregion
			#region Horadric traitor
			Game.QuestManager.Quests.Add(78266, new Quest { Completed = false, Saveable = true, NextQuest = 57335, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[78266].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 2,
				OnAdvance = new Action(() => {
					PlayQuestScene(123146);
				})
			});
			Game.QuestManager.Quests[78266].Steps.Add(2, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 34,
				OnAdvance = new Action(() => {
					if (Game.DestinationEnterQuest == 78266)
						if (Game.DestinationEnterQuestStep == -1 || Game.DestinationEnterQuestStep == 2)
						{
							Game.AddOnLoadWorldAction(WorldSno.caout_refugeecamp, () =>
							{
								ActiveArrow(Game.GetWorld(WorldSno.caout_refugeecamp), ActorSno._g_portal_archtall_orange_icondoor, WorldSno.caout_town);
							});
							Game.AddOnLoadWorldAction(WorldSno.caout_town, () =>
							{
								ActiveArrow(Game.GetWorld(WorldSno.caout_town), ActorSno._g_portal_circle_blue, WorldSno.a2_swr_fcauseway_01);
							});
						}

					ListenProximity(ActorSno._a2dunswr_gates_causeway_gates, new Advance());

				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(34, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 31,
				OnAdvance = new Action(() => {
					OfferQuestTalk(ActorSno._hakan, new Advance(), 180063);
					ListenProximity(ActorSno._hakan, new LaunchConversation(180063));
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(31, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 4,
				OnAdvance = new Action(() => {
					ListenTeleport(175367, new Advance());
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 22,
				OnAdvance = new Action(() => {
					ListenTeleport(61632, new Advance());
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(22, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 24,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._a2dun_zolt_head_container, new Advance());
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(24, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 26,
				OnAdvance = new Action(() => {
					ListenInteract(ActorSno._a2dun_zolt_head_container, 1, new Advance());
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(26, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 11,
				OnAdvance = new Action(() => {
					OfferQuestTalk(ActorSno._adria, new Advance(), 82727, 185928);
				})
			});

			Game.QuestManager.Quests[78266].Steps.Add(11, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Blood and Sand
			Game.QuestManager.Quests.Add(57335, new Quest { Completed = false, Saveable = true, NextQuest = 57337, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[57335].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 34,
				OnAdvance = new Action(() => {
					PlayQuestScene(145891);
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(34, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 40,
				OnAdvance = new Action(() => {
					ListenTeleport(62752, new Advance());
					SetOutWithKulle(Game.GetWorld(WorldSno.caout_town));
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(40, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 52,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a2dun_aqd_special_01);
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_special_01, () =>
					{
						(world.FindActorAt(ActorSno._a2dun_aqd_act_stone_slab_a_01, new Vector3D { X = 175.1f, Y = 62.275f, Z = 50.17f }, 20.0f) as Door).Open();
					});
					ListenInteract(ActorSno._a2dun_aqd_act_waterwheel_lever_a_01, 1, new CompleteObjective(0));
					ListenInteract(ActorSno._a2dun_aqd_act_waterwheel_lever_b_01, 1, new CompleteObjective(1), taskIndex: 1);
					StartConversation(world, 186905);
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(52, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 54,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_special_01, () =>
					{
						var world = Game.GetWorld(WorldSno.a2dun_aqd_special_01);
						Open(world, ActorSno._a2dun_aqd_act_stone_slab_a_01);
						Open(world, ActorSno._a2dun_aqd_special_01_waterfall);
						Open(world, ActorSno._a2dun_aqd_mainpuzzle_door);
					});
					ListenTeleport(192694, new Advance());
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(54, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 56,
				OnAdvance = new Action(() => {
					// "A secret door hidden behind a waterfall. How imaginative."
					EscortSays(KullesSpirit, 187263);
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						var world = Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00);
						SetActorOperable(world, ActorSno._spawner_leor_iron_maiden_jewelerquest, false);
						world.SpawnMonster(ActorSno._fastmummy_a, new Vector3D { X = 75.209f, Y = 191.342f, Z = -1.5f });
						world.SpawnMonster(ActorSno._fastmummy_a, new Vector3D { X = 44.703f, Y = 179.753f, Z = -1.56f });
						world.SpawnMonster(ActorSno._fastmummy_a, new Vector3D { X = 43.304f, Y = 205.28f, Z = -0.34f });
					});
					ListenKill(ActorSno._fastmummy_a, 3, new Advance(), WorldSno.a2dun_aqd_oasis_level00);
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(56, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 58,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						SetActorOperable(Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00), ActorSno._spawner_leor_iron_maiden_jewelerquest, true);
					});
					ListenInteract(ActorSno._spawner_leor_iron_maiden_jewelerquest, 1, new Advance());
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(58, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 60,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						var world = Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00);
						SpawnAt(world, ActorSno._intro_jeweler, ActorSno._spawner_leor_iron_maiden_jewelerquest);
					});
					OfferQuestTalk(ActorSno._intro_jeweler, new Advance(), 168948);
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(60, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 62,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 60)
						{
							AddFollower(Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00), ActorSno._intro_jeweler);
						}
					});
					// Killed from afar, he would never be met.
					ListenProximity(ActorSno._zombie_unique_jewelerquest, hero => hero.World.SNO == WorldSno.a2dun_aqd_oasis_level01 &&
						(LivingGavin(hero.World) is not { } gavin || PowerSystem.PowerMath.Distance2D(gavin.Position, hero.Position) < 20f), new Advance());
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(62, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 64,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00);
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 62)
						{
							AddUniqueFollower(world, ActorSno._intro_jeweler);
						}
					});
					ListenKill(ActorSno._zombie_unique_jewelerquest, 1, new Advance(), WorldSno.a2dun_aqd_oasis_level01);
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level01, () =>
					{
						var gavins = Game.GetWorld(WorldSno.a2dun_aqd_oasis_level01);
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 62 && LivingGavin(gavins) == null) new Advance().Execute(gavins);
					});
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(64, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 44,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 64)
						{
							AddUniqueFollower(Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00), ActorSno._intro_jeweler);
						}
					});
					ListenInteract(ActorSno._a2dun_aqd_jeweler_altar, 1, new Advance());
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(44, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 24,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level00, () =>
					{
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 44)
						{
							AddUniqueFollower(Game.GetWorld(WorldSno.a2dun_aqd_oasis_level00), ActorSno._intro_jeweler);
						}
					});
					Game.AddOnLoadWorldAction(WorldSno.a2dun_aqd_oasis_level01, () =>
					{
						if (Game.CurrentQuest == 57335 && Game.CurrentStep == 44)
							StartConversation(Game.GetWorld(WorldSno.a2dun_aqd_oasis_level01), 93546);
					});
					ListenTeleport(175330, new Advance());
					if (!Game.Empty)
						foreach (var plr in Game.Players.Values)
						{
							if (!plr.JewelerUnlocked)
							{
								plr.JewelerUnlocked = true;
								plr.GrantAchievement(74987243307780);
								plr.LoadCrafterData();
							}
						}
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(24, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 8,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					DestroyFollower(ActorSno._intro_jeweler);
					EscortSays(KullesSpirit, 148714);
					EscortSays(KullesSpirit, 187278, 40f);
					ListenInteract(ActorSno._a2dun_zolt_blood_container, 1, new CompleteObjective(0));
					ListenInteract(ActorSno._a2dun_zolt_blood_container_02, 1, new CompleteObjective(1), taskIndex: 1);
				})
			});

			Game.QuestManager.Quests[57335].Steps.Add(8, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					PlayCutscene(3);
				})
			});

			#endregion
			#region Black Soulstone
			Game.QuestManager.Quests.Add(57337, new Quest { Completed = false, Saveable = true, NextQuest = 121792, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[57337].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 25,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(25, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 39,
				OnAdvance = new Action(() => {
					ListenTeleport(19800, new Advance());
					EscortSays(KullesSpirit, 147062);
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(39, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 35,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._hakanprojection, new Advance());
					EscortSays(KullesSpirit, 177683);
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(35, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 41,
				Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_lobby, () =>
					{
						// The scene of the arrival (61866) comes from a trigger of the lobby itself.
						if (Game.CurrentQuest == 57337 && Game.CurrentStep == 35)
							(Game.GetWorld(WorldSno.a2dun_zolt_lobby).GetActorBySNO(ActorSno._hakanprojection, true) as InteractiveNPC)?.OfferConversation(187015);
					});
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_level01, () =>
					{
						(Game.GetWorld(WorldSno.a2dun_zolt_level01).GetActorBySNO(ActorSno._spawner_zolt_centerpiece) as Spawner).Spawn();
					});
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_level02, () =>
					{
						(Game.GetWorld(WorldSno.a2dun_zolt_level02).GetActorBySNO(ActorSno._spawner_zolt_centerpiece) as Spawner).Spawn();
					});
					ListenInteract(ActorSno._a2dun_zolt_centerpiece_a, 2, new Advance());
					KulleInHisArchives();
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(41, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 0,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_lobby, () =>
					{
						Open(Game.GetWorld(WorldSno.a2dun_zolt_lobby), ActorSno._a2dun_zolt_shadow_realm_portal_terminus);
					});
					ListenTeleport(80592, new Advance());
					EscortSays(KullesSpirit, 149240);
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(0, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					ListenInteract(ActorSno._a2dun_zolt_body_container, 1, new Advance());
					EscortSays(KullesSpirit, 187549);
					var realm = Game.GetWorld(WorldSno.a2dun_zolt_shadowrealm_level01);
					if (realm.GetActorBySNO(ActorSno._a2dun_zolt_body_container) is { } body)
						WhenHeroNears(realm, body.Position, 40f, () => EscortSays(KullesSpirit, 149178));
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 26,
				OnAdvance = new Action(() => {
					_kulleHasRisen = false;
					OfferQuestTalk(ActorSno._leah, new RunScript(KulleRises), 62505);
					foreach (var act in Game.GetWorld(WorldSno.a2dun_zolt_lobby).GetActorsBySNO(ActorSno._temp_zknavblocker))
						act.Destroy();
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(26, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 27,
				OnAdvance = new Action(() => {
					ListenTeleport(60194, new Advance());
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(27, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 4,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_bossfight_level04, () =>
					{
						if (IsAt(57337, 27)) KulleBetraysTheHero();
					});
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(4, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 31,
				OnAdvance = new Action(() => {
					HoldBack(Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04).GetActorBySNO(ActorSno._zoltunkulle, true), false);
					ListenKill(ActorSno._zoltunkulle, 1, new Advance(), WorldSno.a2dun_zolt_bossfight_level04);
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(31, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 33,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2dun_zolt_bossfight_level04, () =>
					{
						Open(Game.GetWorld(WorldSno.a2dun_zolt_bossfight_level04), ActorSno._a2dun_zolt_sandbridgebase_bossfight);
					});
					ListenInteract(ActorSno._a2dun_zolt_black_soulstone, 1, new RunScript(TheSoulstoneIsTaken));
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(33, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 6,
				OnAdvance = new Action(() => {
					OfferQuestTalk(ActorSno._adria, new Advance(), 80513);
				})
			});

			Game.QuestManager.Quests[57337].Steps.Add(6, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Rush in Caldeum
			Game.QuestManager.Quests.Add(121792, new Quest { Completed = false, Saveable = true, NextQuest = 57339, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[121792].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 34,
				OnAdvance = new Action(() => {
					PlayQuestScene(59896);
				})
			});

			Game.QuestManager.Quests[121792].Steps.Add(34, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 23,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.caout_town, () =>
					{
						var world = Game.GetWorld(WorldSno.caout_town);
						world.ShowOnlyNumNPC(ActorSno._asheara, 1);
						// A game that starts at a later step still has this to do when the hero arrives.
						if (!IsAt(121792, 34)) return;
						script = new Advance();
						script.Execute(world);
					});
				})
			});

			Game.QuestManager.Quests[121792].Steps.Add(23, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 21,
				OnAdvance = new Action(() => {
					RevealStartsHidden(Game.GetWorld(WorldSno.caout_town), ActorSno._leah_in_caldeum_uprising);
					foreach (var Ashe in Game.GetWorld(WorldSno.caout_town).GetActorsBySNO(ActorSno._asheara))
						AddQuestConversation(Ashe, 121359);
					ListenConversation(121359, new Advance());
				})
			});

			Game.QuestManager.Quests[121792].Steps.Add(21, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 3,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.caout_town);
					try { (world.FindActorAt(ActorSno._a2dun_cald_exit_gate, new Vector3D { X = 3135.3f, Y = 1546.1f, Z = 250.545f }, 15.0f) as Door).Open(); } catch { }
					foreach (var Ashe in world.GetActorsBySNO(ActorSno._asheara))
						RemoveConversations(Ashe);
					LeaveScene(world, ActorSno._leah_in_caldeum_uprising);
					EvacuateTheBazaar(world);
				})
			});

			Game.QuestManager.Quests[121792].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region Lord of Lies
			Game.QuestManager.Quests.Add(57339, new Quest { Completed = false, Saveable = true, NextQuest = -1, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[57339].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 12,
				OnAdvance = new Action(() => {
					AddFollower(Game.GetWorld(WorldSno.a2_belial_room_intro), ActorSno._leah);
					AddFollower(Game.GetWorld(WorldSno.caout_refugeecamp), ActorSno._adria);
					ListenTeleport(210451, StartQuestDialogue(122192));
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(12, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 29,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a2dun_cald_uprising);
					foreach (var guard in world.GetActorsBySNO(ActorSno._caldeumguard_spear_b_nowander))
						guard.Destroy();
					AddUniqueFollower(Game.GetWorld(WorldSno.a2_belial_room_intro), ActorSno._leah);
					AddUniqueFollower(Game.GetWorld(WorldSno.caout_refugeecamp), ActorSno._adria);
					Game.AddOnLoadWorldAction(WorldSno.a2dun_cald_uprising, () =>
					{
						script = new SpawnBelialDefenders();
						script.Execute(world);
					});
					StormThePalace(world);
					ListenTeleport(60757, new Advance());
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(29, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 13,
				OnAdvance = new Action(() => {
					DestroyFollower(ActorSno._leah);
					DestroyFollower(ActorSno._adria);
					foreach (var ally in _leftAtTheGate) ally?.Destroy();
					_leftAtTheGate.Clear();
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_01, () =>
					{
						var world = Game.GetWorld(WorldSno.a2_belial_room_01);
						SetActorOperable(world, ActorSno._a2dun_cald_belial_room_a_breakable_main, false);
						SetActorOperable(world, ActorSno._a2dun_cald_belial_room_gate_a, false);
						SetActorVisible(world, ActorSno._a2dun_zolt_black_soulstone_nofx, false);
						if (Game.CurrentQuest == 57339 && Game.CurrentStep == 29)
						{
							DisableEveryone(world, true);
							foreach (var boy in world.GetActorsBySNO(ActorSno._belialboyemperor))
							{
								boy.Attributes[GameAttributes.Invulnerable] = true;
								boy.Attributes.BroadcastChangedIfRevealed();
							}
							foreach (var Adr in world.GetActorsBySNO(ActorSno._adria))
								(Adr as Living)?.Brain?.DeActivate();
							foreach (var Adr in world.GetActorsBySNO(ActorSno._leah))
								(Adr as Living)?.Brain?.DeActivate();
							System.Threading.Tasks.Task.Run(() =>
							{
								bool Ready(Func<Player, bool> test) => Game.Players.Values.Any(test);
								while (!Ready(p => p.World?.SNO == WorldSno.a2_belial_room_01))
								{
									if (!Game.Working) return;
									System.Threading.Thread.Sleep(100);
								}
								// The room holds two boy emperors, one of them invisible; World.Actors is hash-ordered, so a plain
								// lookup sometimes waited on the invisible one, which is never revealed (#98).
								Actor Boy() => world.GetActorBySNO(ActorSno._belialboyemperor, true) ?? world.GetActorBySNO(ActorSno._belialboyemperor);
								while (!Ready(p => Boy()?.IsRevealedToPlayer(p) == true))
								{
									if (!Game.Working) return;
									System.Threading.Thread.Sleep(100);
								}

								foreach (var plr in Game.Players.Values)
									plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraCriptedSequenceStartMessage() { Activate = true });

								foreach (var plr in Game.Players.Values)
									plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Camera.CameraFocusMessage() { ActorID = (int)Boy().DynamicID(plr), Duration = 1f, Snap = false });
								StartConversation(world, 61130);
							});

						}
					});
					ListenConversation(61130, new BelialStageOne());

					ListenKill(ActorSno._khamsin_snakeman_melee, 4, new LaunchConversationWithCutScene(68408, ActorSno._belial_trueform), WorldSno.a2_belial_room_01);
					ListenConversation(68408, new BelialStageTwo());

					ListenKill(ActorSno._belial_trueform, 1, new LaunchConversationWithCutScene(62229, ActorSno._belial_trueform), WorldSno.a2_belial_room_01);
					ListenConversation(62229, new BelialStageThree());
					ListenKill(ActorSno._belial, 1, new Advance(), WorldSno.a2_belial_room_01);
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(13, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 27,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_01, () =>
					{
						(Game.GetWorld(WorldSno.a2_belial_room_01).GetActorBySNO(ActorSno._a2dun_cald_belial_room_a_breakable_main) as BelialRoom).Rebuild();
					});
					ListenInteract(ActorSno._belial_bss_soul, 1, new RunScript(BelialsSoulIsTaken));
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(27, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 14,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a2_belial_room_01, () =>
					{
						var world = Game.GetWorld(WorldSno.a2_belial_room_01);
						SetActorOperable(world, ActorSno._a2dun_cald_belial_room_gate_a, true);
						world.GetActorBySNO(ActorSno._belial_bss_soul, true)?.Destroy();
					});
					OfferQuestTalk(ActorSno._tyrael, new Advance(), 80329);
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(14, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					ListenInteract(ActorSno._hub_caravanleader, 1, new LaunchConversation(177669));
					ListenConversation(177669, new ChangeAct(200));
					Game.GetWorld(WorldSno.caout_refugeecamp).GetActorBySNO(ActorSno._hub_caravanleader, true).NotifyConversation(1);
				})
			});

			Game.QuestManager.Quests[57339].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
		}

		private bool IsAt(int quest, int step) => Game.CurrentQuest == quest && Game.CurrentStep == step;

		// A ritual lasts as long as one of the cultists around its victim lives, whoever killed the others and when.
		private void ListenRitual(ActorSno victim, WorldSno lair, int cultists, int objective) =>
			ListenProximity(victim, hero => hero.World.SNO == lair && !Cultists(hero.World, cultists).Any(c => !c.Dead),
				new RitualDisrupted(objective, world => Cultists(world, cultists).FirstOrDefault()));

		private static IEnumerable<Monster> Cultists(MapSystem.World lair, int group) => lair.GetActorsInGroup(group).OfType<Monster>();

		private static Monster LivingGavin(MapSystem.World world) =>
			world.GetActorsBySNO(ActorSno._zombie_unique_jewelerquest).OfType<Monster>().FirstOrDefault(gavin => !gavin.Dead);

		public static void AddQuestConversation(Actor actor, int conversation)
		{
			var NPC = actor as InteractiveNPC;
			if (NPC != null)
			{
				NPC.OfferConversation(conversation);

			}
			else if (actor != null)
			{
				foreach (var N in actor.World.GetActorsBySNO(actor.SNO))
					if (N is InteractiveNPC)
					{
						NPC = N as InteractiveNPC;
						NPC.OfferConversation(conversation);
					}
			}
			else
				Logger.Warn("Failed to assign a dialog for NPC.");
		}

		public static void RemoveConversations(Actor actor)
		{
			if (actor is InteractiveNPC npc)
			{
				npc.WithdrawConversations();
			}
		}

		public static void DisableEveryone(MapSystem.World world, bool disabled)
		{
			foreach (var actor in world.Actors.Values.Where(a => a is Monster || a is Player || a is Minion || a is Hireling))
			{
				actor.Disable = disabled;
			}
		}
	}
}
