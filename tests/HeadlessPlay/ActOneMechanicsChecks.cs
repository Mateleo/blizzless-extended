using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using static HeadlessPlay.EscortStoryChecks;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// What a quest step of Act I waits for, and in which order its fights, talks and companions come (retail: Pbs-B7Jci9g).
internal static class ActOneMechanicsChecks
{
    const int BlackKing = 72061, ShatteredCrown = 72221, BrokenBlade = 72738, Wortham = 73236;

    public static bool Run(Options o) => Beacons(o) & DrownedTemple(o) & OldMill(o) & LeahInWortham(o) & Templar(o) & Mira(o);

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(5);

    static int Plays(Session s, int conversation) => s.Bot0.Player.Conversations.Plays(conversation);

    static bool At(Session s, int quest, int step, string what) =>
        Expect(s.WaitUntil(() => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step, Soon), $"{what} opens {quest}/{step} (now {Step(s)})");

    static bool Still(Session s, int step, string what) => Expect(s.Game.CurrentStep == step, $"{what} leaves the step at {step} (now {Step(s)})");

    // Waits for the line, checks what must hold while it is heard, then ends it as the hero would by clicking through.
    static bool Hears(Session s, int conversation, string when, Func<bool> meanwhile = null)
    {
        var ok = Expect(s.WaitUntil(() => Plays(s, conversation) >= 1, TimeSpan.FromSeconds(12)), $"{Step(s)}: {when}, conversation {conversation} plays");
        if (meanwhile != null) ok &= meanwhile();
        lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.Stop(conversation);
        return ok;
    }

    static bool Offered(Session s, Actor npc, int conversation) => Expect(
        s.WaitUntil(() => npc != null && npc.Attributes[GameAttributes.Conversation_Icon, s.Bot0.Player.PlayerIndex] == 2 && QuestMarkerChecks.Marked(s.Bot0, npc), Soon) &&
        !s.Bot0.Player.Conversations.IsOpen(conversation) && Plays(s, conversation) == 0,
        $"{Step(s)}: {npc?.SNO.ToString() ?? "nobody"} waits with {conversation}, the ! and the marker " +
        $"(icon {npc?.Attributes[GameAttributes.Conversation_Icon, s.Bot0.Player.PlayerIndex]}, plays {Plays(s, conversation)})");

    static void Kill(Session s, params Actor[] victims)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
            foreach (var victim in victims.Where(v => v is { Dead: false }))
                new DeathPayload(new PowerContext { User = player, World = victim.World }, DamageType.Physical, victim).Apply();
    }

    static Actor[] QuestMonsters(World world) => world.Actors.Values
        .Where(a => a is Monster { Dead: false } && Shown(a) && a.Attributes[GameAttributes.Quest_Monster] && !a.Attributes[GameAttributes.Untargetable]).ToArray();

    static bool HeadedFor(Session s, int step) => s.WaitUntil(() => s.Game.CurrentStep == step, TimeSpan.FromSeconds(2));

    static bool Beacons(Options o)
    {
        const ActorSno honor = ActorSno._a1dun_caves_nephalem_altar_a_chest_03, light = ActorSno._a1dun_caves_nephalem_altar_a_chest_03_b;
        using var s = Start(o, 0, BrokenBlade, 12);
        var ok = Expect(s.Game.QuestManager.Quests[BrokenBlade].Steps[12].Objectives.Count == 2, "72738/12 has an objective per beacon");
        var mark = s.Bot0.Client.MarkInbox();
        List<QuestCounterMessage> Counters() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>()
            .Where(m => m.snoQuest == BrokenBlade && m.StepID == 12).ToList();

        ok &= Open(light);
        s.WaitUntil(() => Counters().Count > 0, Soon);
        ok &= Expect(Counters().Count > 0 && Counters().All(m => m.TaskIndex == 1 && m.Checked == 1),
            $"the Beacon of Light ticks its own line only ({string.Join(", ", Counters().Select(m => $"{m.TaskIndex}:{m.Checked}"))})");
        ok &= Still(s, 12, "one beacon");
        ok &= Open(honor);
        ok &= Expect(Counters().Any(m => m.TaskIndex == 0 && m.Checked == 1), "the Beacon of Honor ticks the first line");
        return ok & At(s, BrokenBlade, 14, "the second beacon");

        bool Open(ActorSno sno)
        {
            var chest = new[] { WorldSno.trdun_cave_nephalem_01, WorldSno.trdun_cave_nephalem_02 }
                .Select(w => s.Game.GetWorld(w).GetActorBySNO(sno)).FirstOrDefault(a => a != null);
            if (!Expect(chest != null, $"{sno} stands in its crypt")) return false;
            Go(s, chest.World, chest.Position);
            s.WaitUntil(() => chest.TryGetDynamicID(s.Bot0.Player, out _), Soon);
            s.Bot0.Use(-1, chest);
            return Expect(s.WaitUntil(() => chest.Attributes[GameAttributes.Gizmo_Has_Been_Operated] || s.Game.CurrentStep != 12, Soon), $"{sno} opens");
        }
    }

    static bool DrownedTemple(Options o)
    {
        const int none = 133216, rise = 133356, reborn = 108256, enter = 133372, taunt = 198925, fill = 133487;
        using var s = Start(o, 0, BrokenBlade, 38);
        var temple = s.Game.GetWorld(WorldSno.trdun_cave_nephalem_03);
        Go(s, temple, new Vector3D(292f, 300f, -76f));
        var maghda = temple.GetActorBySNO(ActorSno._maghda_a_tempprojection);
        var ok = Expect(maghda != null && !Shown(maghda), "Maghda does not wait by the shard before she speaks");
        Kill(s, Enumerable.Range(0, 14).Select(_ => temple.SpawnMonster(ActorSno._skeleton_b, new Vector3D(285f, 320f, -76f))).ToArray());
        ok &= Hears(s, none, "after the 14 skeletons", () => Expect(Plays(s, reborn) == 0, "Alaric does not praise the hero before the fight"));
        ok &= At(s, BrokenBlade, 69, "Ezek's arrival");
        ok &= Hears(s, rise, "as Ezek calls his brothers");
        List<Actor> Prophets() => temple.GetActorsBySNO(ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton,
            ActorSno._nephalem_ghost_a_drownedtemple_martyr1_skeleton, ActorSno._nephalem_ghost_a_drownedtemple_martyr2_skeleton,
            ActorSno._nephalem_ghost_a_drownedtemple_martyr3_skeleton).Where(a => a is Monster { Dead: false } && Shown(a)).ToList();
        ok &= Expect(Prophets().Count == 4, $"Ezek fights beside his three brothers ({Prophets().Count})");
        Kill(s, Prophets().Where(a => a.SNO == ActorSno._nephalem_ghost_a_drownedtemple_martyr_skeleton).ToArray());
        HeadedFor(s, 99);
        ok &= Still(s, 69, "Ezek's death alone") & Expect(Plays(s, reborn) == 0, "Alaric waits for the brothers' end");
        Kill(s, Prophets().ToArray());
        ok &= At(s, BrokenBlade, 99, "the last of the four");
        var alaric = temple.GetActorsBySNO(ActorSno._ghostknight1_festering).FirstOrDefault(Shown);
        ok &= Offered(s, alaric, reborn);
        if (alaric != null)
        {
            Go(s, temple, alaric.Position);
            s.Bot0.Use(-1, alaric);
        }
        ok &= Hears(s, reborn, "when the hero talks to Alaric") & Hears(s, enter, "after his praise");
        ok &= At(s, BrokenBlade, 103, "Alaric's leave to enter");

        var shard = temple.GetActorBySNO(ActorSno._trdun_cave_swordofjustice_shard);
        Go(s, temple, new Vector3D(shard.Position.X + 12f, shard.Position.Y + 6f, shard.Position.Z));
        HeadedFor(s, 71);
        ok &= Still(s, 103, "reaching the shard") & Hears(s, taunt, "beside the shard", () => Expect(Shown(maghda), "Maghda appears"));
        ok &= Hears(s, fill, "after her taunt");
        s.WaitUntil(() => QuestMonsters(temple).Length > 0, Soon);
        var cult = QuestMonsters(temple);
        ok &= Expect(cult.Length >= 6, $"her cult attacks ({string.Join(", ", cult.GroupBy(a => a.SNO).Select(g => $"{g.Count()} {g.Key}"))})");
        ok &= Expect(temple.GetActorsBySNO(ActorSno._maghda_a_tempprojection).All(a => !Shown(a)), "Maghda leaves them to it");
        Kill(s, cult.Skip(1).ToArray());
        ok &= Still(s, 103, "the ambush with a cultist left");
        Kill(s, cult);
        ok &= At(s, BrokenBlade, 71, "the won ambush");
        Go(s, temple, shard.Position);
        s.Bot0.Use(-1, shard);
        return ok & At(s, BrokenBlade, 56, "taking the shard") & Expect(Plays(s, reborn) == 1, $"Alaric praises the hero once ({Plays(s, reborn)})");
    }

    static bool OldMill(Options o)
    {
        const ActorSno lyndon = ActorSno._scoundrelnpc, nigel = ActorSno._graverobber_c_nigel;
        const int call = 141772, story = 111893, girl = 167656, confrontation = 167677, attack = 174043, last = 141765, relic = 111899, betrothed = 223934;
        using var s = Start(o, 0, BrokenBlade, 86);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var scoundrel = town.GetActorBySNO(lyndon);
        var post = new Vector3D(scoundrel.Position.X, scoundrel.Position.Y, scoundrel.Position.Z);
        var ok = Expect(QuestMonsters(town).All(a => a.CurrentScene?.SceneSNO.Id != 78212), "nobody at the mill is an objective yet");
        Go(s, town, new Vector3D(post.X + 32f, post.Y + 20f, post.Z));
        ok &= Hears(s, call, "within earshot of the scoundrel", () => Expect(Plays(s, story) == 0, "he calls before he explains"));
        Go(s, town, new Vector3D(post.X + 6f, post.Y + 6f, post.Z));
        ok &= Hears(s, story, "beside the scoundrel") & At(s, BrokenBlade, 88, "his plea");
        ok &= Following(s, lyndon, 0) & Hears(s, girl, "on the way to the gate") & At(s, BrokenBlade, 90, "his story");
        HeadedFor(s, 92);
        ok &= Expect(Plays(s, confrontation) == 0, "the brigands say nothing while the hero is at the gate") & Following(s, lyndon, 0);

        var leader = town.GetActorBySNO(ActorSno._graverobber_d_npc);
        ok &= Expect(leader.Attributes[GameAttributes.Untargetable], "the brigands can't be attacked before the talk");
        Go(s, town, new Vector3D(leader.Position.X + 10f, leader.Position.Y + 6f, leader.Position.Z));
        ok &= Hears(s, confrontation, "in front of the brigands") & At(s, BrokenBlade, 92, "their threat");
        s.WaitUntil(() => QuestMonsters(town).Length > 0, Soon);
        var gang = QuestMonsters(town);
        ok &= Expect(gang.Length >= 5 && gang.All(a => a.SNO != nigel) && !town.GetActorsBySNO(nigel).Any(Shown),
            $"the brigands attack without Nigel ({string.Join(", ", gang.GroupBy(a => a.SNO).Select(g => $"{g.Count()} {g.Key}"))})");
        ok &= Expect(Plays(s, attack) == 0, "Nigel is not heard yet");
        Kill(s, gang);
        ok &= Hears(s, attack, "once they are dead");
        gang = QuestMonsters(town);
        ok &= Expect(gang.Any(a => a.SNO == nigel), "Nigel attacks") & Still(s, 92, "the first brigands' death");
        Kill(s, gang);
        ok &= Hears(s, last, "as Nigel dies", () => Still(s, 92, "his threat")) & At(s, BrokenBlade, 94, "the end of his threat");
        ok &= Following(s, lyndon, 0) & Offered(s, scoundrel, relic);

        var mark = s.Bot0.Client.MarkInbox();
        bool Asked() => s.Bot0.Client.MessagesAfter(mark).OfType<HirelingSwapMessage>().Any(m => m.NewClass == 2);
        Go(s, town, scoundrel.Position);
        s.Bot0.Use(-1, scoundrel);
        ok &= Hears(s, relic, "when the hero talks to him") & At(s, BrokenBlade, 112, "the relic");
        s.WaitUntil(() => Escorts(s, lyndon).Count == 1, Soon);
        ok &= Following(s, lyndon, 1) & Expect(!Asked() && !s.Bot0.Player.HirelingScoundrelUnlocked, "he does not ask to be hired at the mill");
        var alaric = town.GetActorsBySNO(ActorSno._ghostknight1_festering).First();
        var waypoint = town.GetActorsBySNO(ActorSno._waypoint).MinBy(w => MovementHelpers.GetDistance(w.Position, alaric.Position));
        ok &= Expect(s.WaitUntil(() => QuestMarkerChecks.Marked(s.Bot0, waypoint), Soon), "the marker leads to the waypoint by the temple");
        Go(s, town, new Vector3D(waypoint.Position.X + 6f, waypoint.Position.Y, waypoint.Position.Z));
        ok &= Hears(s, betrothed, "at the waypoint", () => Still(s, 112, "reaching the waypoint") & Expect(!Asked(), "he talks before he asks"));
        ok &= At(s, BrokenBlade, 8, "his farewell") & Expect(s.WaitUntil(Asked, Soon) && s.Bot0.Player.HirelingScoundrelUnlocked, "he then asks to be hired");
        return ok & Following(s, lyndon, 0) & Expect(Plays(s, betrothed) == 1, "his farewell is heard once");
    }

    static bool LeahInWortham(Options o)
    {
        const ActorSno leah = ActorSno._leah, inWortham = ActorSno._leah_in_wortham;
        using var s = Start(o, 0, Wortham, -1);
        Advance(s, Wortham, 34);
        s.WaitUntil(() => Escorts(s, leah).Count == 1, Soon);
        var ok = Following(s, leah, 1);
        var village = s.Game.GetWorld(WorldSno.trout_townattack);
        Go(s, village, village.GetStartingPointById(116).Position);
        Advance(s, Wortham, 20);
        s.WaitUntil(() => Escorts(s, inWortham).Count == 1, Soon);
        ok &= Escorted();
        Advance(s, Wortham, 59);
        ok &= Escorted();
        Go(s, village, new Vector3D(565f, 575f, 70f));
        Kill(s, village.GetActorsBySNO(ActorSno._townattackcultistmelee).Where(a => a.CurrentScene?.SceneSNO.Id == 76000).ToArray());
        ok &= Hears(s, 194933, "once the cultists are dead", () => Standing(s, village, 1, ActorSno._maghda_a_tempprojection));
        ok &= Hears(s, 194942, "after her first threat") & At(s, Wortham, 11, "Maghda's last threat");
        ok &= Expect(s.WaitUntil(() => !village.GetActorsBySNO(ActorSno._maghda_a_tempprojection).Any(Shown), Soon), "Maghda's image leaves with her last word");
        ok &= Escorted();
        Advance(s, Wortham, 16);
        ok &= Escorted();
        Advance(s, Wortham, 63);
        ok &= Escorted();
        Advance(s, Wortham, 65);
        ok &= Hears(s, 129613, "with the village saved", Escorted);
        s.WaitUntil(() => Escorts(s, inWortham).Count == 0, Soon);
        ok &= Following(s, inWortham, 0) & Following(s, leah, 0) & Standing(s, village, 0, inWortham, leah);
        var cellar = s.Game.GetWorld(WorldSno.trout_townattack_chapelcellar_a);
        Go(s, cellar, cellar.StartingPoints.First().Position);
        Advance(s, Wortham, 69);
        ok &= Hears(s, 143182, "with the sword piece lost");
        Go(s, WorldSno.trout_town);
        return ok & Following(s, leah, 0) & Expect(s.Game.GetWorld(WorldSno.trout_town).GetActorsBySNO(leah, inWortham).Count(Shown) <= 1, "at most one Leah is in New Tristram");

        bool Escorted() => Following(s, inWortham, 1) & Following(s, leah, 0) & Standing(s, village, 1, inWortham, leah);
    }

    static bool Templar(Options o)
    {
        const ActorSno captive = ActorSno._templarnpc_imprisoned, armoured = ActorSno._templarnpc;
        using var s = Start(o, 0, BlackKing, -1);
        Advance(s, BlackKing, 37);
        var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        var warrior = level.GetActorBySNO(captive);
        Vector3D In(int scene, float x, float y) => level.Scenes.Values.First(sc => sc.SceneSNO.Id == scene).Position + new Vector3D(x, y, 0f);
        Go(s, level, new Vector3D(warrior.Position.X + 25f, warrior.Position.Y, warrior.Position.Z));
        var ok = Hears(s, 104695, "beside the ritual");
        Kill(s, level.GetActorsBySNO(ActorSno._triunecultist_a_templar).Where(a => MovementHelpers.GetDistance(a.Position, warrior.Position) < 80f).ToArray());
        HeadedFor(s, 40);
        ok &= Still(s, 37, "the seventh cultist") & Offered(s, warrior, 104408);
        ok &= Hears(s, 103964, "once he is free") & Hears(s, 104033, "right after");
        Go(s, level, warrior.Position);
        s.Bot0.Use(-1, warrior);
        ok &= Hears(s, 104408, "when the hero talks to the warrior", () => Still(s, 37, "his answer")) & At(s, BlackKing, 40, "the end of his answer");
        ok &= Following(s, captive, 1) & Following(s, armoured, 0) & Hears(s, 144816, "on the way to his gear");
        Go(s, level, In(91612, 105.65f, 162.41f));
        ok &= Hears(s, 104474, "above the pit");
        Go(s, level, In(91612, 168.2f, 98.35f));
        ok &= Hears(s, 104627, "at the crossroads to his weapons");
        var stash = level.GetActorBySNO(ActorSno._templarintro_stash);
        Go(s, level, stash.Position);
        s.Bot0.Use(-1, stash);
        ok &= At(s, BlackKing, 42, "his stash");
        s.WaitUntil(() => Escorts(s, armoured).Count == 1, Soon);
        ok &= Following(s, armoured, 1) & Following(s, captive, 0) & Standing(s, level, 1, armoured, captive) & Hears(s, 168278, "in his armour");
        List<Actor> Walls() => level.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Where(w => w.Position.Z > -23f).ToList();
        ok &= Expect(Walls().Count > 0, "a bone wall bars the way");
        Go(s, level, In(32993, 140.63f, 105.42f));
        ok &= Hears(s, 104877, "in front of it") & Hears(s, 105561, "right after") &
            Expect(s.WaitUntil(() => Walls().Count == 0, Soon), $"it breaks ({Walls().Count} left)");
        var jondar = level.GetActorBySNO(ActorSno._adventurer_d_templarintrounique);
        Go(s, level, new Vector3D(jondar.Position.X + 20f, jondar.Position.Y, jondar.Position.Z));
        ok &= Hears(s, 168282, "in Jondar's sight");
        Kill(s, jondar);
        ok &= At(s, BlackKing, 56, "Jondar's death") & Hears(s, 104670, "as he dies", () => Expect(Plays(s, 104676) == 0, "Kormac waits for his last words"));
        ok &= Hears(s, 104676, "after that", () => Following(s, armoured, 1)) & At(s, BlackKing, 44, "the end of his offer");
        return ok & Following(s, armoured, 0) & Following(s, captive, 0) & Standing(s, level, 0, armoured, captive);
    }

    static bool Mira(Options o)
    {
        const ActorSno risen = ActorSno._zombieskinny_a_leahinn;
        using var s = Start(o, 0, ShatteredCrown, 41);
        Advance(s, ShatteredCrown, 43);
        var cellar = s.Game.GetWorld(WorldSno.trout_oldtristram_cellar_f);
        Go(s, cellar, cellar.StartingPoints.First().Position);
        Kill(s, Enumerable.Range(0, 14).Select(_ => cellar.SpawnMonster(risen, s.Bot0.Player.Position)).ToArray());
        bool Waits() => Still(s, 43, "a line of the scene") & Expect(!cellar.GetActorsBySNO(ActorSno._zombiefemale_a_blacksmitha).Any(Shown), "Mira has not turned yet");
        return Hears(s, 131345, "after the 14th villager", Waits) & Hears(s, 193264, "after her cry", Waits) & At(s, ShatteredCrown, 51, "Haedrig's answer") &
            Expect(s.WaitUntil(() => cellar.GetActorsBySNO(ActorSno._zombiefemale_a_blacksmitha).Any(Shown), Soon), "Mira turns");
    }
}
