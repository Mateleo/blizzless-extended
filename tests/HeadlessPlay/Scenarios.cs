using System.Reflection;
using System.Runtime.CompilerServices;
using bgs.protocol.matchmaking.v1;
using D3.OnlineService;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.ChannelSystem;
using DiIiS_NA.LoginServer.GamesSystem;

namespace HeadlessPlay;

public static class Scenarios
{
    public delegate bool Scenario(Options o);

    public static readonly Dictionary<string, Scenario> All = new()
    {
        ["smoke"] = Smoke,
        ["escorts"] = EscortChecks.Run,
        ["companions"] = CompanionMotionChecks.Run,
        ["escortcatchup"] = EscortCatchUpChecks.Run,
        ["innleah"] = MovementScenarioChecks.InnLeah,
        ["escortwinding"] = MovementScenarioChecks.EscortWinding,
        ["wallchase"] = MovementScenarioChecks.WallChase,
        ["canyonleap"] = CliffLeapChecks.Canyon,
        ["iceleap"] = CliffLeapChecks.IceCaves,
        ["adria"] = EscortChecks.Adria,
        ["escortstory"] = EscortStoryChecks.Run,
        ["act1mechanics"] = ActOneMechanicsChecks.Run,
        ["oldmillscoundrel"] = OldMillScoundrelChecks.Run,
        ["monsterfreeze"] = MonsterFreezeChecks.Run,
        ["monsterreach"] = MonsterReachChecks.Run,
        ["monstermath"] = MonsterMathChecks.Run,
        ["drownedtempleambush"] = DrownedTempleAmbushChecks.Run,
        ["actchange"] = EscortStoryChecks.ActChange,
        ["detectors"] = PlaythroughWatchChecks.Run,
        ["waypoints"] = Waypoints,
        ["party"] = Party,
        ["pauseclock"] = PauseClockChecks.Run,
        ["rejoin"] = Rejoin,
        ["herotwice"] = HeroJoinsTwiceChecks.Run,
        ["stalledreader"] = StalledReaderChecks.Run,
        ["logout"] = Logout,
        ["joinpause"] = JoinEndsPauseChecks.Run,
        ["combat"] = Combat,
        ["probe"] = Probe,
        ["assets"] = DataDump.Run,
        ["sidedungeons"] = SideDungeonChecks.Run,
        ["gardens"] = GardensOfHopeChecks.Run,
        ["full"] = Full,
        ["reveal"] = Reveal,
        ["revealstress"] = RevealStress,
        ["movestress"] = MoveStressChecks.Run,
        ["questresume"] = QuestResume,
        ["questopenings"] = QuestOpenings,
        ["questdialogue"] = HiddenMarkerChecks.Dialogue,
        ["campaignreset"] = CampaignResetChecks.Run,
        ["lastmode"] = LastPlayedModeChecks.Run,
        ["hardcore"] = HardcoreChecks.Run,
        ["lostjoin"] = LostJoinChecks.Run,
        ["act1"] = ActOne.Run,
        ["act1cain"] = ActOneCainParty.Run,
        ["act1handoff"] = ActOneCainParty.Handoff,
        ["act1conv"] = ActOneConversationChecks.Run,
        ["speakers"] = SpeakerResolutionChecks.Run,
        ["gestures"] = GestureChecks.Run,
        ["healers"] = HealerChecks.Run,
        ["barkoverlap"] = BarkOverlapChecks.Run,
        ["barklength"] = BarkLengthChecks.Run,
        ["jointemplar"] = ActOneKing.JoinTemplarScenario,
        ["templarritual"] = TemplarRitualChecks.Run,
        ["oldruins"] = ActOneRuins.Run,
        ["rumford"] = ActOneRuins.RumfordInTown,
        ["wortham"] = ActOneWortham.Run,
        ["angel"] = ActOneAngel.Run,
        ["strangerritual"] = StrangerRitualChecks.Run,
        ["butcher"] = ButcherChecks.Run,
        ["spiderqueen"] = ActOneCoven.SpiderQueenScenario,
        ["triggeredcallouts"] = TriggeredCalloutChecks.Run,
        ["ambientdeaths"] = AmbientDeathChecks.Run,
        ["traps"] = TrapChecks.Run,
        ["banter"] = BanterChecks.Run,
        ["followerlines"] = FollowerLineChecks.Run,
        ["townlists"] = TownListChecks.Run,
        ["heardtopics"] = HeardTopicChecks.Run,
        ["tyraeltopics"] = TownListChecks.Tyrael,
        ["walkpull"] = VortexWalkChecks.Run,
        ["login"] = Login.Run,
        ["dbwrites"] = DbWriteChecks.OffTheGameThread,
        ["dbcut"] = DbWriteChecks.CutConnections,
        ["dbrejoin"] = DbWriteChecks.LeaveAndRejoin,
        ["depot"] = DepotChecks.Run,
        ["archiveindex"] = ArchiveIndexChecks.Run,
        ["presence"] = PresenceChecks.Run,
        ["inventory"] = InventoryTravel.Run,
        ["affixes"] = AffixChecks.Run,
        ["eliteaffixes"] = EliteAffixChecks.Run,
        ["storyuniqueaffixes"] = StoryUniqueAffixChecks.Run,
        ["affixload"] = AffixLoadChecks.Run,
        ["minimap"] = MinimapChecks.Run,
        ["scenelight"] = SceneLightChecks.Run,
        ["itemcmd"] = ItemCommandChecks.Run,
        ["monsterz"] = MonsterHeightChecks.Run,
        ["follower"] = FollowerChecks.Run,
        ["followersheet"] = FollowerChecks.Sheet,
        ["followerreturn"] = FollowerChecks.Return,
        ["questrewards"] = QuestRewardChecks.Run,
        ["eventrewards"] = QuestRewardChecks.Events,
        ["gateguards"] = GateGuardChecks.Run,
        ["density"] = DensityChecks.Run,
        ["northgate"] = NorthGateChecks.Run,
        ["killscope"] = KillScopeChecks.Run,
        ["act3mechanics"] = ActThreeMechanicsChecks.Run,
        ["act3story"] = ActThreeStoryChecks.Run,
        ["retailcallouts"] = StoryLineChecks.Callouts,
        ["act1lines"] = StoryLineChecks.ActOne,
        ["act2lines"] = StoryLineChecks.ActTwo,
        ["act3lines"] = StoryLineChecks.ActThree,
        ["sideevents"] = SideEventChecks.ActsOneAndTwo,
        ["sideevents3"] = SideEventChecks.ActThree,
        ["strangerinneed"] = StrangerInNeedChecks.Run,
        ["rifts"] = RiftChecks.Run,
        ["riftparty"] = RiftPartyChecks.Run,
        ["challengerift"] = ChallengeRiftChecks.Run,
        ["riftfloors"] = RiftFloorChecks.Run,
        ["westmgate"] = WestmarchGateChecks.Run,
        ["scriptdoors"] = ScriptDoorChecks.Run,
        ["opendoors"] = OpenDoorChecks.Run,
        ["genstall"] = GenerationStallChecks.Run,
        ["pilotreach"] = PilotReachChecks.Run,
        ["afk"] = AfkChecks.Run,
        ["longpause"] = LongPauseChecks.Run,
        ["crafting"] = CraftingChecks.Run,
        ["kadala70"] = EndgameChecks.Kadala70,
        ["urshi"] = UrshiChecks.Run,
        ["greaterrift"] = GreaterRiftChecks.Run,
        ["difficulties"] = DifficultyChecks.Run,
        ["paragon"] = EndgameChecks.Paragon,
        ["autoplay"] = Autopilot.Run,
        ["barbarian"] = BarbarianChecks.Run,
        ["necro"] = NecromancerChecks.Run,
        ["questmarkers"] = QuestMarkerChecks.Run,
        ["questdots"] = QuestMarkerChecks.Dots,
        ["tornzombie"] = TornZombieChecks.Run,
        ["channelteleport"] = ChannelTeleportChecks.Run,
        ["itherael"] = QuestScriptSpawnChecks.Itherael,
        ["diablophases"] = DiabloPhaseChecks.Run,
        ["act4rifts"] = ActFourRiftChecks.Run,
        ["diablomechanics"] = DiabloMechanicsChecks.Run,
        ["hiddenmarkers"] = HiddenMarkerChecks.Run,
        ["act2mechanics"] = Act2MechanicsChecks.Run,
        ["act5mechanics"] = Act5MechanicsChecks.Run,
        ["act2story"] = Act2StoryChecks.Run,
        ["act5story"] = Act5StoryChecks.Run,
        ["act5events"] = Act5EventChecks.Run,
        ["legacyofcain"] = LegacyOfCainChecks.Run,
        ["cainshouse"] = CainsHouseRitualChecks.Run,
        ["waypointunlocks"] = WaypointUnlockChecks.Run,
        ["portaldest"] = PortalDestinationChecks.Run,
        ["townportal"] = TownPortalChecks.Run,
        ["townportallock"] = TownPortalChecks.LockedUntilTheCrown,
        ["advwaypoints"] = AdventureWaypointChecks.Run,
        ["bountyach"] = BountyAchievementChecks.Run,
        ["achievementcmd"] = AchievementCommandChecks.Run,
        ["commandlist"] = CommandListChecks.Run,
        ["animations"] = AnimationChecks.Run,
        ["skeletonking"] = SkeletonKingChecks.Run,
        ["bosspowers"] = BossPowerChecks.Run,
        ["belialportal"] = BossPortalChecks.Belial,
        ["bossdoorparty"] = BossPortalChecks.Party,
        ["belialsoul"] = BossPortalChecks.BelialSoul,
        ["vendor"] = VendorChecks.Run,
        ["partyvotes"] = PartyVoteChecks.Run,
        ["endgameactors"] = EndgameActorChecks.Run,
        ["eventmarkers"] = EventMarkerChecks.Run,
        ["setdungeonmaps"] = SetDungeonChecks.Maps,
        ["setdungeon"] = SetDungeonChecks.Solo,
        ["setdungeonparty"] = SetDungeonChecks.Party,
        ["setdungeongoals"] = SetDungeonChecks.Goals,
        ["bossvote"] = VendorChecks.BossVote,
        ["uiactions"] = UiActionChecks.Run,
        ["npcsolo"] = NpcSoloChecks.Run,
        ["armory"] = UiActionChecks.Armory,
        ["altar"] = AltarChecks.Run,
        ["resistances"] = ResistanceChecks.Run,
        ["liferegen"] = LifeRegenChecks.Run,
        ["openworld"] = OpenWorldModeChecks.Run,
        ["bgsheroes"] = BgsChecks.Heroes,
        ["bgssocial"] = BgsChecks.Social,
        ["bgsparty"] = BgsChecks.Party,
        ["adventureoff"] = BgsChecks.AdventureOff,
        ["bgsguilds"] = BgsChecks.Guilds,
        ["monsterdamage"] = MonsterDamageChecks.Run,
        ["fixedlayouts"] = FixedLayoutChecks.Run,
        ["massacres"] = VideoRecheckChecks.Massacres,
        ["haedrigleads"] = VideoRecheckChecks.HaedrigLeads,
        ["necromancerskills"] = NecromancerSkillChecks.Run,
    };
    public static IEnumerable<string> Names => All.Keys;
    static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(90);
    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur, HpMax = GameAttributes.Hitpoints_Max_Total;

    static bool QuestOpenings(Options o)
    {
        var ok = true;
        foreach (var (act, quest, conversation) in new[]
        {
            (0, 72546, 138268), (0, 72801, 141902), (0, 136656, 120253),
            (100, 57331, 213860), (100, 78266, 123146), (100, 57335, 145891), (100, 121792, 59896),
            (200, 93697, 134311), (200, 101756, 134423), (200, 101750, 203711),
            (400, 284683, 284649), (400, 285098, 285100), (400, 257120, 346431)
        })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"opening{Guid.NewGuid():N}"),
                act: act, quest: quest, step: -1, level: 60);
            s.JoinAll(JoinTimeout);
            ok &= Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(conversation), TimeSpan.FromSeconds(5)) &&
                s.Game.CurrentQuest == quest && s.Game.CurrentStep == -1 && s.Game.QuestProgress.QuestTriggers.ContainsKey(conversation),
                $"{quest}/-1 waits for {conversation} on resume (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            if (quest == 285098)
            {
                lock (s.Game.UpdateLock)
                {
                    var talks = s.Bot0.Player.Conversations;
                    talks.Stop(285100);
                    ok &= Expect(s.Game.CurrentStep == -1 && talks.IsOpen(344228), "Urzael is named before the objective changes");
                    talks.Stop(344228);
                    ok &= Expect(s.Game.CurrentStep == 1 && talks.Plays(285106) == 1, "Myriam offers enchanting once");
                }
            }
        }
        return ok;
    }

    static bool QuestResume(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: 87700, step: 26, level: 1);
        s.JoinAll(JoinTimeout);
        var game = s.Game;
        var resumed = Expect(game.CurrentQuest == 72095 && game.CurrentStep == -1 && game.QuestProgress.QuestTriggers.ContainsKey(198541) &&
                game.QuestManager.Quests[87700].Completed && !game.QuestManager.Quests[72095].Completed,
            $"completed Fallen Star resumes where Leah assigns Rescue Cain, 72095/-1 (actual {game.CurrentQuest}/{game.CurrentStep})");
        return resumed && Expect(s.WaitUntil(() => s.Bot0.Client.Inbox.OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == 72095 && m.StepID == -1), TimeSpan.FromSeconds(5)),
            "the resumed bot receives the Rescue Cain checkpoint") && ResumeActV(o) && ResumeHighlands(o);
    }

    static bool ResumeHighlands(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: 72546, step: 26, level: 1);
        s.JoinAll(JoinTimeout);
        var ok = Expect(s.Game.OpenedWaypoints.Contains(11),
            $"72546/26 resumes with the Southern Highlands waypoint open ({string.Join(",", s.Game.OpenedWaypoints)})");
        var id = s.Bot0.Player.Toon.PersistentID;
        s.Bot0.Client.Send(new DWordDataMessage { Id = (int)Opcodes.TeleportToWaypoint, Field0 = 11 });
        ok = ok & Expect(s.WaitUntil(() => DBSessions.SessionGet<DBToon>(id)?.CurrentQuestStepId == 47 &&
                    DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == id && h.QuestId == 72546).Any(h => h.QuestStep == 47),
                TimeSpan.FromSeconds(10)),
            $"the Highlands waypoint advances 72546 to step 47 and saves it (game {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        var karyna = s.Bot0.Player.World.GetActorsBySNO(ActorSno._mystic_b).OfType<InteractiveNPC>()
            .FirstOrDefault(n => n.Visible && !n.Hidden && n.Conversations.Any(c => c.ConversationSNO == 191511));
        if (!Expect(karyna != null && !s.Game.QuestProgress.QuestTriggers.ContainsKey((int)ActorSno._mystic_b),
            "Karyna offers 191511 without an approach trigger")) return false;
        lock (s.Game.UpdateLock) s.Bot0.Player.Teleport(karyna.Position);
        ok &= Expect(s.WaitUntil(() => karyna.IsRevealedToPlayer(s.Bot0.Player) && QuestMarkerChecks.Marked(s.Bot0, karyna),
            TimeSpan.FromSeconds(5)) && karyna.Attributes[GameAttributes.Conversation_Icon, 0] == 2 &&
            !s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(191511) != 0, TimeSpan.FromSeconds(1)),
            "Karyna has a quest icon and map marker and stays silent beside the hero");
        s.Bot0.Use(-1, karyna);
        return ok & Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(191511) == 1, TimeSpan.FromSeconds(5)),
            "clicking Karyna starts the quest talk");
    }

    static bool ResumeActV(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 400, quest: 251355, step: 7, level: 1);
        s.JoinAll(JoinTimeout);
        var p = s.Bot0.Player;
        return Expect(p.World.SNO == WorldSno.x1_westm_intro && Session.LevelAreasAt(p.World, p.Position).Contains(270011),
                $"Act V 251355/7 resumes in the Survivors' Enclave (actual {p.World.SNO} at {Fmt(p.Position)})") &
            Expect(!s.Bot0.Client.Received.ContainsKey("PlayCutsceneMessage"), "no intro cinematic on resume");
    }

    static bool Smoke(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Expect(s.WaitUntil(() => bot.Client.Received.ContainsKey("GameTickMessage"), TimeSpan.FromSeconds(10)), "server ticks reach the bot");
        ok &= Expect(s.WaitUntil(() => bot.Client.Received.ContainsKey("EnterWorldMessage"), TimeSpan.FromSeconds(10)), "the bot decodes its world entry message");
        ok &= Expect(s.WaitUntil(() => bot.Client.Received.ContainsKey("ACDEnterKnownMessage"), TimeSpan.FromSeconds(10)), "actors are revealed to the bot");
        ok &= Expect(player.Attributes[HpCur] > 1f, $"hero has hit points ({player.Attributes[HpCur]:0.#})");
        var mark = bot.Client.MarkInbox();
        Thread.Sleep(2000);
        var charges = bot.Client.MessagesAfter(mark).Sum(m => m switch
        {
            DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute.AttributesSetValuesMessage many =>
                many.atKeyVals.Count(v => v.Attribute?.Id == GameAttributes.Skill_Charges.Id),
            DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute.AttributeSetValueMessage one =>
                one.Attribute?.Attribute?.Id == GameAttributes.Skill_Charges.Id ? 1 : 0,
            _ => 0
        });
        ok &= Expect(charges == 0, $"a hero standing still is sent no skill charges it doesn't use ({charges} in 2 s)");
        Log.Info($"{bot.Name} lvl {bot.Toon.Level} in {player.World.SNO} at {Fmt(player.Position)}, level areas [{string.Join(",", Session.LevelAreasAt(player.World, player.Position))}]");
        Log.Info($"bot received {bot.Client.Packets} packets, {bot.Client.BytesIn} bytes, {bot.Client.UndecodedPackets} not fully decoded; top: " +
                 string.Join(", ", bot.Client.Received.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key}={kv.Value}")));
        return ok;
    }

    static bool Probe(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        var before = BotLogTarget.ErrorCount;
        for (var i = 0; i < 3; i++)
        {
            using var probe = new System.Net.Sockets.TcpClient();
            probe.Connect(System.Net.IPAddress.Loopback, o.Port);
            Thread.Sleep(200);
        }
        s.WaitUntil(() => BotLogTarget.ErrorCount > before, TimeSpan.FromSeconds(3));
        var errors = BotLogTarget.ErrorsSince(before);
        foreach (var error in errors) Log.Info($"   server error: {error}");
        var ok = Expect(errors.Length == 0, $"connections that never joined log no error ({errors.Length} error(s))");
        ok &= Expect(s.Game.Players.IsEmpty, $"a connection that never joined does not become a player ({s.Game.Players.Count} in the game)");
        return ok;
    }

    static bool Waypoints(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var act = (Act)MPQStorage.Data.Assets[SNOGroup.Act][s.Game.CurrentActSnoId].Data;
        var infos = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1).ToList();
        var used = infos.Count(w => w.SNOWorld != -1);
        Log.Info($"act {s.Game.CurrentAct} (SNO {s.Game.CurrentActSnoId}) has {used} waypoints");
        var failures = 0;
        var mismatched = bot.Player.World.GetAllWaypoints().Where(w => w.SNOLevelArea == -1 && w.WaypointId >= 0).ToArray();
        var idsOk = Expect(mismatched.Length == 0, $"unmapped waypoint actors do not claim valid IDs ({mismatched.Length} false matches)");
        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            if (info.SNOWorld == -1) continue;
            var expectWorld = (WorldSno)info.SNOWorld;
            var before = bot.Client.MarkInbox();
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = i });
            var arrived = s.WaitUntil(() =>
                    bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>().Any() &&
                    bot.Player.World?.SNO == expectWorld && !bot.Player.BetweenWorlds,
                TimeSpan.FromSeconds(60));
            var player = bot.Player;
            var areas = player.World == null ? Array.Empty<int>() : Session.LevelAreasAt(player.World, player.Position);
            var detail = $"waypoint #{i,-2} expect {expectWorld}/LA {info.SNOLevelArea} -> {(arrived ? "" : "NO ARRIVAL, ")}" +
                         $"{player.World?.SNO}/LA [{string.Join(",", areas)}] at {Fmt(player.Position)}";
            if (arrived && areas.Contains(info.SNOLevelArea)) { Log.Pass(detail); continue; }
            failures++;
            Log.Fail(detail);
            var target = s.Game.GetWorld(expectWorld);
            foreach (var wp in target?.GetAllWaypointsInWorld(target) ?? Array.Empty<Waypoint>())
                Log.Info($"      {expectWorld} waypoint actor id {wp.WaypointId} LA {wp.SNOLevelArea} at {Fmt(wp.Position)}");
        }
        Log.Info($"waypoints: {used - failures}/{used} landed where the act data says");
        var first = infos.FirstOrDefault();
        if (first != null && first.SNOWorld != -1)
        {
            var before = bot.Client.MarkInbox();
            bot.Client.Send(new DWordDataMessage((int)Opcodes.TeleportToWaypoint) { Field0 = 0 });
            idsOk &= Expect(s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>()
                        .Any(m => m.LevelAreaSNO == first.SNOLevelArea) &&
                        bot.Player.World?.SNO == (WorldSno)first.SNOWorld &&
                        Session.LevelAreasAt(bot.Player.World, bot.Player.Position).Contains(first.SNOLevelArea), TimeSpan.FromSeconds(10)),
                    $"map waypoint #0 lands in its level area ({first.SNOLevelArea})");
        }
        return idsOk && failures == 0;
    }

    static bool Party(Options o)
    {
        var n = Math.Max(2, o.Bots);
        var toons = HostSetup.EnsureToons(o, n);
        var gameLevel = Math.Min(60, (int)toons.Max(t => t.Level) + 5);
        using var s = new Session(o, toons, level: gameLevel);
        s.Join(s.Bot0, JoinTimeout);
        var ok = true;
        var monster = NearestMonster(s.Bot0.Player, 400f);
        float soloMax = monster?.Attributes[HpMax] ?? 0, soloBase = monster?.Attributes[GameAttributes.Hitpoints_Max] ?? 0, roll = 0;
        if (monster != null)
        {
            roll = HealthRoll(monster, s.Game.InitialMonsterLevel, 1);
            ok &= Expect(roll is >= -0.001f and <= 1.001f,
                $"solo, the health row is the game's starting level {s.Game.InitialMonsterLevel} (roll {roll:0.###} in that row; heroes are level {toons.Max(t => t.Level)})");
            monster.Attributes[HpCur] = soloMax / 2f;
            monster.Attributes.BroadcastChangedIfRevealed();
            Log.Info($"tracking {monster.SNO} at {Fmt(monster.Position)}: {soloMax:0.#} max HP with 1 player, injured to 50%");
        }
        else Log.Info("no monster near the start point; skipping the HP scaling checks");

        if (monster != null) Log.Info($"before the others join: {monster.Attributes[HpCur]:0.#}/{monster.Attributes[HpMax]:0.#}");
        foreach (var bot in s.Bots.Skip(1)) s.Join(bot, JoinTimeout);
        ok &= Expect(s.Game.Players.Count == n, $"{n} players are in the game ({s.Game.Players.Count})");
        foreach (var bot in s.Bots)
        {
            var others = s.Bots.Where(b => b != bot).Select(b => b.Player.PlayerIndex).ToHashSet();
            var seen = s.WaitUntil(() => others.All(idx => bot.Client.Inbox.Any(m =>
                m.GetType().Name == "NewPlayerMessage" && (int)m.GetType().GetField("PlayerIndex").GetValue(m) == idx)), TimeSpan.FromSeconds(10));
            ok &= Expect(seen, $"{bot.Name} was told about the other {n - 1} player(s)");
        }

        if (monster != null)
        {
            var partyLevel = s.Game.ConnectedPlayers[0].Level;
            var want = SoloHitpoints(monster, partyLevel, roll) * PartyHealth(s.Game, n);
            var scaled = s.WaitUntil(() => Math.Abs(monster.Attributes[GameAttributes.Hitpoints_Max] - want) < want * 0.01f, TimeSpan.FromSeconds(10));
            var max = monster.Attributes[HpMax]; var cur = monster.Attributes[HpCur];
            ok &= Expect(scaled, $"monster max HP is row {partyLevel} at the same roll x {n} players ({want:0.#}; solo {soloBase:0.#} -> {monster.Attributes[GameAttributes.Hitpoints_Max]:0.#})");
            ok &= Expect(Math.Abs(cur / max - 0.5f) < 0.02f, $"monster keeps its 50% injury when players join ({cur:0.#}/{max:0.#})");
        }

        var leaver = s.Bots[^1];
        leaver.Leave();
        ok &= Expect(s.WaitUntil(() => s.Game.Players.Count == n - 1, TimeSpan.FromSeconds(10)), $"{leaver.Name} leaves cleanly");
        ok &= Expect(s.Bots.Take(n - 1).All(b => b.Client.Connected && b.InWorld), "the remaining players stay in the game");
        var leaveIdx = s.Bots.Take(n - 1).All(b => s.WaitUntil(() => b.Client.Inbox.Any(m => m.Id == (int)Opcodes.PlayerLeaveGameMessage), TimeSpan.FromSeconds(5)));
        ok &= Expect(leaveIdx, "the remaining players are told someone left");
        if (monster != null && n == 2)
        {
            var back = s.WaitUntil(() => Math.Abs(monster.Attributes[GameAttributes.Hitpoints_Max] - soloBase) < soloBase * 0.001f, TimeSpan.FromSeconds(10));
            var max = monster.Attributes[HpMax]; var cur = monster.Attributes[HpCur];
            ok &= Expect(back, $"monster max HP returns to the same solo roll after the party shrinks ({monster.Attributes[GameAttributes.Hitpoints_Max]:0.#}, solo {soloBase:0.#})");
            ok &= Expect(Math.Abs(cur / max - 0.5f) < 0.02f, $"monster keeps its injury when a player leaves ({cur:0.#}/{max:0.#})");
        }
        return ok;
    }

    static DiIiS_NA.Core.MPQ.FileFormats.GameBalance MonsterLevels =>
        (DiIiS_NA.Core.MPQ.FileFormats.GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;

    static float PartyHealth(Game g, int players) => 1f + (0.75f + 0.1f * g.Difficulty) * (players - 1);

    static float SoloHitpoints(Monster m, int level, float roll)
    {
        var row = MonsterLevels.MonsterLevel[level];
        return (row.HPMin + roll * row.HPDelta) * m.HpMultiplier * m.World.Game.HpModifier;
    }

    static float HealthRoll(Monster m, int level, int players)
    {
        var row = MonsterLevels.MonsterLevel[level];
        var solo = m.Attributes[GameAttributes.Hitpoints_Max] / PartyHealth(m.World.Game, players) / (m.HpMultiplier * m.World.Game.HpModifier);
        return row.HPDelta > 0f ? (solo - row.HPMin) / row.HPDelta : solo == row.HPMin ? 0f : float.NaN;
    }

    static bool Rejoin(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2));
        s.JoinAll(JoinTimeout);
        var ok = true;
        var b = s.Bots[1];
        for (var round = 1; round <= 8; round++)
        {
            b.Leave();
            ok &= Expect(s.WaitUntil(() => s.Game.Players.Count == 1, TimeSpan.FromSeconds(10)), $"round {round}: {b.Name} left");
            var mark = s.Bot0.Client.MarkInbox();
            try { s.Join(b, JoinTimeout); ok &= Expect(true, $"round {round}: {b.Name} rejoined and entered the world"); }
            catch (Exception ex) { ok &= Expect(false, $"round {round}: rejoin failed: {ex.Message}"); break; }
            ok &= Expect(s.Game.Players.Count == 2, $"round {round}: both players in the game ({s.Game.Players.Count})");
            var host = s.Bot0;
            var idx = b.Player.PlayerIndex;
            ok &= Expect(idx is >= 0 and < Game.PlayerSlots, $"round {round}: the returning player's index {idx} is a client slot (0-{Game.PlayerSlots - 1})");
            ok &= Expect(s.Game.Players.Values.Select(p => p.PlayerIndex).OrderBy(i => i).SequenceEqual(new[] { 0, 1 }),
                $"round {round}: the two players hold slots 0-1 ([{string.Join(",", s.Game.Players.Values.Select(p => p.PlayerIndex).OrderBy(i => i))}])");
            ok &= Expect(s.WaitUntil(() => host.Client.MessagesAfter(mark).OfType<NewPlayerMessage>()
                .Any(m => m.PlayerIndex == idx && m.ToonName == b.Name), TimeSpan.FromSeconds(10)),
                $"round {round}: the host sees the returning player (index {idx})");
        }
        return ok;
    }

    // The 2.8 client's own Leave Game flow, twice on the same connection: LogoutContextMessage starts
    // the countdown and LogoutComplete finishes it and must be answered with QuitGameMessage every
    // time. The retry arrives after the player and the whole game session are gone, and used to be
    // dropped, leaving the client to wait for its own Timeout_LeaveGame (#115).
    static bool Logout(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var ok = true;
        for (var round = 1; round <= 2; round++)
        {
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new LogoutContextMessage { Id = (int)Opcodes.LogoutContextMessage });
            ok &= Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m is LogoutTickTimeMessage), TimeSpan.FromSeconds(5)),
                $"round {round}: the leave countdown request is answered");

            mark = bot.Client.MarkInbox();
            bot.Client.Send(new LogoutComplete { Id = (int)Opcodes.LogoutComplete });
            ok &= Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m is QuitGameMessage), TimeSpan.FromSeconds(5)),
                $"round {round}: the finished leave is answered with QuitGameMessage");
            ok &= Expect(s.WaitUntil(() => s.Game.Players.IsEmpty, TimeSpan.FromSeconds(5)),
                $"round {round}: the player is out of the game");
        }
        ok &= Expect(bot.Client.Connected, "the client is still on its game socket, so a retry can be answered");
        return ok;
    }

    static bool Full(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, Game.PlayerSlots + 1));
        foreach (var bot in s.Bots.Take(Game.PlayerSlots)) s.Join(bot, JoinTimeout);
        var ok = Expect(s.Game.Players.Count == Game.PlayerSlots, $"{Game.PlayerSlots} players are in the game ({s.Game.Players.Count})");
        var slots = s.Game.Players.Values.Select(p => p.PlayerIndex).OrderBy(i => i).ToArray();
        ok &= Expect(slots.SequenceEqual(Enumerable.Range(0, Game.PlayerSlots)), $"the players take slots 0-{Game.PlayerSlots - 1} ([{string.Join(",", slots)}])");
        var extra = s.Bots[Game.PlayerSlots];
        extra.Join(o.Port);
        bool told = false, openWhenTold = false;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            var connected = extra.Client.Connected;
            if (extra.Bnet.MatchmakingResults.Contains(GameFactoryManager.ErrorGameFull)) { told = true; openWhenTold = connected; break; }
            if (!connected) break;
            Thread.Sleep(1);
        }
        ok &= Expect(told && openWhenTold, $"the fifth player hears \"game full\" before the game socket closes (told={told}, socket open then={openWhenTold}, after {watch.ElapsedMilliseconds} ms)");
        ok &= Expect(s.WaitUntil(() => !extra.Client.Connected, TimeSpan.FromSeconds(30)),
            $"the fifth player is disconnected ({extra.Client.CloseReason ?? "still connected"})");
        ok &= Expect(extra.Player == null, "the fifth player never becomes a player of the game");
        ok &= Expect(s.Game.Players.Count == Game.PlayerSlots, $"the game keeps its {Game.PlayerSlots} players ({s.Game.Players.Count})");
        ok &= Expect(s.Bots.Take(Game.PlayerSlots).All(b => b.Client.Connected && b.InWorld), "the players who joined stay in the game");
        ok &= Expect(s.WaitUntil(() => extra.Bnet.MatchmakingResults.Contains(GameFactoryManager.ErrorGameFull), TimeSpan.FromSeconds(5)),
            $"the fifth player's battle.net session is told the game is full (matchmaking results [{string.Join(",", extra.Bnet.MatchmakingResults)}], want {GameFactoryManager.ErrorGameFull})");

        const string tag = "headless-full";
        var descriptor = Matchmade(s, s.Bot0.Bnet, tag);
        try
        {
            ok &= Expect(!OfferedGames(s.Game).Contains(descriptor), $"matchmaking does not offer the full game to a public join ({descriptor.PlayersCount} players)");
            ok &= Expect(TagGame(tag) == null, "matchmaking does not send a team tag to the full game");
            var leaver = s.Bots[Game.PlayerSlots - 1];
            leaver.Leave();
            ok &= Expect(s.WaitUntil(() => s.Game.Players.Count == Game.PlayerSlots - 1, TimeSpan.FromSeconds(10)), $"{leaver.Name} leaves");
            descriptor.PlayersCount = s.Game.Players.Count;
            ok &= Expect(OfferedGames(s.Game).Contains(descriptor), $"with a free slot, matchmaking offers the game again ({descriptor.PlayersCount} players)");
            ok &= Expect(TagGame(tag) == descriptor, "with a free slot, the team tag finds the game again");
        }
        finally
        {
            GameFactoryManager.DeleteGame(descriptor.DynamicId);
            s.Bot0.Bnet.GameTeamTag = "";
        }
        return ok;
    }

    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    static GameDescriptor Matchmade(Session s, BattleClient owner, string tag)
    {
        var d = (GameDescriptor)RuntimeHelpers.GetUninitializedObject(typeof(GameDescriptor));
        d.DynamicId = (ulong)s.Game.GameId;
        d.Public = true;
        d.PlayersCount = s.Game.Players.Count;
        typeof(GameDescriptor).GetProperty(nameof(GameDescriptor.GameCreateParams))!.SetValue(d, CreateParams(s.Game));
        typeof(Channel).GetProperty(nameof(Channel.Owner))!.SetValue(d, owner);
        owner.GameTeamTag = tag;
        var creators = (Dictionary<ulong, GameDescriptor>)typeof(GameFactoryManager).GetField("GameCreators", PrivateStatic)!.GetValue(null);
        creators[d.DynamicId] = d;
        return d;
    }

    static GameCreateParams CreateParams(Game g) => GameCreateParams.CreateBuilder()
        .SetCampaignOrAdventureMode(CampaignOrAdventureModeCreateParams.CreateBuilder()
            .SetAct(g.CurrentAct).SetHandicapLevel(g.Difficulty).SetSnoQuest(g.CurrentQuest).SetQuestStepId(g.DestinationEnterQuestStep).BuildPartial())
        .SetGameType(1).SetCreationFlags(256)
        .BuildPartial();

    static List<GameDescriptor> OfferedGames(Game g)
    {
        var parameters = bgs.protocol.v2.Attribute.CreateBuilder().SetName("GameCreateParams")
            .SetValue(bgs.protocol.v2.Variant.CreateBuilder().SetBlobValue(CreateParams(g).ToByteString()).BuildPartial()).BuildPartial();
        var request = QueueMatchmakingRequest.CreateBuilder().SetOptions(GameMatchmakingOptions.CreateBuilder()
            .SetCreationProperties(GameCreationProperties.CreateBuilder().AddAttribute(parameters).BuildPartial())
            .SetMatchmakerFilter(GameMatchmakerFilter.CreateBuilder().BuildPartial())
            .BuildPartial()).BuildPartial();
        return (List<GameDescriptor>)typeof(GameFactoryManager).GetMethod("FindMatchingGames", PrivateStatic)!.Invoke(null, new object[] { request });
    }

    static GameDescriptor TagGame(string tag) =>
        (GameDescriptor)typeof(GameFactoryManager).GetMethod("FindTagGame", PrivateStatic)!.Invoke(null, new object[] { tag });

    static bool Reveal(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var player = s.Bot0.Player;
        Actor actor = null;
        s.WaitUntil(() => (actor = player.World.Actors.Values.OfType<Actor>()
            .FirstOrDefault(a => a != player && player.RevealedObjects.ContainsKey(a.GlobalID))) != null, TimeSpan.FromSeconds(60));
        if (!Expect(actor != null, $"an actor is revealed to the bot ({player.RevealedObjects.Count} objects revealed)")) return false;
        var dynamicId = actor.DynamicID(player);
        var warningsBefore = BotLogTarget.WarningCount;
        uint fallback;
        bool threw;
        lock (player.RevealSync) player.RevealedObjects.TryRemove(actor.GlobalID, out _);
        try { fallback = actor.DynamicID(player); threw = false; }
        catch (Exception ex) { Log.Info($"   {ex.GetType().Name}: {ex.Message}"); fallback = 0; threw = true; }
        var ok = Expect(!threw, $"{actor.GetType().Name} {actor.SNO} without a reveal entry does not throw");
        ok &= Expect(fallback == actor.GlobalID, $"it falls back to the global id ({fallback}, global {actor.GlobalID})");
        var warnings = BotLogTarget.WarningsSince(warningsBefore);
        ok &= Expect(warnings.Any(w => w.Contains(actor.GlobalID.ToString())), $"the server says which actor it was ({string.Join("; ", warnings)})");
        lock (player.RevealSync) player.RevealedObjects[actor.GlobalID] = dynamicId;
        return ok;
    }

    static bool RevealStress(Options o)
    {
        // It sends positions from threads of its own, which nothing in the server does.
        using var unaudited = MovementAudit.Off();
        using var s = new Session(o, HostSetup.EnsureToons(o, Game.PlayerSlots));
        s.JoinAll(JoinTimeout);
        var world = s.Bot0.Player.World;
        var spots = new List<Vector3D>();
        foreach (var a in world.Actors.Values.OfType<Actor>().Where(a => a is not DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player && a.Position != null).OrderBy(a => a.GlobalID))
            if (spots.Count < 6 && spots.All(p => Dist(p, a.Position) > 120f)) spots.Add(new Vector3D(a.Position.X, a.Position.Y, a.Position.Z));
        if (!Expect(spots.Count >= 4, $"{world.SNO} has spots to jump between ({spots.Count})")) return false;
        Log.Info($"{s.Bots.Count} bots jumping between {spots.Count} spots of {world.SNO} for {StressTime.TotalSeconds:0} s");

        var exceptions = new System.Collections.Concurrent.ConcurrentQueue<string>();
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> onException = (_, e) =>
        {
            if (Thread.CurrentThread.Name == "bot-reader") return;
            var st = new System.Diagnostics.StackTrace(1, false).ToString();
            if (st.Contains("Npgsql")) return;
            if (st.Contains("GameServer.GSSystem")) exceptions.Enqueue($"{e.Exception.GetType().Name}: {e.Exception.Message}\n{string.Join("\n", st.Split('\n').Take(6))}");
        };
        var warningsBefore = BotLogTarget.WarningCount;
        var jumps = 0;
        AppDomain.CurrentDomain.FirstChanceException += onException;
        try
        {
            var stop = DateTime.UtcNow + StressTime;
            // Per bot, one thread teleports it (server side, as a waypoint does) and one walks it in client
            // moves, which the server handles on its network threads: two writers on the bot's own map, and
            // the bots share spots, so each one's moves and reveals also touch the others' maps.
            var threads = s.Bots.SelectMany(bot => new[]
            {
                new Thread(() =>
                {
                    var rnd = new Random(bot.Index);
                    while (DateTime.UtcNow < stop && bot.Client.Connected)
                    {
                        var player = bot.Player;
                        if (player?.World == null) { Thread.Sleep(5); continue; }
                        try { player.Teleport(spots[rnd.Next(spots.Count)]); Interlocked.Increment(ref jumps); }
                        catch (Exception ex) { exceptions.Enqueue($"Teleport: {ex}"); }
                        Thread.Sleep(rnd.Next(0, 10));
                    }
                }) { IsBackground = true, Name = $"stress-tp-{bot.Name}" },
                new Thread(() =>
                {
                    var rnd = new Random(100 + bot.Index);
                    while (DateTime.UtcNow < stop && bot.Client.Connected)
                    {
                        var at = bot.Player?.Position;
                        if (at != null) bot.MoveTo(new Vector3D(at.X + rnd.Next(-15, 16), at.Y + rnd.Next(-15, 16), at.Z));
                        Thread.Sleep(rnd.Next(1, 6));
                    }
                }) { IsBackground = true, Name = $"stress-move-{bot.Name}" },
            }).ToList();
            var actors = world.Actors.Values.OfType<Actor>().Where(a => a is not DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player && a.Position != null &&
                spots.Any(p => Dist(p, a.Position) < 100f)).ToArray();
            for (var b = 0; b < 2; b++)
            {
                var seed = b;
                threads.Add(new Thread(() =>
                {
                    var rnd = new Random(200 + seed);
                    while (DateTime.UtcNow < stop)
                    {
                        var actor = actors[rnd.Next(actors.Length)];
                        try
                        {
                            world.BroadcastIfRevealed(plr => new DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD.ACDTranslateSyncMessage
                                { ActorId = actor.DynamicID(plr), Position = actor.Position }, actor);
                            if (rnd.Next(20) == 0) actor.Attributes.BroadcastIfRevealed();
                        }
                        catch (Exception ex) { exceptions.Enqueue($"Broadcast: {ex}"); }
                    }
                }) { IsBackground = true, Name = $"stress-tick-{seed}" });
            }
            Log.Info($"broadcasting {actors.Length} actors near the spots");
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
            Thread.Sleep(500);
        }
        finally { AppDomain.CurrentDomain.FirstChanceException -= onException; }

        var missing = BotLogTarget.WarningsSince(warningsBefore).Where(w => w.Contains("is not revealed to")).ToArray();
        foreach (var w in missing.Take(5)) Log.Info($"   {w}");
        foreach (var e in exceptions.Take(5)) Log.Info($"   {e}");
        var ok = Expect(jumps > 100, $"the bots jumped {jumps} times");
        ok &= Expect(missing.Length == 0, $"no actor is used while missing from a player's revealed objects ({missing.Length} warning(s))");
        ok &= Expect(exceptions.IsEmpty, $"the game logic throws nothing ({exceptions.Count} exception(s))");
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            KeyValuePair<uint, uint>[] revealed;
            lock (player.RevealSync) revealed = player.RevealedObjects.ToArray();
            var shared = revealed.Where(kv => kv.Key != kv.Value).GroupBy(kv => kv.Value).Where(g => g.Count() > 1).ToArray();
            ok &= Expect(shared.Length == 0, $"{bot.Name}: no two of its {revealed.Length} revealed actors share a dynamic id" +
                (shared.Length == 0 ? "" : $" ({string.Join("; ", shared.Take(3).Select(g => $"{g.Key}: {string.Join(",", g.Select(kv => kv.Key))}"))})"));
        }
        ok &= Expect(s.Bots.All(b => b.Client.Connected && b.InWorld), "every bot is still in the game");
        return ok;
    }

    static readonly TimeSpan StressTime = TimeSpan.FromSeconds(20);

    static bool Combat(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var player = bot.Player;
        if (!Expect(!player.Attributes[GameAttributes.Loading] && !player.Attributes[GameAttributes.Disabled],
                "the hero finished loading and can attack and be targeted")) return false;
        var monster = NearestMonster(player, 2000f);
        if (monster == null)
        {
            var all = player.World.Actors.Values.OfType<Monster>().ToList();
            Log.Info($"{player.World.SNO}: {all.Count} Monster actors; by team: " + string.Join(", ", all.GroupBy(m => m.Attributes[GameAttributes.TeamID]).Select(g => $"{g.Key}={g.Count()}")) +
                     $"; alive: {all.Count(m => !m.Dead)}");
            foreach (var m in all.Take(5))
                Log.Info($"   {m.SNO} HP {m.Attributes[HpCur]:0.#} dead={m.Dead} at {Fmt(m.Position)} {Dist(m.Position, player.Position):0} away");
        }
        if (!Expect(monster != null, "a monster exists in the starting world")) return false;
        Log.Info($"target {monster.SNO} lvl {monster.Attributes[GameAttributes.Level]} HP {monster.Attributes[HpCur]:0.#}/{monster.Attributes[HpMax]:0.#} at {Fmt(monster.Position)}, {Dist(player.Position, monster.Position):0} away");
        player.Teleport(new Vector3D(monster.Position.X + 4f, monster.Position.Y, monster.Position.Z));
        if (!Expect(s.WaitUntil(() => Dist(player.Position, monster.Position) < 10f && monster.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)),
                "the target is nearby and visible to the bot")) return false;
        var heroStart = player.Attributes[HpCur];
        var hurt = s.WaitUntil(() => player.Attributes[HpCur] < heroStart - 0.01f || player.Dead, TimeSpan.FromSeconds(20));
        var ok = Expect(hurt, $"the monster hurts the hero ({heroStart:0.#} -> {player.Attributes[HpCur]:0.#})");
        var monsterStart = monster.Attributes[HpCur];
        var hit = false;
        for (var i = 0; i < 400 && !hit && !player.Dead; i++)
        {
            bot.Use(player.SkillSet.HotBarSkills[0].SNOSkill, monster);
            hit = s.WaitUntil(() => monster.Attributes[HpCur] < monsterStart - 0.01f || monster.Dead, TimeSpan.FromMilliseconds(500));
        }
        ok &= Expect(hit, $"the hero's attack hurts the monster ({monsterStart:0.#} -> {monster.Attributes[HpCur]:0.#}{(monster.Dead ? ", dead" : "")})");
        if (player.Dead) Log.Info("the hero died during the test");
        return ok;
    }

    static Monster NearestMonster(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player p, float range) =>
        p.World.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[HpCur] > 0 && m.Attributes[GameAttributes.TeamID] is 9 or 10 && !m.Attributes[GameAttributes.Untargetable] && !m.Attributes[GameAttributes.Invulnerable] && Dist(m.Position, p.Position) <= range)
            .OrderBy(m => Dist(m.Position, p.Position)).FirstOrDefault();

    static float Dist(Vector3D a, Vector3D b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    static string Fmt(Vector3D v) => v == null ? "?" : $"({v.X:0},{v.Y:0},{v.Z:0})";

    public static bool Expect(bool cond, string what)
    {
        if (cond) Log.Pass(what); else Log.Fail(what);
        return cond;
    }
}
