using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using Shopkeeper = DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Vendor;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Trade;

namespace HeadlessPlay;

// #399: the town vendors call out their new goods and greet the hero, Act II's freed Iron Wolves say their lines, and Tyrael
// has his topics in the Adventure Mode hubs and in Pandemonium. Their lists were missing or empty.
internal static class TownListChecks
{
    private const int Bounties = 371237, HoradrimReborn = 371255, NewCause = 367567, Kadala = 367991, KeepingWatch = 368021;
    private const int AboutPandemonium = 279249, Disappearance = 280320, Fortress = 288314;

    // Lists no conversation of the client can be matched to: the Act II miner's callouts, and what the caged Templar says.
    private static readonly int[] Unknown = { 378193, 104412 };

    private sealed record Npc(ActorSno Sno, int[] Calls, int Greeting);

    private static readonly Npc
        TristramCollector = new(ActorSno._a1_uniquevendor_collector_intown_01, new[] { 210888, 211391 }, 177835),
        TristramFence = new(ActorSno._a1_uniquevendor_fence_intown_01, new[] { 211395, 210884 }, 177849),
        TristramMiner = new(ActorSno._a1_uniquevendor_miner_intown_01, new[] { 211399, 210879 }, 177856),
        CampPeddler = new(ActorSno._a2_uniquevendor_peddler_intown_01, new[] { 211419, 211252 }, 180862),
        CampFence = new(ActorSno._a2_uniquevendor_fence_intown_01, new[] { 211975, 211971 }, 180867),
        CaldeumCollector = new(ActorSno._a2_uniquevendor_collector_intown_01, new[] { 211411, 210892 }, 180872),
        CaldeumMiner = new(ActorSno._a2_uniquevendor_miner_intown_01, Array.Empty<int>(), 180879),
        KeepCollector = new(ActorSno._a3_uniquevendor_collector_intown_01, new[] { 211423, 211258 }, 182020),
        KeepFence = new(ActorSno._a3_uniquevendor_fence_intown_01, new[] { 211428, 211263 }, 182014),
        KeepMiner = new(ActorSno._a3_uniquevendor_miner_intown_01, new[] { 211432, 211267 }, 182025),
        HeavenCollector = new(ActorSno._a4_uniquevendor_collector_intown_01, new[] { 211436 }, 182020),
        HeavenFence = new(ActorSno._a4_uniquevendor_fence_intown_01, new[] { 211443 }, 182014),
        HeavenMiner = new(ActorSno._a4_uniquevendor_miner_intown_01, new[] { 211447 }, 182025),
        WestmarchCollector = new(ActorSno._x1_a5_uniquevendor_collector, Array.Empty<int>(), 309797),
        WestmarchFence = new(ActorSno._x1_a5_uniquevendor_fence, Array.Empty<int>(), 309820),
        WestmarchMiner = new(ActorSno._x1_a5_uniquevendor_miner, Array.Empty<int>(), 309840),
        WestmarchInnkeeper = new(ActorSno._x1_a5_uniquevendor_innkeeper, Array.Empty<int>(), 309716);

    private static readonly (int Act, int Quest, int Step, WorldSno World, Npc[] Npcs)[] Story =
    {
        (0, 87700, 50, WorldSno.trout_town, new[] { TristramFence, TristramMiner with { Calls = Array.Empty<int>() } }),
        (0, 72221, 43, WorldSno.trout_town, new[] { TristramCollector, TristramFence, TristramMiner }),
        (100, 57335, 34, WorldSno.caout_refugeecamp, new[] { CampPeddler, CampFence }),
        (100, 57331, 1, WorldSno.caout_town, new[] { CaldeumCollector, CaldeumMiner }),
        (200, 93595, -1, WorldSno.a3dun_hub_keep, new[] { KeepCollector, KeepFence, KeepMiner }),
        (300, 112498, 15, WorldSno.a4dun_heaven_hub_keep, new[] { HeavenCollector, HeavenFence, HeavenMiner }),
        (400, 273408, 8, WorldSno.x1_westmarch_hub, new[] { WestmarchCollector, WestmarchFence, WestmarchMiner, WestmarchInnkeeper })
    };

    private static readonly (WorldSno World, Npc[] Npcs, int TurnIn)[] Hubs =
    {
        (WorldSno.x1_tristram_adventure_mode_hub, new[] { TristramCollector, TristramFence, TristramMiner }, 356988),
        (WorldSno.caout_refugeecamp, new[] { CampPeddler, CampFence }, 356994),
        (WorldSno.a3dun_hub_keep, new[] { HeavenCollector, HeavenFence, HeavenMiner }, 356996),
        (WorldSno.x1_westmarch_hub, new[] { WestmarchCollector, WestmarchFence, WestmarchMiner, WestmarchInnkeeper }, 357001)
    };

    public static bool Run(Options o)
    {
        var ok = Lists();
        foreach (var (act, quest, step, world, npcs) in Story)
            using (var s = Start(o, act, quest, step))
            {
                Enter(s, world);
                foreach (var npc in npcs) ok &= Vendor(s, npc, $"{quest}/{step}, {world}");
            }
        return ok & IronWolves(o);
    }

    public static bool Tyrael(Options o) => Pandemonium(o) & Adventure(o);

    static bool Lists()
    {
        var called = MPQStorage.Data.Assets[SNOGroup.MarkerSet].Values.Select(a => a.Data as MarkerSet).Where(set => set?.Markers != null)
            .SelectMany(set => set.Markers).Where(m => m.TagMap != null && m.TagMap.ContainsKey(MarkerKeys.TriggeredConversation1))
            .Select(m => m.TagMap[MarkerKeys.TriggeredConversation1].Id).Distinct().ToList();
        var missing = called.Where(sno => !MPQStorage.Data.Assets[SNOGroup.Conversation].ContainsKey(sno) && Entries(sno).Length == 0).Except(Unknown).ToList();
        return Scenarios.Expect(called.Count >= 20 && missing.Count == 0, $"every callout list a marker names has its lines ({called.Count} lists, missing {string.Join(", ", missing)})");
    }

    static bool Vendor(Session s, Npc npc, string where)
    {
        var bot = s.Bot0;
        var world = bot.Player.World;
        var actor = Seen(world, npc.Sno);
        if (!Scenarios.Expect(actor != null, $"{where}: {npc.Sno} is there")) return false;
        var twins = world.Actors.Values.Where(a => a is Shopkeeper && a.Visible && !a.Hidden && a != actor && MathF.Abs(a.Position.X - actor.Position.X) + MathF.Abs(a.Position.Y - actor.Position.Y) < 2f).ToList();
        var ok = Scenarios.Expect(twins.Count == 0, $"{where}: {npc.Sno} stands alone ({string.Join(", ", twins.Select(a => a.SNO))})");
        foreach (var call in npc.Calls.Append(-1))
        {
            // The same placement without the pause between two callouts.
            actor = Renew(actor);
            var heard = Approach(s, bot, actor);
            ok &= Scenarios.Expect(call < 0 ? heard.Count == 0 : heard.Count == 1 && heard[0].PlayLineParams.SNOConversation == call && heard[0].ActorID == actor.DynamicID(bot.Player),
                $"{where}: {npc.Sno} {(call < 0 ? "has nothing more to call out" : $"calls out {call}")} ({Describe(heard)})");
            foreach (var line in heard) bot.Player.Conversations.Stop(line.PlayLineParams.SNOConversation);
        }
        var (menu, said, shop) = Click(s, bot, actor);
        ok &= Scenarios.Expect(menu == null && said?.PlayLineParams.SNOConversation == npc.Greeting, $"{where}: {npc.Sno} greets the hero with {npc.Greeting} ({said?.PlayLineParams.SNOConversation})");
        if (actor is Shopkeeper) ok &= Scenarios.Expect(shop, $"{where}: {npc.Sno} opens the shop");
        return ok;
    }

    static bool IronWolves(Options o)
    {
        using var s = Start(o, 100, 74128, -1);
        Enter(s, WorldSno.caout_town);
        var bot = s.Bot0;
        var ok = true;
        var wolves = new[] { (Sno: ActorSno._caliem, Call: 81365), (Sno: ActorSno._aleser, Call: 81368), (Sno: ActorSno._kadin, Call: 81371) };
        foreach (var (sno, call) in wolves)
        {
            var wolf = Seen(bot.Player.World, sno);
            if (!Scenarios.Expect(wolf != null && wolf.Tags.ContainsKey(MarkerKeys.TriggeredConversation1), $"City of Blood: the real {sno} stands in Khamsin")) { ok = false; continue; }
            // They stand together: the way to one passes the others.
            var heard = Approach(s, bot, Renew(wolf));
            ok &= Scenarios.Expect(heard.Any(l => l.PlayLineParams.SNOConversation == call && l.PlayLineParams.SNOSpeakerActor == (int)sno), $"City of Blood: {sno} says {call} ({Describe(heard)})");
            foreach (var other in wolves) bot.Player.Conversations.Stop(other.Call);
        }
        return ok;
    }

    // Tyrael by the ram, named by a stand-in in his talks. He has the quest's own talk first.
    static bool Pandemonium(Options o)
    {
        const int direNews = 346540;
        using var s = Start(o, 400, 273790, 33);
        Enter(s, WorldSno.x1_pand_ext_batteringram_entrance_a);
        var bot = s.Bot0;
        if (Seen(bot.Player.World, ActorSno._x1_tyrael_pandext) is not InteractiveNPC tyrael) return Scenarios.Expect(false, "Tyrael stands by the ram");
        Approach(s, bot, tyrael);
        var (menu, said, _) = Click(s, bot, tyrael);
        var ok = Scenarios.Expect(menu == null && said?.PlayLineParams.SNOConversation == direNews, $"Tyrael tells his news first, without a menu ({Describe(menu)}, {said?.PlayLineParams.SNOConversation})");
        bot.Player.Conversations.Stop(direNews);
        ok &= Topics(s, tyrael, "by the ram", AboutPandemonium, Disappearance);
        Choose(s, tyrael, Disappearance);
        return ok & Topics(s, tyrael, "by the ram, once asked about Malthael", AboutPandemonium, Disappearance, Fortress);
    }

    static bool Adventure(Options o)
    {
        using var s = Start(o, 3000, -1, -1);
        var bot = s.Bot0;
        var ok = true;
        var heardNewCause = false;
        foreach (var (world, npcs, turnIn) in Hubs)
        {
            Enter(s, world);
            var where = $"Adventure Mode, {world}";
            foreach (var npc in npcs) ok &= Vendor(s, npc with { Calls = npc.Calls.Where(call => bot.Player.Conversations.Plays(call) == 0).ToArray() }, where);
            if (Seen(bot.Player.World, ActorSno._tyrael_heaven) is not InteractiveNPC tyrael)
            {
                ok = Scenarios.Expect(false, $"{where}: Tyrael is there");
                continue;
            }
            Approach(s, bot, tyrael);
            var (menu, said, _) = Click(s, bot, tyrael);
            ok &= Scenarios.Expect(menu == null && said?.PlayLineParams.SNOConversation == Bounties, $"{where}: Tyrael speaks of the bounties first ({Describe(menu)}, {said?.PlayLineParams.SNOConversation})");
            bot.Player.Conversations.Stop(Bounties);
            // What "A New Cause" leads to waits until the hero has heard it, in this hub or an earlier one (#516).
            ok &= heardNewCause
                ? Topics(s, tyrael, $"{where}, \"A New Cause\" heard in an earlier hub", Bounties, HoradrimReborn, NewCause, Kadala, KeepingWatch)
                : Topics(s, tyrael, where, Bounties, HoradrimReborn, NewCause);
            Choose(s, tyrael, NewCause);
            heardNewCause = true;
            ok &= Topics(s, tyrael, $"{where}, after \"A New Cause\"", Bounties, HoradrimReborn, NewCause, Kadala, KeepingWatch);

            var line = Choose(s, tyrael, HoradrimReborn, stop: false);
            var lorath = Seen(bot.Player.World, ActorSno._x1_adventuremode_lorathnahr);
            ok &= Scenarios.Expect(lorath != null && line != null && line.ActorID == lorath.DynamicID(bot.Player), $"{where}: Lorath begins \"The Horadrim Reborn\"");
            bot.Player.Conversations.Stop(HoradrimReborn);
            ok &= TurnIn(s, tyrael, turnIn, where);
        }
        return ok;
    }

    // The bounties' hand-in on the click is not followed by the menu.
    static bool TurnIn(Session s, InteractiveNPC tyrael, int quest, string where)
    {
        s.Game.QuestManager.LaunchSideQuest(quest, true);
        s.WaitUntil(() => s.Game.CurrentSideQuest == quest && s.Game.CurrentSideStep == 1, TimeSpan.FromSeconds(3));
        var (menu, said, _) = Click(s, s.Bot0, tyrael);
        var ok = Scenarios.Expect(menu == null && said != null && said.PlayLineParams.SNOConversation is not (Bounties or HoradrimReborn or NewCause),
            $"{where}: Tyrael takes the finished bounties, without his menu ({Describe(menu)}, {said?.PlayLineParams.SNOConversation})");
        if (said != null) s.Bot0.Player.Conversations.Stop(said.PlayLineParams.SNOConversation);
        s.WaitUntil(() => s.Game.CurrentSideQuest != quest, TimeSpan.FromSeconds(3));
        return ok;
    }

    static bool Topics(Session s, InteractiveNPC npc, string where, params int[] expected)
    {
        var (menu, _, _) = Click(s, s.Bot0, npc);
        return Scenarios.Expect(menu != null && menu.tNPCInteraction.Select(i => i.ConversationSNO).Order().SequenceEqual(expected.Order()),
            $"{where}: {npc.SNO} offers {string.Join(", ", expected)} ({Describe(menu)})");
    }

    static PlayConvLineMessage Choose(Session s, InteractiveNPC npc, int topic, bool stop = true)
    {
        var bot = s.Bot0;
        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new NPCSelectConversationMessage { Id = (int)Opcodes.NPCSelectConversationMessage, ConversationSNO = topic });
        PlayConvLineMessage Line() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().FirstOrDefault(l => l.PlayLineParams.SNOConversation == topic);
        s.WaitUntil(() => Line() != null, TimeSpan.FromSeconds(3));
        if (stop) bot.Player.Conversations.Stop(topic);
        return Line();
    }

    static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"twl{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return s;
    }

    static void Enter(Session s, WorldSno sno)
    {
        var world = s.Game.GetWorld(sno);
        if (s.Bot0.Player.World == world) return;
        s.Bot0.Player.ChangeWorld(world, world.StartingPoints.First().Position);
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => s.Bot0.InWorld, TimeSpan.FromSeconds(10));
    }

    static ConversationListEntry[] Entries(int list) =>
        MPQStorage.Data.Assets[SNOGroup.ConversationList].TryGetValue(list, out var asset) && asset.Data is ConversationList data ? data.ConversationListEntries.ToArray() : Array.Empty<ConversationListEntry>();

    static Actor Seen(World world, ActorSno sno) => world.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible && !a.Hidden);

    static Actor Renew(Actor actor)
    {
        var (world, spot) = (actor.World, actor.Position);
        var next = ActorFactory.Create(world, actor.SNO, actor.Tags);
        actor.Destroy();
        next.AdjustPosition = false;
        next.EnterWorld(spot);
        return next;
    }

    static List<PlayConvLineMessage> Approach(Session s, Bot bot, Actor npc)
    {
        Vector3D At(float yards) => new(npc.Position.X + yards, npc.Position.Y, npc.Position.Z);
        bot.Player.Teleport(At(40f));
        s.WaitUntil(() => { npc.Reveal(bot.Player); return npc.IsRevealedToPlayer(bot.Player); }, TimeSpan.FromSeconds(3));
        var mark = bot.Client.MarkInbox();
        List<PlayConvLineMessage> Heard() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Where(l => npc.TryGetDynamicID(bot.Player, out var id) && l.ActorID == id || IsVendorTalk(l.PlayLineParams.SNOConversation))
            .DistinctBy(l => l.PlayLineParams.SNOConversation).ToList();
        for (var yards = 20f; yards >= 5f; yards -= 3f) { bot.MoveTo(At(yards)); Thread.Sleep(60); }
        // Whoever speaks already is heard out first (#435).
        s.WaitUntil(() => Heard().Count > 0 || !bot.Player.Conversations.IsAnythingSaid, TimeSpan.FromSeconds(25));
        s.WaitUntil(() => Heard().Count > 0, TimeSpan.FromMilliseconds(600));
        Thread.Sleep(100);
        return Heard();
    }

    static bool IsVendorTalk(int talk) => MPQStorage.Data.Assets[SNOGroup.Conversation][talk].Name is { } name && (name.Contains("_InTown_") || name.Contains("WestmHub_"));

    static (NPCInteractOptionsMessage Menu, PlayConvLineMessage Line, bool Shop) Click(Session s, Bot bot, Actor npc)
    {
        var mark = bot.Client.MarkInbox();
        NPCInteractOptionsMessage Menu() => bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>().FirstOrDefault();
        PlayConvLineMessage Line() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().FirstOrDefault(l => !l.PlayLineParams.SNOConversation.Equals(0) && Dialog(l.PlayLineParams.SNOConversation));
        bot.Use(-1, npc);
        s.WaitUntil(() => Menu() != null || Line() != null, TimeSpan.FromSeconds(2));
        Thread.Sleep(150);
        return (Menu(), Line(), bot.Client.MessagesAfter(mark).OfType<OpenTradeWindowMessage>().Any());
    }

    static bool Dialog(int talk) => MPQStorage.Data.Assets[SNOGroup.Conversation][talk].Data is Conversation { ConversationType: not ConversationTypes.AmbientFloat };

    static string Describe(NPCInteractOptionsMessage menu) => menu == null ? "no menu" : $"menu {string.Join(", ", menu.tNPCInteraction.Select(i => i.ConversationSNO))}";
    static string Describe(List<PlayConvLineMessage> lines) => lines.Count == 0 ? "silent" : string.Join(", ", lines.Select(l => $"{l.PlayLineParams.SNOConversation} by {l.PlayLineParams.SNOSpeakerActor}"));
}
