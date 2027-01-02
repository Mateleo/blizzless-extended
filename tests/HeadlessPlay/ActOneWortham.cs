using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneWortham
{
    const int Quest = 73236;
    const int PriestConversation = 120372;
    static readonly Vector3D ChapelSquare = new(575f, 575f, 70.1f);

    public static bool Run(Options o) =>
        WorthamLive(o) & WorthamStep63Resume(o) & WorthamStep16Resume(o) & ChapelResume(o);

    // #523: the cellar's door is a part of the chapel's model, so the door is open once the client has been shown the broken chapel.
    static bool ChapelIs(Session s, Bot bot, World world, GameMessage since, bool broken, string when)
    {
        var chapel = world.GetActorBySNO(ActorSno._trout_town_attack_church_switch);
        uint id = 0;
        if (!Scenarios.Expect(chapel != null && s.WaitUntil(() => chapel.TryGetDynamicID(bot.Player, out id), TimeSpan.FromSeconds(5)),
                $"{when}: the chapel is shown to {bot.Name}")) return false;
        bool ShownBroken() => bot.Client.MessagesAfter(since).OfType<SetIdleAnimationMessage>()
            .LastOrDefault(m => m.ActorID == id)?.AnimationSNO == AnimationSetKeys.Open.ID;
        if (broken) s.WaitUntil(ShownBroken, TimeSpan.FromSeconds(5));
        else Thread.Sleep(500);
        return Scenarios.Expect(ShownBroken() == broken, $"{when}: the chapel over the cellar is {(broken ? "broken open" : "whole")}");
    }

    static List<int> ChapelPlays(Bot bot, World world, GameMessage since) =>
        world.GetActorBySNO(ActorSno._trout_town_attack_church_switch).TryGetDynamicID(bot.Player, out var id)
            ? bot.Client.MessagesAfter(since).OfType<PlayAnimationMessage>().Where(m => m.ActorID == id).Select(m => m.tAnim[0].AnimationSNO).ToList()
            : new();

    static bool CellarIs(Session s, World world, bool open, string when)
    {
        bool Shown() => world.Actors.Values.OfType<Portal>().Any(p => p.Visible && p.Destination?.WorldSNO == (int)WorldSno.trout_townattack_chapelcellar_a);
        s.WaitUntil(() => Shown() == open, TimeSpan.FromSeconds(5));
        return Scenarios.Expect(Shown() == open, $"{when}: the way down is {(open ? "there" : "not there")}");
    }

    static bool ChapelResume(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"wr65{Guid.NewGuid():N}"), act: 0, quest: Quest, step: 65, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var world = s.Game.GetWorld(WorldSno.trout_townattack);
        var ok = true;
        foreach (var bot in s.Bots)
        {
            var mark = bot.Client.MarkInbox();
            if (!EnterWortham(s, bot, world, ChapelSquare)) return false;
            ok &= ChapelIs(s, bot, world, mark, true, $"resumed 73236/65, {bot.Name}");
            ok &= Scenarios.Expect(ChapelPlays(bot, world, mark).Count == 0, $"resumed 73236/65, {bot.Name}: it does not break again");
        }
        ok &= CellarIs(s, world, true, "resumed 73236/65");

        using var adventure = new Session(o, HostSetup.EnsureToons(o, 1, $"wadv{Guid.NewGuid():N}"), act: 3000, level: 22);
        adventure.JoinAll(TimeSpan.FromSeconds(90));
        world = adventure.Game.GetWorld(WorldSno.trout_townattack);
        var arrival = adventure.Bot0.Client.MarkInbox();
        if (!EnterWortham(adventure, adventure.Bot0, world, ChapelSquare)) return false;
        return ok & CellarIs(adventure, world, true, "Adventure Mode") & ChapelIs(adventure, adventure.Bot0, world, arrival, true, "Adventure Mode");
    }

    static bool WorthamLive(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"wth{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 11, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = s.Game.GetWorld(WorldSno.trout_townattack);
        var arrival = bot.Client.MarkInbox();
        if (!EnterWortham(s, bot, world, ChapelSquare)) return false;

        var ok = StreetsAreRetail(s, world) & ChapelIs(s, bot, world, arrival, false, "73236/11") & CellarIs(s, world, false, "73236/11");
        var urzel = s.WaitUntil(() => world.GetActorsBySNO(ActorSno._townattack_summoner_unique)
            .OfType<Monster>().Any(m => !m.Dead), TimeSpan.FromSeconds(5))
            ? world.GetActorsBySNO(ActorSno._townattack_summoner_unique).OfType<Monster>().FirstOrDefault(m => !m.Dead)
            : null;
        ok &= Scenarios.Expect(urzel != null, "Urzel Mordreg spawned for 73236/11");
        if (urzel == null) return false;

        Monster ambientBerserker;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            ambientBerserker = world.SpawnMonster(ActorSno._townattack_berserker, new Vector3D(570f, 570f, 70.1f)) as Monster;
        }
        ok &= Scenarios.Expect(ambientBerserker != null, "ambient _townattack_berserker spawned before step 16");
        if (ambientBerserker == null) return false;

        var priestBefore = world.GetActorBySNO(ActorSno._priest);
        ok &= Scenarios.Expect(priestBefore is InteractiveNPC && !priestBefore.Visible,
            $"Wortham priest is an InteractiveNPC and hidden before step 63 (type={priestBefore?.GetType().Name}, visible={priestBefore?.Visible})");

        var before16 = bot.Client.MarkInbox();
        ok &= KillTarget(s, bot, urzel, "Urzel Mordreg");
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 16 &&
            bot.Client.MessagesAfter(before16).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 16 && !m.Failed), TimeSpan.FromSeconds(5)),
            $"killing Urzel Mordreg opened 73236/16 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!ok) return false;
        var urzelDied = DateTime.UtcNow;
        s.WaitUntil(() => StepBerserkers(world).Count == 3, TimeSpan.FromSeconds(8));
        var wait = (DateTime.UtcNow - urzelDied).TotalSeconds;
        ok &= Scenarios.Expect(wait is > 3.5 and < 6, $"they come 4.5 s after his death ({wait:0.0} s)");

        var stepBerserkers = world.GetActorsBySNO(ActorSno._townattack_berserker)
            .OfType<Monster>()
            .Where(m => !m.Dead && m.GlobalID != ambientBerserker.GlobalID && m.Attributes[GameAttributes.Quest_Monster])
            .ToList();
        ok &= Scenarios.Expect(stepBerserkers.Count == 3,
            $"step 16 spawned 3 quest-marked Dark Berserkers (got {stepBerserkers.Count})");
        if (stepBerserkers.Count != 3) return false;
        ok &= ChapelIs(s, bot, world, arrival, false, "73236/16");
        ok &= Scenarios.Expect(stepBerserkers.All(b => b is Champion && b.AffixList.Count > 0)
            && stepBerserkers.Select(b => string.Join(",", b.AffixList.Select(a => a.AffixGbid))).Distinct().Count() == 1
            && stepBerserkers.All(b => PowerMath.Distance2D(b.Position, stepBerserkers[0].Position) < 15f),
            $"they are one pack of champions with the same power ({string.Join(", ", stepBerserkers.Select(b => $"{b.GetType().Name} {b.AffixList.Count}"))})");

        // Killing an ambient berserker left over from the town fight must not increment the counter.
        var beforeAmbient = bot.Client.MarkInbox();
        ok &= KillTarget(s, bot, ambientBerserker, "ambient Dark Berserker");
        Thread.Sleep(300);
        var ambientCounters = bot.Client.MessagesAfter(beforeAmbient).OfType<QuestCounterMessage>()
            .Where(m => m.snoQuest == Quest && m.StepID == 16).ToList();
        ok &= Scenarios.Expect(ambientCounters.Count == 0 && s.Game.CurrentStep == 16,
            $"ambient Dark Berserker kill did not count (counters={ambientCounters.Count}, step={s.Game.CurrentStep})");

        // Each of the 3 step-16 berserkers increments TaskIndex 1 (Kill the Dark Berserkers) 1/3 -> 2/3 -> 3/3.
        var beforeKills = bot.Client.MarkInbox();
        for (int i = 0; i < stepBerserkers.Count; i++)
        {
            var expected = i + 1;
            var expectedChecked = expected == 3 ? 1 : 0;
            var beforeKill = bot.Client.MarkInbox();
            ok &= KillTarget(s, bot, stepBerserkers[i], $"step-16 Dark Berserker #{expected}");
            var gotCounter = s.WaitUntil(() => bot.Client.MessagesAfter(beforeKill).OfType<QuestCounterMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 16 && m.TaskIndex == 1 &&
                    m.Counter == expected && m.Checked == expectedChecked), TimeSpan.FromSeconds(5));
            ok &= Scenarios.Expect(gotCounter,
                $"berserker #{expected} sent QuestCounterMessage(TaskIndex=1, Counter={expected}, Checked={expectedChecked})");
            if (expected < 3)
                ok &= Scenarios.Expect(s.Game.CurrentStep == 16,
                    $"step 16 stays open after {expected}/3 kills (step={s.Game.CurrentStep})");
        }

        var task0Counters = bot.Client.MessagesAfter(beforeKills).OfType<QuestCounterMessage>()
            .Where(m => m.snoQuest == Quest && m.StepID == 16 && m.TaskIndex == 0).ToList();
        ok &= Scenarios.Expect(task0Counters.Count == 0,
            $"no QuestCounterMessage sent for TaskIndex 0 (Save Wortham) during step 16 (got {task0Counters.Count})");

        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 63 &&
            bot.Client.MessagesAfter(beforeKills).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 63 && !m.Failed), TimeSpan.FromSeconds(5)),
            $"killing 3rd berserker opened 73236/63 Talk to the Priest (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!ok) return false;

        // Conversation 120372 must NOT auto-start when entering step 63.
        Thread.Sleep(800);
        var autoStarted = bot.Client.MessagesAfter(beforeKills).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == PriestConversation);
        ok &= Scenarios.Expect(!autoStarted, "conversation 120372 did not auto-start on entering step 63");

        ok &= ChapelIs(s, bot, world, beforeKills, true, "live 73236/63") & CellarIs(s, world, false, "live 73236/63");
        int[] breaking = { (int)AnimationSno.trout_town_attack_church_gizmostate_1, (int)AnimationSno.trout_town_attack_church_death };
        ok &= Scenarios.Expect(ChapelPlays(bot, world, beforeKills).SequenceEqual(breaking[..1]), "live 73236/63: first its steeple falls and the side door bursts");
        s.WaitUntil(() => ChapelPlays(bot, world, beforeKills).Count == 2, TimeSpan.FromSeconds(10));
        ok &= Scenarios.Expect(ChapelPlays(bot, world, beforeKills).SequenceEqual(breaking),
            $"live 73236/63: then the rest of the roof goes ({string.Join(", ", ChapelPlays(bot, world, beforeKills))})");

        ok &= VerifyAndTalkToPriest(s, bot, world, "live 73236/63");
        ok &= CellarIs(s, world, true, "live 73236/65");

        lock (s.Game.UpdateLock) bot.Player.ChangeWorld(s.Game.GetWorld(WorldSno.trout_town), s.Game.GetWorld(WorldSno.trout_town).StartingPoints.First().Position);
        s.WaitUntil(() => bot.Player.World.SNO == WorldSno.trout_town && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(15));
        if (bot.Player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        var back = bot.Client.MarkInbox();
        if (!EnterWortham(s, bot, world, ChapelSquare)) return false;
        ok &= ChapelIs(s, bot, world, back, true, "back at 73236/65");
        ok &= Scenarios.Expect(ChapelPlays(bot, world, back).Count == 0, "back at 73236/65: it does not break again");
        return ok;
    }

    static bool WorthamStep63Resume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"wr63{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 63, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 63,
            $"resumed save opens at 73236/63 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Scenarios.Expect(s.Game.QuestProgress.QuestTriggers.ContainsKey(PriestConversation),
            $"resumed 73236/63 listens for conversation {PriestConversation}");

        var world = s.Game.GetWorld(WorldSno.trout_townattack);
        var mark = bot.Client.MarkInbox();
        if (!EnterWortham(s, bot, world, ChapelSquare)) return false;

        Thread.Sleep(800);
        var autoStarted = bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == PriestConversation);
        ok &= Scenarios.Expect(!autoStarted, "resumed 73236/63 did not auto-start conversation 120372 on entering Wortham");

        ok &= VerifyAndTalkToPriest(s, bot, world, "resumed 73236/63");
        return ok;
    }

    static List<Monster> StepBerserkers(World world) => world.GetActorsBySNO(ActorSno._townattack_berserker)
        .OfType<Monster>().Where(m => !m.Dead && m.Attributes[GameAttributes.Quest_Monster]).ToList();

    // Nobody waits at the dock, and the berserkers only come after Urzel.
    static bool StreetsAreRetail(Session s, World world)
    {
        List<Monster> monsters;
        lock (s.Game.UpdateLock) monsters = world.Actors.Values.OfType<Monster>().Where(m => !m.Dead && m.Visible).ToList();
        var ferryman = world.GetActorBySNO(ActorSno._ferryman);
        var atDock = monsters.Where(m => PowerMath.Distance2D(m.Position, ferryman.Position) < 45f).ToList();
        var early = monsters.Where(m => m.SNO is ActorSno._townattack_berserker or ActorSno._triune_berserker_a && !m.Attributes[GameAttributes.Quest_Monster]).ToList();
        return Scenarios.Expect(monsters.Count > 10 && atDock.Count == 0, $"no monster waits at the dock ({atDock.Count} of {monsters.Count}: {string.Join(", ", atDock.Select(m => m.SNO))})")
            & Scenarios.Expect(early.Count == 0, $"no Dark Berserker walks the streets before the last fight ({early.Count})");
    }

    static bool WorthamStep16Resume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"wr16{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 16, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 16,
            $"resumed save opens at 73236/16 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var world = s.Game.GetWorld(WorldSno.trout_townattack);
        if (!EnterWortham(s, bot, world, ChapelSquare)) return false;

        ok &= StreetsAreRetail(s, world);
        var spawned = s.WaitUntil(() => StepBerserkers(world).Count == 3, TimeSpan.FromSeconds(8));
        ok &= Scenarios.Expect(spawned, "resumed 73236/16 spawned 3 quest-marked Dark Berserkers on arrival");
        return ok;
    }

    static bool VerifyAndTalkToPriest(Session s, Bot bot, World world, string label)
    {
        var player = bot.Player;
        var priest = world.GetActorBySNO(ActorSno._priest) as InteractiveNPC;
        var ok = Scenarios.Expect(priest != null && priest.Visible && !priest.Hidden,
            $"{label}: Wortham priest is visible InteractiveNPC (found={priest != null}, visible={priest?.Visible}, hidden={priest?.Hidden})");
        if (priest == null) return false;

        ok &= Scenarios.Expect(priest.Conversations.Any(c => c.ConversationSNO == PriestConversation),
            $"{label}: priest offers conversation {PriestConversation} (offered=[{string.Join(",", priest.Conversations.Select(c => c.ConversationSNO))}])");
        ok &= Scenarios.Expect(priest.Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex] == 2 &&
            priest.Attributes[GameAttributes.NPC_Has_Interact_Options, player.PlayerIndex],
            $"{label}: priest has quest icon (2) and interact options (icon={priest.Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex]}, interact={priest.Attributes[GameAttributes.NPC_Has_Interact_Options, player.PlayerIndex]})");

        bot.MoveTo(new Vector3D(priest.Position.X + 3f, priest.Position.Y, priest.Position.Z));
        ok &= Scenarios.Expect(s.WaitUntil(() => priest.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)),
            $"{label}: priest revealed to {bot.Name}");
        if (!ok) return false;

        var beforeTalk = bot.Client.MarkInbox();
        bot.Use(-1, priest);
        var started = s.WaitUntil(() => bot.Client.MessagesAfter(beforeTalk).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == PriestConversation), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(started, $"{label}: clicking priest started conversation {PriestConversation}");
        if (!started) return false;

        ok &= Scenarios.Expect(AdvanceConversation(s, bot, PriestConversation, TimeSpan.FromSeconds(15)),
            $"{label}: conversation {PriestConversation} finished cleanly");
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 65 &&
            bot.Client.MessagesAfter(beforeTalk).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 65 && !m.Failed), TimeSpan.FromSeconds(5)),
            $"{label}: ending {PriestConversation} advanced to 73236/65 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= Scenarios.Expect(!priest.Conversations.Any(c => c.ConversationSNO == PriestConversation) &&
            priest.Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex] == 0,
            $"{label}: priest withdrew {PriestConversation} and cleared quest icon after step 63");
        return ok;
    }

    static bool EnterWortham(Session s, Bot bot, World world, Vector3D pos)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(pos.X, pos.Y, pos.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered trout_townattack"))
            return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        bot.MoveTo(new Vector3D(player.Position.X + 1f, player.Position.Y, player.Position.Z));
        return true;
    }

    static bool KillTarget(Session s, Bot bot, Monster target, string name)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock)
        {
            target.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            target.Attributes.BroadcastChangedIfRevealed();
        }
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!target.Dead && DateTime.UtcNow < deadline)
        {
            if (MovementHelpers.GetDistance(player.Position, target.Position) > 5f)
                bot.MoveTo(new Vector3D(target.Position.X + 3f, target.Position.Y, target.Position.Z));
            if (target.TryGetDynamicID(player, out _))
                bot.Use(player.SkillSet.HotBarSkills[0].SNOSkill, target);
            Thread.Sleep(150);
        }
        return Scenarios.Expect(target.Dead,
            $"{name} died (HP={target.Attributes[GameAttributes.Hitpoints_Cur]:0}, dist={MovementHelpers.GetDistance(player.Position, target.Position):0.0})");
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
