using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

// #366: NPCs move their hands while they talk, as filmed on retail (Leah in the inn and in Adria's cellar, Cain in town).
internal static class GestureChecks
{
    const int LeahAboutTristram = 72416, LeahAndHero = 167088;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"talk{Guid.NewGuid():N}"), act: 0, quest: 72095, step: 47, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var cellar = s.Game.GetWorld(WorldSno.trout_adriascellar);
        var leah = cellar.GetActorsBySNO(ActorSno._leah_adriacellar).First(a => a.Visible && !a.Hidden);
        lock (s.Game.UpdateLock) bot.Player.ArriveAt(cellar, new Vector3D(leah.Position.X + 5f, leah.Position.Y, leah.Position.Z));
        bot.MoveTo(new Vector3D(leah.Position.X + 4f, leah.Position.Y, leah.Position.Z));
        var ok = Scenarios.Expect(s.WaitUntil(() => leah.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(10)), "Leah is there to talk");

        List<object> Said(int conversation, int seconds)
        {
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) bot.Player.Conversations.StartConversation(conversation, leah);
            Thread.Sleep(TimeSpan.FromSeconds(seconds));
            lock (s.Game.UpdateLock) bot.Player.Conversations.StopAll();
            Thread.Sleep(300);
            var id = leah.DynamicID(bot.Player);
            var seen = bot.Client.MessagesAfter(mark).Where(m => m is PlayConvLineMessage || m is PlayAnimationMessage a && a.ActorID == id || m is SetIdleAnimationMessage i && i.ActorID == id).Cast<object>().ToList();
            return seen;
        }
        static string Show(IEnumerable<object> seen) => string.Join(", ", seen.Select(m => m switch
        {
            PlayAnimationMessage a => ((AnimationSno)a.tAnim[0].AnimationSNO).ToString(),
            SetIdleAnimationMessage i => $"idle 0x{i.AnimationSNO:x}",
            _ => $"line {((PlayConvLineMessage)m).PlayLineParams.LineID}",
        }));
        static bool Idles(object m, TagKeyInt tag) => m is SetIdleAnimationMessage i && i.AnimationSNO == tag.ID;

        var seen = Said(LeahAboutTristram, 3);
        ok &= Scenarios.Expect(seen.Any(m => Idles(m, AnimationSetKeys.Talk)), $"she idles on her talk animation as she speaks ({Show(seen)})");
        var gesture = seen.OfType<PlayAnimationMessage>().FirstOrDefault()?.tAnim[0];
        ok &= Scenarios.Expect(gesture is { Duration: > 0, AnimationSNO: (int)AnimationSno.leah_emote_talk }, "and plays the animation her line names, once");
        ok &= Scenarios.Expect(Idles(seen[^1], AnimationSetKeys.Idle), "and is back on her own idle when the talk is over");

        seen = Said(LeahAndHero, 8);
        var hers = seen.FindIndex(m => m is PlayConvLineMessage l && l.ActorID == leah.DynamicID(bot.Player));
        ok &= Scenarios.Expect(hers > 0 && seen.Take(hers).All(m => m is PlayConvLineMessage) && seen.Count > hers + 2 && Idles(seen[hers + 1], AnimationSetKeys.Talk) &&
            seen[hers + 2] is PlayAnimationMessage { tAnim: [{ AnimationSNO: (int)AnimationSno.leah_town_talk_01, PermutationIndex: 0 }] },
            $"she keeps still while the hero speaks and puts her hand to her hair as she answers ({Show(seen)})");

        lock (s.Game.UpdateLock) leah.MoveScripted(new Vector3D(leah.Position.X - 6f, leah.Position.Y, leah.Position.Z), 0f, 0.01f);
        seen = Said(LeahAboutTristram, 3);
        ok &= Scenarios.Expect(!seen.Any(m => m is PlayAnimationMessage), $"no gesture on a walk ({Show(seen)})");
        return ok & Coverage();
    }

    // Every line of the game data that names an animation: how many of their speakers' sets have it.
    static bool Coverage()
    {
        var data = MPQStorage.Data.Assets;
        AnimSet SetOf(int actor) => data[SNOGroup.Actor].TryGetValue(actor, out var a) && a.Data is ActorData d &&
            data[SNOGroup.AnimSet].TryGetValue(d.AnimSetSNO, out var set) ? set.Data as AnimSet : null;
        int named = 0, found = 0, talkers = 0, speakers = 0;
        foreach (var conversation in data[SNOGroup.Conversation].Values.Select(c => c.Data).OfType<Conversation>())
        {
            if (SetOf(conversation.SNOPrimaryNpc) is not { } set) continue;
            speakers++;
            if (set.TagExists((AnimationTags)AnimationSetKeys.Talk.ID)) talkers++;
            foreach (var line in conversation.RootTreeNodes.Where(n => n.LineSpeaker == Speaker.PrimaryNPC && n.AnimationTag != -1))
            {
                named++;
                if (set.TagExists((AnimationTags)line.AnimationTag)) found++;
            }
        }
        return Scenarios.Expect(found > 700 && talkers > 0, $"{found} of the {named} lines that name an animation have it in their speaker's set; {talkers} of {speakers} conversations have a speaker with a talk animation");
    }
}
