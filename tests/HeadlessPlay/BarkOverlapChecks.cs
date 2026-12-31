using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

// #335: the client stacks a speaker's bubbles, so a speaker's old bark ends before its next line, and nothing else does.
// #435: one speaker at a time. Whoever the hero comes near while spoken to barks after that, not over it.
internal static class BarkOverlapChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    const int Villager = 84536, OutdoorList = 86756, MalachiSno = 141246, MalachiList = 181329;
    const int MayorBark = 136980, OutdoorGossip = 101029, Blessing = 181330;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"bark{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 42, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (first, second) = (s.Bot0, s.Bots[1]);
        var villager = Find(first, Villager, OutdoorList);
        var malachi = Find(first, MalachiSno, MalachiList);
        if (!Scenarios.Expect(villager != null && malachi != null, "the villager by the mayor and Brother Malachi are in town")) return false;
        var start = first.Client.MarkInbox();
        var otherStart = second.Client.MarkInbox();

        // The other hero's bark of the same line stays up through everything the first one does.
        Near(s, second, villager, 9f);
        var ok = Scenarios.Expect(Heard(s, second, otherStart, MayorBark) != null, "the second hero hears the villager");

        Near(s, first, villager, 9f);
        var bark = Heard(s, first, start, MayorBark);
        if (!Scenarios.Expect(bark != null, "the villager barks about the mayor as the first hero comes near")) return false;

        // An end trigger of the bark still runs when a click cuts it off.
        var ran = new Counted();
        s.Game.QuestProgress.QuestTriggers[MayorBark] = new QuestRegistry.QuestTrigger
        {
            TriggerType = QuestStepObjectiveType.HadConversation, Count = 1, QuestEvent = ran
        };
        var mark = first.Client.MarkInbox();
        first.Use(-1, villager);
        var gossip = Heard(s, first, mark, OutdoorGossip);
        s.Game.QuestProgress.QuestTriggers.Remove(MayorBark);
        ok &= Scenarios.Expect(gossip != null, "clicking her makes her gossip");
        ok &= Scenarios.Expect(EndedBefore(first, start, bark, gossip), "her bark's bubble is closed before the gossip opens");
        ok &= Scenarios.Expect(!first.Player.Conversations.IsOpen(MayorBark), "the bark is over on the server");
        ok &= Scenarios.Expect(ran.Times == 1, $"the bark's end trigger ran once ({ran.Times})");
        ok &= Scenarios.Expect(second.Player.Conversations.IsOpen(MayorBark) && !Stopped(second, otherStart).Any(),
            "the other hero's bubble stays up");

        // Quick repeated clicks don't restart or stack the line.
        mark = first.Client.MarkInbox();
        for (var click = 0; click < 4; click++) first.Use(-1, villager);
        Thread.Sleep(700);
        ok &= Scenarios.Expect(!Played(first, mark).Any() && !Stopped(first, mark).Any(), "four more clicks leave the gossip as it is");

        // The hero walks up to Malachi while the villager still talks, and then stands there.
        Near(s, first, malachi, 9f);
        ok &= Scenarios.Expect(first.Player.Conversations.IsOpen(OutdoorGossip) && !Stopped(first, start).Contains(gossip!.PlayLineParams.Id),
            "the villager talks on as the hero walks up to Malachi");
        s.WaitUntil(() => HeardFrom(first, start, malachi) != null, TimeSpan.FromSeconds(25));
        var prophecy = HeardFrom(first, start, malachi);
        if (!Scenarios.Expect(prophecy != null, "Malachi barks although the hero no longer moves")) return false;
        ok &= Scenarios.Expect(StoppedBefore(first, start, gossip, prophecy), "he waits until the villager is done");

        mark = first.Client.MarkInbox();
        first.Use(-1, malachi);
        var blessing = Heard(s, first, mark, Blessing);
        ok &= Scenarios.Expect(blessing != null, "clicking Malachi opens his dialog box");
        ok &= Scenarios.Expect(EndedBefore(first, start, prophecy, blessing), "his bubble is closed before the dialog opens");
        ok &= Scenarios.Expect(!first.Player.Conversations.IsOpen(prophecy.PlayLineParams.SNOConversation), "his bark is over on the server");

        // Neither a second click nor another bark of his cuts the dialog.
        mark = first.Client.MarkInbox();
        first.Use(-1, malachi);
        Thread.Sleep(500);
        ok &= Scenarios.Expect(first.Player.Conversations.IsOpen(Blessing) && !Stopped(first, mark).Contains(blessing!.PlayLineParams.Id),
            "a second click leaves the dialog open");
        first.Player.Conversations.StartConversation(MayorBark, malachi);
        ok &= Scenarios.Expect(first.Player.Conversations.IsOpen(Blessing), "a later line of another conversation doesn't close a dialog");

        // A hero who meets him while he is already talking to them gets no bubble next to the dialog box.
        s.WaitUntil(() => !second.Player.Conversations.IsOpen(MayorBark), TimeSpan.FromSeconds(20));
        second.Player.Conversations.StartConversation(Blessing, malachi);
        mark = second.Client.MarkInbox();
        Near(s, second, malachi, 9f);
        Thread.Sleep(1000);
        ok &= Scenarios.Expect(second.Player.Conversations.IsOpen(Blessing) && !Played(second, mark).Any(l => l.ActorID == Id(second, malachi) && l.PlayLineParams.SNOConversation != Blessing),
            "he doesn't bark over his own dialog");
        return ok;
    }

    sealed class Counted : QuestEvent
    {
        public int Times;
        public Counted() : base(0) { }
        public override void Execute(DiIiS_NA.GameServer.GSSystem.MapSystem.World world) => Times++;
    }

    static InteractiveNPC Find(Bot bot, int sno, int list) =>
        bot.Player.World.GetActorsBySNO((ActorSno)sno).OfType<InteractiveNPC>().FirstOrDefault(n => n.Visible && !n.Hidden &&
            n.Tags.ContainsKey(MarkerKeys.ConversationList) && n.Tags[MarkerKeys.ConversationList].Id == list);

    static void Near(Session s, Bot bot, InteractiveNPC npc, float distance)
    {
        bot.Player.Teleport(new Vector3D(npc.Position.X + distance, npc.Position.Y, npc.Position.Z));
        s.WaitUntil(() => npc.TryGetDynamicID(bot.Player, out _), Wait);
        bot.MoveTo(new Vector3D(npc.Position.X + distance - 1f, npc.Position.Y, npc.Position.Z));
    }

    static uint Id(Bot bot, InteractiveNPC npc) => npc.TryGetDynamicID(bot.Player, out var id) ? id : 0;

    static IEnumerable<PlayConvLineMessage> Played(Bot bot, GameMessage mark) => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>();

    static IEnumerable<int> Stopped(Bot bot, GameMessage mark) =>
        bot.Client.MessagesAfter(mark).OfType<StopConvLineMessage>().Select(m => m.PlayLineParamsId);

    static PlayConvLineMessage Heard(Session s, Bot bot, GameMessage mark, int conversation)
    {
        s.WaitUntil(() => Played(bot, mark).Any(l => l.PlayLineParams.SNOConversation == conversation), Wait);
        return Played(bot, mark).FirstOrDefault(l => l.PlayLineParams.SNOConversation == conversation);
    }

    static PlayConvLineMessage HeardFrom(Bot bot, GameMessage mark, InteractiveNPC npc) =>
        Played(bot, mark).FirstOrDefault(l => l.ActorID == Id(bot, npc));

    static bool StoppedBefore(Bot bot, GameMessage mark, PlayConvLineMessage old, PlayConvLineMessage next)
    {
        var messages = bot.Client.MessagesAfter(mark).ToList();
        var stop = messages.FindIndex(m => m is StopConvLineMessage x && x.PlayLineParamsId == old.PlayLineParams.Id);
        return stop >= 0 && stop < messages.IndexOf(next);
    }

    static bool EndedBefore(Bot bot, GameMessage mark, PlayConvLineMessage old, PlayConvLineMessage next)
    {
        if (next == null) return false;
        var messages = bot.Client.MessagesAfter(mark).ToList();
        var stop = messages.FindIndex(m => m is StopConvLineMessage { Interrupt: true } x && x.PlayLineParamsId == old.PlayLineParams.Id);
        return stop >= 0 && stop < messages.IndexOf(next);
    }
}
