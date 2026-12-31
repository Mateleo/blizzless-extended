using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

internal static class ActOneConversationChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    const int Villager = 84536;
    const int OutdoorList = 86756, InnList = 221184;
    const int MayorBark = 136980, OutdoorGossip = 101029, FamiliesTopic = 160629, HistoryTopic = 160538, GuardBark = 151107;
    const int CorpseCartGuardSno = 182479, CorpseCartList = 18151, HaedrigGuardSno = 5997, MalachiSno = 141246, MalachiList = 181329;
    const int BurningBodiesTopic = 17693, LeahAndCainTopic = 86674, CorpsewagonBark = 136945, PanickedGuardBark = 108687;
    const int MalachiLastRites = 108743, MalachiProphecy1 = 137270;

    public static bool Run(Options o) => Town(o) & TownState(o) & TownBarks(o) & Flavor(o) & Mayor(o) & Rumford(o) & Adventure(o);

    // #338: who calls out what in New Tristram when a quest begins, as retail does (t1bsmg; the gate checkpoint: 0rcekk).
    static bool TownBarks(Options o)
    {
        const int merchantSno = 178396, checkpointSno = 136964, villagerByWellSno = 151756, rumfordVillagers = 222439;
        const int newStuff = 211399, prophecy2 = 141266;
        var expected = new (int Quest, int Mayor, int Marko, int Well, int Merchant, int Malachi, int Checkpoint)[]
        {
            (87700, MayorBark, PanickedGuardBark, GuardBark, 0, MalachiLastRites, CorpsewagonBark),
            (72095, MayorBark, PanickedGuardBark, 0, newStuff, MalachiProphecy1, CorpsewagonBark),
            (72221, 0, 0, 0, newStuff, prophecy2, 0),
        };
        var ok = true;
        foreach (var row in expected)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"atb{Guid.NewGuid():N}"), act: 0, quest: row.Quest, step: row.Quest == 87700 ? 50 : -1, level: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var world = bot.Player.World;
            var mark = bot.Client.MarkInbox();

            Actor Present(int sno, Func<Actor, bool> which = null) => world.GetActorsBySNO((ActorSno)sno)
                .FirstOrDefault(a => a.Visible && !a.Hidden && (which == null || which(a)));

            void Hears(string who, Actor npc, int want)
            {
                if (npc == null)
                {
                    // Retail has no one there to say it.
                    ok &= Scenarios.Expect(want == 0, $"{row.Quest}: {who} is in town");
                    return;
                }
                WalkUp(s, bot, npc);
                // Whoever speaks already is heard out first (#435).
                s.WaitUntil(() => !bot.Player.Conversations.IsAnythingSaid || bot.Player.Conversations.Plays(want) > 0, TimeSpan.FromSeconds(25));
                Thread.Sleep(1500);
                var heard = npc.TryGetDynamicID(bot.Player, out var id)
                    ? bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().Where(l => l.ActorID == id)
                        .Select(l => l.PlayLineParams.SNOConversation).Distinct().ToArray()
                    : Array.Empty<int>();
                ok &= Scenarios.Expect(want == 0 ? heard.Length == 0 : heard.SequenceEqual(new[] { want }),
                    $"{row.Quest}: {who} says {(want == 0 ? "nothing" : $"{want}")} ({string.Join(", ", heard)})");
            }

            Hears("the villager by the mayor", FindNpc(bot, Villager, OutdoorList), row.Mayor);
            Hears("the guard by Haedrig's spot", Present(HaedrigGuardSno), row.Marko);
            Hears("the villager by the well", Present(villagerByWellSno, a => a.Tags.ContainsKey(MarkerKeys.QuestRange) &&
                a.Tags[MarkerKeys.QuestRange].Id == rumfordVillagers), row.Well);
            Hears("the merchant", Present(merchantSno), row.Merchant);
            Hears("Brother Malachi", FindNpc(bot, MalachiSno, MalachiList), row.Malachi);
            Hears("the guard by the corpse wagon", Present(CorpseCartGuardSno), 0);
            Hears("the guard at the gate checkpoint", Present(checkpointSno), row.Checkpoint);
        }
        return ok;
    }

    // #343: the Traveling Scholar's and the inn-side villager's own lines, whose speaker in the data is a stand-in actor. Retail
    // lets the scholar be clicked in The Fallen Star and The Legacy of Cain, and not as A Shattered Crown begins.
    static bool Flavor(Options o)
    {
        const int scholarSno = 205665, scholarList = 141847, villagerSno = 151756, villagerList = 79540, rumfordVillagers = 222439;
        var ok = true;
        foreach (var (quest, step, scholar, villager) in new[]
                 {
                     (87700, 50, 141849, 0), (72095, -1, 141849, 79537), (72221, -1, 0, 93364), (72221, 43, 141854, 93364),
                     (117779, -1, 141856, 93366), (73236, -1, 141859, 123755)
                 })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"acf{Guid.NewGuid():N}"), act: 0, quest: quest, step: step, level: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;

            void Says(string who, InteractiveNPC npc, int want)
            {
                if (npc == null)
                {
                    ok &= Scenarios.Expect(want == 0, $"{quest}/{step}: {who} is in town");
                    return;
                }
                WalkUp(s, bot, npc);
                ok &= Scenarios.Expect(Options(npc, bot) == (want != 0) && Icon(npc, bot) == 0,
                    $"{quest}/{step}: {who} can{(want == 0 ? "'t" : "")} be clicked, without an icon ({Options(npc, bot)}, icon {Icon(npc, bot)})");
                if (want == 0) return;
                var (menu, line) = Click(s, bot, npc);
                ok &= Scenarios.Expect(menu == null && line?.PlayLineParams.SNOConversation == want && line.ActorID == npc.DynamicID(bot.Player),
                    $"{quest}/{step}: clicking {who} plays {want} without a menu ({line?.PlayLineParams.SNOConversation}, {Describe(menu)})");
            }

            Says("the Traveling Scholar", FindNpc(bot, scholarSno, scholarList), scholar);
            Says("the villager on the inn side", FindNpc(bot, villagerSno, villagerList), villager);
            Says("the villager by the well", bot.Player.World.GetActorsBySNO((ActorSno)villagerSno).OfType<InteractiveNPC>().FirstOrDefault(n =>
                n.Visible && !n.Hidden && n.Tags.ContainsKey(MarkerKeys.QuestRange) && n.Tags[MarkerKeys.QuestRange].Id == rumfordVillagers), 0);
        }
        return ok;
    }

    // #306: Mayor Holus can be talked to for as long as his cart blocks the road; the first click plays the talk and only
    // the next one opens the menu, with the row used.
    static bool Mayor(Options o)
    {
        const int moveTheCart = 108672, wagonBlock = 91615;
        var ok = true;
        foreach (var (quest, step) in new[] { (87700, 42), (72095, -1) })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"acm{Guid.NewGuid():N}"), act: 0, quest: quest, step: step, level: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var mayor = bot.Player.World.GetActorsBySNO(ActorSno._tristram_mayor).OfType<InteractiveNPC>()
                .Single(a => a.Tags[MarkerKeys.QuestRange].Id == wagonBlock);
            bot.Player.Teleport(Beside(mayor, 6f));
            var shown = s.WaitUntil(() => mayor.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(3));
            ok &= Scenarios.Expect(shown && Options(mayor, bot), $"{quest}: Mayor Holus stands on the road and can be clicked");

            var (menu, line) = Click(s, bot, mayor);
            ok &= Scenarios.Expect(menu == null && line?.PlayLineParams.SNOConversation == moveTheCart,
                $"{quest}: the first click plays \"Move the Cart\" without a menu ({Describe(menu)}, line {line?.PlayLineParams.SNOConversation})");
            if (line == null) continue;
            (menu, _) = Click(s, bot, mayor);
            ok &= Scenarios.Expect(menu?.tNPCInteraction is [{ ConversationSNO: moveTheCart, State: NPCInteractionState.Used }],
                $"{quest}: the next click opens the menu with \"Move the Cart\" used ({Describe(menu)})");
        }
        return ok;
    }

    static bool Town(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"acv{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 42, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Scenarios.Expect(s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == 42 && s.Bots.All(b => b.Player.World.SNO == WorldSno.trout_town),
            $"two heroes in New Tristram at The Fallen Star, step 42 ({s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!ok) return false;

        var arrival = s.Bots.ToDictionary(b => b, b => new Vector3D(b.Player.Position));
        ok &= CorpseCartGuard(s);
        ok &= HaedrigSpotGuard(s);
        ok &= Malachi(s);
        ok &= OutdoorVillager(s);
        ok &= Guard(s);
        ok &= Menus(s, "New Tristram", 6);

        foreach (var (bot, position) in arrival) bot.Player.Teleport(position);
        var travel = ActOneFallen.Travel(s, WorldSno.trout_tristram_inn);
        if (!Scenarios.Expect(travel == null, $"both heroes enter the inn{(travel == null ? "" : $": {travel}")}")) return false;
        var entrance = new Vector3D(s.Bot0.Player.Position);
        ok &= InnVillager(s);
        ok &= Gossips(s, 84538, 131694, "a patron");
        ok &= Gossips(s, 4799, 79549, "a patron");
        ok &= Gossips(s, 109467, 113677, "the barkeep");
        ok &= Menus(s, "the inn", 4);

        var leah = s.Bot0.Player.World.GetActorBySNO(ActorSno._leah, true) as InteractiveNPC;
        ok &= Scenarios.Expect(leah != null && s.Bots.All(b => Icon(leah, b) == 2), "Leah wears the quest icon for both heroes");
        s.Bot0.Player.Teleport(entrance);
        var failure = ActOneFallen.Talk(s, ActorSno._leah, 151123, 75);
        return ok & Scenarios.Expect(failure == null, $"clicking Leah starts her quest conversation{(failure == null ? "" : $": {failure}")}");
    }

    // #215: the markers' QuestRanges decide who is in New Tristram, and Haedrig waits for his quest even when the
    // account already unlocked him. #305: his anvil, carts and crates stand there all along, and the client only gets
    // the smithy's data, which dresses the station up, with Haedrig.
    static bool TownState(Options o)
    {
        const int wagonBlock = 91615, wagonUnblock = 116077, brawling = 275450;
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"ats{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 42, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var town = bot.Player.World;
        bot.Player.BlacksmithUnlocked = true;
        var joined = bot.Client.MarkInbox();
        bot.Player.LoadCrafterData();

        ActorSno[] station =
        {
            ActorSno._pt_blacksmith_repairshortcut, ActorSno._pt_blacksmith_forgeweaponshortcut, ActorSno._pt_blacksmith_forgearmorshortcut
        };
        bool Dressed(GameMessage mark) => s.WaitUntil(() => bot.Client.MessagesAfter(mark)
            .Any(m => m.Id == (int)Opcodes.CraftingDataBlacksmithInitialMessage), TimeSpan.FromSeconds(3));

        bool Shown(Actor actor)
        {
            bot.Player.Teleport(Beside(actor, 6f));
            return s.WaitUntil(() => actor.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(3));
        }
        bool Ranged(ActorSno sno, int range) => Shown(town.GetActorsBySNO(sno)
            .Single(a => a.Tags.ContainsKey(MarkerKeys.QuestRange) && a.Tags[MarkerKeys.QuestRange].Id == range));

        var ok = true;
        void At(string when, bool blocked, bool haedrig)
        {
            ok &= Scenarios.Expect(Ranged(ActorSno._tristram_mayor, wagonBlock) == blocked, $"{when}: Mayor Holus {(blocked ? "stands" : "no longer stands")} on the road");
            ok &= Scenarios.Expect(Ranged(ActorSno._trout_newtristram_blocking_cart, wagonBlock) == blocked, $"{when}: his cart {(blocked ? "blocks" : "no longer blocks")} it");
            ok &= Scenarios.Expect(Ranged(ActorSno._cain_intro_bridge_invisi_wall, wagonBlock) == blocked, $"{when}: the wall by the cart is {(blocked ? "up" : "gone")}");
            ok &= Scenarios.Expect(Ranged(ActorSno._trout_newtristram_blocking_cart, wagonUnblock) == !blocked, $"{when}: the moved cart is {(blocked ? "not there yet" : "in the square")}");
            ok &= Scenarios.Expect(Shown(town.GetActorBySNO(ActorSno._pt_blacksmith, true)) == haedrig, $"{when}: Haedrig is {(haedrig ? "" : "not ")}at his forge");
            foreach (var sno in station)
            {
                var prop = (InteractiveNPC)town.GetActorBySNO(sno, true);
                ok &= Scenarios.Expect(Shown(prop) && Options(prop, bot) == haedrig,
                    $"{when}: {sno} stands at the forge and {(haedrig ? "can" : "cannot")} be clicked");
            }
        }

        At("The Fallen Star", blocked: true, haedrig: false);
        ok &= Scenarios.Expect(!Dressed(joined), "The Fallen Star: the smithy stays packed up");
        var nek = (InteractiveNPC)town.GetActorBySNO(ActorSno._pvp_dueling_npc, true);
        ok &= Scenarios.Expect(Shown(nek) && Has(nek, brawling), "Nek the Brawler is there and offers brawling");
        var (menu, _) = Click(s, bot, nek);
        ok &= Scenarios.Expect(menu?.tNPCInteraction.Any(i => i.ConversationSNO == brawling) == true, $"clicking Nek opens his menu ({Describe(menu)})");

        s.Game.QuestManager.AdvanceTo(72095, 47);
        At("Rescue Cain, on the way to the Cathedral", blocked: true, haedrig: false);
        var packed = bot.Client.MarkInbox();
        s.Game.QuestManager.AdvanceTo(72221, 35);
        At("Haedrig back from the crypt", blocked: false, haedrig: true);
        ok &= Scenarios.Expect(Dressed(packed), "Haedrig back from the crypt: the client gets the smithy's data");
        return ok;
    }

    static bool CorpseCartGuard(Session s)
    {
        var bot = s.Bot0;
        var npc = FindNpc(bot, CorpseCartGuardSno, CorpseCartList);
        if (!Scenarios.Expect(npc != null, $"the corpse-cart guard ({CorpseCartGuardSno}, list {CorpseCartList})")) return false;
        var ok = Scenarios.Expect(Has(npc, BurningBodiesTopic) && !Has(npc, CorpsewagonBark) && !Has(npc, LeahAndCainTopic),
            "corpse-cart guard offers 17693, without 86674 at step 42");

        bot.Player.Teleport(Beside(npc, 6f));
        s.WaitUntil(() => npc.TryGetDynamicID(bot.Player, out _), Wait);
        var (menu, _) = Click(s, bot, npc);
        return ok & Scenarios.Expect(menu is { Type: NPCInteractOptionsType.Normal, tNPCInteraction.Length: 1 } &&
                menu.tNPCInteraction[0] is { Type: NPCInteractionType.Conversation, ConversationSNO: BurningBodiesTopic },
            $"clicking corpse-cart guard offers only \"The Burning Bodies\" ({Describe(menu)})");
    }

    static bool HaedrigSpotGuard(Session s)
    {
        var bot = s.Bot0;
        var npc = bot.Player.World.GetActorsBySNO((ActorSno)HaedrigGuardSno).OfType<InteractiveNPC>()
            .FirstOrDefault(n => n.Visible && !n.Hidden);
        if (!Scenarios.Expect(npc != null, $"the guard near Haedrig's spot ({HaedrigGuardSno})")) return false;
        var ok = Scenarios.Expect(npc.AmbientFloats.Any(c => c.ConversationSNO == PanickedGuardBark) &&
                npc.Conversations.All(c => c.ConversationSNO != PanickedGuardBark),
            "guard near Haedrig's spot carries 108687 as a bark only (never a menu row)");
        ok &= Scenarios.Expect(!Options(npc, bot) && Icon(npc, bot) == 0,
            "guard near Haedrig's spot has no icon and cannot be clicked");

        bot.Player.Teleport(Beside(npc, 60f));
        var mark = bot.Client.MarkInbox();
        WalkUp(s, bot, npc);
        var line = LineAfter(s, bot, mark, PanickedGuardBark);
        ok &= Scenarios.Expect(line != null && line.ActorID == npc.DynamicID(bot.Player),
            "guard near Haedrig's spot speaks 108687 on approach");

        var (menu, _) = Click(s, bot, npc, TimeSpan.FromMilliseconds(400));
        return ok & Scenarios.Expect(menu == null, $"clicking guard near Haedrig's spot opens no menu ({Describe(menu)})");
    }

    static bool Malachi(Session s)
    {
        var bot = s.Bot0;
        var npc = FindNpc(bot, MalachiSno, MalachiList);
        if (!Scenarios.Expect(npc != null, $"Malachi the Healer ({MalachiSno}, list {MalachiList})")) return false;
        var ok = Scenarios.Expect(npc.AmbientFloats.Any(c => c.ConversationSNO == MalachiLastRites) &&
                npc.AmbientFloats.All(c => c.ConversationSNO != MalachiProphecy1),
            "Malachi carries 108743 and not 137270 at step 42");

        bot.Player.Teleport(Beside(npc, 60f));
        var mark = bot.Client.MarkInbox();
        WalkUp(s, bot, npc);
        ok &= Scenarios.Expect(LineAfter(s, bot, mark, MalachiLastRites)?.ActorID == npc.DynamicID(bot.Player),
            "Malachi speaks 108743 on approach");

        s.WaitUntil(() => !bot.Player.Conversations.IsOpen(MalachiLastRites), TimeSpan.FromSeconds(20));
        var afterMark = bot.Client.MarkInbox();
        bot.MoveTo(Beside(npc, 12f));
        Thread.Sleep(500);
        bot.Player.Teleport(Beside(npc, 60f));
        WalkUp(s, bot, npc);
        Thread.Sleep(1000);
        return ok & Scenarios.Expect(!Lines(bot, afterMark, MalachiProphecy1).Any(),
            "Malachi does not speak 137270 when walking away or returning at step 42");
    }

    static bool OutdoorVillager(Session s)
    {
        var npc = FindNpc(s.Bot0, Villager, OutdoorList);
        if (!Scenarios.Expect(npc != null, $"the outdoor villager ({Villager}, list {OutdoorList})")) return false;
        var ok = Scenarios.Expect(Has(npc, OutdoorGossip) && !Has(npc, FamiliesTopic), "she has her own marker's conversations, not the inn's");
        ok &= Scenarios.Expect(s.Bots.All(b => Icon(npc, b) == 0 && Options(npc, b)), "she has no icon and can be clicked, for both heroes");

        foreach (var bot in s.Bots)
        {
            var others = s.Bots.Where(b => b != bot).ToDictionary(b => b, b => b.Client.MarkInbox());
            var mark = bot.Client.MarkInbox();
            WalkUp(s, bot, npc);
            var line = LineAfter(s, bot, mark, MayorBark);
            ok &= Scenarios.Expect(line != null && line.ActorID == npc.DynamicID(bot.Player) && line.PlayLineParams.SNOSpeakerActor == Villager,
                $"she calls out about the mayor when {bot.Name} comes near");
            ok &= Scenarios.Expect(others.All(other => !Lines(other.Key, other.Value, MayorBark).Any()), $"only {bot.Name} hears it");
        }

        var first = s.Bot0;
        s.WaitUntil(() => !first.Player.Conversations.IsOpen(MayorBark), TimeSpan.FromSeconds(20));
        first.Player.Teleport(Beside(npc, 60f));
        var again = first.Client.MarkInbox();
        WalkUp(s, first, npc);
        Thread.Sleep(1000);
        ok &= Scenarios.Expect(!Lines(first, again, MayorBark).Any(), "she doesn't repeat it to a hero who comes back");

        var (menu, gossip) = Click(s, first, npc);
        ok &= Scenarios.Expect(menu == null, "clicking her opens no menu");
        return ok & Scenarios.Expect(gossip?.PlayLineParams.SNOConversation == OutdoorGossip && gossip.ActorID == npc.DynamicID(first.Player),
            $"clicking her makes her gossip ({gossip?.PlayLineParams.SNOConversation})");
    }

    static bool Guard(Session s)
    {
        var npc = FindNpc(s.Bot0, 151756, 79540);
        if (npc == null)
        {
            Log.Info("the villager by the gate (151756) isn't in this New Tristram");
            return true;
        }
        var mark = s.Bot0.Client.MarkInbox();
        WalkUp(s, s.Bot0, npc);
        return Scenarios.Expect(LineAfter(s, s.Bot0, mark, GuardBark)?.ActorID == npc.DynamicID(s.Bot0.Player), "the villager by the gate talks about Rumford when a hero comes near") &
            Scenarios.Expect(s.Bots.All(b => !Options(npc, b) && Icon(npc, b) == 0), "with nothing else to say, he can't be clicked and has no icon");
    }

    static bool InnVillager(Session s)
    {
        var bot = s.Bot0;
        var npc = FindNpc(bot, Villager, InnList);
        if (!Scenarios.Expect(npc != null, $"the villager in the inn ({Villager}, list {InnList})")) return false;
        var ok = Scenarios.Expect(Has(npc, FamiliesTopic) && !Has(npc, OutdoorGossip) && !Has(npc, MayorBark), "she has her own marker's conversations, not the outdoor villager's");
        ok &= Scenarios.Expect(s.Bots.All(b => Icon(npc, b) == 0 && Options(npc, b)), "she has no icon and can be clicked");

        var mark = bot.Client.MarkInbox();
        WalkUp(s, bot, npc);
        Thread.Sleep(1000);
        ok &= Scenarios.Expect(!Lines(bot, mark, MayorBark).Any(), "she doesn't call out about the mayor");

        var (menu, _) = Click(s, bot, npc);
        ok &= Scenarios.Expect(menu is { Type: NPCInteractOptionsType.Normal, tNPCInteraction.Length: 1 } &&
                menu.tNPCInteraction[0] is { Type: NPCInteractionType.Conversation, ConversationSNO: FamiliesTopic, State: NPCInteractionState.New },
            $"clicking her offers only \"Tristram's Families\", as new ({Describe(menu)})");
        mark = bot.Client.MarkInbox();
        bot.Client.Send(new NPCSelectConversationMessage { Id = (int)Opcodes.NPCSelectConversationMessage, ConversationSNO = FamiliesTopic });
        ok &= Scenarios.Expect(LineAfter(s, bot, mark, FamiliesTopic) != null, "choosing it plays it");
        (menu, _) = Click(s, bot, npc);
        ok &= Scenarios.Expect(menu?.tNPCInteraction.Length == 1 && menu.tNPCInteraction[0].State == NPCInteractionState.Used, $"then it shows as heard ({Describe(menu)})");
        var other = s.Bots[1];
        WalkUp(s, other, npc);
        (menu, _) = Click(s, other, npc);
        return ok & Scenarios.Expect(menu?.tNPCInteraction.Length == 1 && menu.tNPCInteraction[0].State == NPCInteractionState.New,
            $"but still as new to the other hero ({Describe(menu)})");
    }

    static bool Gossips(Session s, int sno, int list, string name)
    {
        var npc = FindNpc(s.Bot0, sno, list);
        if (!Scenarios.Expect(npc != null, $"{name} in the inn ({sno}, list {list})")) return false;
        var ok = Scenarios.Expect(Icon(npc, s.Bot0) == 0, $"{name} ({sno}) has no icon");
        WalkUp(s, s.Bot0, npc);
        var (menu, line) = Click(s, s.Bot0, npc);
        return ok & Scenarios.Expect(menu == null && line != null && line.ActorID == npc.DynamicID(s.Bot0.Player) &&
                TypeOf(line.PlayLineParams.SNOConversation) == ConversationTypes.AmbientGossip,
            $"clicking {name} ({sno}) makes them gossip, without a menu ({line?.PlayLineParams.SNOConversation}, {Describe(menu)})");
    }

    static bool Menus(Session s, string place, int atLeast)
    {
        var bot = s.Bot0;
        var clicked = 0;
        var bad = new List<string>();
        foreach (var npc in bot.Player.World.Actors.Values.OfType<InteractiveNPC>()
                     .Where(n => n.Visible && !n.Hidden && n is not Hireling { IsHireling: true } && n.ImportantConversationSNO <= 0 &&
                         !n.World.EncounterLocks.IsLocked((int)n.SNO)).ToArray())
        {
            foreach (var conversation in npc.Conversations.Concat(npc.AmbientGossips).Concat(npc.AmbientFloats))
                if (conversation.Conversation == null) bad.Add($"{npc.SNO}: {conversation.ConversationSNO} doesn't exist");
            bot.Player.Teleport(Beside(npc, 4f));
            if (!s.WaitUntil(() => npc.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(1))) continue;
            var says = npc.Conversations.Count + npc.AmbientGossips.Count + npc.Interactions.Count(i => i.IsOffered(bot.Player)) > 0;
            if (says && !Options(npc, bot)) bad.Add($"{npc.SNO} has something to say but can't be clicked");
            var (menu, _) = Click(s, bot, npc, TimeSpan.FromMilliseconds(400));
            clicked++;
            if (menu == null) continue;
            if (menu.tNPCInteraction.Length is 0 or > 20) bad.Add($"{npc.SNO}: {menu.tNPCInteraction.Length} menu entries");
            foreach (var entry in menu.tNPCInteraction.Where(i => i.Type == NPCInteractionType.Conversation))
                if (!ConversationMetadata.HasMenuLabel(entry.ConversationSNO) || !ConversationMetadata.IsMenuType(TypeOf(entry.ConversationSNO)))
                    bad.Add($"{npc.SNO}: {entry.ConversationSNO} ({TypeOf(entry.ConversationSNO)}) in its menu");
            if ((int)npc.SNO == 84542 && !menu.tNPCInteraction.Select(i => i.ConversationSNO).SequenceEqual(new[] { HistoryTopic }))
                bad.Add($"{npc.SNO} offers {Describe(menu)}, not only {HistoryTopic}");
        }
        return Scenarios.Expect(clicked >= atLeast && bad.Count == 0, $"the {clicked} NPCs of {place} offer only titled topics ({string.Join("; ", bad)})");
    }

    static bool Rumford(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"acr{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 50, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Scenarios.Expect(s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == 50, $"a hero at The Fallen Star, step 50 ({s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        var rumford = s.Bot0.Player.World.GetActorsBySNO(ActorSno._captainrumfoord).OfType<InteractiveNPC>().FirstOrDefault(n => n.Visible && !n.Hidden);
        if (!Scenarios.Expect(rumford != null && Icon(rumford, s.Bot0) == 2 && rumford.ImportantConversationSNO == 198503, $"Captain Rumford wears the quest icon for 198503 ({rumford?.ImportantConversationSNO})"))
            return false;
        var cartGuard = FindNpc(s.Bot0, CorpseCartGuardSno, CorpseCartList);
        ok &= Scenarios.Expect(cartGuard != null && Has(cartGuard, BurningBodiesTopic) && Has(cartGuard, LeahAndCainTopic),
            "corpse-cart guard unlocks 86674 alongside 17693 by step 50");
        var malachi = FindNpc(s.Bot0, MalachiSno, MalachiList);
        ok &= Scenarios.Expect(malachi != null && !Has(malachi, MalachiProphecy1),
            "Malachi does not have 137270 yet at step 50");
        var failure = ActOneFallen.Talk(s, ActorSno._captainrumfoord, 198503, 60);
        ok &= Scenarios.Expect(failure == null, $"clicking him starts it and the quest goes on{(failure == null ? "" : $": {failure}")}");
        ok &= Scenarios.Expect(s.WaitUntil(() => Icon(rumford, s.Bot0) != 2, Wait), $"his quest icon goes away ({Icon(rumford, s.Bot0)})");
        var travel = ActOneFallen.Travel(s, WorldSno.trout_tristram_inn);
        return Scenarios.Expect(travel == null, $"the hero enters the inn{(travel == null ? "" : $": {travel}")}") && Gossips(s, 181599, 134234, "the drunk") & ok;
    }

    static bool Adventure(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"aca{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var npcs = s.Bot0.Player.World.Actors.Values.OfType<InteractiveNPC>().ToArray();
        var campaign = (from npc in npcs
            from entry in ListOf(npc)
            where entry.SpecialEventFlag != -1 && entry.SNOConversation != 181330 && Has(npc, entry.SNOConversation)
            select $"{npc.SNO}: {entry.SNOConversation}").ToArray();
        return Scenarios.Expect(npcs.Length > 5 && campaign.Length == 0, $"the {npcs.Length} NPCs of the Adventure Mode town have no campaign conversation ({string.Join("; ", campaign)})")
            & Scenarios.Expect(!s.Bot0.Player.World.Actors.Values.Any(a => a.Visible && a.Tags != null && a.Tags.ContainsKey(MarkerKeys.QuestRange) &&
                a.Tags[MarkerKeys.QuestRange].Id == 91615), "Mayor Holus's cart doesn't block the road in Adventure Mode")
            & Menus(s, "the Adventure Mode town", 6);
    }

    static InteractiveNPC FindNpc(Bot bot, int sno, int list) =>
        bot.Player.World.GetActorsBySNO((ActorSno)sno).OfType<InteractiveNPC>().FirstOrDefault(n => n.Visible && !n.Hidden &&
            n.Tags.ContainsKey(MarkerKeys.ConversationList) && n.Tags[MarkerKeys.ConversationList].Id == list);

    static IEnumerable<ConversationListEntry> ListOf(InteractiveNPC npc) =>
        npc.Tags.ContainsKey(MarkerKeys.ConversationList) &&
        MPQStorage.Data.Assets[SNOGroup.ConversationList].TryGetValue(npc.Tags[MarkerKeys.ConversationList].Id, out var list)
            ? ((ConversationList)list.Data).ConversationListEntries : Enumerable.Empty<ConversationListEntry>();

    static bool Has(InteractiveNPC npc, int conversation) =>
        npc.Conversations.Concat(npc.AmbientGossips).Concat(npc.AmbientFloats).Any(c => c.ConversationSNO == conversation);

    static int Icon(InteractiveNPC npc, Bot bot) => npc.Attributes[GameAttributes.Conversation_Icon, bot.Player.PlayerIndex];
    static bool Options(InteractiveNPC npc, Bot bot) => npc.Attributes[GameAttributes.NPC_Has_Interact_Options, bot.Player.PlayerIndex];
    static ConversationTypes TypeOf(int conversation) => ConversationMetadata.Get(conversation).ConversationType;

    static Vector3D Beside(Actor npc, float distance) => new(npc.Position.X + distance, npc.Position.Y, npc.Position.Z);

    static string Describe(NPCInteractOptionsMessage menu) =>
        menu == null ? "no menu" : $"menu {string.Join(", ", menu.tNPCInteraction.Select(i => $"{i.Type} {i.ConversationSNO} {i.State}"))}";

    static void WalkUp(Session s, Bot bot, Actor npc)
    {
        bot.Player.Teleport(Beside(npc, 14f));
        s.WaitUntil(() => npc.TryGetDynamicID(bot.Player, out _), Wait);
        for (var distance = 13f; distance >= 10f; distance -= 1f)
        {
            bot.MoveTo(Beside(npc, distance));
            Thread.Sleep(150);
        }
    }

    static IEnumerable<PlayConvLineMessage> Lines(Bot bot, GameMessage mark, int conversation) =>
        bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().Where(l => l.PlayLineParams.SNOConversation == conversation);

    static PlayConvLineMessage LineAfter(Session s, Bot bot, GameMessage mark, int conversation)
    {
        s.WaitUntil(() => Lines(bot, mark, conversation).Any(), Wait);
        return Lines(bot, mark, conversation).FirstOrDefault();
    }

    static (NPCInteractOptionsMessage Menu, PlayConvLineMessage Line) Click(Session s, Bot bot, InteractiveNPC npc, TimeSpan? wait = null)
    {
        npc.TryGetDynamicID(bot.Player, out var id);
        var mark = bot.Client.MarkInbox();
        NPCInteractOptionsMessage Menu() => bot.Client.MessagesAfter(mark).OfType<NPCInteractOptionsMessage>().FirstOrDefault(m => m.ActorID == id);
        PlayConvLineMessage Line() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>().FirstOrDefault(l => l.ActorID == id);
        bot.Use(-1, npc);
        s.WaitUntil(() => Menu() != null || Line() != null, wait ?? Wait);
        Thread.Sleep(100);
        return (Menu(), Line());
    }
}
