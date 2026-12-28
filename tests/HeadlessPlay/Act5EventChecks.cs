using System.Text.Json;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
using DiIiS_NA.REST;
using QuestStepComplete = D3.Quests.QuestStepComplete;
using static HeadlessPlay.Scenarios;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Act V's side events, the lines of its story beside them, the health of bosses and the pilot's gear (retail: Pbs-B7Jci9g).
internal static class Act5EventChecks
{
    const int Fall = 251355, Harbinger = 285098, Witch = 257120, Battlefields = 273790, AngelOfDeath = 273408;
    static readonly TimeSpan Moment = TimeSpan.FromSeconds(1), Soon = TimeSpan.FromSeconds(10), Scene = TimeSpan.FromSeconds(45);

    static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead;

    static Session Start(Options o, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"ev5{Guid.NewGuid():N}"), act: 400, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    static World Go(Session s, World world, Vector3D at)
    {
        var bot = s.Bot0;
        lock (s.Game.UpdateLock)
        {
            if (bot.Player.World == world) bot.Player.Teleport(at);
            else bot.Player.ChangeWorld(world, at);
        }
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld && bot.Player.World == world && !bot.Player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(20));
        bot.MoveTo(bot.Player.Position);
        s.WaitUntil(() => false, TimeSpan.FromMilliseconds(300));
        return world;
    }

    static World Enter(Session s, WorldSno sno) => Go(s, s.Game.GetWorld(sno), s.Game.GetWorld(sno).StartingPoints[0].Position);

    static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    static void Kill(Session s, Actor monster)
    {
        lock (s.Game.UpdateLock)
        {
            if (monster.Dead || monster.World == null) return;
            monster.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = monster.World }, DamageType.Physical, monster).Apply();
        }
    }

    static bool Hears(Session s, string beat, int line, TimeSpan? time = null) =>
        Expect(s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(line) > 0, time ?? Soon) && s.Bot0.Player.Conversations.Plays(line) == 1,
            $"{beat} ({line}, heard {s.Bot0.Player.Conversations.Plays(line)} times)");

    // A hero in one of the events: goes where it plays, kills what it marks and clicks through its dialogs.
    sealed class Visit(Session s, int quest, string name, World world, Vector3D origin)
    {
        GameMessage _start = s.Bot0.Client.MarkInbox(), _seen = s.Bot0.Client.MarkInbox();
        public bool Ok { get; private set; } = true;

        public Vector3D Spot(float x, float y, float z = 0f) => origin + new Vector3D(x, y, z);

        public bool That(bool condition, string what)
        {
            Ok &= Expect(condition, $"{quest} {name}: {what}");
            return condition;
        }

        public bool Reached(int step) => s.Game.QuestManager.SideQuests.TryGetValue(quest, out var event_) &&
            event_.Steps.Values.Any(previous => previous.NextStep == step && previous.Completed);

        bool Wait(Func<bool> condition, TimeSpan time, Action meanwhile = null) => s.WaitUntil(() =>
        {
            foreach (var message in s.Bot0.Client.MessagesAfter(_seen))
            {
                _seen = message;
                if (message is PlayConvLineMessage { PlayLineParams: var line })
                    s.Bot0.Client.Send(new AdvanceConvMessage { Id = (int)Opcodes.AdvanceConvMessage, SNOConversation = line.SNOConversation, PlayLineParamsId = line.LineID });
            }
            if (condition()) return true;
            meanwhile?.Invoke();
            return false;
        }, time);

        public void Go(float x, float y, float z = 0f) => Act5EventChecks.Go(s, world, Spot(x, y, z));
        public void Go(Actor to) => Act5EventChecks.Go(s, world, to.Position);

        public void Step(int step, string what, TimeSpan? time = null) => That(Wait(() => Reached(step), time ?? Soon), $"step {step}, {what}");

        public void Hear(int line, string who, TimeSpan? time = null) =>
            That(Wait(() => s.Bot0.Player.Conversations.Plays(line) > 0, time ?? Soon) && s.Bot0.Player.Conversations.Plays(line) == 1,
                $"{who} ({line}, heard {s.Bot0.Player.Conversations.Plays(line)} times)");

        IEnumerable<Actor> Foes() => world.Actors.Values.Where(a => a is Monster && !a.Dead && a.Attributes[GameAttributes.Quest_Monster]);

        public void KillFoes(int step, string what, TimeSpan? time = null)
        {
            var killed = 0;
            var ended = Wait(() => Reached(step), time ?? Scene, () =>
            {
                lock (s.Game.UpdateLock)
                    if (!Reached(step)) foreach (var foe in Foes().ToList())
                    {
                        Kill(s, foe);
                        killed++;
                    }
            });
            That(ended && killed > 0, $"step {step}, {what} ({killed} killed)");
        }

        public void Talk(ActorSno sno, int conversation, int step, string what)
        {
            InteractiveNPC Host() => world.GetActorsBySNO(sno).OfType<InteractiveNPC>().FirstOrDefault(npc => Shown(npc) && npc.OffersConversation(conversation));
            if (!That(Wait(() => Host() != null, Scene), $"{sno} offers {conversation}")) return;
            var host = Host();
            That(Wait(() => host.Attributes[GameAttributes.Conversation_Icon, s.Bot0.Player.PlayerIndex] is 2 or 6, Moment) && !s.Bot0.Player.Conversations.IsOpen(conversation), $"{conversation} waits for a click");
            Go(host);
            s.Bot0.Use(-1, host);
            That(Wait(() => Reached(step), Scene) && s.Bot0.Player.Conversations.Plays(conversation) == 1, $"step {step}, {what}");
        }

        public bool Pays()
        {
            List<QuestStepComplete> Boxes() => s.Bot0.Client.MessagesAfter(_start).OfType<QuestStepCompleteMessage>()
                .Select(m => m.QuestStepComplete).Where(box => box.Reward.SnoQuest == quest).ToList();
            Wait(() => Boxes().Count > 0 && s.Game.QuestManager.SideQuests[quest].Completed, Soon);
            return That(Boxes() is [{ IsQuestComplete: true }] && s.Game.QuestManager.SideQuests[quest].Completed, $"ends with one reward ({Boxes().Count})") && Ok;
        }
    }

    static bool House(Session s, WorldSno sno, int quest, string name, Action<Visit> play)
    {
        try
        {
            var visit = new Visit(s, quest, name, Enter(s, sno), new Vector3D(0f, 0f, 0f));
            play(visit);
            return visit.Pays();
        }
        catch (Exception e) { return Expect(false, $"{quest} {name}: {e.GetType().Name}: {e.Message}"); }
    }

    // Not every map has the scene of every event, so one is laid where its exits fit. Gives back the layouts as they were.
    static Action Lay(WorldSno sno, int[] scenes)
    {
        var undo = new List<Action>();
        var tiles = ((DiIiS_NA.Core.MPQ.FileFormats.World)MPQStorage.Data.Assets[SNOGroup.Worlds][(int)sno].Data).DRLGParams.SelectMany(p => p.Tiles);
        if (tiles.FirstOrDefault(t => scenes.Contains(t.SNOScene)) is not { } tile || !DRLGTemplate.Templates.TryGetValue(sno, out var layouts)) return () => { };
        foreach (var layout in layouts)
            for (var y = 0; y < layout.map.Count; y++)
            {
                var row = layout.map[y];
                var x = row.FindIndex(cell => cell == tile.ExitDirectionBits);
                if (x < 0 || (x, y) == (layout.enterPositionX, layout.enterPositionY) || (x, y) == (layout.exitPositionX, layout.exitPositionY)) continue;
                row[x] = tile.SNOScene;
                undo.Add(() => row[x] = tile.ExitDirectionBits);
                break;
            }
        return () => undo.ForEach(put => put());
    }

    static bool InScene(Options o, WorldSno sno, int quest, string name, int[] scenes, Action<Session, World, Visit> play)
    {
        var restore = Lay(sno, scenes);
        try
        {
            for (var map = 0; map < 12; map++)
            {
                using var s = Start(o, Witch, -1);
                var world = s.Game.GetWorld(sno);
                if (world.Scenes.Values.FirstOrDefault(scene => scenes.Contains(scene.SceneSNO.Id)) is not { } place) continue;
                Enter(s, sno);
                var visit = new Visit(s, quest, name, world, place.Position);
                play(s, world, visit);
                return visit.Pays();
            }
            return Expect(false, $"{quest} {name}: no map had its scene");
        }
        catch (Exception e) { return Expect(false, $"{quest} {name}: {e.GetType().Name}: {e.Message}"); }
        finally { restore(); }
    }

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var check in new Func<Options, bool>[] { Doors, Houses, Park, Research, Treasure, Hive, War, Overlook, Marsh, Fortress, BossHealth, FullBag })
            try { ok &= check(o); }
            catch (Exception e) { ok = Expect(false, $"{check.Method.Name}: {e.GetType().Name}: {e.Message}"); }
        return ok;
    }

    static readonly WorldSno[] HouseWorlds =
    {
        WorldSno.x1_westm_int_rescue_guards_01, WorldSno.x1_westm_int_gen_a_01_captainstokely, WorldSno.x1_westm_int_gen_a_03_kingevent01, WorldSno.x1_westm_int_rescue_guards_02,
        WorldSno.x1_westm_int_gen_b_02_kingevent02, WorldSno.x1_westm_int_gen_a_01zombiesorcerer, WorldSno.x1_westm_int_gen_a_04_kingevent03,
    };

    static bool Doors(Options o)
    {
        using var s = Start(o, Harbinger, -1);
        var doors = new List<Portal>();
        foreach (var street in new[] { WorldSno.x1_westm_zone_01, WorldSno.x1_westm_zone_03 })
            doors.AddRange(Enter(s, street).Actors.Values.OfType<Portal>().Where(p => HouseWorlds.Contains((WorldSno)p.Destination.WorldSNO)));
        var ok = Expect(HouseWorlds.All(house => doors.Count(d => d.Destination.WorldSNO == (int)house) == 1),
            $"each of the {HouseWorlds.Length} houses has one door on the streets of Westmarch ({string.Join(", ", doors.Select(d => (WorldSno)d.Destination.WorldSNO))})");
        foreach (var door in doors)
        {
            var (street, house) = (door.World, (WorldSno)door.Destination.WorldSNO);
            Go(s, street, door.Position);
            s.Bot0.Use(-1, door);
            var entered = s.WaitUntil(() => s.Bot0.Player.World.SNO == house, Soon);
            s.Bot0.CompleteLoad();
            s.WaitUntil(() => s.Bot0.InWorld && !s.Bot0.Player.Attributes[GameAttributes.Loading], Soon);
            var exit = s.Bot0.Player.World.Actors.Values.OfType<Portal>().FirstOrDefault(p => p.Destination.WorldSNO == (int)street.SNO);
            if (entered && exit != null)
            {
                s.WaitUntil(() => false, Moment);
                Go(s, exit.World, exit.Position);
                s.Bot0.Use(-1, exit);
            }
            ok &= Expect(entered && exit != null && s.WaitUntil(() => s.Bot0.Player.World == street, Soon) && PowerMath.Distance2D(s.Bot0.Player.Position, door.Position) < 40f,
                $"{house}: its door leads in and back out to {street.SNO}");
            s.Bot0.CompleteLoad();
            s.WaitUntil(() => s.Bot0.InWorld && !s.Bot0.Player.Attributes[GameAttributes.Loading], Soon);
        }
        return ok;
    }

    static bool Houses(Options o)
    {
        using var s = Start(o, Harbinger, -1);
        var hero = s.Bot0.Player;
        var ok = House(s, HouseWorlds[0], 322261, "Last Stand", v =>
        {
            v.Go(155f, 190f);
            v.Hear(303779, "a soldier calls for help");
            v.KillFoes(3, "the reapers fall");
            v.Talk(ActorSno._x1_survivorcaptain_rescue_guards, 310716, 5, "the captain gives thanks");
        });
        ok &= House(s, HouseWorlds[1], 321939, "A Shameful Death", v =>
        {
            v.Go(96f, 177f);
            v.Hear(321935, "Stokely's ghost speaks over his body");
            v.KillFoes(4, "his men rise and fall");
            v.Talk(ActorSno._x1_temp_westm_ghostsoldier_01, 321941, 6, "he tells of his shame");
            v.KillFoes(8, "his flesh is destroyed");
            v.Talk(ActorSno._x1_temp_westm_ghostsoldier_01, 321943, 10, "he is at peace");
        });
        ok &= House(s, HouseWorlds[2], 336583, "The Rebellious Rabble", v =>
        {
            v.That(s.WaitUntil(() => hero.CountFollowers(ActorSno._x1_npc_westmarch_male_a_severin) == 1, Soon), "Severin comes along");
            v.Hear(336502, "and asks for help");
            v.Go(145.2f, 186.1f);
            v.Step(1, "the entrance is cleared");
            v.Hear(336530, "Severin urges the hero on", Scene);
            v.Go(215f, 152.8f);
            v.Hear(336534, "he sees the citizens", Scene);
            v.KillFoes(3, "they are saved");
            v.Talk(ActorSno._x1_npc_westmarch_male_a_severin, 336510, 5, "he gives thanks");
        });
        ok &= House(s, HouseWorlds[3], 357198, "The Lost Patrol", v =>
        {
            v.Talk(ActorSno._x1_survivorcaptain_rescue_guards_02, 306927, 3, "the captain tells of the ambush");
            v.KillFoes(5, "the ambushers fall");
            v.KillFoes(7, "their leader falls");
            v.Talk(ActorSno._x1_survivorcaptain_rescue_guards_02, 351830, 9, "he gives thanks");
        });
        ok &= House(s, HouseWorlds[4], 361550, "Noble Deaths", v =>
        {
            v.Go(91.6f, 140.5f);
            v.Hear(344958, "the hero finds the bodies");
            v.That(hero.Conversations.Plays(344976) == 0, "344976 waits for the next room");
            v.Go(167f, 112.2f);
            v.Hear(344976, "and the ones after");
            v.Go(190.4f, 25.1f);
            v.Hear(336857, "Gorrel speaks to his men");
            v.That(v.Reached(6) || s.WaitUntil(() => v.Reached(6), Scene), "step 6");
            v.That(s.Bot0.Player.World.Actors.Values.Where(a => a.SNO == ActorSno._x1_westmarch_male_event_kingevent2).All(a => a.Attributes[GameAttributes.TeamID] == 2), "the conspirators hold until he has spoken");
            v.Talk(ActorSno._x1_npc_westmarch_gorrel_nonunique, 336638, 3, "Gorrel boasts");
            v.KillFoes(5, "the conspirators fall");
        });
        ok &= House(s, HouseWorlds[5], 356582, "Magic Misfire", v =>
        {
            v.Talk(ActorSno._x1_npc_zombiecellar_male_a, 283067, 1, "the sorcerer explains");
            v.Hear(283083, "he tries his spell");
            v.KillFoes(6, "the dead rise and fall");
            v.KillFoes(3, "the reaper falls");
            v.Hear(300797, "the hero speaks to him");
            v.Talk(ActorSno._x1_npc_zombiecellar_male_a, 300813, 5, "he regrets");
        });
        return ok & House(s, HouseWorlds[6], 356212, "True Son of the Wolf", v =>
        {
            v.Go(117.6f, 151.7f);
            v.Step(3, "Aldritch is found");
            v.That(s.Bot0.Player.World.GetActorsBySNO(ActorSno._x1_npc_westmarch_aldritch).OfType<InteractiveNPC>().Any(Shown), "he does not fight before he has spoken");
            v.Talk(ActorSno._x1_npc_westmarch_aldritch, 336713, 5, "he claims the crown");
            v.Hear(336725, "he calls his men");
            v.KillFoes(7, "the usurper falls");
        });
    }

    static bool Park(Options o) => InScene(o, WorldSno.x1_westm_zone_01, 348273, "Walk in the Park", new[] { 289135 }, (s, world, v) =>
    {
        var gates = world.GetActorsBySNO(ActorSno._x1_westm_door_gate_soul).Where(g => PowerMath.Distance2D(g.Position, v.Spot(150f, 100f)) < 90f).ToList();
        int Closed() => gates.Count(g => !g.Attributes[GameAttributes.Gizmo_Has_Been_Operated]);
        var before = Closed();
        v.Go(162.5f, 60f);
        v.Step(1, "the gates shut");
        v.That(Closed() > before, $"behind the hero ({before} then {Closed()} of {gates.Count} shut)");
        v.KillFoes(3, "the dead within fall");
        v.KillFoes(6, "the dead around fall");
        v.That(s.WaitUntil(() => Closed() == 0, Soon), $"the gates open again ({Closed()} shut)");
    });

    static bool Research(Options o) => InScene(o, WorldSno.x1_bog_01, 343103, "Research Problems", new[] { 341531, 306986 }, (s, _, v) =>
    {
        v.Go(66f, 59.2f);
        v.KillFoes(6, "the terrors fall");
        v.Talk(ActorSno._omninpc_tristram_male_e_angrybatsevent, 343142, 8, "the researcher gives thanks");
        v.Hear(343157, "and tells of the cure");
        v.KillFoes(10, "the boggits fall");
        v.Hear(343417, "he goes back to work", Scene);
    });

    static bool Treasure(Options o) => InScene(o, WorldSno.x1_catacombs_level02, 338054, "The Lost Treasure", new[] { 256956 }, (s, world, v) =>
    {
        List<Actor> All(ActorSno sno) => world.GetActorsBySNO(sno).Where(a => PowerMath.Distance2D(a.Position, v.Spot(120f, 120f)) < 120f).ToList();
        v.Go(106.5f, 111.7f);
        v.Step(3, "the room is found");
        var switches = All(ActorSno._x1_catacombs_nephalem_event_switch);
        v.That(switches.Count == 3, $"three switches ({switches.Count})");
        for (var i = 0; i < switches.Count; i++)
        {
            v.Go(switches[i]);
            s.Bot0.Use(-1, switches[i]);
            if (i == 0) v.Step(6, "one switch is thrown");
            else if (i == 1) v.That(!s.WaitUntil(() => v.Reached(11), Moment), "two are not enough");
        }
        v.Step(11, "all three open the room");
        var chest = All(ActorSno._x1_catacombs_chest_rare_treasureroom).First();
        v.Go(chest);
        s.Bot0.Use(-1, chest);
        v.Step(5, "the treasure is taken");
    });

    static bool Hive(Options o) => InScene(o, WorldSno.x1_pand_ext_2_battlefields, 353677, "The Hive", new[] { 352998 }, (_, _, v) =>
    {
        v.Go(111.2f, 126.1f);
        v.Step(1, "the hive is found");
        v.KillFoes(5, "its clusters are destroyed");
        v.KillFoes(7, "its queen falls");
    });

    static bool War(Options o) => InScene(o, WorldSno.x1_pand_ext_2_battlefields, 301058, "The War That Time Forgot", new[] { 300692 }, (s, world, v) =>
    {
        v.Go(168.5f, 32.3f);
        v.Step(7, "the prison is found");
        var prison = world.GetActorBySNO(ActorSno._x1_pandext_time_activator);
        v.Go(prison);
        s.Bot0.Use(-1, prison);
        v.Step(2, "time moves on");
        v.Go(139.9f, 106.4f);
        v.Hear(301090, "a soldier of heaven speaks", Scene);
        foreach (var (leader, line) in new[] { (ActorSno._x1_bigred_chronodemon_event_forgottenwar, 301094), (ActorSno._x1_angel_trooperboss_event_forgottenwar, 301097) })
        {
            var foe = world.GetActorBySNO(leader);
            v.Go(foe);
            v.Hear(line, $"{leader} speaks", Scene);
            v.That(!v.Reached(1), $"the war goes on until {leader} falls");
            Kill(s, foe);
        }
        v.Step(1, "both leaders fall");
    });

    static bool Overlook(Options o)
    {
        using var s = Start(o, Fall, -1);
        Advance(s, Fall, 2);
        var bridge = Enter(s, WorldSno.x1_westmarch_overlook_d);
        var ok = Expect(s.Bot0.Player.Conversations.Plays(293446) == 0, "251355/2: the hero has not seen the gate yet");
        Go(s, bridge, bridge.GetActorBySNO(ActorSno._g_portal_archtall_blue).Position);
        return ok & Hears(s, "251355/2: the hero sees another way into the city", 293446);
    }

    static bool Marsh(Options o)
    {
        const ActorSno lorath = ActorSno._x1_npc_lorathnahr;
        ActV.RoadTalkPace = 0.02f;
        using var s = Start(o, Harbinger, -1);
        Advance(s, Harbinger, 18);
        Enter(s, WorldSno.x1_westmarch_hub);
        var hub = s.Bot0.Player.World;
        var sliver = hub.GetActorsBySNO(ActorSno._x1_westmhub_bss, ActorSno._x1_westmhub_bss_postchange).First();
        Go(s, hub, sliver.Position);
        var ok = Hears(s, "285098/18: the Soulstone mutters beside Tyrael", 364134, Scene);

        Advance(s, Witch, 67);
        lock (s.Game.UpdateLock) if (s.Bot0.Player.CountFollowers(lorath) == 0) s.Game.QuestProgress.AddUniqueFollower(hub, lorath);
        var ruins = Enter(s, WorldSno.x1_bog_adriaritual);
        ok &= Expect(!s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(343564) > 0, Moment), "257120/67: Lorath waits for the hero to walk on");
        Go(s, ruins, s.Bot0.Player.Position + new Vector3D(10f, 6f, 0f));
        ok &= Hears(s, "257120/67: then he speaks of the ruins", 343564, Scene);
        Advance(s, Witch, 92);
        ok &= Hears(s, "257120/92: he speaks of the guidestones", 343883);
        Enter(s, WorldSno.x1_bog_01);
        ok &= Hears(s, "257120/92: he and the hero speak of Adria in the marsh", 256637, Scene);
        Advance(s, Witch, 73);
        ok &= Hears(s, "257120/73: he speaks of Leah on the way", 350609, Scene);
        Enter(s, WorldSno.x1_catacombs_level01);
        s.WaitUntil(() => s.Game.CurrentStep == 108, Soon);
        return ok & Hears(s, "257120/108: he wonders about the nephalem", 350621, Scene);
    }

    static bool Fortress(Options o)
    {
        using var s = Start(o, AngelOfDeath, -1);
        Advance(s, AngelOfDeath, 30);
        var fortress = Enter(s, WorldSno.x1_fortress_level_01);
        Go(s, fortress, fortress.GetActorBySNO(ActorSno._tyrael).Position);
        return Hears(s, "273408/30: Tyrael names the fortress", 302948);
    }

    // The health of the data: level row times the difficulty times the monster's own bonus, and no other factor but the hero level's.
    static bool BossHealth(Options o)
    {
        GameBalance Table(int id) => (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][id].Data;
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"hp{Guid.NewGuid():N}"), act: 400, quest: AngelOfDeath, step: 4, difficulty: 1, level: 62);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var hard = Table(256027).HandicapLevelTables[2].HPMod;
        var row = Table(19760).MonsterLevel[62];
        var world = s.Bot0.Player.World;
        var ok = Expect(s.Game.Difficulty == 1 && s.Game.HpModifier == hard && hard == 2f, $"Hard doubles the health of monsters (x{s.Game.HpModifier})");
        foreach (var (sno, bonus) in new[] { (ActorSno._x1_malthael_boss, 135), (ActorSno._x1_urzael_boss, 100), (ActorSno._x1_adria_boss, 100), (ActorSno._diablo, 85) })
        {
            lock (s.Game.UpdateLock)
            {
                var boss = (Monster)ActorFactory.Create(world, sno, new TagMap());
                float Max() => boss.Attributes[GameAttributes.Hitpoints_Max];
                var (low, high) = (row.HPMin * (1 + bonus) * hard, (row.HPMin + row.HPDelta) * (1 + bonus) * hard);
                var first = Max();
                ok &= Expect(first >= low * .9999f && first <= high * 1.0001f, $"{sno} at 62 on Hard: {first:N0} HP, the data's {low:N0} to {high:N0}");
                boss.UpdateStats();
                ok &= Expect(Math.Abs(Max() / first - 1f) < .001f, $"{sno}: as many when the hero gains a level ({Max():N0})");
            }
        }
        return ok;
    }

    static bool FullBag(Options o)
    {
        using var s = Start(o, Fall, 2);
        var player = s.Bot0.Player;
        Item keep;
        lock (s.Game.UpdateLock)
        {
            keep = ItemGenerator.Cook(player, "PrimordialKey");
            player.Inventory.PickUp(keep);
            for (var i = 0; i < 200; i++)
            {
                var loot = ItemGenerator.GenerateRandomEquip(player, player.Level, 3);
                if (loot != null && !player.Inventory.HasInventorySpace(loot)) { loot.Destroy(); if (i > 100) break; }
                else if (loot != null) player.Inventory.PickUp(loot);
            }
        }
        var worn = player.Inventory.GetEquippedItems().Count;
        var ok = Expect(player.Inventory.GetBackPackItems().Count > 25, $"the bag is full of loot ({player.Inventory.GetBackPackItems().Count} items, {worn} worn)");
        for (var call = 1; call <= 2; call++)
        {
            var answer = JsonDocument.Parse(PilotActions.Handle("gear", new Dictionary<string, string> { ["name"] = s.Bot0.Name })).RootElement;
            var geared = player.Inventory.GetEquippedItems().Count;
            ok &= Expect(answer.TryGetProperty("ok", out var done) && done.GetBoolean() && geared >= 11,
                $"gear {call} dresses a hero with a full bag ({geared} worn{(answer.TryGetProperty("error", out var error) ? ", " + error : "")})");
        }
        return ok & Expect(player.Inventory.GetBackPackItems().Contains(keep), "and keeps the quest item in it");
    }
}
