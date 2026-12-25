using System.Text.RegularExpressions;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

// #389: the followers at a camp fire and Tyrael and Lorath in a hub talk to each other as a hero comes within the reach of
// their trigger (the marker's, or else the 30 yards of its type), about something else each time.
internal static class BanterChecks
{
    private const int Visits = 5;

    private static readonly (WorldSno World, int Fires, bool Hub)[] Towns =
    {
        (WorldSno.x1_tristram_adventure_mode_hub, 1, true), (WorldSno.caout_refugeecamp, 1, true), (WorldSno.a3dun_hub_keep, 1, true),
        (WorldSno.a4dun_heaven_hub_keep, 2, false), (WorldSno.x1_westmarch_hub, 1, true)
    };

    private static readonly (int Act, int Quest, int Step, WorldSno Town)[] Story =
    {
        (0, 72061, -1, WorldSno.trout_town), (100, 57335, 34, WorldSno.caout_refugeecamp), (200, 93595, -1, WorldSno.a3dun_hub_keep),
        (300, 112498, 15, WorldSno.a4dun_heaven_hub_keep), (400, 257120, -1, WorldSno.x1_westmarch_hub)
    };

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var (act, quest, step, town) in Story)
            using (var s = Start(o, act, quest, step))
                ok &= Town(s, new(), town, Towns.First(t => t.World == town || town == WorldSno.trout_town).Fires, false, $"Act {act / 100 + 1}");
        var told = new HashSet<int>();
        using (var s = Start(o, 3000, -1, -1))
            foreach (var (world, fires, hub) in Towns)
                ok &= Town(s, told, world, fires, hub, "Adventure Mode");
        return ok;
    }

    static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"ban{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return s;
    }

    static bool Town(Session s, HashSet<int> told, WorldSno sno, int fires, bool hub, string where)
    {
        var world = s.Game.GetWorld(sno);
        var player = s.Bot0.Player;
        if (player.World != world)
        {
            player.ChangeWorld(world, world.StartingPoints.First().Position);
            s.Bot0.CompleteLoad();
        }
        var triggers = world.Actors.Values.Where(a => a.SNO is ActorSno._campfiretrigger or ActorSno._x1_adventuremode_hubbantertrigger).ToList();
        var ok = Scenarios.Expect(triggers.Count == fires + (hub ? 1 : 0), $"{where}, {sno}: {triggers.Count} banter triggers");
        foreach (var trigger in triggers)
        {
            var speakers = trigger.GetActorsInRange(trigger.Position, 30f).Where(a => trigger.SNO == ActorSno._campfiretrigger
                ? a.SNO is ActorSno._templar or ActorSno._scoundrel or ActorSno._enchantress
                : a.SNO is ActorSno._tyrael_heaven or ActorSno._x1_adventuremode_lorathnahr).ToList();
            var place = $"{where}, {sno} {trigger.SNO}";
            if (world.SNO == WorldSno.trout_town)
            {
                player.HirelingTemplarUnlocked = true;
                ok &= Place(s, told, trigger, speakers.Where(a => a.SNO == ActorSno._templar).ToList(), place + " with the Templar alone");
            }
            player.HirelingTemplarUnlocked = player.HirelingScoundrelUnlocked = player.HirelingEnchantressUnlocked = true;
            ok &= Place(s, told, world.Actors.Values.First(a => a.SNO == trigger.SNO && a.Position == trigger.Position), speakers, place);
        }
        return ok;
    }

    static bool Place(Session s, HashSet<int> told, Actor trigger, List<Actor> speakers, string where)
    {
        var bot = s.Bot0;
        var spot = trigger.Position;
        var reach = trigger.Tags.ContainsKey(MarkerKeys.TriggerDistance) ? trigger.Tags[MarkerKeys.TriggerDistance] : trigger.ActorData.TagMap[ActorKeys.TriggerDistance];
        var ok = Scenarios.Expect(reach is > 14f and <= 30f, $"{where}: reaches {reach} yards");
        Vector3D At(float yards) => new(spot.X + yards, spot.Y, spot.Z);
        // A hero can arrive in town within reach, and have heard them already.
        bot.Player.Teleport(At(reach + 30f));
        trigger = Renew(trigger);
        foreach (var speaker in speakers) speaker.Reveal(bot.Player);
        var mark = bot.Client.MarkInbox();
        for (var yards = reach + 15f; yards >= reach + 2f; yards -= 3f) { bot.MoveTo(At(yards)); Thread.Sleep(40); }
        Thread.Sleep(300);
        ok &= Scenarios.Expect(!Banter(bot, mark, trigger).Any(), $"{where}: silent for a hero just out of reach");

        var heard = new List<int>();
        for (var visit = 0; visit < Visits; visit++)
        {
            if (visit > 0) trigger = Renew(trigger);
            mark = bot.Client.MarkInbox();
            for (var yards = reach + 2f; yards >= reach - 4f; yards -= 3f) { bot.MoveTo(At(yards)); Thread.Sleep(40); }
            if (speakers.Count == 0)
            {
                Thread.Sleep(300);
                return ok & Scenarios.Expect(!Banter(bot, mark, trigger).Any(), $"{where}: nobody is there to talk");
            }
            s.WaitUntil(() => Banter(bot, mark, trigger).Any(), TimeSpan.FromSeconds(2));
            var line = Banter(bot, mark, trigger).FirstOrDefault();
            if (!Scenarios.Expect(line != null, $"{where}: they talk as the hero comes within reach, visit {visit + 1} ({string.Join(", ", speakers.Select(a => a.SNO))})")) return false;
            var talk = line.PlayLineParams.SNOConversation;
            heard.Add(talk);
            var data = Data(talk);
            var missing = new[] { data.SNOPrimaryNpc, data.SNOAltNpc1, data.SNOAltNpc2 }.Where(npc => npc > 0 && speakers.All(a => (int)a.SNO != npc)).ToList();
            ok &= Scenarios.Expect(missing.Count == 0, $"{where}: everyone {Name(talk)} needs is there (missing {string.Join(", ", missing)})");
            ok &= Scenarios.Expect(speakers.Any(a => a.TryGetDynamicID(bot.Player, out var id) && id == line.ActorID), $"{where}: one of them says the first line of {Name(talk)}");
            bot.Player.Conversations.Stop(talk);
            s.WaitUntil(() => !bot.Player.Conversations.IsOpen(talk), TimeSpan.FromSeconds(2));
            bot.MoveTo(At(reach + 15f));
            Thread.Sleep(60);
        }
        Log.Info($"{where}: {string.Join(", ", heard.Select(Name))}");
        var hubTalk = trigger.SNO != ActorSno._campfiretrigger;
        ok &= Scenarios.Expect(heard.Distinct().Count() == (hubTalk ? 1 : Visits), $"{where}: {heard.Distinct().Count()} different talks in {Visits} visits");
        foreach (var talk in heard)
        {
            var before = MPQStorage.Data.Assets[SNOGroup.Conversation].Values.Where(a => a.Data is Conversation c && c.snoConvUnlocks.Contains(talk) &&
                IsBanter(a.SNOId, trigger)).Select(a => a.SNOId).ToList();
            ok &= Scenarios.Expect(before.Count == 0 || before.Any(told.Contains), $"{where}: {Name(talk)} waits for the talk before it");
            told.Add(talk);
        }
        return ok;
    }

    // The same placement without the 15 minutes its last talk leaves it silent for.
    static Actor Renew(Actor trigger)
    {
        var (world, spot) = (trigger.World, trigger.Position);
        var next = ActorFactory.Create(world, trigger.SNO, trigger.Tags);
        trigger.Destroy();
        next.AdjustPosition = false;
        next.EnterWorld(spot);
        return next;
    }

    static Conversation Data(int talk) => (Conversation)MPQStorage.Data.Assets[SNOGroup.Conversation][talk].Data;
    static string Name(int talk) => MPQStorage.Data.Assets[SNOGroup.Conversation][talk].Name;

    static bool IsBanter(int talk, Actor trigger) => Regex.IsMatch(Name(talk),
        trigger.SNO == ActorSno._campfiretrigger ? "^(X1_)?Fol_(TP_SC|EN_TP|EN_SC|All|TP|SC|EN)_Camp_" : "^x1_AdventureMode_HoradrimBanter", RegexOptions.IgnoreCase);

    static IEnumerable<PlayConvLineMessage> Banter(Bot bot, GameMessage mark, Actor trigger) =>
        bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().Where(l => IsBanter(l.PlayLineParams.SNOConversation, trigger));
}
