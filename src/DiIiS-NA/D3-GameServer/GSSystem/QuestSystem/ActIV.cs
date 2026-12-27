using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System.Linq;
using System;
using System.Collections.Generic;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public class ActIV : QuestRegistry
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		public ActIV(Game game) : base(game)
		{
		}

		private bool _banishing;

		private static bool DiabloStep(Game game, int step) =>
			game.CurrentAct == 300 && game.CurrentQuest == 114901 && game.CurrentStep == step;

		internal static bool IsFirstDiabloPhase(Actor actor) =>
			actor.World.SNO == WorldSno.a4dun_diablo_arena && DiabloStep(actor.World.Game, 1);

		internal void CheckBanishment(Monster diablo)
		{
			if (_banishing || !IsFirstDiabloPhase(diablo) ||
				diablo.Attributes[GameAttributes.Hitpoints_Cur] >= diablo.Attributes[GameAttributes.Hitpoints_Max_Total] / 2)
				return;

			var arena = diablo.World;
			if (arena.Players.IsEmpty) return;
			_banishing = true;
			diablo.Attributes[GameAttributes.Hitpoints_Cur] = diablo.Attributes[GameAttributes.Hitpoints_Max_Total];
			Game.Play(new SceneScript(arena, () => DiabloStep(Game, 1), () => _banishing = false)
				.Then(() => Speak(diablo, 220040))
				.WaitUntil(() => arena.Players.Values.All(p => !p.Conversations.IsOpen(220040)), 15)
				.Then(() =>
				{
					if (arena.Players.IsEmpty) return;
					var shadow = Game.GetWorld(WorldSno.a4dun_diablo_shadowrealm_01);
					Game.QuestManager.Advance();
					TeleportToWorld(arena, shadow, 172);
				}));
		}

		private static void Speak(Actor diablo, int conversation)
		{
			foreach (var player in diablo.World.Players.Values)
			{
				if (!diablo.IsRevealedToPlayer(player)) diablo.Reveal(player);
				player.Conversations.StartConversation(conversation, diablo, requirePresentSpeakers: true);
			}
		}

		public override void SetQuests()
		{
			#region Fall of Heavens
			Game.QuestManager.Quests.Add(112498, new Quest { Completed = false, Saveable = true, NextQuest = 113910, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[112498].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 2,
				OnAdvance = new Action(() => {
					var Tyrael = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance).GetActorBySNO(ActorSno._tyrael) as InteractiveNPC;
					Tyrael.WithdrawConversations();
					Tyrael.OverridedConv = true;
					Tyrael.SetUsable(false);
					ListenProximity(ActorSno._tyrael, new LaunchConversation(195607));
					ListenConversation(195607, new Advance());
				})
			});

			Game.QuestManager.Quests[112498].Steps.Add(2, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 17,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a4dun_heaven_1000_monsters_fight_entrance, () =>
					{
						if (Game.CurrentQuest == 112498 && Game.CurrentStep == 2)
						{
							var Tyrael = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight_entrance).GetActorBySNO(ActorSno._tyrael) as InteractiveNPC;
							Tyrael.OfferConversation(112449);
							Tyrael.OverridedConv = true;
							Tyrael.SetUsable(true);
						}
					});
					ListenConversation(112449, new LaunchConversation(195641));
					ListenConversation(195641, new Advance());
				})
			});

			Game.QuestManager.Quests[112498].Steps.Add(17, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 15,
				OnAdvance = new Action(() => {
					ListenTeleport(109149, new Advance());
				})
			});

			Game.QuestManager.Quests[112498].Steps.Add(15, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 12,
				OnAdvance = new Action(() => {
					if (!Game.Empty)
					{
						var world = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight);
						script = new Invasion(world.Players.First().Value.Position, 50f, new List<ActorSno> { ActorSno._shadowvermin_a }, 30f, ActorSno._terrordemon_a_unique_1000monster, true);
						script.Execute(world);
						ListenKill(ActorSno._terrordemon_a_unique_1000monster, 1, new Advance(), WorldSno.a4dun_heaven_1000_monsters_fight);
					}
				})
			});

			Game.QuestManager.Quests[112498].Steps.Add(12, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
				})
			});

			#endregion
			#region Restoration of Hope
			Game.QuestManager.Quests.Add(113910, new Quest { Completed = false, Saveable = true, NextQuest = 114795, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[113910].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 66,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(66, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 58,
				OnAdvance = new Action(() => {
					var world = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight);
					Open(world, ActorSno._a4dungarden_corruption_gate);
					SpawnAt(world, ActorSno._fate, ActorSno._spawner_itherael);
					ListenProximity(ActorSno._fate, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(58, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 40,
				OnAdvance = new Action(() => {

					var Ityrael = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight).GetActorBySNO(ActorSno._fate) as InteractiveNPC;
					Ityrael.OfferConversation(112763);
					Ityrael.OverridedConv = true;
					Ityrael.SetUsable(true);

					ListenConversation(112763, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(40, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 17,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(3);
					var Ityrael = Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight).GetActorBySNO(ActorSno._fate) as InteractiveNPC;
					Ityrael.WithdrawConversations();

					ListenTeleport(109514, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(17, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 11,
				OnAdvance = new Action(() => {
					ListenTeleport(143648, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(11, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 13,
				OnAdvance = new Action(() => {
					var Library = Game.GetWorld(WorldSno.a4dun_libraryoffate);

					ListenKill(ActorSno._despair, 1, new Advance(), WorldSno.a4dun_libraryoffate);
					Game.AddOnLoadWorldAction(WorldSno.a4dun_libraryoffate, () =>
					{
						var Fate = Library.GetActorBySNO(ActorSno._fate); Vector3D Fate_Dist = Fate.Position; Library.Leave(Fate);
						var Hope = Library.GetActorBySNO(ActorSno._hope); Vector3D Hope_Dist = Hope.Position; Library.Leave(Hope);
						var Hope_Bound = Library.GetActorBySNO(ActorSno._a4dunspire_interactives_hope_bound);
						var ExitPortal = Library.GetActorBySNO(ActorSno._g_portal_heaventeal);
						ExitPortal.Hidden = true;
						ExitPortal.SetVisible(false);

						Hope_Bound.Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
						Hope_Bound.Attributes[GameAttributes.Gizmo_State] = 1;
						Hope_Bound.Attributes[GameAttributes.Untargetable] = true;
						Hope_Bound.Attributes.BroadcastChangedIfRevealed();

						foreach (var plr in Library.Players.Values)
							plr.Teleport(new Vector3D(272.52695f, 650.290004f, 15.191491f));
						StartConversation(Library, 217221);
					});
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(13, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 33,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;

					var Library = Game.GetWorld(WorldSno.a4dun_libraryoffate);
					StartConversation(Library, 217223);

					var Hope_Bound = Library.GetActorBySNO(ActorSno._a4dunspire_interactives_hope_bound);
					Hope_Bound.Attributes[GameAttributes.Gizmo_Has_Been_Operated] = false;
					Hope_Bound.Attributes[GameAttributes.Gizmo_State] = 0;
					Hope_Bound.Attributes[GameAttributes.Untargetable] = false;
					Hope_Bound.Attributes.BroadcastChangedIfRevealed();

					ListenInteract(ActorSno._a4dunspire_interactives_hope_bound, 1, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(33, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 38,
				OnAdvance = new Action(() => {

					var Library = Game.GetWorld(WorldSno.a4dun_libraryoffate);
					var Hope_Bound = Library.GetActorBySNO(ActorSno._a4dunspire_interactives_hope_bound);
					var Hope = Library.SpawnMonster(ActorSno._hope, new Vector3D(Hope_Bound.Position.X - 0.3854f, Hope_Bound.Position.Y + 0.44201f, Hope_Bound.Position.Z));
                    var Fate = Library.SpawnMonster(ActorSno._fate, new Vector3D(Hope_Bound.Position.X - 18.6041f, Hope_Bound.Position.Y + 2.35458f, Hope_Bound.Position.Z));

                    Hope.PlayAnimation(5, AnimationSno.omninpc_female_hope_spawn_01, 1);
                    Fate.PlayAnimation(5, AnimationSno.omninpc_male_fate_spawn_01, 1);

					Hope.Attributes[GameAttributes.MinimapActive] = true;
                    (Hope as InteractiveNPC).OfferConversation(114124);
					(Hope as InteractiveNPC).OverridedConv = true;

					ListenConversation(114124, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(38, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 42,
				OnAdvance = new Action(() => {
					PlayCutscene(1);
					var Library = Game.GetWorld(WorldSno.a4dun_libraryoffate);
					var Hope = Library.GetActorBySNO(ActorSno._hope, true);
					(Hope as InteractiveNPC).WithdrawConversations();
					(Hope as InteractiveNPC).OverridedConv = true;
					var ExitPortal = Library.GetActorBySNO(ActorSno._g_portal_heaventeal);
					ExitPortal.Hidden = false;
					ExitPortal.SetVisible(true);
					foreach (var plr in Library.Players.Values)
						ExitPortal.Reveal(plr);

					ListenTeleport(109514, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(42, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 44,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._a4_heaven_gardens_hellportal, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(44, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 62,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._a4dun_garden_hellportal_pillar, 1, new Advance(), WorldSno.a4dun_hell_portal_01);

				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(62, new QuestStep
			{
				Completed = false,
				Saveable = false,
				NextStep = 50,
				OnAdvance = new Action(() => {
					var World = Game.GetWorld(WorldSno.a4dun_hell_portal_01);
					World.SpawnMonster(ActorSno._diablo_vo, World.Players.Values.First().Position);
					StartConversation(World, 217230);
					ListenTeleport(109514, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(50, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 52,
				OnAdvance = new Action(() => {
					ListenTeleport(109516, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(52, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 48,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(4);
					ListenProximity(ActorSno._a4_heaven_gardens_hellportal, new AdvanceInWorld(WorldSno.a4dun_garden_of_hope_random));
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(48, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 60,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._a4dun_garden_hellportal_pillar, 1, new Advance(), WorldSno.a4dun_hell_portal_02);
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(60, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 56,
				OnAdvance = new Action(() => {
					var World = Game.GetWorld(WorldSno.a4dun_hell_portal_02);
					World.SpawnMonster(ActorSno._diablo_vo, World.Players.Values.First().Position);
					StartConversation(World, 217232);
					ListenTeleport(109516, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(56, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 54,
				OnAdvance = new Action(() => {
					ListenProximity(ActorSno._coreelitedemon_a_nopod_unique, new Advance());
					// The unique guarding the portal can die before this step (a hero clearing the Gardens during the
					// hell rift steps), and a dead one never triggers: Tyrael waits at the same portal (#97).
					ListenProximity(ActorSno._tyrael_heaven_spire, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(54, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 23,
				OnAdvance = new Action(() => {

					var Garden = Game.GetWorld(WorldSno.a4dun_garden_of_hope_random);
					var Tyrael = Garden.GetActorBySNO(ActorSno._tyrael_heaven_spire);
					Tyrael.Attributes[GameAttributes.MinimapActive] = true;
					(Tyrael as InteractiveNPC).OfferConversation(114131);
					(Tyrael as InteractiveNPC).OverridedConv = true;
					ListenConversation(114131, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(23, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 29,
				OnAdvance = new Action(() => {
					ListenTeleport(119882, new Advance());
				})
			});

			Game.QuestManager.Quests[113910].Steps.Add(29, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
					Game.CurrentEncounter.Activated = false;
					PlayCutscene(2);
				})
			});

			#endregion
			#region To the Spire
			Game.QuestManager.Quests.Add(114795, new Quest { Completed = false, Saveable = true, NextQuest = 114901, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[114795].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 14,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[114795].Steps.Add(14, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 18,
				OnAdvance = new Action(() => {
					var CrystalWorld = Game.GetWorld(WorldSno.a4dun_garden3_spireentrance);

					Game.AddOnLoadWorldAction(WorldSno.a4dun_garden3_spireentrance, () =>
					{
						foreach (var mob in CrystalWorld.GetActorsBySNO(ActorSno._bigred_a))
						{
							(mob as Monster).Brain.DeActivate();
							mob.Attributes[GameAttributes.Untargetable] = true;
						}
						script = new ImperiumScene();
						script.Execute(CrystalWorld);
					});

				})
			});

			Game.QuestManager.Quests[114795].Steps.Add(18, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 16,
				OnAdvance = new Action(() => {
					ListenConversation(196579, new Advance());
				})
			});

			Game.QuestManager.Quests[114795].Steps.Add(16, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 12,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a4dun_garden3_spireentrance, () =>
					{
						var CrystalWorld = Game.GetWorld(WorldSno.a4dun_garden3_spireentrance);
						foreach (var plr in CrystalWorld.Players.Values)
						{
							plr.InGameClient.SendMessage(new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage) { Field0 = true });
							plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage) { });
						}

						if (Game.CurrentQuest == 114795 && Game.CurrentStep == 16)
						{
							StartConversation(CrystalWorld, 196566);
						}
					});
					ListenTeleport(198564, new Advance());
				})
			});

			Game.QuestManager.Quests[114795].Steps.Add(12, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});

			#endregion
			#region United Evil
			Game.QuestManager.Quests.Add(114901, new Quest { Completed = false, Saveable = true, NextQuest = -1, Steps = new Dictionary<int, QuestStep> { } });

			Game.QuestManager.Quests[114901].Steps.Add(-1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 24,
				OnAdvance = new Action(() => {
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(24, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 26,
				OnAdvance = new Action(() => {
					ListenTeleport(215396, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(26, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 7,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a4dun_spire_exterior, () =>
					{
						var world = Game.GetWorld(WorldSno.a4dun_spire_exterior);
						world.SpawnMonster(ActorSno._bigred_izual, new Vector3D { X = 585.439f, Y = 560.823f, Z = 0.1f });
						var iceBarrier = world.GetActorBySNO(ActorSno._a4dunspire_interactives_izual_ice_barrier_a);
						while (iceBarrier != null)
						{
							iceBarrier.Destroy();
							iceBarrier = world.GetActorBySNO(ActorSno._a4dunspire_interactives_izual_ice_barrier_a);
						}
					});
					ListenKill(ActorSno._bigred_izual, 1, new Advance(), WorldSno.a4dun_spire_exterior);
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(7, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 20,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(6);
					ListenTeleport(205434, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(20, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 22,
				OnAdvance = new Action(() => {
					if (Game.Empty) UnlockTeleport(7);
					ListenProximity(ActorSno._tyrael_heaven_spire, new LaunchConversation(199698));
					ListenConversation(199698, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(22, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 10,
				OnAdvance = new Action(() => {
					ListenTeleport(109563, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(10, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 1,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a4dun_diablo_arena, () =>
					{
						Open(Game.GetWorld(WorldSno.a4dun_diablo_arena), ActorSno._a4dun_diablo_bone_gate);
					});
					ListenProximity(ActorSno._a4dun_diablo_bone_gate, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(1, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 6,
				OnAdvance = new Action(() => {
					Game.AddOnLoadWorldAction(WorldSno.a4dun_diablo_arena, () =>
					{
						if (Game.CurrentQuest == 114901 && Game.CurrentStep == 1)
						{
							StartConversation(Game.GetWorld(WorldSno.a4dun_diablo_arena), 132632);
						}
					});
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(6, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 12,
				OnAdvance = new Action(() => {
					ListenKill(ActorSno._terrordiablo, 1, new RunScript(() =>
					{
						if (DiabloStep(Game, 6)) Game.QuestManager.Advance();
					}), WorldSno.a4dun_diablo_shadowrealm_01);
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(12, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 3,
				OnAdvance = new Action(() => {
					var targetWorld = Game.GetWorld(WorldSno.a4dun_diablo_arena_phase3);
					TeleportToWorld(Game.GetWorld(WorldSno.a4dun_diablo_shadowrealm_01), targetWorld, 172);
					ListenKill(ActorSno._diablo, 1, new Advance(), WorldSno.a4dun_diablo_arena_phase3);
					var diablo = targetWorld.GetActorBySNO(ActorSno._diablo);
					Game.Play(new SceneScript(targetWorld, () => DiabloStep(Game, 12))
						.Then(() => Speak(diablo, 132638))
						.WaitUntil(() => targetWorld.Players.Values.All(p => !p.Conversations.IsOpen(132638)), 15)
						.Then(() => Speak(diablo, 132640)));
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(3, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 17,
				OnAdvance = new Action(() => {
					StartConversation(Game.GetWorld(WorldSno.a4dun_diablo_arena_phase3), 205783);
					ListenConversation(205783, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(17, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = 5,
				OnAdvance = new Action(() => {
					Game.GetWorld(WorldSno.a4dun_diablo_arena_phase3).GetActorBySNO(ActorSno._hope).NotifyConversation(1);
					if (Game.IsHardcore)
					{
						foreach (var plr in Game.Players.Values)
							if (!plr.Toon.GameAccount.Flags.HasFlag(GameAccount.GameAccountFlags.HardcoreMasterUnlocked))
								plr.Toon.GameAccount.Flags = plr.Toon.GameAccount.Flags | GameAccount.GameAccountFlags.HardcoreMasterUnlocked;
					}
					else
					{
						foreach (var plr in Game.Players.Values)
							if (!plr.Toon.GameAccount.Flags.HasFlag(GameAccount.GameAccountFlags.MasterUnlocked))
								plr.Toon.GameAccount.Flags = plr.Toon.GameAccount.Flags | GameAccount.GameAccountFlags.MasterUnlocked;
					}
					ListenInteract(ActorSno._hope, 1, new LaunchConversation(199726));
					ListenConversation(199726, new Advance());
				})
			});

			Game.QuestManager.Quests[114901].Steps.Add(5, new QuestStep
			{
				Completed = false,
				Saveable = true,
				NextStep = -1,
				OnAdvance = new Action(() => {
				})
			});
			#endregion
		}

		protected void TeleportToWorld(MapSystem.World source, MapSystem.World dest, int point)
		{
			foreach (var plr in source.Players.Values)
				plr.ChangeWorld(dest, dest.GetStartingPointById(point).Position);
		}
	}
}
