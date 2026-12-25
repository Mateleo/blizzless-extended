using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

// #362: a line with its own text for women ("... at the hands of a chosen woman") lasts its full time for a heroine too.
internal static class BarkLengthChecks
{
    const int ShatteredCrown = 72221, MalachiSno = 141246, Prophecy = 141266;
    // The data's enUS times of that line, in ticks.
    const int MaleTicks = 685, FemaleTicks = 658;

    public static bool Run(Options o)
    {
        var ok = Prophecies(o);
        var bad = new List<string>();
        foreach (var asset in MPQStorage.Data.Assets[SNOGroup.Conversation].Values)
            if (asset.Data is Conversation conversation)
                foreach (var line in Lines(conversation.RootTreeNodes))
                    for (var slot = 0; slot < 14; slot++)
                    {
                        var (voice, gender) = (slot / 2, slot % 2);
                        var timed = line.ChildNodes.Any(c => (c.ClassFilter == voice || c.ClassFilter == -1) && c.CompressedDisplayTimes[2].Languages[slot] > 0);
                        if (timed && line.DisplayTime(2, voice, gender) <= 1) bad.Add($"{asset.SNOId} line {line.LineID} for {voice}/{gender}");
                    }
        return ok & Scenarios.Expect(bad.Count == 0, $"every line with a time for a hero lasts that time ({bad.Count} don't: {string.Join("; ", bad.Take(5))})");
    }

    static bool Prophecies(Options o)
    {
        var prefix = $"barklen{Guid.NewGuid():N}";
        using var s = new Session(o, new List<DiIiS_NA.LoginServer.Toons.Toon>
        {
            HostSetup.EnsureToon(o, 0, "Wizard", prefix), HostSetup.EnsureToon(o, 1, "Wizard", prefix, female: true)
        }, act: 0, quest: ShatteredCrown, step: -1, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = true;
        foreach (var (bot, who, ticks) in new[] { (s.Bot0, "a hero", MaleTicks), (s.Bots[1], "a heroine", FemaleTicks) })
        {
            var malachi = bot.Player.World.GetActorsBySNO((ActorSno)MalachiSno).FirstOrDefault(a => a.Visible && !a.Hidden);
            if (!Scenarios.Expect(malachi != null, "Brother Malachi is in town")) return false;
            var mark = bot.Client.MarkInbox();
            bot.Player.Teleport(new Vector3D(malachi.Position.X + 9f, malachi.Position.Y, malachi.Position.Z));
            s.WaitUntil(() => malachi.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5));
            bot.MoveTo(new Vector3D(malachi.Position.X + 8f, malachi.Position.Y, malachi.Position.Z));

            PlayConvLineMessage Bark() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .FirstOrDefault(l => l.PlayLineParams.SNOConversation == Prophecy);
            s.WaitUntil(() => Bark() != null, TimeSpan.FromSeconds(5));
            var bark = Bark();
            if (!Scenarios.Expect(bark != null, $"Malachi barks his prophecy to {who}")) return false;
            Thread.Sleep(3000);
            var cut = bot.Client.MessagesAfter(mark).OfType<StopConvLineMessage>().Any(m => m.PlayLineParamsId == bark.PlayLineParams.Id);
            ok &= Scenarios.Expect(!cut && bot.Player.Conversations.IsOpen(Prophecy), $"his bubble is still up for {who} after 3 s");
            ok &= Scenarios.Expect(bark.Duration == ticks, $"the line lasts {ticks} ticks for {who} ({bark.Duration})");
        }
        return ok;
    }

    static IEnumerable<ConversationTreeNode> Lines(IEnumerable<ConversationTreeNode> nodes) => (nodes ?? []).SelectMany(n =>
        (n.ChildNodes?.Any(c => c.ConvNodeType == 5) == true ? [n] : Enumerable.Empty<ConversationTreeNode>())
            .Concat(Lines(n.ChildNodes)).Concat(Lines(n.TrueNodes)).Concat(Lines(n.FalseNodes)));
}
