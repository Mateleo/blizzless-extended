using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using System.Collections.Concurrent;
using System.Collections.Generic;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations;
using System.Linq;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations.Act_I;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActI : QuestRegistry
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		private uint LeahTempId = 0;

        public List<ActorSystem.Monster> Prisoners = new List<ActorSystem.Monster>() { };

        public EffectActor ProxyObject = null;

        public ActI(Game game) : base(game)
		{
		}

        public override void SetQuests()
        {
            #region Fallen Star
            Game.QuestManager.Quests.Add(87700, new Quest
            {
                RewardXp = 1125,
                RewardGold = 370,
                Completed = false,
                Saveable = true,
                NextQuest = 72095,
                Steps = new Dictionary<int, QuestStep>
                {

                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 66,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    SetActorOperable(world, ActorSno._trout_newtristram_gate_town, false);
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, GuardsFightAtTheGate);
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(66, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 42,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    world.LockNpcs(GateFight, ActorSno._captainrumfoord);
                    var waves = new SurviveTheWaves();
                    script = waves;
                    ListenKill(ActorSno._zombieskinny_a, 6, new SecondWave());
                    ListenKill(ActorSno._zombiecrawler_a, 7, new Advance());
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
                    {
                        if (Game.CurrentQuest == 87700 && Game.CurrentStep == 66)
                            waves.Execute(world);
                    });

                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(42, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 75,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    StartConversation(world, 151102);

                    world.LockNpcs(GateFight, ActorSno._captainrumfoord);
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, GuardsReturnToTheGate);
                    UnlockTeleport(0);
                    if (world.GetActorsBySNO(ActorSno._trout_newtristram_gate_town).FirstOrDefault(d => d.Visible) != null)
                        Open(world, ActorSno._trout_newtristram_gate_town);
                    ActiveArrow(world, ActorSno._g_portal_rectangle_orange_icondoor, WorldSno.trout_tristram_inn);
                    ListenConversation(151123, new Advance());
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(75, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 46,
                OnAdvance = () =>
                {
                    var encounter = new LeahInn();
                    script = encounter;

                    ListenKill(ActorSno._zombieskinny_a_leahinn, 5, new RunScript(() =>
                    {
                        StartConversation(Game.GetWorld(WorldSno.trout_tristram_inn), 151156);
                        Game.QuestManager.Advance();
                    }));
                    Game.AddOnLoadWorldAction(WorldSno.trout_tristram_inn, () =>
                    {
                        if (Game.CurrentQuest != 87700 || Game.CurrentStep != 75) return;
                        var inn = Game.GetWorld(WorldSno.trout_tristram_inn);
                        inn.LockAllNpcs(InnFight);
                        encounter.Execute(inn);
                    });
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(46, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 50,
                OnAdvance = () =>
                {
                    Game.GetWorld(WorldSno.trout_tristram_inn).UnlockNpcs(InnFight);
                    Game.GetWorld(WorldSno.trout_town).UnlockNpcs(GateFight);
                    ListenConversation(151167, new Advance());
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
                    {
                        if (Game.CurrentQuest == 87700)
                            ActiveArrow(Game.GetWorld(WorldSno.trout_town), ActorSno._captainrumfoord);
                    });
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(50, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 60,
                OnAdvance = () =>
                {

                    ListenConversation(198503, new Advance());
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(60, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 27,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    Break(world, ActorSno._trout_wagon_barricade);

                    foreach (var sp in world.GetActorsBySNO(ActorSno._spawner_zombieskinny_a_immediate))
                    {
                        if (sp.CurrentScene.SceneSNO.Id == 33348)
                            if (sp is ActorSystem.Spawner)
                                world.SpawnMonster(ActorSno._zombieskinny_a, sp.Position);
                    }

                    ActivateQuestMonsters(world, ActorSno._zombiefemale_a_tristramquest_unique);
                    ListenKill(ActorSno._zombiefemale_a_tristramquest_unique, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(27, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 55,
                OnAdvance = () =>
                {
                    StartConversation(Game.GetWorld(WorldSno.trout_town), 156223);
                    ListenKill(ActorSno._zombiefemale_unique_wretchedqueen, 1, new Advance(), marked: true);
                    ListenKillBonus(ActorSno._zombiefemale_a_tristramquest_unique, 3, new SideTarget());
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(55, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 26,
                Objectives = new List<Objective> { Objective.Default(), Objective.Default() },
                OnAdvance = () =>
                {
                    DeactivateQuestMonsters(Game.GetWorld(WorldSno.trout_town), ActorSno._zombiefemale_a_tristramquest_unique);
                    ListenInteract(ActorSno._waypoint_oldtristram, 1, new CompleteObjective(0));
                    ListenConversation(198521, new Advance());
                }
            });

            Game.QuestManager.Quests[87700].Steps.Add(26, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Rescue Cain
            Game.QuestManager.Quests.Add(72095, new Quest { RewardXp = 3630, RewardGold = 190, Completed = false, Saveable = true, NextQuest = 72221});

            Game.QuestManager.Quests[72095].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 7,
                OnAdvance = () =>
                {
                    ListenConversation(198541, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(7, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 28,
                OnAdvance = () =>
                {
                    UnlockTeleport(1);
                    ListenTeleport(101351, new Advance());
                    BringLeahAlong();
                    PointAtTownWaypoint();
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(28, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 49,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    ListenConversation(GateLine, new Advance());
                    BringLeahAlong();
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, LeahOpensTheGate);
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
                    {
                        if (Game.CurrentQuest == 72095)
                            if (Game.CurrentStep == 28 || Game.CurrentStep == 7 || Game.CurrentStep == -1)
                                ActiveArrow(world, ActorSno._trout_oldtristram_exit_gate);

                    });
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(49, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 39,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    BringLeahAlong();
                    LeahTellsOfAdria();
                    if (_gateScene is not { Finished: false } &&
                        world.GetAllDoors(ActorSno._trout_oldtristram_exit_gate).Any(d => d.Visible && !d.isOpened))
                        Open(world, ActorSno._trout_oldtristram_exit_gate);
                    Game.AddOnLoadWorldAction(WorldSno.trout_town, () =>
                    {
                        if (Game.CurrentQuest == 72095)
                            if (Game.CurrentStep == 49 || Game.CurrentStep == 39)
                                ActiveArrow(world, ActorSno._g_portal_square_blue_cellar, WorldSno.trout_adriascellar);
                    });
                    ListenProximity(ActorSno._g_portal_square_blue_cellar, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(39, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 41,
                OnAdvance = () =>
                {
                    BringLeahAlong();
                    ListenProximity(ActorSno._g_portal_square_blue_cellar, new Advance());

                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(41, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 51,
                OnAdvance = () =>
                {
                    LeahGoesDownFirst();
                    ListenTeleport(62968, new Advance());
                    PrepareCellar();
                    Game.AddOnLoadWorldAction(WorldSno.trout_adriascellar, () =>
                    {
                        if (Game.CurrentQuest == 72095)
                            ActiveArrow(Game.GetWorld(WorldSno.trout_adriascellar), ActorSno._trout_oldtristram_adriacellar_cauldron);
                    });
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(51, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 43,
                OnAdvance = () =>
                {
                    PrepareCellar();
                    ExploreCellar();
                    ListenProximity(ActorSno._trout_oldtristram_adriacellar_cauldron, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(43, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 45,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trout_adriascellar, SpawnDaltyn);
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(45, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 47,
                OnAdvance = () =>
                {
                    LeahGoesToTheBook();
                    ListenConversation(198588, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(47, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 23,
                OnAdvance = () =>
                {
                    ListenProximity(ActorSno._trdun_cath_cathedraldoorexterior, new RunScript(() =>
                    {
                        StartConversation(Game.GetWorld(WorldSno.trout_town), 132451);
                        Game.QuestManager.Advance();
                    }));
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(23, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 11,
                OnAdvance = () =>
                {
                    ListenTeleport(19780, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(11, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 15,
                OnAdvance = () =>
                {
                    PlaceDyingGuard();
                    PrepareCainsPassage();
                    ListenTeleport(60714, new RunScript(() => CainIntroCinematic.Play(Game.GetWorld(WorldSno.trdun_cain_intro))));
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(15, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 17,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_cain_intro, () =>
                    {
                        var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
                        SetActorOperable(passage, ActorSno._trdun_skeletonking_intro_sealed_door, false);
                        DefendCain();
                    });
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(17, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 19,
                OnAdvance = () =>
                {
                    SetActorOperable(Game.GetWorld(WorldSno.trout_town), ActorSno._trout_newtristram_gate_town_nw, false);
                    Game.GetWorld(WorldSno.trdun_cain_intro).UnlockNpcs(CainFight);
                    RescuedCain(Game.GetWorld(WorldSno.trdun_cain_intro))?.SetScriptVisibility(null);
                    ListenConversation(17667, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(19, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 32,
                OnAdvance = () =>
                {
                    Game.CurrentEncounter.Activated = false;
                    CainOpensThePassage();
                    ListenTeleport(19938, new RunScript(CainLeadsToTristram));
                    ListenTeleport(19947, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(32, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 21,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_cain_intro, () =>
                    {
                        var passage = Game.GetWorld(WorldSno.trdun_cain_intro);
                        if (passage.GetAllDoors(ActorSno._trdun_cath_bookcaseshelf_door_reverse).Any(d => !d.isOpened))
                            Open(passage, ActorSno._trdun_cath_bookcaseshelf_door_reverse);
                    });
                    _gardenScene?.Finish();
                    DestroyFollower(ActorSno._leah);
                    Game.GetWorld(WorldSno.trout_town).LockNpcs(CainWaitsForLeah, ActorSno._cain);
                    ListenConversation(198617, new Advance());
                }
            });

            Game.QuestManager.Quests[72095].Steps.Add(21, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                    Game.GetWorld(WorldSno.trout_town).UnlockNpcs(CainWaitsForLeah);
                    UnlockTeleport(2);
                    PlayCutscene(1);
                }
            });
            #endregion
            #region Shattered Crown
            Game.QuestManager.Quests.Add(72221, new Quest { RewardXp = 900, RewardGold = 195, Completed = false, Saveable = true, NextQuest = 72061});

            Game.QuestManager.Quests[72221].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 41,
                OnAdvance = () =>
                {
                    ListenConversation(198691, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(41, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 43,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    ActiveArrow(world, ActorSno._pt_blacksmith_nonvendor);
                    ListenConversation(198292, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(43, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 51,
                OnAdvance = () =>
                {
                    var tristramWorld = Game.GetWorld(WorldSno.trout_town);
                    DisableArrow(tristramWorld, tristramWorld.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor));
                    Game.AddOnLoadWorldAction(WorldSno.trout_oldtristram_cellar_f, () =>
                    {
                        var questWorld = Game.GetWorld(WorldSno.trout_oldtristram_cellar_f);
                        var questActor = questWorld.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor);
                        questActor.Hidden = true;
                        questActor.SetVisible(false);
                        foreach (var plr in questWorld.Players.Values)
                            questActor.Unreveal(plr);
                        AddFollower(questWorld, ActorSno._pt_blacksmith_nonvendor);
                        foreach (var Smith in questWorld.GetActorsBySNO(ActorSno._pt_blacksmith_nonvendor))
                        {
                            var monsterLevels = (DiIiS_NA.Core.MPQ.FileFormats.GameBalance)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[Core.Types.SNO.SNOGroup.GameBalance][19760].Data;
                            float DamageMin = monsterLevels.MonsterLevel[Game.MonsterLevel].Dmg * 0.5f;
                            float DamageDelta = DamageMin * 0.3f;
                            Smith.Attributes[GameAttributes.Damage_Weapon_Min, 0] = DamageMin * Game.DmgModifier;
                            Smith.Attributes[GameAttributes.Damage_Weapon_Delta, 0] = DamageDelta;
                        }

                    });
                    ListenInteract(ActorSno._trdun_blacksmith_cellardoor_breakable, 1, new CellarZombies());
                    ListenConversation(131339, new LaunchConversation(131774));
                    ListenKill(ActorSno._zombieskinny_a_leahinn, 14, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(51, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 45,
                OnAdvance = () =>
                {
                    ListenProximity(ActorSno._blacksmithwife, new LaunchConversation(131345));
                    ListenConversation(131345, new LaunchConversation(193264));
                    ListenConversation(193264, new SpawnMiraImon());
                    ListenKill(ActorSno._zombiefemale_a_blacksmitha, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(45, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 35,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_oldtristram_cellar_f);
                    var Hedric = world.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor, true);
                    if (Hedric != null)
                    {
                        Vector3D PositionToSpawn = Hedric.Position;
                        DestroyFollower(ActorSno._pt_blacksmith_nonvendor);
                        world.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor).Teleport(PositionToSpawn);
                    }
                    world.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor).Hidden = false;
                    world.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor).SetVisible(true);
                    foreach (var plr in world.Players.Values) world.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor).Reveal(plr);
                    ListenConversation(198312, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(35, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 25,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._trout_newtristram_gate_town_nw, 1, new Advance());
                    if (!Game.Empty)
                        foreach (var plr in Game.Players.Values)
                        {
                            if (!plr.BlacksmithUnlocked)
                            {
                                plr.BlacksmithUnlocked = true;
                                plr.GrantAchievement(74987243307766);
                            }
                            plr.RedressArtisanStations();
                        }
                    SetActorOperable(Game.GetWorld(WorldSno.trout_town), ActorSno._trout_newtristram_gate_town_nw, true);
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(25, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 37,
                OnAdvance = () =>
                {
                    ListenProximity(ActorSno._cemetary_gate_trout_wilderness_no_lock, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(37, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 59,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    script = new CryptPortals();
                    script.Execute(world);
                    if (Game.Players.Count == 0) UnlockTeleport(6);
                    if (world.GetActorsBySNO(ActorSno._cemetary_gate_trout_wilderness_no_lock).Where(d => d.Visible).FirstOrDefault() != null)
                        Open(world, ActorSno._cemetary_gate_trout_wilderness_no_lock);
                    ListenInteract(ActorSno._a1dun_crypts_leoric_crown_holder, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(59, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 61,
                OnAdvance = () =>
                {
                    if (!Game.Players.IsEmpty) UnlockTeleport(6);
                    Game.AddOnLoadWorldAction(WorldSno.trdun_crypt_skeletonkingcrown_02, () =>
                    {
                        var world = Game.GetWorld(WorldSno.trdun_crypt_skeletonkingcrown_02);
                        world.SpawnMonster(ActorSno._ghost_a_unique_chancellor, world.GetActorBySNO(ActorSno._ghost_a_unique_chancellor_spawner).Position);
                    });
                    ListenKill(ActorSno._ghost_a_unique_chancellor, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(61, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 54,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._a1dun_crypts_leoric_crown_holder_crowntreasureclass, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(54, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 17,
                OnAdvance = () =>
                {
                    ListenConversation(196041, new Advance());
                }
            });

            Game.QuestManager.Quests[72221].Steps.Add(17, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Reign of Black King
            Game.QuestManager.Quests.Add(72061, new Quest { RewardXp = 5625, RewardGold = 810, Completed = false, Saveable = true, NextQuest = 117779});

            Game.QuestManager.Quests[72061].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 30,
                OnAdvance = () =>
                {
                    ListenConversation(80681, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(30, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 28,
                OnAdvance = () =>
                {
                    ListenTeleport(19938, new BackToCath());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(28, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 3,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_cain_intro, () =>
                    {
                        SetActorOperable(Game.GetWorld(WorldSno.trdun_cain_intro), ActorSno._trdun_skeletonking_intro_sealed_door, true);
                    });
                    ListenTeleport(60714, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(3, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 6,
                OnAdvance = () =>
                {
                    ListenTeleport(19783, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(6, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 37,
                OnAdvance = () =>
                {
                    ListenTeleport(87907, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(37, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 40,
                OnAdvance = () =>
                {
                    var Kormak_Imprisoned = Game.GetWorld(WorldSno.a1trdun_level05_templar).GetActorBySNO(ActorSno._templarnpc_imprisoned);
                    foreach (var act in Kormak_Imprisoned.GetActorsInRange(80))
                        if (act.SNO == ActorSno._triunecultist_a_templar)
                        {
                            Prisoners.Add(act as ActorSystem.Monster);
                            (act as ActorSystem.Monster).Brain.DeActivate();
                            act.SetFacingRotation(ActorSystem.Movement.MovementHelpers.GetFacingAngle(act, Kormak_Imprisoned));
                        }

                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_level05_templar, () =>
                    {
                        try
                        {
                            foreach (var act in Prisoners)
                            {
                                Kormak_Imprisoned.AddRopeEffect(182614, act);
                                act.SetFacingRotation(ActorSystem.Movement.MovementHelpers.GetFacingAngle(act, Kormak_Imprisoned));
                                act.PlayActionAnimation(AnimationSno.triunecultist_emote_outraisedhands);
                                act.SetIdleAnimation(AnimationSno.triunecultist_emote_outraisedhands);
                            }
                        }
                        catch { }
                    });
                    if (Game.Players.IsEmpty) UnlockTeleport(3);
                    ListenKill(ActorSno._triunecultist_a_templar, 7, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(40, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 42,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_level05_templar, () =>
                    {
                        if (Game.CurrentQuest == 72061 && Game.CurrentStep == 40)
                        {
                            var world = Game.GetWorld(WorldSno.a1trdun_level05_templar);
                            foreach (var act in Prisoners)
                                act.Brain.Activate();
                            if (ProxyObject != null)
                                ProxyObject.Destroy();
                            AddFollower(world, ActorSno._templarnpc_imprisoned);
                            StartConversation(world, 104782);
                        }
                    });
                    ListenInteract(ActorSno._templarintro_stash, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(42, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 56,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_level05_templar, () =>
                    {
                        if (Game.CurrentQuest == 72061 && Game.CurrentStep == 42)
                        {
                            var world = Game.GetWorld(WorldSno.a1trdun_level05_templar);
                            AddUniqueFollower(world, ActorSno._templarnpc_imprisoned);
                            StartConversation(world, 168278);
                            Game.AddOnLoadSceneAction(32993, () =>
                            {
                                StartConversation(world, 168282);
                            });
                        }
                    });
                    ListenKill(ActorSno._adventurer_d_templarintrounique, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(56, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 44,
                OnAdvance = () =>
                {
                    ListenConversation(104676, new JondarDeath());
                    // Schedule on the next tick so QuestUpdateMessage(56) reaches the client before 104676 starts,
                    // and queue via OnLoadWorldAction so a save resumed at 72061/56 replays 104676 on arrival.
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_level05_templar, () =>
                    {
                        if (Game.CurrentQuest == 72061 && Game.CurrentStep == 56)
                        {
                            var world = Game.GetWorld(WorldSno.a1trdun_level05_templar);
                            foreach (var plr in world.Players.Values)
                                plr.Conversations.Schedule(104676, 1,
                                    () => Game.CurrentQuest == 72061 && Game.CurrentStep == 56,
                                    source: "script");
                        }
                    });
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(44, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 66,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_level05_templar, () =>
                    {
                        var world = Game.GetWorld(WorldSno.a1trdun_level05_templar);
                        DestroyFollower(ActorSno._templarnpc_imprisoned);
                        foreach (var wall in world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door))
                        {
                            wall.PlayAnimation(11, AnimationSno.trdun_cath_bonewall_a_death);
                            wall.Attributes[GameAttributes.Deleted_On_Server] = true;
                            wall.Attributes[GameAttributes.Could_Have_Ragdolled] = true;
                            wall.Attributes.BroadcastChangedIfRevealed();
                            wall.Destroy();
                        }
                    });
                    UnlockTeleport(3);
                    if (!Game.Empty)
                        foreach (var plr in Game.Players.Values)
                        {
                            if (!plr.HirelingTemplarUnlocked)
                            {
                                plr.HirelingTemplarUnlocked = true;
                                plr.InGameClient.SendMessage(new HirelingNewUnlocked() { NewClass = 1 });
                                plr.GrantAchievement(74987243307073);
                            }
                        }
                    ListenTeleport(19787, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(66, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 16,
                OnAdvance = () =>
                {
                    ListenProximity(ActorSno._trdun_skeletonking_sealed_door, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(16, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 58,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_king_level08, () =>
                    {
                        Game.GetWorld(WorldSno.a1trdun_king_level08).GetActorBySNO(ActorSno._trdun_skeletonking_bridge_active, true).Hidden = true;
                    });
                    UnlockTeleport(4);
                    ListenTeleport(19789, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(58, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 19,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_king_level08, () =>
                    {
                        script = new SpawnSkeletons();
                        script.Execute(Game.GetWorld(WorldSno.a1trdun_king_level08));

                    });

                    ListenKill(ActorSno._skeletonking_shield_skeleton, 4, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(19, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 21,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_king_level08, () =>
                    {
                        var world = Game.GetWorld(WorldSno.a1trdun_king_level08);
                        if (world.Players.Any())
                        {
                            var player = world.Players.First();
                            var portal = world.GetPortals(player.Value);
                            portal.First().SetUsable(false);
                        }

                        Open(Game.GetWorld(WorldSno.a1trdun_king_level08), ActorSno._trdun_cath_gate_b_skeletonking);
                    });
                    ListenInteract(ActorSno._skeletonkinggizmo, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(21, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 48,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_king_level08, () =>
                    {
                        var world = Game.GetWorld(WorldSno.a1trdun_king_level08);
                        if (!world.Players.Any()) return;
                        var player = world.Players.First();
                        var portal = world.GetPortals(player.Value);
                        portal.First().SetUsable(false);
                    });

                    ListenKill(ActorSno._skeletonking, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(48, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 50,
                OnAdvance = () =>
                {
                    Game.CurrentEncounter.Activated = false;
                    Game.AddOnLoadWorldAction(WorldSno.a1trdun_king_level08, () =>
                    {
                        var world = Game.GetWorld(WorldSno.a1trdun_king_level08);
                        Open(world, ActorSno._trdun_crypt_skeleton_king_throne_parts);
                        if (!world.Players.Any()) return;
                        var player = world.Players.First();
                        var portal = world.GetPortals(player.Value);
                        portal.First().SetUsable(true);
                    });
                    ListenTeleport(117411, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(50, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 52,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._stranger_crater, 1, new LaunchConversation(181910));
                    ListenConversation(181910, new LaunchConversation(181912));
                    ListenConversation(181912, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(52, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 54,
                OnAdvance = () =>
                {
                    ListenTeleport(19947, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(54, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 24,
                OnAdvance = () =>
                {
                    UnlockTeleport(5);
                    ListenConversation(117371, new Advance());
                }
            });

            Game.QuestManager.Quests[72061].Steps.Add(24, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                    PlayCutscene(2);
                }
            });
            #endregion
            #region Tyrael Sword
            Game.QuestManager.Quests.Add(117779, new Quest { RewardXp = 4125, RewardGold = 630, Completed = false, Saveable = true, NextQuest = 72738});

            Game.QuestManager.Quests[117779].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 1,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    ListenConversation(198706, new Advance());
                    world.GetActorBySNO(ActorSno._cemetary_gate_trout_wilderness_static).Hidden = true;
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 10,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    ListenTeleport(19952, new Advance());
                    ListenProximity(ActorSno._woodfencee_fields_trout, new Advance());
                    var Gate = world.GetActorBySNO(ActorSno._cemetary_gate_trout_wilderness_no_lock);
                    Gate.Field2 = 16;
                    Gate.PlayAnimation(5, (AnimationSno)Gate.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening]);
                    world.BroadcastIfRevealed(plr => new MessageSystem.Message.Definitions.ACD.ACDCollFlagsMessage
                    {
                        ActorID = Gate.DynamicID(plr),
                        CollFlags = 0
                    }, Gate);

                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(10, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 3,
                OnAdvance = () =>
                {
                    ListenTeleport(119893, new Advance());
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(3, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 18,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.fields_cave_swordofjustice_level01, () =>
                    {
                        if (Game.CurrentQuest == 117779 && Game.CurrentStep == 3)
                        {
                            StartConversation(Game.GetWorld(WorldSno.fields_cave_swordofjustice_level01), 130225);
                        }
                    });
                    ListenProximity(ActorSno._triunecultist_e, new Advance());
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(18, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 13,
                OnAdvance = () =>
                {
                    UnlockTeleport(7);
                    ListenKill(ActorSno._triunecultist_e, 6, new LaunchConversation(131144));
                    ListenConversation(131144, new LaunchConversation(194412));
                    ListenConversation(194412, new LaunchConversation(141778));
                    ListenConversation(141778, new Advance());
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(13, new QuestStep
            {
                Completed = false,
                Saveable = false,
                NextStep = 5,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._trdun_cave_swordofjustice_blade, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(5, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 7,
                OnAdvance = () =>
                {
                    ListenConversation(118037, new Advance());
                }
            });

            Game.QuestManager.Quests[117779].Steps.Add(7, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Broken Blade
            Game.QuestManager.Quests.Add(72738, new Quest { RewardXp = 6205, RewardGold = 1065, Completed = false, Saveable = true, NextQuest = 73236});

            Game.QuestManager.Quests[72738].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 86,
                OnAdvance = () =>
                {
                    ListenConversation(198713, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(86, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 88,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    var leah = world.GetActorBySNO(ActorSno._leah, true);
                    LeahTempId = leah.GlobalID;
                    leah.Hidden = true;
                    AddFollower(world, ActorSno._leah);
                    ListenProximity(ActorSno._scoundrelnpc, new LaunchConversation(111893));
                    ListenConversation(111893, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(88, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 90,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    AddFollower(world, ActorSno._scoundrelnpc);
                    StartConversation(world, 167656);
                    ListenConversation(167656, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(90, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 92,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    try { (world.FindActorAt(ActorSno._trout_tristramfield_field_gate, new Vector3D { X = 1523.13f, Y = 857.71f, Z = 39.26f }, 5.0f) as Door).Open(); } catch { }
                    StartConversation(world, 167677);
                    ListenConversation(167677, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(92, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 94,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    world.SpawnMonster(ActorSno._graverobber_c_nigel, new Vector3D { X = 1471.473f, Y = 747.4875f, Z = 40.1f });
                    ListenKill(ActorSno._graverobber_c_nigel, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(94, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 112,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);
                    ListenProximity(ActorSno._scoundrelnpc, new LaunchConversation(111899));
                    ListenConversation(111899, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(112, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 8,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    try { (world.FindActorAt(ActorSno._trout_tristramfield_field_gate, new Vector3D { X = 1444.1f, Y = 786.64f, Z = 39.7f }, 4.0f) as Door).Open(); } catch { }
                    SetActorOperable(world, ActorSno._keybox_trout_tristramfield_02, false);
                    SetActorOperable(world, ActorSno._keybox_trout_tristramfield, false);
                    ListenProximity(ActorSno._waypoint, new Advance());
                    if (!Game.Empty)
                        foreach (var plr in Game.Players.Values)
                        {
                            if (!plr.HirelingScoundrelUnlocked)
                            {
                                plr.HirelingScoundrelUnlocked = true;
                                plr.InGameClient.SendMessage(new HirelingNewUnlocked() { NewClass = 2 });
                                plr.GrantAchievement(74987243307147);
                            }
                            if (Game.Players.Count > 1)
                                plr.InGameClient.SendMessage(new HirelingNoSwapMessage() { NewClass = 2 });
                            else
                                plr.InGameClient.SendMessage(new HirelingSwapMessage() { NewClass = 2 });
                        }
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(8, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 26,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    StartConversation(world, 223934);
                    AddUniqueFollower(world, ActorSno._leah);
                    DestroyFollower(ActorSno._scoundrelnpc);
                    ListenProximity(ActorSno._ghostknight1_festering, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(26, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 28,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);
                    UnlockTeleport(8);
                    ListenConversation(81576, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(28, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 12,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    Open(world, ActorSno._a1dun_caves_neph_waterbridge_a);
                    ListenProximity(ActorSno._a1dun_caves_neph_waterbridge_a, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(12, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 14,
                Objectives = new List<Objective> { Objective.WithLimit(2) },
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    ListenInteract(ActorSno._a1dun_caves_nephalem_altar_a_chest_03, 1, new CompleteObjective(0));
                    ListenInteract(ActorSno._a1dun_caves_nephalem_altar_a_chest_03_b, 1, new CompleteObjective(0));
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(14, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 30,
                Objectives = new List<Objective> { Objective.WithLimit(2) },
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    UnlockTeleport(9);
                    SetActorOperable(world, ActorSno._keybox_trout_tristramfield_02, true);
                    SetActorOperable(world, ActorSno._keybox_trout_tristramfield, true);
                    ListenInteract(ActorSno._keybox_trout_tristramfield_02, 1, new CompleteObjective(0));
                    ListenInteract(ActorSno._keybox_trout_tristramfield, 1, new CompleteObjective(0));
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(30, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 38,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    Open(world, ActorSno._a1dun_caves_neph_waterbridge_a_short);
                    Open(world, ActorSno._trout_nephalem_door_head_a);
                    ListenTeleport(60398, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(38, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 69,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);

                    ListenProximity(ActorSno._a1dun_caves_ropebridge_b_destructable, new DrownedTemple1());
                    ListenKill(ActorSno._skeleton_b, 14, new LaunchConversation(108256));
                    ListenConversation(108256, new DrownedTemple2());

                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(69, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 99,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);

                    var world = Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
                    foreach (var act in world.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton)) act.Destroy();
                    world.SpawnMonster(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton, new Vector3D(292f, 275f, -76f));

                    ListenKill(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(99, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 103,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);
                    StartConversation(Game.GetWorld(WorldSno.trdun_cave_nephalem_03), 133372);
                    ListenConversation(133372, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(103, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 71,
                OnAdvance = () =>
                {
                    AddUniqueFollower(Game.GetWorld(WorldSno.trout_town), ActorSno._leah);
                    Game.AddOnLoadWorldAction(WorldSno.trdun_cave_nephalem_03, () =>
                    {
                        var world = Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
                        Open(world, ActorSno._a1dun_caves_drownedtemple_walldoor);
                        if (Game.CurrentQuest == 72738 && Game.CurrentStep == 103)
                        {
                            StartConversation(world, 108256);
                        }
                    });
                    ListenProximity(ActorSno._trdun_cave_swordofjustice_shard, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(71, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 56,
                OnAdvance = () =>
                {
                    var world = Game.GetWorld(WorldSno.trout_town);
                    AddUniqueFollower(world, ActorSno._leah);
                    ListenInteract(ActorSno._trdun_cave_swordofjustice_shard, 1, new LaunchConversation(198925));
                    ListenConversation(198925, new LaunchConversation(133487));
                    ListenConversation(133487, new Advance());
                    world.GetActorByGlobalId(LeahTempId).Hidden = false;
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(56, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 21,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_cave_nephalem_03, () =>
                    {
                        if (Game.CurrentQuest == 72738 && Game.CurrentStep == 56)
                        {
                            StartConversation(Game.GetWorld(WorldSno.trdun_cave_nephalem_03), 202967);
                        }
                    });
                    DestroyFollower(ActorSno._leah);
                    ListenProximity(ActorSno._cain, new Advance());
                }
            });

            Game.QuestManager.Quests[72738].Steps.Add(21, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Doom of Vortham
            Game.QuestManager.Quests.Add(73236, new Quest { RewardXp = 4950, RewardGold = 670, Completed = false, Saveable = true, NextQuest = 72546});

            Game.QuestManager.Quests[73236].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 34,
                OnAdvance = () =>
                {
                    ListenConversation(120357, new Advance());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(34, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 20,
                OnAdvance = () =>
                {
                    ListenConversation(72817, new Advance());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(20, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 59,
                OnAdvance = () =>
                {
                    var AttackedTown = Game.GetWorld(WorldSno.trout_townattack);
                    var Maghda = AttackedTown.GetActorBySNO(ActorSno._maghda_a_tempprojection);
                    AttackedTown.Leave(Maghda);

                    ListenProximity(ActorSno._townattack_cultist, new Advance());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(59, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 11,
                OnAdvance = () =>
                {
                    int Count = 0;
                    foreach (var cultist in Game.GetWorld(WorldSno.trout_townattack).GetActorsBySNO(ActorSno._townattackcultistmelee))
                        if (cultist.CurrentScene.SceneSNO.Id == 76000)
                        {
                            cultist.Attributes[GameAttributes.Quest_Monster] = true;
                            cultist.Attributes.BroadcastChangedIfRevealed();
                            Count++;
                        }

                    ListenKill(ActorSno._townattackcultistmelee, Count, new AttackTownKilled());
                    ListenConversation(194933, new LaunchConversation(194942));
                    ListenConversation(194942, new Advance());

                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(11, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 16,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trout_townattack, () =>
                    {
                        if (Game.CurrentQuest == 73236 && Game.CurrentStep == 11)
                        {
                            Game.GetWorld(WorldSno.trout_townattack).SpawnMonster(ActorSno._townattack_summoner_unique, new Vector3D { X = 581.237f, Y = 584.346f, Z = 70.1f });
                            ActivateQuestMonsters(Game.GetWorld(WorldSno.trout_townattack), ActorSno._townattack_summoner_unique);
                        }
                        ListenKill(ActorSno._townattack_summoner_unique, 1, new Advance());
                    });
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(16, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 63,
                OnAdvance = () =>
                {
                    var berserkers = new ConcurrentDictionary<uint, byte>();
                    // Step 16 has two CASC objectives: Save Wortham (0) and Kill the Dark Berserkers (1, cnt 3).
                    ListenKill(ActorSno._townattack_berserker, 3, new Advance(), WorldSno.trout_townattack,
                        taskIndex: 1, targetIds: berserkers);
                    Game.AddOnLoadWorldAction(WorldSno.trout_townattack, () =>
                    {
                        if (Game.CurrentQuest == 73236 && Game.CurrentStep == 16)
                        {
                            var world = Game.GetWorld(WorldSno.trout_townattack);
                            foreach (var pos in new Vector3D[]
                            {
                                new() { X = 577.724f, Y = 562.869f, Z = 70.1f },
                                new() { X = 565.886f, Y = 577.66f, Z = 70.1f },
                                new() { X = 581.308f, Y = 581.079f, Z = 70.1f },
                            })
                            {
                                var berserker = world.SpawnMonster(ActorSno._townattack_berserker, pos);
                                if (berserker == null) continue;
                                berserker.Attributes[GameAttributes.Quest_Monster] = true;
                                berserker.Attributes.BroadcastChangedIfRevealed();
                                berserkers.TryAdd(berserker.GlobalID, 0);
                            }
                        }
                    });
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(63, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 65,
                OnAdvance = () =>
                {
                    ListenConversation(120372, new Advance());
                    Game.AddOnLoadWorldAction(WorldSno.trout_townattack, () =>
                    {
                        if (Game.CurrentQuest == 73236 && Game.CurrentStep == 63)
                        {
                            var world = Game.GetWorld(WorldSno.trout_townattack);
                            if (world?.GetActorBySNO(ActorSno._priest) is InteractiveNPC priest)
                            {
                                priest.OfferConversation(120372);
                                Game.QuestManager.AutoSetQuestMarker();
                            }
                        }
                    });
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(65, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 67,
                OnAdvance = () =>
                {
                    ListenTeleport(119870, new Advance());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(67, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 69,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._trout_townattack_cellar_altar, 1, new LaunchConversation(165080));
                    ListenConversation(165080, new LaunchConversation(165101));
                    ListenConversation(165101, new Advance());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(69, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 9,
                OnAdvance = () =>
                {

                    if (!Game.Empty) StartConversation(Game.GetWorld(WorldSno.fields_cave_swordofjustice_level01), 130225);
                    ListenTeleport(130163, new StartSceneinHome());
                    ListenConversation(165125, new LaunchConversation(190199));
                    ListenConversation(190199, new LaunchConversation(190201));
                    ListenConversation(190201, new AttackTownBoominHome());
                    ListenConversation(165428, new LaunchConversation(129640));
                    ListenConversation(129640, new LaunchConversation(178394));
                    ListenConversation(178394, new LaunchConversation(165161));
                    ListenConversation(165161, new LaunchConversation(165170));
                    ListenConversation(165170, new LaunchConversation(120382));
                    ListenConversation(120382, new LaunchConversation(121703));

                    ListenConversation(121703, new EndSceneinHome());
                }
            });

            Game.QuestManager.Quests[73236].Steps.Add(9, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                    UnlockTeleport(10);
                }
            });
            #endregion
            #region To the Black Cult
            Game.QuestManager.Quests.Add(72546, new Quest { RewardXp = 8275, RewardGold = 455, Completed = false, Saveable = true, NextQuest = 72801});

            Game.QuestManager.Quests[72546].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 1,
                OnAdvance = () =>
                {
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 8,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trout_townattack_chapelcellar_a, () =>
                    {
                        var world = Game.GetWorld(WorldSno.trout_townattack_chapelcellar_a);
                        foreach (var Table in world.GetActorsBySNO(ActorSno._trout_townattack_cellar_altar)) {
                            Table.SetUsable(false);
                            Table.SetIdleAnimation((AnimationSno)Table.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Open]);
                        }
                        foreach (var Maghda in world.GetActorsBySNO(ActorSno._maghda_a_tempprojection)) Maghda.Destroy();
                    });
                    var tristramWorld = Game.GetWorld(WorldSno.trout_town);
                    var Leah = tristramWorld.GetActorBySNO(ActorSno._leah);
                    var LeahAfterEvent = tristramWorld.SpawnMonster(ActorSno._leah_afterevent31_exit, Leah.Position);

                    (LeahAfterEvent as ActorSystem.InteractiveNPC).OfferConversation(93337);
                    ListenConversation(93337, new Advance());
                    Game.CurrentEncounter.Activated = false;
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(8, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 17,
                OnAdvance = () =>
                {
                    var LeahAfterEvent = Game.GetWorld(WorldSno.trout_town).GetActorBySNO(ActorSno._leah_afterevent31_exit);
                    (LeahAfterEvent as ActorSystem.InteractiveNPC).UpdateConversationIcons();
                    ListenTeleport(78572, new AdvanceWithNotify());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(17, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 31,
                OnAdvance = () =>
                {
                    Game.GetWorld(WorldSno.trout_town).GetActorBySNO(ActorSno._leah_afterevent31_exit, true).Hidden = true;
                    ListenTeleport(62726, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(31, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 19,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1dun_spidercave_02, PrepareSpiderChamber);
                    ListenProximity(ActorSno._a2dun_spider_queen_web_door, new LaunchConversation(191494));
                    ListenConversation(191494, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(19, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 21,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1dun_spidercave_02, WakeSpiderQueen);
                    ListenKill(ActorSno._spiderqueen, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(21, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 23,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1dun_spidercave_02, () =>
                    {
                        if (Game.CurrentQuest != 72546 || Game.CurrentStep != 21) return;
                        var world = Game.GetWorld(WorldSno.a1dun_spidercave_02);
                        SetActorOperable(world, ActorSno._a2dun_spider_venom_pool, true);
                        SetActorOperable(world, ActorSno._a2dun_spider_queen_web_door, false);
                    });
                    ListenInteract(ActorSno._a2dun_spider_venom_pool, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(23, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 26,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.a1dun_spidercave_02, () =>
                    {
                        if (Game.CurrentQuest != 72546 || Game.CurrentStep != 23) return;
                        SetActorOperable(Game.GetWorld(WorldSno.a1dun_spidercave_02), ActorSno._a2dun_spider_queen_web_door, true);
                    });
                    ListenInteract(ActorSno._a2dun_spider_queen_web_door, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(26, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 47,
                OnAdvance = () =>
                {
                    ListenTeleport(93632, new Advance());
                    if (Game.Empty) UnlockTeleport(11);
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(47, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 29,
                OnAdvance = () =>
                {
                    SetActorOperable(Game.GetWorld(WorldSno.trout_town), ActorSno._trout_highlands_goatmen_chokepoint_gate, false);
                    ListenProximity(ActorSno._mystic_b, new LaunchConversation(191511));
                    ListenConversation(191511, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(29, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 36,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._trout_highlands_mystic_wagon, 1, new Advance());
                    if (Game.Empty) UnlockTeleport(11);
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(36, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 10,
                OnAdvance = () =>
                {
                    SetActorOperable(Game.GetWorld(WorldSno.trout_town), ActorSno._trout_highlands_goatmen_chokepoint_gate, true);
                    UnlockTeleport(11);
                    ListenInteract(ActorSno._trout_highlands_goatmen_chokepoint_gate, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(10, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 51,
                OnAdvance = () =>
                {
                    ListenInteract(ActorSno._trout_highlands_manor_front_gate, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(51, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 34,
                OnAdvance = () =>
                {
                    ListenTeleport(100854, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(34, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 43,
                OnAdvance = () =>
                {
                    UnlockTeleport(12);
                    ListenInteract(ActorSno._a1dun_leor_manor_deathofcain_door, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(43, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 16,
                OnAdvance = () =>
                {
                    if (!Game.Empty) StartConversation(Game.GetWorld(WorldSno.a1dun_leor_manor), 134968);
                    ListenConversation(134968, new LaunchConversation(134565));
                    ListenKill(ActorSno._triunecultist_a, 7, new Advance());
                }
            });

            Game.QuestManager.Quests[72546].Steps.Add(16, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Captived Angel
            Game.QuestManager.Quests.Add(72801, new Quest { RewardXp = 10925, RewardGold = 1465, Completed = false, Saveable = true, NextQuest = 136656});

            Game.QuestManager.Quests[72801].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 1,
                OnAdvance = () =>
                {
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 21,
                OnAdvance = () =>
                {
                    UnlockTeleport(13);
                    ListenTeleport(19774, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(21, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 65,
                OnAdvance = () =>
                {
                    ListenTeleport(19775, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(65, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 2,
                OnAdvance = () =>
                {
                    if (Game.Empty) UnlockTeleport(14);
                    ListenTeleport(87832, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(2, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 34,
                OnAdvance = () =>
                {
                    UnlockTeleport(14);
                    ListenTeleport(94672, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(34, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 17,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_jail_level01, () =>
                    {
                        SetActorOperable(Game.GetWorld(WorldSno.trdun_jail_level01), ActorSno._a1dun_leor_jail_door_a, false);
                    });
                    ListenConversation(103388, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(17, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 19,
                OnAdvance = () =>
                {
                    var prisoners = new ConcurrentDictionary<uint, byte>();
                    ListenInteract(ActorSno._ghost_jail_prisoner, 6, new Advance(),
                        world: WorldSno.trdun_jail_level01, targetIds: prisoners);
                    Game.AddOnLoadWorldAction(WorldSno.trdun_jail_level01, () =>
                    {
                        var world = Game.GetWorld(WorldSno.trdun_jail_level01);
                        SetActorOperable(world, ActorSno._a1dun_leor_jail_door_a, true);
                        if (Game.CurrentQuest == 72801 && Game.CurrentStep == 17)
                        {
                            script = new SpawnSouls(prisoners);
                            script.Execute(world);
                            Game.QuestManager.AutoSetQuestMarker();
                        }
                    });
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(19, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 36,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_jail_level01, () =>
                    {
                        Game.GetWorld(WorldSno.trdun_jail_level01).SpawnMonster(ActorSno._gravedigger_warden, new Vector3D { X = 360.236f, Y = 840.47f, Z = 0.1f });
                    });
                    ListenKill(ActorSno._gravedigger_warden, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(36, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 7,
                OnAdvance = () =>
                {
                    if (Game.Empty) UnlockTeleport(15);
                    Game.AddOnLoadWorldAction(WorldSno.trdun_jail_level01, () =>
                    {
                        Open(Game.GetWorld(WorldSno.trdun_jail_level01), ActorSno._a1dun_leor_jail_door_a_exit);
                    });
                    ListenTeleport(90881, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(7, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 41,
                OnAdvance = () =>
                {
                    Game.AddOnLoadWorldAction(WorldSno.trdun_butcherslair_02, () =>
                    {
                        var world = Game.GetWorld(WorldSno.trdun_butcherslair_02);
                        SetActorOperable(world, ActorSno._a1dun_leor_gate_a, false);
                        if (world.GetActorBySNO(ActorSno._butcher) == null)
                            world.SpawnMonster(ActorSno._butcher, new Vector3D { X = 93.022f, Y = 89.86f, Z = 0.1f });

                    });
                    UnlockTeleport(15);
                    ListenKill(ActorSno._butcher, 1, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(41, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 39,
                OnAdvance = () =>
                {
                    Game.CurrentEncounter.Activated = false;
                    Game.AddOnLoadWorldAction(WorldSno.trdun_butcherslair_02, () =>
                    {
                        SetActorOperable(Game.GetWorld(WorldSno.trdun_butcherslair_02), ActorSno._a1dun_leor_gate_a, true);
                    });
                    ListenTeleport(148551, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(39, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 11,
                OnAdvance = () =>
                {
                    ListenKill(ActorSno._triunevessel_event31, 6, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(11, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 13,
                OnAdvance = () =>
                {
                    ListenProximity(ActorSno._stranger_ritual, new LaunchConversation(120220));
                    ListenConversation(120220, new Advance());
                }
            });

            Game.QuestManager.Quests[72801].Steps.Add(13, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
            #region Return to New Tristram
            Game.QuestManager.Quests.Add(136656, new Quest { RewardXp = 0, RewardGold = 0, Completed = false, Saveable = true, NextQuest = -1});

            Game.QuestManager.Quests[136656].Steps.Add(-1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 1,
                OnAdvance = () =>
                {
                }
            });

            Game.QuestManager.Quests[136656].Steps.Add(1, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 8,
                OnAdvance = () =>
                {

                    ListenProximity(ActorSno._tyrael, new LaunchConversation(72897));
                    ListenConversation(72897, new Advance());
                }
            });

            Game.QuestManager.Quests[136656].Steps.Add(8, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = 4,
                OnAdvance = () =>
                {

                    ListenConversation(177564, new ChangeAct(100));
                }
            });

            Game.QuestManager.Quests[136656].Steps.Add(4, new QuestStep
            {
                Completed = false,
                Saveable = true,
                NextStep = -1,
                OnAdvance = () =>
                {
                }
            });
            #endregion
        }

        private static readonly Vector3D SpiderQueenArenaSpot = new(149.439f, 121.452f, 13.794f);

        private void PrepareSpiderChamber()
        {
            if (Game.CurrentQuest != 72546 || Game.CurrentStep is not (31 or 19)) return;
            var world = Game.GetWorld(WorldSno.a1dun_spidercave_02);
            SetActorOperable(world, ActorSno._a2dun_spider_venom_pool, false);
            SetActorOperable(world, ActorSno._a2dun_spider_queen_web_door, false);
        }

        private void WakeSpiderQueen()
        {
            if (Game.CurrentQuest != 72546 || Game.CurrentStep != 19) return;
            var world = Game.GetWorld(WorldSno.a1dun_spidercave_02);
            SetActorOperable(world, ActorSno._a2dun_spider_venom_pool, false);
            SetActorOperable(world, ActorSno._a2dun_spider_queen_web_door, false);
            var queens = world.GetActorsBySNO(ActorSno._spiderqueen)
                .OfType<ActorSystem.Monster>().Where(m => !m.Dead).ToList();
            if (queens.Count == 0)
            {
                world.SpawnMonster(ActorSno._spiderqueen, SpiderQueenArenaSpot);
                return;
            }
            var queen = queens[0];
            foreach (var extra in queens.Skip(1)) extra.Destroy();
            queen.Position = SpiderQueenArenaSpot;
            queen.BasePoint = SpiderQueenArenaSpot;
            queen.Hidden = false;
            queen.SetScriptVisibility(true);
            queen.Brain?.Activate();
            if (queen.AnimationSet != null)
            {
                var spawnAnim = new[] { AnimationSetKeys.Spawn, AnimationSetKeys.Spawn2 }
                    .FirstOrDefault(k => queen.AnimationSet.TagMapAnimDefault.ContainsKey(k));
                if (spawnAnim != null)
                    queen.PlayAnimation(5, (AnimationSno)queen.AnimationSet.TagMapAnimDefault[spawnAnim], 1f, 150);
            }
        }

        public static bool Break(MapSystem.World world, ActorSno sno)
		{
			var actor = world.GetActorBySNO(sno);
			(actor as DesctructibleLootContainer).Die();
			return true;
		}
	}
}
