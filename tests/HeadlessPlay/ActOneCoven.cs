using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneCoven
{
    const int Quest = 72546;
    const int WebGuyIntro = 191494;
    const int SpiderQueenEncounter = 181436;
    static readonly Vector3D ArenaSpot = new(149.439f, 121.452f, 13.794f);

    public static bool SpiderQueenScenario(Options o) =>
        SpiderQueenLive(o) & SpiderQueenResume31(o) & SpiderQueenResume19(o);

    static bool SpiderQueenLive(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sql{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 8, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = true;

        var townAttack = s.Game.GetWorld(WorldSno.trout_townattack);
        var cavePortal = townAttack.Actors.Values.OfType<Portal>()
            .FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == 78572);
        if (!Scenarios.Expect(cavePortal != null, "Caverns of Araneae portal exists in trout_townattack"))
            return false;
        if (!EnterWorldAt(s, bot, townAttack, new Vector3D(cavePortal.Position.X + 2f, cavePortal.Position.Y, cavePortal.Position.Z)))
            return false;
        if (!Scenarios.Expect(s.WaitUntil(() => cavePortal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)),
                "Caverns of Araneae portal was revealed"))
            return false;

        var mark8 = bot.Client.MarkInbox();
        bot.Use(-1, cavePortal);
        var got17 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 17 &&
            player.World.SNO == WorldSno.a1dun_spidercave_01 &&
            bot.Client.MessagesAfter(mark8).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 17 && !m.Failed),
            TimeSpan.FromSeconds(15));
        ok &= Scenarios.Expect(got17, $"entering a1dun_spidercave_01 advanced 72546/8 -> 17 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got17) return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();

        var msgs8 = bot.Client.MessagesAfter(mark8).ToList();
        var idxCounter8 = msgs8.FindIndex(m => m is QuestCounterMessage c &&
            c.snoQuest == Quest && c.StepID == 8 && c.TaskIndex == 0 && c.Checked == 1);
        var idxStep17 = msgs8.FindIndex(m => m is QuestUpdateMessage u &&
            u.snoQuest == Quest && u.StepID == 17 && !u.Failed);
        ok &= Scenarios.Expect(idxCounter8 >= 0 && idxCounter8 < idxStep17,
            $"step 8 sent QuestCounterMessage(Checked=1) before step 17 (idxCounter8={idxCounter8}, idxStep17={idxStep17})");

        var mark17 = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            s.Game.CurrentEncounter.Activated = true;
            s.Game.TeleportToBossEncounter(SpiderQueenEncounter);
        }
        var got31 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31 &&
            player.World.SNO == WorldSno.a1dun_spidercave_02 &&
            bot.Client.MessagesAfter(mark17).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 31 && !m.Failed),
            TimeSpan.FromSeconds(15));
        ok &= Scenarios.Expect(got31, $"entering a1dun_spidercave_02 advanced 72546/17 -> 31 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got31) return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));

        var chamber = player.World;
        ok &= ExpectQueenDormant(chamber, player, "on arrival at 72546/31");
        ok &= PlayWebWomanAndKillQueen(s, bot, chamber);
        return ok;
    }

    static bool SpiderQueenResume31(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sq31{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 31, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31,
            $"resumed save opens at 72546/31 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var chamber = s.Game.GetWorld(WorldSno.a1dun_spidercave_02);
        var start = chamber.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        if (!EnterWorldAt(s, bot, chamber, start)) return false;

        ok &= ExpectQueenDormant(chamber, player, "on resumed 72546/31");
        ok &= PlayWebWomanAndKillQueen(s, bot, chamber);
        return ok;
    }

    static bool SpiderQueenResume19(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sq19{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 19, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19,
            $"resumed save opens at 72546/19 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var chamber = s.Game.GetWorld(WorldSno.a1dun_spidercave_02);
        var start = chamber.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        if (!EnterWorldAt(s, bot, chamber, start)) return false;

        ok &= KillSingleAwakeQueen(s, bot, chamber, "resumed 72546/19");
        return ok;
    }

    static bool PlayWebWomanAndKillQueen(Session s, Bot bot, World chamber)
    {
        var player = bot.Player;
        var webDoor = chamber.GetActorBySNO(ActorSno._a2dun_spider_queen_web_door);
        if (!Scenarios.Expect(webDoor != null, "a2dun_Spider_Queen_Web_Door exists in a1dun_spidercave_02"))
            return false;
        var ok = true;

        var mark31 = bot.Client.MarkInbox();
        var nearWeb = new Vector3D(webDoor.Position.X + 12f, webDoor.Position.Y, webDoor.Position.Z);
        bot.MoveTo(nearWeb);
        if (!s.WaitUntil(() => bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == WebGuyIntro), TimeSpan.FromSeconds(5)))
        {
            lock (s.Game.UpdateLock) player.Teleport(nearWeb);
            bot.MoveTo(new Vector3D(nearWeb.X - 1f, nearWeb.Y, nearWeb.Z));
        }

        var gotLine = s.WaitUntil(() => bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == WebGuyIntro), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(gotLine, $"approaching web door started conversation {WebGuyIntro}");
        if (!gotLine) return false;

        var line = bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
            .First(m => m.PlayLineParams.SNOConversation == WebGuyIntro);
        ok &= Scenarios.Expect(line.PlayLineParams.SNOSpeakerActor == (int)ActorSno._a2dun_spider_queen_web_door,
            $"conversation {WebGuyIntro} is spoken by _a2dun_spider_queen_web_door (got {line.PlayLineParams.SNOSpeakerActor})");
        ok &= Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31,
            $"72546/31 stays active while {WebGuyIntro} plays (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= ExpectQueenDormant(chamber, player, "while WebGuyIntro is playing");

        var ended = AdvanceConversation(s, bot, WebGuyIntro, TimeSpan.FromSeconds(10));
        ok &= Scenarios.Expect(ended, $"conversation {WebGuyIntro} finished cleanly");

        var got19 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19 &&
            bot.Client.MessagesAfter(mark31).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 19 && !m.Failed),
            TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got19, $"ending {WebGuyIntro} advanced 72546/31 -> 19 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got19) return false;

        ok &= KillSingleAwakeQueen(s, bot, chamber, "72546/19");
        return ok;
    }

    static bool ExpectQueenDormant(World chamber, Player player, string when)
    {
        var queens = chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Where(m => !m.Dead).ToList();
        var ok = Scenarios.Expect(queens.Count <= 1, $"at most one _spiderqueen exists {when} (got {queens.Count})");
        foreach (var q in queens)
        {
            ok &= Scenarios.Expect(!q.Visible && q.Hidden, $"_spiderqueen is hidden {when} (visible={q.Visible}, hidden={q.Hidden})");
            ok &= Scenarios.Expect(!q.IsRevealedToPlayer(player), $"_spiderqueen is not revealed (no boss bar) {when}");
            ok &= Scenarios.Expect(q.Brain?.State == BrainState.Off, $"_spiderqueen brain is off {when} (state={q.Brain?.State})");
        }
        return ok;
    }

    static bool KillSingleAwakeQueen(Session s, Bot bot, World chamber, string label)
    {
        var player = bot.Player;
        var ok = Scenarios.Expect(s.WaitUntil(() =>
            chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Any(m => !m.Dead && m.Visible && !m.Hidden),
            TimeSpan.FromSeconds(5)), $"Queen Araneae woke up on {label}");
        var queens = chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Where(m => !m.Dead).ToList();
        ok &= Scenarios.Expect(queens.Count == 1, $"exactly one _spiderqueen exists on {label} (got {queens.Count})");
        if (queens.Count == 0) return false;

        var queen = queens[0];
        ok &= Scenarios.Expect(queen.Visible && !queen.Hidden, $"Queen Araneae is visible on {label}");
        ok &= Scenarios.Expect(queen.Brain?.State != BrainState.Off, $"Queen Araneae brain is active on {label}");
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(queen.Position, ArenaSpot) < 25f,
            $"Queen Araneae is in the arena on {label} (at {queen.Position})");
        ok &= Scenarios.Expect(s.WaitUntil(() => queen.IsRevealedToPlayer(player), TimeSpan.FromSeconds(5)),
            $"Queen Araneae is revealed to the player on {label}");
        ok &= Scenarios.Expect(queen.Attributes[GameAttributes.using_Bossbar], $"Queen Araneae has boss bar on {label}");

        lock (s.Game.UpdateLock)
        {
            player.Teleport(new Vector3D(queen.Position.X + 4f, queen.Position.Y, queen.Position.Z));
            queen.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            queen.Attributes.BroadcastChangedIfRevealed();
        }
        var mark19 = bot.Client.MarkInbox();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!queen.Dead && DateTime.UtcNow < deadline)
        {
            if (MovementHelpers.GetDistance(player.Position, queen.Position) > 6f)
                bot.MoveTo(new Vector3D(queen.Position.X + 3f, queen.Position.Y, queen.Position.Z));
            if (queen.TryGetDynamicID(player, out _))
                bot.Use(player.SkillSet.HotBarSkills[0].SNOSkill, queen);
            Thread.Sleep(150);
        }
        ok &= Scenarios.Expect(queen.Dead, $"Queen Araneae died on {label}");

        var got21 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 21 &&
            bot.Client.MessagesAfter(mark19).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 21 && !m.Failed),
            TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got21, $"killing Queen Araneae advanced {label} -> 21 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var venomPool = chamber.GetActorBySNO(ActorSno._a2dun_spider_venom_pool);
        ok &= Scenarios.Expect(venomPool != null && venomPool.Attributes[GameAttributes.Operatable],
            $"Pool of Venom became operable at 72546/21 on {label}");
        return ok;
    }

    static bool EnterWorldAt(Session s, Bot bot, World world, Vector3D pos)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(pos.X, pos.Y, pos.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered {world.SNO}"))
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
}
