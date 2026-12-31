using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

internal static class ActOneKing
{
    internal const int Quest = 72061;
    const int CathedralLevelOne = 19780;
    const int HallOfLeoric = 60714;

    public static string ReachGarden(Session s)
    {
        const int townWaypoint = 0;
        const int gardenWaypoint = 2;
        const int gardenArea = 19938;
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var world = player.World;
            if (world.SNO != WorldSno.trout_town) return $"{bot.Name} is not in New Tristram";
            var waypoint = world.GetAllWaypoints().FirstOrDefault(wp => wp.WaypointId == townWaypoint);
            if (waypoint == null) return "The New Tristram waypoint is missing";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, waypoint.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to the New Tristram waypoint: {pathFailure}";
            if (!s.WaitUntil(() => waypoint.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)) ||
                !waypoint.TryGetDynamicID(player, out var id))
                return $"The New Tristram waypoint was not revealed to {bot.Name}";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, waypoint);
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<ANNDataMessage>()
                    .Any(m => m.Id == (int)Opcodes.OpenWaypointSelectionWindowMessage && m.ActorID == id),
                    TimeSpan.FromSeconds(5))) return $"The New Tristram waypoint did not open for {bot.Name}";
            bot.Client.Send(new TryWaypointMessage { ActorDyID = unchecked((int)id), nWaypoint = gardenWaypoint });
            if (!s.WaitUntil(() => player.World == world && Session.LevelAreasAt(world, player.Position).Contains(gardenArea) &&
                    bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>().Any(m => m.LevelAreaSNO == gardenArea),
                    TimeSpan.FromSeconds(10))) return $"{bot.Name} did not arrive at the Cathedral Garden waypoint";
        }
        return ExpectStep(s, marks, 28);
    }

    public static string EnterHall(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        if (FindHallPortal(s.Bot0) == null && s.Bots.Any(bot => bot.Player.World.SNO != WorldSno.a1trdun_level01))
        {
            var leader = s.Bot0;
            var world = leader.Player.World;
            bool LevelOneVisible() => world.Actors.Values.OfType<Portal>().Any(p =>
                p.Destination?.WorldSNO == (int)WorldSno.a1trdun_level01 && p.Visible && !p.Hidden);
            var entrance = world.GetActorBySNO(ActorSno._trdun_cath_cathedraldoorexterior, true);
            if (entrance == null) return $"The Cathedral exterior door is missing from {world.SNO}";
            if (!LevelOneVisible())
            {
                if (!s.WaitUntil(() => entrance.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
                    return "The Cathedral exterior door was not revealed to the party leader";
                leader.Use(-1, entrance);
                if (!s.WaitUntil(LevelOneVisible, TimeSpan.FromSeconds(8)))
                    return $"The Cathedral exterior door ({entrance.GetType().Name}, opened={(entrance as Door)?.isOpened}) " +
                        $"did not expose the entrance from {world.SNO}; {Describe(world, entrance.Position)}";
            }
            var travel = ActOneFallen.Travel(s, WorldSno.a1trdun_level01, approachRadius: 6f, recover: true);
            if (travel != null) return $"{travel}; {Describe(world, entrance.Position)}";
        }

        var hall = s.Bot0.Player.World;
        var door = FindHallPortal(s.Bot0);
        if (door == null)
            return $"No visible portal in {hall.SNO} leads to the Hall of Leoric ({HallOfLeoric}); " +
                Describe(hall, s.Bot0.Player.Position);
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, door.Position, 4f, out var reason))
                return $"{bot.Name} could not reach {door.SNO}: {reason}";
            var failure = ActOneFallen.UsePortal(s, bot, door, WorldSno.trdun_cain_intro);
            if (failure != null) return failure;
            if (!Session.LevelAreasAt(bot.Player.World, bot.Player.Position).Contains(HallOfLeoric))
                return $"{bot.Name} entered {bot.Player.World.SNO} outside level area {HallOfLeoric}";
        }
        return ExpectStep(s, marks, 3);
    }

    public static string Descend(Session s, int area, int step)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var world = s.Bot0.Player.World;
        var portal = world.Actors.Values.OfType<Portal>()
            .Where(p => p.Destination?.DestLevelAreaSNO == area && !p.Hidden)
            .OrderBy(p => MovementHelpers.GetDistance(s.Bot0.Player.Position, p.Position)).FirstOrDefault();
        if (portal == null)
            return $"No visible portal in {world.SNO} leads to level area {area}; " +
                Describe(world, s.Bot0.Player.Position);
        var door = world.Actors.Values.OfType<Door>()
            .Where(d => MovementHelpers.GetDistance(portal.Position, d.Position) <= 10f && !d.isOpened)
            .OrderBy(d => MovementHelpers.GetDistance(portal.Position, d.Position)).FirstOrDefault();
        if (door != null)
        {
            foreach (var bot in s.Bots)
            {
                if (!CampaignNavigation.ApproachWithRecovery(s, bot, door.Position, 4f, out var reason))
                    return $"{bot.Name} could not walk to {door.SNO}: {reason}; " + DescribeDoors(world, door.Position);
                if (!s.WaitUntil(() => door.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)))
                    return $"{door.SNO} was not revealed to {bot.Name} at {door.Position} " +
                        $"(operable={door.Attributes[GameAttributes.NPC_Is_Operatable]}, " +
                        $"disabled={door.Attributes[GameAttributes.Disabled]}); " + DescribeDoors(world, door.Position);
                bot.Use(-1, door);
                if (!s.WaitUntil(() => door.isOpened, TimeSpan.FromSeconds(8)))
                    return $"{bot.Name} operated {door.SNO} but it stayed closed " +
                        $"(disabled={door.Attributes[GameAttributes.Disabled]}, " +
                        $"operable={door.Attributes[GameAttributes.NPC_Is_Operatable]}); " + DescribeDoors(world, door.Position);
            }
            s.WaitUntil(() => portal.Visible, TimeSpan.FromSeconds(4));
        }
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 6f, out var reason))
                return $"{bot.Name} could not walk to {portal.SNO} for level area {area}: {reason}; " +
                    Describe(world, portal.Position) + "; " + DescribeDoors(world, portal.Position);
            if (!portal.Visible && !s.WaitUntil(() => portal.Visible && !portal.Hidden, TimeSpan.FromSeconds(6)))
                return $"{portal.SNO} to level area {area} stayed hidden after {bot.Name} walked to it " +
                    $"(scene {portal.CurrentScene?.SceneSNO.Id}, " +
                    $"revealed={portal.CurrentScene?.IsRevealedToPlayer(bot.Player)}); " +
                    Describe(world, portal.Position) + "; " + DescribeDoors(world, portal.Position);
        }
        foreach (var bot in s.Bots)
            if (UsePortalTo(s, bot, portal, area) is { } failure) return failure;
        return ExpectStep(s, marks, step);
    }

    public static string FreeTemplar(Session s)
    {
        var warrior = s.Bot0.Player.World.GetActorBySNO(ActorSno._templarnpc_imprisoned) as InteractiveNPC;
        if (warrior == null) return "The imprisoned warrior is missing";
        var failure = ActOne.Fight(s, 37, () => warrior.OffersConversation(104408), TimeSpan.FromSeconds(75), ActorSno._triunecultist_a_templar);
        return failure ?? Interact(s, ActorSno._templarnpc_imprisoned, 40, TimeSpan.FromSeconds(20));
    }

    public static string OpenStash(Session s) => Interact(s, ActorSno._templarintro_stash, 42);

    const int TemplarDestroysWall = 104676;

    public static string KillJondar(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var failure = ActOne.Fight(s, 56, null, false, TimeSpan.FromSeconds(90), true, ActorSno._adventurer_d_templarintrounique);
        return failure ?? ExpectStep(s, marks, 56);
    }

    public static string JoinTemplar(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var leader = s.Bot0;
        if (!s.WaitUntil(() => leader.Client.Inbox.OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == TemplarDestroysWall), TimeSpan.FromSeconds(25)))
            return $"Conversation {TemplarDestroysWall} did not start during 72061/56";
        if (!AdvanceConversation(s, leader, TemplarDestroysWall, TimeSpan.FromSeconds(15)))
            return $"Conversation {TemplarDestroysWall} did not finish";
        var stepFailure = ExpectStep(s, marks, 44);
        if (stepFailure != null) return stepFailure;
        var world = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        if (world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Any())
            return "Bone wall remained after Join the Templar completed";
        return null;
    }

    public static bool JoinTemplarScenario(Options o) =>
        JoinTemplarLive(o) & JoinTemplarResume(o) & JoinTemplarAfterResume(o);

    static bool JoinTemplarLive(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"jtl{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 42, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var quest = s.Game.QuestManager.Quests[Quest];
        var ok = Scenarios.Expect(!quest.Steps[56].Saveable && quest.Steps[44].Saveable,
            $"72061/56 is not saveable ({quest.Steps[56].Saveable}) and 72061/44 is saveable ({quest.Steps[44].Saveable})");

        var world = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        var jondar = world.GetActorsBySNO(ActorSno._adventurer_d_templarintrounique).OfType<Monster>().FirstOrDefault(m => !m.Dead);
        if (!Scenarios.Expect(jondar != null, "Jondar exists in a1trdun_level05_templar")) return false;
        var besideJondar = new Vector3D(jondar.Position.X + 4f, jondar.Position.Y, jondar.Position.Z);
        if (!EnterTemplarFloor(s, bot, world, besideJondar)) return false;

        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            jondar.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            jondar.Attributes.BroadcastChangedIfRevealed();
        }
        var mark = bot.Client.MarkInbox();
        var fightDeadline = DateTime.UtcNow.AddSeconds(20);
        while (!jondar.Dead && DateTime.UtcNow < fightDeadline)
        {
            if (MovementHelpers.GetDistance(player.Position, jondar.Position) > 5f)
                bot.MoveTo(new Vector3D(jondar.Position.X + 3f, jondar.Position.Y, jondar.Position.Z));
            if (jondar.TryGetDynamicID(player, out _))
                bot.Use(player.SkillSet.HotBarSkills[0].SNOSkill, jondar);
            Thread.Sleep(150);
        }
        ok &= Scenarios.Expect(jondar.Dead, $"Jondar died (HP {jondar.Attributes[GameAttributes.Hitpoints_Cur]:0}, dist={MovementHelpers.GetDistance(player.Position, jondar.Position):0.0}, loading={player.Attributes[GameAttributes.Loading]}, disabled={player.Attributes[GameAttributes.Disabled]}, skill={player.SkillSet.HotBarSkills[0].SNOSkill})");

        var got56 = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>()
            .Any(m => m.snoQuest == Quest && m.StepID == 56 && !m.Failed), TimeSpan.FromSeconds(5));
        var gotLine = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == TemplarDestroysWall), TimeSpan.FromSeconds(25));
        ok &= Scenarios.Expect(got56, $"killing Jondar opened 72061/56 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Scenarios.Expect(gotLine, $"conversation {TemplarDestroysWall} started during 72061/56");
        if (!got56 || !gotLine) return false;

        var msgs = bot.Client.MessagesAfter(mark).ToList();
        var idx56 = msgs.FindIndex(m => m is QuestUpdateMessage q && q.snoQuest == Quest && q.StepID == 56);
        var idxConv = msgs.FindIndex(m => m is PlayConvLineMessage c && c.PlayLineParams.SNOConversation == TemplarDestroysWall);
        var idx44Early = msgs.FindIndex(m => m is QuestUpdateMessage q && q.snoQuest == Quest && q.StepID == 44);
        ok &= Scenarios.Expect(idx56 >= 0 && idxConv > idx56,
            $"72061/56 arrived before conversation {TemplarDestroysWall} (idx56={idx56}, idxConv={idxConv})");
        ok &= Scenarios.Expect(idx44Early < 0 && s.Game.CurrentStep == 56,
            $"72061/56 stays open while {TemplarDestroysWall} plays (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep}, idx44={idx44Early})");
        ok &= Scenarios.Expect(world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Any(w => w.Position.Z <= -23f),
            "the exit bone wall stands until conversation 104676 ends");
        ok &= Scenarios.Expect(player.HaveFollower(ActorSno._templarnpc),
            "Kormac stays as quest follower while conversation 104676 plays");

        var ended = AdvanceConversation(s, bot, TemplarDestroysWall, TimeSpan.FromSeconds(15));
        ok &= Scenarios.Expect(ended, $"conversation {TemplarDestroysWall} finished cleanly");

        var got44 = s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 44 &&
            bot.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 44 && !m.Failed), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got44, $"ending {TemplarDestroysWall} advanced 72061/56 → 44 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        // The last thing to arrive.
        s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<HirelingSwapMessage>().Any(), TimeSpan.FromSeconds(3));
        var after = bot.Client.MessagesAfter(mark).ToList();
        var spokenLines = after.OfType<PlayConvLineMessage>()
            .Where(m => m.PlayLineParams.SNOConversation == TemplarDestroysWall)
            .Select(m => m.PlayLineParams.LineID).Distinct().ToHashSet();
        ok &= Scenarios.Expect(spokenLines.Contains(1) && spokenLines.Contains(7) && spokenLines.Contains(8) && spokenLines.Contains(9),
            $"all four lines of {TemplarDestroysWall} played (got [{string.Join(",", spokenLines)}])");
        ok &= Scenarios.Expect(!world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Any(),
            "bone wall was destroyed when conversation 104676 ended");
        ok &= Scenarios.Expect(!player.HaveFollower(ActorSno._templarnpc) && !player.HaveFollower(ActorSno._templarnpc_imprisoned),
            "Kormac quest follower was removed when 72061/56 ended");
        ok &= Scenarios.Expect(s.Game.OpenedWaypoints.Contains(3),
            $"waypoint 3 unlocked (waypoints: {string.Join(",", s.Game.OpenedWaypoints)})");
        ok &= Scenarios.Expect(player.HirelingTemplarUnlocked, "Templar hireling unlocked");
        ok &= Scenarios.Expect(after.OfType<HirelingNewUnlocked>().Any(m => m.NewClass == 1),
            "solo player received HirelingNewUnlocked for Templar");
        ok &= Scenarios.Expect(after.OfType<HirelingSwapMessage>().Any(m => m.NewClass == 1),
            "solo player received HirelingSwapMessage for Templar");
        return ok;
    }

    static bool JoinTemplarResume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 2, $"jtr{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 56, level: 10);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 56,
            $"resumed save opens at 72061/56 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Scenarios.Expect(s.Game.OpenedWaypoints.Contains(3),
            $"resumed 72061/56 has waypoint 3 unlocked ({string.Join(",", s.Game.OpenedWaypoints)})");
        ok &= Scenarios.Expect(s.Game.QuestProgress.QuestTriggers.ContainsKey(TemplarDestroysWall),
            $"resumed 72061/56 listens for conversation {TemplarDestroysWall}");

        var world = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        var mark0 = s.Bot0.Client.MarkInbox();
        var mark1 = s.Bots[1].Client.MarkInbox();
        var start = world.StartingPoints.FirstOrDefault()?.Position ?? new Vector3D(120f, 120f, 0f);
        if (!EnterTemplarFloor(s, s.Bot0, world, start)) return false;

        var restarted = s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark0).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == TemplarDestroysWall), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(restarted, $"entering a1trdun_level05_templar restarts {TemplarDestroysWall} on resumed 72061/56");
        if (!restarted) return false;

        ok &= Scenarios.Expect(AdvanceConversation(s, s.Bot0, TemplarDestroysWall, TimeSpan.FromSeconds(15)),
            $"restarted {TemplarDestroysWall} finished on resumed 72061/56");
        var got44 = s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 44 &&
            s.Bot0.Client.MessagesAfter(mark0).OfType<QuestUpdateMessage>().Any(m => m.snoQuest == Quest && m.StepID == 44) &&
            s.Bots[1].Client.MessagesAfter(mark1).OfType<QuestUpdateMessage>().Any(m => m.snoQuest == Quest && m.StepID == 44),
            TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got44, $"resumed 72061/56 completed to 44 for both party members (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Scenarios.Expect(!world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Any(),
            "resumed 72061/56 destroyed the bone wall on completion");
        ok &= Scenarios.Expect(s.Bots.All(b => b.Player.HirelingTemplarUnlocked),
            "both party members unlocked Templar");
        ok &= Scenarios.Expect(s.Bot0.Client.MessagesAfter(mark0).OfType<HirelingNoSwapMessage>().Any(m => m.NewClass == 1) &&
            s.Bots[1].Client.MessagesAfter(mark1).OfType<HirelingNoSwapMessage>().Any(m => m.NewClass == 1),
            "party members received HirelingNoSwapMessage for Templar");
        return ok;
    }

    static bool JoinTemplarAfterResume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"jta{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 44, level: 10);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Scenarios.Expect(s.Game.OpenedWaypoints.Contains(3),
            $"resumed 72061/44 has waypoint 3 unlocked ({string.Join(",", s.Game.OpenedWaypoints)})");
        var world = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        var start = world.StartingPoints.FirstOrDefault()?.Position ?? new Vector3D(120f, 120f, 0f);
        if (!EnterTemplarFloor(s, s.Bot0, world, start)) return false;
        ok &= Scenarios.Expect(s.WaitUntil(() => !world.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Any(), TimeSpan.FromSeconds(5)),
            "resumed 72061/44 destroys the bone wall on entering a1trdun_level05_templar");
        return ok;
    }

    static bool EnterTemplarFloor(Session s, Bot bot, World world, Vector3D pos)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(pos.X, pos.Y, pos.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered a1trdun_level05_templar"))
            return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        bot.MoveTo(new Vector3D(player.Position.X + 1f, player.Position.Y, player.Position.Z));
        return true;
    }

    static bool AdvanceConversation(Session s, Bot bot, int convSno, TimeSpan timeout)
    {
        var advanced = new HashSet<int>();
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (bot.Client.Inbox.OfType<EndConversationMessage>().Any(m => m.SNOConversation == convSno))
                return true;
            foreach (var line in bot.Client.Inbox.OfType<PlayConvLineMessage>()
                .Where(m => m.PlayLineParams.SNOConversation == convSno))
            {
                if (advanced.Add(line.PlayLineParams.LineID))
                    bot.Client.Send(new AdvanceConvMessage
                    {
                        Id = (int)Opcodes.AdvanceConvMessage,
                        SNOConversation = convSno,
                        PlayLineParamsId = line.PlayLineParams.LineID,
                    });
            }
            Thread.Sleep(50);
        }
        return false;
    }

    static string Interact(Session s, ActorSno sno, int nextStep, TimeSpan? patience = null)
    {
        var leader = s.Bot0;
        var target = leader.Player.World.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible && !a.Hidden);
        if (target == null)
            return $"No visible {sno} in {leader.Player.World.SNO}";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, target.Position, 6f, out var pathFailure))
            return $"Could not approach {sno}: {pathFailure}";
        if (!s.WaitUntil(() => target.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return $"{sno} was not revealed to {leader.Name} at {target.Position}";
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        leader.Use(-1, target);
        if (patience is { } wait) s.WaitUntil(() => s.Game.CurrentStep == nextStep, wait);
        return ExpectStep(s, marks, nextStep);
    }

    static Portal FindHallPortal(Bot bot) =>
        bot.Player.World.Actors.Values.OfType<Portal>()
            .Where(p => p.Destination?.DestLevelAreaSNO == HallOfLeoric && p.Visible && !p.Hidden)
            .OrderBy(p => MovementHelpers.GetDistance(bot.Player.Position, p.Position)).FirstOrDefault();

    static string UsePortalTo(Session s, Bot bot, Portal portal, int levelArea)
    {
        var player = bot.Player;
        if (!s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return $"{portal.SNO} was not revealed to {bot.Name} at {player.Position}";
        var before = bot.Client.MarkInbox();
        bot.Use(-1, portal);
        if (!s.WaitUntil(() => bot.InWorld && Session.LevelAreasAt(player.World, player.Position).Contains(levelArea) &&
                bot.Client.MessagesAfter(before).OfType<EnterWorldMessage>().Any(),
                TimeSpan.FromSeconds(10)))
            return $"{bot.Name} used {portal.SNO} but did not arrive in level area {levelArea} " +
                $"(now {player.World.SNO} at {player.Position})";
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        return null;
    }

    static string Describe(World world, Vector3D origin) =>
        "visible portals: " + string.Join("; ", world.Actors.Values.OfType<Portal>()
            .Where(p => MovementHelpers.GetDistance(origin, p.Position) <= 200f)
            .OrderBy(p => MovementHelpers.GetDistance(origin, p.Position))
            .Select(p => $"{p.SNO}->{p.Destination?.WorldSNO}/{p.Destination?.DestLevelAreaSNO} at {p.Position} " +
                $"(visible={p.Visible}, hidden={p.Hidden})")
            .DefaultIfEmpty("none"));

    static string DescribeDoors(World world, Vector3D origin) =>
        "doors: " + string.Join("; ", world.Actors.Values.OfType<Door>()
            .Where(d => MovementHelpers.GetDistance(origin, d.Position) <= 200f)
            .OrderBy(d => MovementHelpers.GetDistance(origin, d.Position))
            .Select(d => $"{d.SNO} at {d.Position} (opened={d.isOpened}, visible={d.Visible}, hidden={d.Hidden})")
            .DefaultIfEmpty("none"));

    static string ExpectStep(Session s, Dictionary<Bot, GameMessage> marks, int step) =>
        s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == step &&
            s.Bots.All(bot => bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == step && !m.Failed)), TimeSpan.FromSeconds(5))
            ? null : $"Not every bot decoded Reign of the Black King step {step} (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})";
}
