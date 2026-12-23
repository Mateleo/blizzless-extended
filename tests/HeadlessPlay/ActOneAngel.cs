using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneAngel
{
    const int Quest = 72801;
    const int QueenConversation = 103388;
    static readonly HashSet<int> MarkerHashes = Enumerable.Range(0, 8)
        .Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();

    public static bool Run(Options o) =>
        PrisonersLive(o) & PrisonersStep17Resume(o) & PrisonersStep19Resume(o);

    static bool PrisonersLive(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"ang{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 34, level: 34);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var world = s.Game.GetWorld(WorldSno.trdun_jail_level01);
        if (!EnterJail(s, bot, world)) return false;

        var ok = true;
        var queen = world.GetActorBySNO(ActorSno._ghost_queen_leoric) as InteractiveNPC;
        ok &= Scenarios.Expect(queen != null && queen.Visible && !queen.Hidden,
            $"Queen Asylla visible in trdun_jail_level01 (found={queen != null}, visible={queen?.Visible})");
        if (queen == null) return false;

        // Moved again until she shows: a move right after the loading screen can be dropped.
        var revealed = false;
        for (var tries = 0; tries < 10 && !revealed; tries++)
        {
            bot.MoveTo(new Vector3D(queen.Position.X + 3f + tries % 2, queen.Position.Y, queen.Position.Z));
            revealed = s.WaitUntil(() => queen.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(2));
        }
        ok &= Scenarios.Expect(revealed, "Queen Asylla revealed");
        if (!ok) return false;

        var beforeTalk = bot.Client.MarkInbox();
        bot.Use(-1, queen);
        var started = s.WaitUntil(() => bot.Client.MessagesAfter(beforeTalk).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == QueenConversation), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(started, $"clicking Queen Asylla started conversation {QueenConversation}");
        if (!started) return false;

        ok &= Scenarios.Expect(AdvanceConversation(bot, QueenConversation, TimeSpan.FromSeconds(15)),
            $"conversation {QueenConversation} finished cleanly");
        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 17 &&
            bot.Client.MessagesAfter(beforeTalk).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 17 && !m.Failed), TimeSpan.FromSeconds(5)),
            $"ending {QueenConversation} opened 72801/17 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!ok) return false;

        return VerifySixPrisoners(s, bot, world, "live 72801/17");
    }

    static bool PrisonersStep17Resume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"ar17{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 17, level: 34);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 17,
            $"resumed save opens at 72801/17 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        var world = s.Game.GetWorld(WorldSno.trdun_jail_level01);
        if (!EnterJail(s, bot, world)) return false;

        return ok & VerifySixPrisoners(s, bot, world, "resumed 72801/17");
    }

    static bool PrisonersStep19Resume(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"ar19{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 19, level: 34);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19,
            $"resumed save opens at 72801/19 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        var world = s.Game.GetWorld(WorldSno.trdun_jail_level01);
        if (!EnterJail(s, bot, world)) return false;

        ok &= Scenarios.Expect(s.WaitUntil(() => world.GetActorsBySNO(ActorSno._gravedigger_warden)
            .OfType<Monster>().Any(m => !m.Dead), TimeSpan.FromSeconds(5)),
            "resumed 72801/19 spawned Warden");
        var stray = world.GetActorsBySNO(ActorSno._ghost_jail_prisoner).Count;
        ok &= Scenarios.Expect(stray == 0,
            $"resumed 72801/19 did not spawn stray _ghost_jail_prisoner actors (got {stray})");
        return ok;
    }

    static bool VerifySixPrisoners(Session s, Bot bot, World world, string label)
    {
        var ok = true;
        var spawned = s.WaitUntil(() => world.GetActorsBySNO(ActorSno._ghost_jail_prisoner).Count == 6,
            TimeSpan.FromSeconds(5));
        var prisoners = world.GetActorsBySNO(ActorSno._ghost_jail_prisoner).ToList();
        ok &= Scenarios.Expect(spawned && prisoners.Count == 6,
            $"{label}: expected 6 _ghost_jail_prisoner actors (got {prisoners.Count})");
        if (prisoners.Count != 6) return false;

        var distinctSpots = prisoners.Select(p => ((int)MathF.Round(p.Position.X), (int)MathF.Round(p.Position.Y))).Distinct().Count();
        ok &= Scenarios.Expect(distinctSpots == 6,
            $"{label}: 6 prisoners at 6 distinct positions (got {distinctSpots} distinct)");

        List<Vector3D> markers = null;
        ok &= Scenarios.Expect(s.WaitUntil(() =>
            (markers = ActiveMarkers(bot, world.GlobalID)).Count == 6 &&
            prisoners.All(p => Marked(markers, p)), TimeSpan.FromSeconds(5)),
            $"{label}: all 6 prisoners have active minimap quest markers (got {markers?.Count ?? 0})");

        // An untracked prisoner spawned outside step 17's SpawnSouls must not increment the counter.
        Actor untracked;
        lock (s.Game.UpdateLock)
            untracked = world.SpawnMonster(ActorSno._ghost_jail_prisoner, new Vector3D(bot.Player.Position.X + 2f, bot.Player.Position.Y, bot.Player.Position.Z));
        if (untracked != null && s.WaitUntil(() => untracked.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)))
        {
            var beforeUntracked = bot.Client.MarkInbox();
            bot.Use(-1, untracked);
            Thread.Sleep(250);
            var untrackedCounters = bot.Client.MessagesAfter(beforeUntracked).OfType<QuestCounterMessage>()
                .Where(m => m.snoQuest == Quest && m.StepID == 17).ToList();
            ok &= Scenarios.Expect(untrackedCounters.Count == 0 && s.Game.CurrentStep == 17,
                $"{label}: untracked _ghost_jail_prisoner did not count (counters={untrackedCounters.Count}, step={s.Game.CurrentStep})");
        }

        for (int i = 0; i < prisoners.Count; i++)
        {
            var prisoner = prisoners[i];
            var expected = i + 1;
            var expectedChecked = expected == 6 ? 1 : 0;

            MoveNear(s, bot, prisoner);
            if (!Scenarios.Expect(s.WaitUntil(() => prisoner.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)),
                    $"{label}: prisoner #{expected} revealed"))
                return false;

            var beforeUse = bot.Client.MarkInbox();
            bot.Use(-1, prisoner);

            var gotCounter = s.WaitUntil(() => bot.Client.MessagesAfter(beforeUse).OfType<QuestCounterMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 17 && m.TaskIndex == 0 &&
                    m.Counter == expected && m.Checked == expectedChecked), TimeSpan.FromSeconds(5));
            var counters = bot.Client.MessagesAfter(beforeUse).OfType<QuestCounterMessage>()
                .Where(m => m.snoQuest == Quest && m.StepID == 17).ToList();
            ok &= Scenarios.Expect(gotCounter && counters.Count == 1,
                $"{label}: prisoner #{expected} sent 1 QuestCounterMessage(TaskIndex=0, Counter={expected}, Checked={expectedChecked}) (got {counters.Count}, step={s.Game.CurrentStep})");
            ok &= Scenarios.Expect(prisoner.Attributes[GameAttributes.Disabled] && prisoner.Attributes[GameAttributes.Gizmo_Has_Been_Operated],
                $"{label}: prisoner #{expected} marked Disabled and Gizmo_Has_Been_Operated");

            if (expected < 6)
            {
                var remaining = prisoners.Skip(expected).ToList();
                var freed = prisoners.Take(expected).ToList();
                ok &= Scenarios.Expect(s.WaitUntil(() =>
                    (markers = ActiveMarkers(bot, world.GlobalID)).Count == remaining.Count &&
                    remaining.All(p => Marked(markers, p)) &&
                    freed.All(p => !Marked(markers, p)), TimeSpan.FromSeconds(5)),
                    $"{label}: after {expected}/6, minimap keeps {remaining.Count} markers and clears freed prisoner #{expected} (got {markers?.Count ?? 0})");

                ok &= Scenarios.Expect(s.Game.CurrentStep == 17,
                    $"{label}: step 17 stays open after {expected}/6 prisoners (step={s.Game.CurrentStep})");

                var beforeRetry = bot.Client.MarkInbox();
                bot.Use(-1, prisoner);
                Thread.Sleep(250);
                var retryCounters = bot.Client.MessagesAfter(beforeRetry).OfType<QuestCounterMessage>()
                    .Where(m => m.snoQuest == Quest && m.StepID == 17).ToList();
                ok &= Scenarios.Expect(retryCounters.Count == 0 && s.Game.CurrentStep == 17,
                    $"{label}: re-clicking freed prisoner #{expected} did not count again (counters={retryCounters.Count}, step={s.Game.CurrentStep})");
            }
            if (!ok) return false;
        }

        ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19 &&
            bot.Client.Inbox.OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 19 && !m.Failed), TimeSpan.FromSeconds(5)),
            $"{label}: 6th prisoner advanced to 72801/19 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        ok &= Scenarios.Expect(s.WaitUntil(() => world.GetActorsBySNO(ActorSno._gravedigger_warden)
            .OfType<Monster>().Any(m => !m.Dead), TimeSpan.FromSeconds(5)),
            $"{label}: Warden spawned on step 19");
        return ok;
    }

    static List<Vector3D> ActiveMarkers(Bot bot, uint worldId)
    {
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (MarkerHashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).Select(m => m.Place.Position).ToList();
    }

    static bool Marked(List<Vector3D> markers, Actor actor) =>
        markers.Any(p => MovementHelpers.GetDistance(p, actor.Position) < 1f);

    static bool EnterJail(Session s, Bot bot, World world)
    {
        var player = bot.Player;
        var start = world.StartingPoints.FirstOrDefault()?.Position ?? new Vector3D(100f, 100f, 0.1f);
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(start.X, start.Y, start.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered trdun_jail_level01"))
            return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        bot.MoveTo(new Vector3D(player.Position.X + 1f, player.Position.Y, player.Position.Z));
        return true;
    }

    static void MoveNear(Session s, Bot bot, Actor target)
    {
        var player = bot.Player;
        if (MovementHelpers.GetDistance(player.Position, target.Position) <= 8f) return;
        lock (s.Game.UpdateLock)
        {
            var spot = target.World.NearestWalkable(target.Position.X + 3f, target.Position.Y, target.Position.Z, 15f)
                ?? new Vector3D(target.Position.X + 3f, target.Position.Y, target.Position.Z);
            player.ArriveAt(target.World, spot);
        }
        bot.MoveTo(new Vector3D(player.Position.X + 0.5f, player.Position.Y, player.Position.Z));
    }

    static bool AdvanceConversation(Bot bot, int convSno, TimeSpan timeout)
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
