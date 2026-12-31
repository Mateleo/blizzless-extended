using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Act V's passages, cutscenes, leftover actors, class spirits and Myriam's lines (retail: Pbs-B7Jci9g).
internal static class Act5MechanicsChecks
{
    const int Souls = 284683, Harbinger = 285098, Witch = 257120, Gate = 263851, Breach = 269552, AngelOfDeath = 273408;
    static readonly TimeSpan Moment = TimeSpan.FromSeconds(2), Soon = TimeSpan.FromSeconds(8);

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;
    static string Step(Session s) => $"{s.Game.CurrentQuest}/{s.Game.CurrentStep}";
    static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;
    static int Heard(Session s, int conversation) => s.Bot0.Player.Conversations.Plays(conversation);
    static bool Hears(Session s, int conversation) => s.WaitUntil(() => Heard(s, conversation) == 1, Soon);
    static List<Actor> Standing(World world, ActorSno sno) => world.GetActorsBySNO(sno).Where(Shown).ToList();

    static Session Start(Options o, int quest, int step, params (string Class, bool Female)[] heroes)
    {
        if (heroes.Length == 0) heroes = new[] { ("Barbarian", false) };
        var account = $"am5{Guid.NewGuid():N}";
        var s = new Session(o, heroes.Select((h, i) => HostSetup.EnsureToon(o, i, h.Class, account, female: h.Female)).ToList(),
            act: 400, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        foreach (var bot in s.Bots) bot.Protect();
        return s;
    }

    static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    static void Go(Session s, Bot bot, World world, Vector3D at)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock)
        {
            if (player.World == world) player.Teleport(at);
            else player.ChangeWorld(world, at);
        }
        Arrive(s, bot, world);
    }

    static bool Arrive(Session s, Bot bot, World world)
    {
        var player = bot.Player;
        bot.CompleteLoad();
        var there = s.WaitUntil(() => bot.InWorld && player.World == world && !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(20));
        bot.MoveTo(player.Position);
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(500));
        return there;
    }

    static void Go(Session s, World world, Vector3D at) => Go(s, s.Bot0, world, at);

    static World Enter(Session s, WorldSno sno)
    {
        var world = s.Game.GetWorld(sno);
        Go(s, world, world.StartingPoints.First().Position);
        return world;
    }

    static void Kill(Session s, Actor monster)
    {
        lock (s.Game.UpdateLock)
        {
            // As a hit that kills does (HitPayload).
            monster.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = monster.World }, DamageType.Physical, monster).Apply();
        }
    }

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[] { Guidestones, LuckyPassage, ResumedPassage, Cutscenes, Ending, Leftovers, FirstSpirits, SecondSpirits, Myriam, Lorath })
            try { ok &= check(o); }
            catch (Exception e) { ok = Expect(false, $"{check.Method.Name}: {e.GetType().Name}: {e.Message}"); }
        return ok;
    }

    // Wind, Fire, Leaf, Wave: the objective that crosses the passage out, and the step that names it as the right one.
    static readonly (int Eliminated, int Step)[] Sigils = { (6, 61), (7, 98), (8, 101), (9, 102) };
    static readonly int[] ExitScenes = { 265624, 265655, 265678, 265693 };

    static List<Portal> Passages(World bog) => bog.Actors.Values.OfType<Portal>()
        .Where(p => p.SNO == ActorSno._g_portal_square_blue && Array.IndexOf(ExitScenes, p.CurrentScene.SceneSNO.Id) >= 0).ToList();

    static bool IsRight(Portal passage) => passage.Destination.WorldSNO == (int)WorldSno.x1_catacombs_level01;

    static List<Portal> Pointed(Session s, World bog)
    {
        var passages = Passages(bog);
        return s.Game.QuestManager.QuestMarkerTargets(bog).OfType<Portal>().Where(passages.Contains).ToList();
    }

    static bool Take(Session s, Portal passage)
    {
        Go(s, passage.World, passage.Position);
        s.WaitUntil(() => passage.IsRevealedToPlayer(s.Bot0.Player), Moment);
        s.Bot0.Use(-1, passage);
        var leadsTo = (WorldSno)passage.Destination.WorldSNO;
        return s.WaitUntil(() => s.Bot0.Player.World.SNO == leadsTo, Soon) && Arrive(s, s.Bot0, s.Bot0.Player.World);
    }

    static bool Guidestones(Options o)
    {
        using var s = Start(o, Witch, 92);
        var bog = s.Game.GetWorld(WorldSno.x1_bog_01);
        var passages = Passages(bog);
        var ok = Expect(passages.Count == 4 && passages.Count(IsRight) == 1, $"the bog has four passages, one of them right ({passages.Count}, {passages.Count(IsRight)})");
        foreach (var passage in passages)
        {
            var areas = s.Game.GetWorld((WorldSno)passage.Destination.WorldSNO).Scenes.Values.SelectMany(x => x.Specification.SNOLevelAreas).ToHashSet();
            ok &= Expect(areas.Contains(passage.Destination.DestLevelAreaSNO),
                $"the passage to {(WorldSno)passage.Destination.WorldSNO} names an area of that world ({passage.Destination.DestLevelAreaSNO})");
        }

        var first = bog.GetActorBySNO(ActorSno._x1_bog_catacombsportal_beaconloc_first);
        Go(s, bog, first.Position);
        ok &= Expect(s.WaitUntil(() => At(s, Witch, 106), Soon) && Hears(s, 346611), $"257120/106: Lorath notes the guidestone (346611, {Step(s)})");
        var mark = s.Bot0.Client.MarkInbox();
        List<int> Eliminated() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>()
            .Where(m => m.snoQuest == Witch && m.StepID == 73 && m.TaskIndex is >= 6 and <= 9 && m.Checked == 1).Select(m => m.TaskIndex).Distinct().ToList();
        s.Bot0.Use(-1, first);
        ok &= Expect(s.WaitUntil(() => At(s, Witch, 73), Soon) && Hears(s, 347205), $"257120/73: he explains the sigils (347205, {Step(s)})");
        ok &= Expect(s.WaitUntil(() => Eliminated().Count == 1, Soon) && Eliminated().Count == 1, $"257120/73: the first stone eliminates one passage ({string.Join(",", Eliminated())})");
        ok &= Expect(Pointed(s, bog).Count == 0, $"257120/73: no arrow gives the right one away ({Pointed(s, bog).Count})");

        foreach (var passage in passages.Where(p => !IsRight(p)))
        {
            ok &= Expect(Take(s, passage), $"257120/73: the hero enters {(WorldSno)passage.Destination.WorldSNO}");
            ok &= Expect(!s.WaitUntil(() => !At(s, Witch, 73), Moment), $"257120/73: that dead end does not end the step ({Step(s)})");
            if (!At(s, Witch, 73)) return false;
        }
        ok &= Expect(Heard(s, 351849) + Heard(s, 351834) > 0, $"257120/73: the hero remarks on the passages (351849: {Heard(s, 351849)}, 351834: {Heard(s, 351834)})");
        var deadEnd = s.Bot0.Player.World.Actors.Values.OfType<Portal>().FirstOrDefault(p => p.Destination.WorldSNO == -1);
        if (deadEnd != null) Go(s, deadEnd.World, deadEnd.Position);
        ok &= Expect(Hears(s, 341467), "257120/73: and on the dead end (341467)");

        var stones = Standing(bog, ActorSno._x1_bog_catacombsportal_beaconloc);
        if (!Expect(stones.Count == 2, $"257120/73: two more guidestones stand in the Paths of the Drowned ({stones.Count})")) return false;
        for (var i = 0; i < 2; i++)
        {
            Go(s, bog, stones[i].Position);
            ok &= Expect(s.WaitUntil(() => stones[i].IsRevealedToPlayer(s.Bot0.Player), Soon), $"257120/73: the hero sees stone {i + 2}");
            s.Bot0.Use(-1, stones[i]);
            ok &= Expect(s.WaitUntil(() => Eliminated().Count == i + 2, Soon), $"257120/73: stone {i + 2} eliminates another ({string.Join(",", Eliminated())})");
            if (i == 0) ok &= Expect(At(s, Witch, 73) && Hears(s, 351902), $"257120/73: the hero needs another stone (351902, {Step(s)})");
        }
        var left = Sigils.Where(x => !Eliminated().Contains(x.Eliminated)).ToList();
        ok &= Expect(left.Count == 1 && s.WaitUntil(() => At(s, Witch, left[0].Step), Soon), $"257120: the step names the one left ({Step(s)})");
        ok &= Expect(Hears(s, 351884), "257120: the hero knows the right sigil (351884)");
        var pointed = Pointed(s, bog);
        ok &= Expect(pointed.Count == 1 && IsRight(pointed[0]), $"257120: the arrow leads to it ({pointed.Count})");
        ok &= Expect(Take(s, passages.Single(IsRight)) && s.WaitUntil(() => At(s, Witch, 108), Soon), $"257120/108: entering it starts the search for the ruins ({Step(s)})");
        ok &= Expect(Heard(s, 351869) == 1, $"257120: the hero has found the passage (351869: {Heard(s, 351869)})");
        var ruins = s.Game.GetWorld(WorldSno.x1_catacombs_level02);
        // The ruins can also be entered from the Great Hall, right at its door, which ends the next step too.
        var hall = ruins.Actors.Values.OfType<BossPortal>().First().Position;
        Go(s, ruins, ruins.StartingPoints.MaxBy(start => PowerMath.Distance2D(start.Position, hall)).Position);
        ok &= Expect(s.WaitUntil(() => At(s, Witch, 10), Soon), $"257120/10: the Ruins of Corvus end it ({Step(s)})");
        Go(s, ruins, hall);
        return ok & Expect(s.WaitUntil(() => At(s, Witch, 110), Soon), $"257120/110: at the door of the Great Hall ({Step(s)})");
    }

    static bool LuckyPassage(Options o)
    {
        using var s = Start(o, Witch, 73);
        var bog = s.Game.GetWorld(WorldSno.x1_bog_01);
        Go(s, bog, bog.GetActorBySNO(ActorSno._x1_bog_catacombsportal_beaconloc_first).Position);
        var ok = Expect(Take(s, Passages(bog).Single(IsRight)), "257120/73: the hero tries the right passage first");
        return ok & Expect(s.WaitUntil(() => At(s, Witch, 108), Soon) && !s.WaitUntil(() => !At(s, Witch, 108), Moment), $"257120/73: which ends the step without more stones ({Step(s)})");
    }

    static bool ResumedPassage(Options o)
    {
        var ok = true;
        foreach (var (scene, step) in ExitScenes.Zip(Sigils, (scene, sigil) => (scene, sigil.Step)))
        {
            using var s = Start(o, Witch, step);
            if (!Expect(At(s, Witch, step), $"257120/{step} can be resumed ({Step(s)})")) return false;
            var bog = s.Game.GetWorld(WorldSno.x1_bog_01);
            Go(s, bog, bog.GetActorBySNO(ActorSno._x1_bog_catacombsportal_beaconloc_first).Position);
            var pointed = Pointed(s, bog);
            ok &= Expect(pointed.Count == 1 && IsRight(pointed[0]) && pointed[0].CurrentScene.SceneSNO.Id == scene && Passages(bog).Count(IsRight) == 1,
                $"257120/{step}: the arrow points at that sigil's passage, the right one ({string.Join(",", pointed.Select(p => p.CurrentScene.SceneSNO.Id))})");
        }
        return ok;
    }

    static bool Cutscenes(Options o)
    {
        var ok = true;
        GameMessage mark = null;
        List<int> Played(Session s) => s.Bot0.Client.MessagesAfter(mark).OfType<PlayCutsceneMessage>().Select(m => m.Index).ToList();
        string List(Session s) => $"played: [{string.Join(",", Played(s))}], {Step(s)}";
        using (var s = Start(o, Harbinger, 18))
        {
            mark = s.Bot0.Client.MarkInbox();
            Enter(s, WorldSno.x1_westmarch_hub);
            Advance(s, Witch, 67);
            ok &= Expect(!s.WaitUntil(() => Played(s).Count > 0, Moment), $"285098/3: no cutscene in town ({List(s)})");
            Enter(s, WorldSno.x1_bog_adriaritual);
            ok &= Expect(s.WaitUntil(() => Played(s).Count > 0, Soon) && Played(s) is [1], $"257120/67: the first plays on leaving for the bog ({List(s)})");
        }
        using (var s = Start(o, Witch, 115))
        {
            mark = s.Bot0.Client.MarkInbox();
            Enter(s, WorldSno.x1_westmarch_hub);
            Advance(s, Gate, 15);
            ok &= Expect(!s.WaitUntil(() => Played(s).Count > 0, Moment), $"257120/3: no cutscene after Tyrael's talk ({List(s)})");
            Advance(s, Gate, 11);
            Go(s, s.Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook), s.Game.GetWorld(WorldSno.x1_pand_ext_gateoverlook).StartingPoints.First().Position);
            lock (s.Game.UpdateLock) if (At(s, Gate, 11)) s.Game.QuestManager.Advance();
            ok &= Expect(s.WaitUntil(() => Played(s).Count > 0, Soon) && Played(s) is [2] && s.Game.CurrentQuest == 273790, $"263851/11: the second on entering the Path of War ({List(s)})");
        }
        using (var s = Start(o, Breach, 22))
        {
            mark = s.Bot0.Client.MarkInbox();
            Enter(s, WorldSno.x1_fortress_level_01);
            Advance(s, AngelOfDeath, 12);
            ok &= Expect(!s.WaitUntil(() => Played(s).Count > 0, Moment), $"273408/12: no cutscene before the spirit has spoken ({List(s)})");
            Advance(s, AngelOfDeath, 36);
            ok &= Expect(s.WaitUntil(() => Played(s).Count > 0, Soon) && Played(s) is [3], $"273408/36: the third after his talk ({List(s)})");
        }
        return ok;
    }

    static bool Ending(Options o)
    {
        using var s = Start(o, AngelOfDeath, 8);
        int? Reason()
        {
            var mark = s.Bot0.Client.MarkInbox();
            s.Bot0.Client.Send(new SNODataMessage(Opcodes.GameEndRequestMessageg) { Field0 = 0 });
            s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<QuitGameMessage>().Any(), Soon);
            return s.Bot0.Client.MessagesAfter(mark).OfType<QuitGameMessage>().FirstOrDefault()?.Reason;
        }
        var ok = Expect(Reason() is 0, "273408/8: ending the game early only leaves it");
        Advance(s, AngelOfDeath, 7);
        var reason = Reason();
        return ok & Expect(reason is 10, $"273408/7: ending it after the last talk plays the ending and the credits (reason {reason})");
    }

    static bool Leftovers(Options o)
    {
        var ok = true;
        using (var s = Start(o, Harbinger, 12))
        {
            var arena = Enter(s, WorldSno.x1_urzael_arena);
            Advance(s, Harbinger, 14);
            ok &= Expect(s.WaitUntil(() => Standing(arena, ActorSno._x1_malthael).Count == 1, Soon), "285098/14: Malthael waits in the arena");
            Advance(s, Harbinger, 16);
            ok &= Expect(s.WaitUntil(() => Standing(arena, ActorSno._x1_malthael).Count == 0, Soon), "285098/16: and is gone after his talk");
        }
        using (var s = Start(o, Witch, 110))
        {
            var arena = Enter(s, WorldSno.x1_adria_boss_arena_02);
            Advance(s, Witch, 14);
            s.WaitUntil(() => !s.Game.HasActiveScene(arena), TimeSpan.FromSeconds(75));
            var (human, boss, prop) = (Standing(arena, ActorSno._x1_catacombs_adria).Count, Standing(arena, ActorSno._x1_adria_boss).Count,
                Standing(arena, ActorSno._x1_adria_boss_scriptedsequenceonly).Count);
            ok &= Expect(human == 0 && boss == 1 && prop == 0, $"257120/14: once changed, Adria the demon fights alone (human {human}, demon {boss}, transformation prop {prop})");
            Advance(s, Witch, 115);
            prop = Standing(arena, ActorSno._x1_adria_boss_scriptedsequenceonly).Count;
            ok &= Expect(prop == 0, $"257120/115: nor is the prop left behind ({prop})");
        }
        using (var s = Start(o, Souls, 34))
        {
            var courtyard = s.Game.GetWorld(WorldSno.x1_westm_deathorb_kerwinsrow);
            Go(s, courtyard, courtyard.GetActorBySNO(ActorSno._x1_death_orb_master_monster).Position);
            Advance(s, Souls, 40);
            ok &= Expect(Hears(s, 346287), "284683/40: Urzael cries out as the crucible breaks (346287)");
            ok &= Expect(s.WaitUntil(() => Standing(courtyard, ActorSno._x1_urzael_invisible).Count == 0, TimeSpan.FromSeconds(15)), "284683/40: and leaves no body behind");
        }
        return ok;
    }

    sealed record Spirit(string Class, bool Female, ActorSno Sno, int First, int[] Gossip1, int Second, int[] Gossip2);

    static readonly Spirit[] Spirits =
    {
        new("Barbarian", false, ActorSno._x1_fortress_spiritbarbarian, 335174, new[] { 312675, 312684, 312686 }, 308778, new[] { 312705, 314430 }),
        new("Crusader", false, ActorSno._x1_fortress_spiritcrusadermmaster, 336672, new[] { 315090, 315098, 334953 }, 314942, new[] { 315094, 315152, 315156 }),
        new("DemonHunter", false, ActorSno._x1_fortress_spiritdemonhunter, 336676, new[] { 315103, 315107, 315112 }, 314946, new[] { 315161, 315165 }),
        new("Monk", false, ActorSno._x1_fortress_spiritmonkpatriarch, 336678, new[] { 315116, 315120, 315122 }, 314950, new[] { 315169, 315173 }),
        new("Necromancer", false, ActorSno._x1_fortress_spiritnecromancerordan, 469534, new[] { 469593, 469602 }, 469645, new[] { 469651, 469661, 469669 }),
        new("Crusader", true, ActorSno._x1_fortress_spiritcrusaderfmaster, 336674, new[] { 319525, 319529, 323562 }, 319535, new[] { 319527, 319537, 319540 }),
        new("WitchDoctor", false, ActorSno._x1_fortress_spiritwitchdoctor, 336680, new[] { 315124, 315132 }, 314954, new[] { 315177, 315181 }),
        new("Wizard", false, ActorSno._x1_fortress_spiritwizard, 336682, new[] { 315140, 315144, 315148 }, 314958, new[] { 315185, 315189, 323631 }),
    };

    static bool FirstSpirits(Options o) => Meet(o, Spirits[..4]);
    static bool SecondSpirits(Options o) => Meet(o, Spirits[4..]);

    // Four heroes of different classes in one game: each one's spirit is theirs alone.
    static bool Meet(Options o, Spirit[] spirits)
    {
        using var s = Start(o, AngelOfDeath, 30, spirits.Select(x => (x.Class, x.Female)).ToArray());
        var ok = true;
        InteractiveNPC In(World world, ActorSno sno) => world.GetActorsBySNO(sno).OfType<InteractiveNPC>().First();
        void Gather(World world)
        {
            foreach (var bot in s.Bots) Go(s, bot, world, In(world, spirits[0].Sno).Position);
        }
        bool SeesOnlyTheirs(World world, int i) => Spirits.All(x => world.GetActorsBySNO(x.Sno).Any(a => a.IsRevealedToPlayer(s.Bots[i].Player)) == (x == spirits[i]));

        var upper = s.Game.GetWorld(WorldSno.x1_fortress_level_01);
        Advance(s, AngelOfDeath, 12);
        Gather(upper);
        for (var i = 0; i < spirits.Length; i++)
        {
            var (spirit, talks) = (spirits[i], s.Bots[i].Player.Conversations);
            ok &= Expect(s.WaitUntil(() => talks.Plays(spirit.First) == 1, Soon) && spirits.Where(x => x != spirit).All(x => talks.Plays(x.First) == 0),
                $"273408/12: {spirit.Sno} alone speaks to the {spirit.Class} ({spirit.First}: {talks.Plays(spirit.First)})");
            ok &= Expect(SeesOnlyTheirs(upper, i), $"273408/12: the {spirit.Class} sees no other spirit");
        }
        s.WaitUntil(() => false, TimeSpan.FromSeconds(6));
        Advance(s, AngelOfDeath, 36);
        foreach (var spirit in spirits)
            ok &= Expect(s.WaitUntil(() => spirit.Gossip1.All(In(upper, spirit.Sno).OffersConversation), Moment), $"273408/36: {spirit.Sno} has {spirit.Gossip1.Length} topics");

        var lower = s.Game.GetWorld(WorldSno.x1_fortress_level_02);
        Advance(s, AngelOfDeath, 65);
        Gather(lower);
        ok &= Expect(spirits.All(x => !Shown(In(lower, x.Sno))), "273408/65: no spirit waits beside the Soul Grinder yet");
        Advance(s, AngelOfDeath, 3);
        for (var i = 0; i < spirits.Length; i++)
        {
            var (spirit, bot, npc) = (spirits[i], s.Bots[i], In(lower, spirits[i].Sno));
            ok &= Expect(s.WaitUntil(() => SeesOnlyTheirs(lower, i), Soon), $"273408/3: the {spirit.Class} finds {spirit.Sno} again, and no other");
            bot.Use(-1, npc);
            ok &= Expect(s.WaitUntil(() => bot.Player.Conversations.Plays(spirit.Second) == 1, Soon), $"273408/3: {spirit.Sno} speaks a second time ({spirit.Second})");
            ok &= Expect(spirit.Gossip2.All(npc.OffersConversation), $"273408/3: with {spirit.Gossip2.Length} topics");
        }
        s.WaitUntil(() => false, TimeSpan.FromSeconds(4));
        var findings = PlaythroughWatch.Findings(s.Game).Where(f => f.Sno.StartsWith("_x1_fortress_spirit")).ToList();
        return ok & Expect(findings.Count == 0, $"the watch takes no hidden spirit for a fault ({string.Join("; ", findings.Take(3))})");
    }

    static bool Myriam(Options o)
    {
        using var s = Start(o, Souls, 62);
        var ok = true;
        var court = Enter(s, WorldSno.x1_westm_deathorb_gideonscourt);
        Advance(s, Souls, 57);
        ok &= Expect(Hears(s, 313333), "284683/57: the hero sizes up the death maiden (313333)");
        Go(s, court, new Vector3D(385.6f, 289.3f, -18.6f));
        Advance(s, Souls, 30);
        ok &= Expect(Hears(s, 325537), "284683/30: Myriam thanks the hero (325537)");
        Advance(s, Souls, 32);
        ok &= Expect(Hears(s, 305820), "284683/32: she urges the hero on (305820)");
        ok &= Expect(Heard(s, 351567) == 0, "284683/32: Malthael is not in sight yet");
        Go(s, court, court.GetActorBySNO(ActorSno._x1_malthael_deathorbevent).Position);
        ok &= Expect(Hears(s, 351567), "284683/32: Malthael is watching (351567)");
        // Without the long pauses between her lines.
        ActV.RoadTalkPace = 0.02f;
        var cemetery = s.Game.GetWorld(WorldSno.x1_westm_graveyard_deathorb);
        Go(s, cemetery, cemetery.StartingPoints.First().Position);
        Advance(s, Souls, 55);
        ok &= Expect(Hears(s, 307395), "284683/55: she talks in the cemetery (307395)");
        foreach (var line in new[] { 273981, 275908, 308292 })
            ok &= Expect(s.WaitUntil(() => Heard(s, line) == 1, TimeSpan.FromSeconds(30)), $"284683/55: and on the way ({line})");
        var courtyard = s.Game.GetWorld(WorldSno.x1_westm_deathorb_kerwinsrow);
        Go(s, courtyard, courtyard.GetStartingPointById(172).Position);
        ok &= Expect(Heard(s, 327931) == 0, "284683/55: she is silent on entering Nobles' Rest");
        var crucible = courtyard.GetActorBySNO(ActorSno._x1_death_orb_master_monster).Position;
        Go(s, courtyard, new Vector3D(crucible.X + 125f, crucible.Y + 115f, crucible.Z));
        ok &= Expect(Hears(s, 327931) && At(s, Souls, 55), $"284683/55: until the crossing is in sight (327931, {Step(s)})");
        Go(s, courtyard, new Vector3D(crucible.X + 95f, crucible.Y + 90f, crucible.Z));
        return ok & Expect(Hears(s, 249324) && At(s, Souls, 49), $"284683/49: where she waits (249324, {Step(s)})");
    }

    static bool Lorath(Options o)
    {
        using var s = Start(o, Witch, -1);
        Enter(s, WorldSno.x1_westmarch_hub);
        Advance(s, Witch, 67);
        // Myriam's word about Adria comes first.
        var ok = Expect(s.WaitUntil(() => Heard(s, 346844) == 1, TimeSpan.FromSeconds(30)), "257120/67: Lorath insists on coming along (346844)");
        return ok & Expect(!s.WaitUntil(() => Heard(s, 305750) > 0, Moment) && s.Game.GetWorld(WorldSno.x1_westmarch_hub).Actors.Values.OfType<InteractiveNPC>()
            .All(npc => !npc.OffersConversation(305750)), "257120/67: Myriam does not tell of her rescue again (305750)");
    }
}
