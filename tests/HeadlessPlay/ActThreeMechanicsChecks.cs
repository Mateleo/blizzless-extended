using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// What starts, ends and shows in the steps of Act III, against the retail playthrough.
internal static class ActThreeMechanicsChecks
{
    const ActorSno Vision = ActorSno._mouthofazmodan, Captain = ActorSno._a3_rampart_guard_captain_alt,
        Heart = ActorSno._a3dun_crater_st_giantdemonheart_mob, Dome = ActorSno._a3dun_crater_st_giantdemonheart_shield,
        Daughter = ActorSno._succubus_daughterofpain, Siegebreaker = ActorSno._siegebreakerdemon;

    static readonly int[] VisionLines = { 202714, 202570, 202785, 149010, 215318, 203707, 204070, 204074, 134723 };
    internal static readonly TimeSpan Soon = TimeSpan.FromSeconds(8);

    public static bool Run(Options o)
    {
        var checks = new Func<Options, bool>[]
        {
            VisionsOnTheWay, VisionsBetweenQuests, VisionInTheBreach, NoVisionInAdventureMode, ReturnsToTown, Lavail, OneSiegebreaker,
            ObjectiveRows, SinHeart, BridgeOfKorsikk, Betrayal
        };
        var ok = true;
        foreach (var check in checks)
        {
            Console.WriteLine($"-- {check.Method.Name}");
            ok &= check(o);
        }
        return ok;
    }

    internal static bool Shown(Actor a) => a.Visible && !a.Hidden && !a.Dead && a.World != null;

    internal static Session Start(Options o, int quest, int step, int act = 200)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"am{Guid.NewGuid():N}"), act: act, quest: act == 3000 ? null : quest, step: act == 3000 ? null : step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    internal static void Go(Session s, World world, Vector3D at)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock) player.ArriveAt(world, at);
        s.Bot0.CompleteLoad();
        s.WaitUntil(() => s.Bot0.InWorld && player.World == world, TimeSpan.FromSeconds(20));
        s.Bot0.MoveTo(new Vector3D(at.X + 1f, at.Y, at.Z));
    }

    internal static void Advance(Session s, int quest, int step)
    {
        lock (s.Game.UpdateLock)
            if (!At(s, quest, step)) s.Game.QuestManager.AdvanceTo(quest, step);
    }

    internal static bool At(Session s, int quest, int step) => s.Game.CurrentQuest == quest && s.Game.CurrentStep == step;
    internal static string Now(Session s) => $"now {s.Game.CurrentQuest}/{s.Game.CurrentStep}";

    static bool Hears(Session s, int line) => s.WaitUntil(() => s.Bot0.Player.Conversations.IsOpen(line) && LineOf(s, line) != null, Soon);

    internal static void End(Session s, int line)
    {
        lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.Stop(line);
    }

    static PlayConvLineMessage LineOf(Session s, int conversation) => s.Bot0.Client.Inbox.OfType<PlayConvLineMessage>()
        .LastOrDefault(m => m.PlayLineParams.SNOConversation == conversation);

    static bool SeesVision(Session s) => s.WaitUntil(() => s.Bot0.Player.World.GetActorsBySNO(Vision)
        .Any(a => Shown(a) && a.IsRevealedToPlayer(s.Bot0.Player) && Math.Abs(a.Position.Z - s.Bot0.Player.Position.Z) < 50f), Soon);

    static bool VisionSpeaks(Session s, int line, string where)
    {
        var heard = Hears(s, line);
        var ok = Expect(heard, $"{where}: Azmodan speaks {line} ({Now(s)})");
        ok &= Expect(heard && SeesVision(s) && LineOf(s, line)?.PlayLineParams.SNOSpeakerActor == (int)Vision,
            $"{where}: the hero sees his burning head (197138) say it");
        return ok;
    }

    static bool VisionsOnTheWay(Options o)
    {
        var ok = true;
        foreach (var (quest, step, where, scene, line) in new[]
        {
            (93595, 8, WorldSno.a3dun_hub_keep, 172888, 202714), (93595, 26, WorldSno.a3dun_rmpt_level01, 109296, 202570),
            (203595, -1, WorldSno.a3dun_hub_keep, 172876, 215318), (101758, 10, WorldSno.a3dun_crater_level_01, 148089, 204070),
            (101758, 14, WorldSno.a3dun_crater_level_02, 148089, 204074)
        })
        {
            using var s = Start(o, quest, step);
            var world = s.Game.GetWorld(where);
            var marker = world.GetActorsBySNO(Vision).FirstOrDefault(a => a.CurrentScene?.SceneSNO.Id == scene);
            if (!Expect(marker != null, $"{quest}/{step} {where}: the scene has its marker")) return false;
            ok &= Expect(!Shown(marker), $"{quest}/{step} {where}: the vision is not there before the hero comes");
            Go(s, world, marker.Position);
            ok &= VisionSpeaks(s, line, $"{quest}/{step} {where}");
            End(s, line);
            ok &= Expect(s.WaitUntil(() => !world.GetActorsBySNO(Vision).Any(Shown), Soon), $"{quest}/{step} {where}: and it fades after its line");
            s.Bot0.MoveTo(marker.Position);
            ok &= Expect(!s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(line) > 1, TimeSpan.FromSeconds(1)), $"{quest}/{step} {where}: {line} plays once");
        }
        return ok;
    }

    static bool VisionsBetweenQuests(Options o)
    {
        bool ok;
        using (var s = Start(o, 93684, 18))
        {
            var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
            Go(s, s.Game.GetWorld(WorldSno.a3dun_rmpt_level02), s.Game.GetWorld(WorldSno.a3dun_rmpt_level02).StartingPoints.First().Position);
            Advance(s, 93684, 20);
            Go(s, hub, hub.Actors.Values.OfType<HearthPortal>().First().Position);
            if (At(s, 93684, 20)) Go(s, hub, hub.GetActorsBySNO(ActorSno._tyrael_act3).First(Shown).Position);
            ok = VisionSpeaks(s, 202785, "93697/-1 back in town");
            End(s, 202785);
            ok &= Expect(Hears(s, 134311) && At(s, 93697, -1), $"93697/-1: then Tyrael has his talk 134311 ({Now(s)})");
            End(s, 134311);
            ok &= Expect(At(s, 93697, 20), $"93697/-1: which starts the quest ({Now(s)})");
        }
        using (var s = Start(o, 101756, 1))
        {
            var field = s.Game.GetWorld(WorldSno.a3_battlefields_02);
            var tyrael = field.GetActorBySNO(ActorSno._tyrael_act3);
            Go(s, field, field.GetActorBySNO(ActorSno._a3battlefield_demon_trebuchetdevice).Position);
            Advance(s, 101756, 18);
            ok &= Expect(Hears(s, 134723), $"101756/18: his voice 134723 follows the machines' fall ({Now(s)})");
            End(s, 134723);
            Advance(s, 101756, 21);
            Go(s, field, tyrael.Position);
            lock (s.Game.UpdateLock) s.Bot0.Player.Conversations.StartConversation(209125, tyrael);
            End(s, 209125);
            ok &= VisionSpeaks(s, 203707, "101750/-1 beside Tyrael");
            End(s, 203707);
            ok &= Expect(Hears(s, 203711) && At(s, 101750, -1), $"101750/-1: then Tyrael answers with 203711 ({Now(s)})");
        }
        return ok;
    }

    static bool VisionInTheBreach(Options o)
    {
        using var s = Start(o, 93697, 18);
        var breach = s.Game.GetWorld(WorldSno.a3dun_keep_level05);
        Go(s, breach, breach.StartingPoints.First().Position);
        var ok = VisionSpeaks(s, 149010, "93697/18 the Breach");
        ok &= Expect(At(s, 93697, 18), $"93697/18: the step waits for his words ({Now(s)})");
        End(s, 149010);
        return ok & Expect(s.WaitUntil(() => At(s, 93697, 22), Soon) && !breach.GetActorsBySNO(Vision).Any(Shown), $"93697/18: they end it, and the vision ({Now(s)})");
    }

    static bool NoVisionInAdventureMode(Options o)
    {
        using var s = Start(o, 0, 0, act: 3000);
        var ok = true;
        foreach (var where in new[] { WorldSno.a3dun_hub_keep, WorldSno.a3dun_rmpt_level01, WorldSno.a3dun_crater_level_01, WorldSno.a3_battlefields_02 })
        {
            var world = s.Game.GetWorld(where);
            foreach (var vision in world.GetActorsBySNO(Vision))
            {
                Go(s, world, vision.Position);
                ok &= Expect(!s.WaitUntil(() => vision.IsRevealedToPlayer(s.Bot0.Player) || VisionLines.Any(l => s.Bot0.Player.Conversations.Plays(l) > 0), TimeSpan.FromSeconds(1)),
                    $"Adventure Mode {where}: no vision of Azmodan at {vision.Position}");
            }
        }
        foreach (var where in new[] { WorldSno.a3dun_crater_st_level04, WorldSno.a3dun_crater_st_level04b })
        {
            var world = s.Game.GetWorld(where);
            var dome = world.GetActorBySNO(Dome);
            Go(s, world, dome.Position);
            ok &= Expect(!s.WaitUntil(() => dome.IsRevealedToPlayer(s.Bot0.Player), TimeSpan.FromSeconds(1)), $"Adventure Mode {where}: no dome over a heart nobody guards");
        }
        return ok;
    }

    static bool ReturnsToTown(Options o)
    {
        var ok = true;
        foreach (var (quest, before, step) in new[] { (93684, 18, 20), (93697, 1, 16), (101758, 32, 5) })
        {
            using (var s = Start(o, quest, before))
            {
                var rakkis = s.Game.GetWorld(WorldSno.a3_battlefields_02);
                Go(s, rakkis, rakkis.GetActorBySNO(ActorSno._tyrael_act3).Position);
                Advance(s, quest, step);
                ok &= Expect(!s.WaitUntil(() => !At(s, quest, step), TimeSpan.FromSeconds(2)), $"{quest}/{step}: Tyrael on Rakkis Crossing does not end the way back ({Now(s)})");
            }
            using (var s = Start(o, quest, before))
            {
                var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
                var stonefort = s.Game.GetWorld(WorldSno.a3dun_rmpt_level02);
                Go(s, stonefort, stonefort.StartingPoints.First().Position);
                Advance(s, quest, step);
                var far = hub.StartingPoints.OrderByDescending(p => hub.GetActorsBySNO(ActorSno._tyrael_act3).Min(t => PowerMath.Distance2D(t.Position, p.Position))).First();
                Go(s, hub, far.Position);
                ok &= Expect(s.WaitUntil(() => !At(s, quest, step), TimeSpan.FromSeconds(3)), $"{quest}/{step}: entering Bastion's Keep ends it ({Now(s)})");
            }
        }
        using var resumed = Start(o, 101758, 5);
        var here = resumed.Bot0.Player.Position;
        resumed.Bot0.MoveTo(new Vector3D(here.X + 1f, here.Y, here.Z));
        return ok & Expect(resumed.Bot0.Player.World.SNO != WorldSno.a3dun_hub_keep || resumed.WaitUntil(() => At(resumed, 101758, 39), Soon),
            $"101758/5: a save resumed in {resumed.Bot0.Player.World.SNO} is not stuck ({Now(resumed)})");
    }

    static bool Lavail(Options o)
    {
        using var s = Start(o, 101758, 39);
        var talks = s.Bot0.Player.Conversations;
        InteractiveNPC In(World world) => world.GetActorsBySNO(Captain).OfType<InteractiveNPC>().FirstOrDefault(Shown);
        var stonefort = s.Game.GetWorld(WorldSno.a3dun_rmpt_level02);
        var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
        var other = In(stonefort);
        if (!Expect(other != null && In(hub) != null, "101758/39: Lavail stands in Stonefort and in Bastion's Keep")) return false;
        Go(s, stonefort, other.Position);
        s.WaitUntil(() => other.IsRevealedToPlayer(s.Bot0.Player), Soon);
        var ok = Expect(!s.WaitUntil(() => talks.Plays(160644) > 0, TimeSpan.FromSeconds(2)) && !other.OffersConversation(160644), "101758/39: the one in Stonefort does not offer 160644");
        s.Bot0.Use(-1, other);
        ok &= Expect(!s.WaitUntil(() => talks.Plays(160644) > 0, TimeSpan.FromSeconds(2)) && At(s, 101758, 39), $"101758/39: nor gives it when clicked ({Now(s)})");
        End(s, 160644);
        if (!At(s, 101758, 39)) return false;
        var before = talks.Plays(160644);
        var captain = In(hub);
        Go(s, hub, captain.Position);
        ok &= Expect(s.WaitUntil(() => captain.IsRevealedToPlayer(s.Bot0.Player) && captain.OffersConversation(160644) && QuestMarkerChecks.Marked(s.Bot0, captain), Soon) &&
            !s.WaitUntil(() => talks.Plays(160644) > before, TimeSpan.FromSeconds(1)), "101758/39: the one in town is marked and waits for a click");
        s.Bot0.Use(-1, captain);
        ok &= Expect(Hears(s, 160644) && LineOf(s, 160644)?.ActorID == captain.DynamicID(s.Bot0.Player), "101758/39: the click starts his talk");
        End(s, 160644);
        ok &= Expect(s.WaitUntil(() => At(s, 101758, 46), Soon), $"101758/39: which ends the step ({Now(s)})");
        return ok & Expect(!other.OffersConversation(160644), "101758/46: and the one in Stonefort still has nothing to say about it");
    }

    static bool OneSiegebreaker(Options o)
    {
        using var s = Start(o, 101750, 1);
        var worlds = new[] { s.Game.GetWorld(WorldSno.a3_battlefields_02), s.Game.GetWorld(WorldSno.a3_battlefields_03) };
        List<Actor> Living() => worlds.SelectMany(w => w.GetActorsBySNO(Siegebreaker)).Where(Shown).ToList();
        string Where() => string.Join(", ", Living().Select(a => $"{a.World.SNO} {a.Position}"));
        Go(s, worlds[0], worlds[0].GetActorBySNO(ActorSno._adria).Position);
        var ok = Expect(s.WaitUntil(() => At(s, 101750, 10), Soon) && !Living().Any(a => a.World == worlds[0]), $"101750/10: none before the demonic seal ({Where()})");
        ok &= Expect(worlds[0].Actors.Values.OfType<BossPortal>().Any(p => Shown(p) && p.Destination.WorldSNO == (int)WorldSno.a3_battlefields_03), "101750/10: the way to the fight is open");
        var marked = worlds[1].GetActorBySNO(Siegebreaker).Position;
        Go(s, worlds[1], worlds[1].GetStartingPointById(172).Position);
        // He breaks through the gate once a hero is near it.
        s.Bot0.MoveTo(new Vector3D(marked.X + 115f, marked.Y, marked.Z));
        ok &= Expect(s.WaitUntil(() => Living() is [var boss] && boss.World == worlds[1] && PowerMath.Distance2D(boss.Position, marked) > 30f, TimeSpan.FromSeconds(30)), $"101750/10: exactly one Siegebreaker, in the arena ({Where()})");
        foreach (var boss in Living().Where(a => a.World == worlds[1])) Kill(s, boss);
        return ok & Expect(s.WaitUntil(() => At(s, 101750, 17), Soon) && Living().Count == 0, $"101750/17: none is left alive ({Now(s)}; {Where()})");
    }

    internal static void Kill(Session s, Actor actor)
    {
        lock (s.Game.UpdateLock)
        {
            actor.Dead = true;
            new DeathPayload(new PowerContext { User = s.Bot0.Player, World = actor.World }, DamageType.Physical, actor).Apply();
        }
    }

    static List<(int Row, int Counter)> RowsAfter(Session s, GameMessage mark, int quest, int step)
    {
        s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>().Any(), TimeSpan.FromSeconds(3));
        return s.Bot0.Client.MessagesAfter(mark).OfType<QuestCounterMessage>().Where(m => m.snoQuest == quest && m.StepID == step)
            .Select(m => (m.TaskIndex, m.Counter)).ToList();
    }

    static bool ObjectiveRows(Options o)
    {
        bool ok;
        using (var s = Start(o, 101756, 1))
        {
            var field = s.Game.GetWorld(WorldSno.a3_battlefields_02);
            var trebuchet = field.GetActorBySNO(ActorSno._a3battlefield_demon_trebuchetdevice);
            Go(s, field, trebuchet.Position);
            var ballistae = field.GetActorsBySNO(ActorSno._a3_battlefield_demonic_ballista).Where(Shown).ToList();
            ok = Expect(ballistae.Count == s.Game.QuestProgress.QuestTriggers[(int)ActorSno._a3_battlefield_demonic_ballista].Count,
                $"101756/1: the quest asks for the ballistae the field has ({ballistae.Count})");
            var mark = s.Bot0.Client.MarkInbox();
            Kill(s, trebuchet);
            var rows = RowsAfter(s, mark, 101756, 1);
            ok &= Expect(rows.Count > 0 && rows.All(r => r.Row == 1), $"101756/1: the trebuchet ticks the second row only ({string.Join(", ", rows)})");
            mark = s.Bot0.Client.MarkInbox();
            Kill(s, ballistae[0]);
            rows = RowsAfter(s, mark, 101756, 1);
            ok &= Expect(rows.Count > 0 && rows.All(r => r == (0, 1)), $"101756/1: a ballista ticks the first ({string.Join(", ", rows)})");
        }
        foreach (var (act, quest, step, where, first, second) in new[]
        {
            (100, 57335, 40, WorldSno.a2dun_aqd_special_01, ActorSno._a2dun_aqd_act_waterwheel_lever_a_01, ActorSno._a2dun_aqd_act_waterwheel_lever_b_01),
            (100, 57335, 24, WorldSno.__NONE, ActorSno._a2dun_zolt_blood_container, ActorSno._a2dun_zolt_blood_container_02),
            (100, 93396, 30, WorldSno.caout_khamsin_mine, ActorSno._snakeman_melee_c, ActorSno._caout_cage_noscript),
            (200, 101758, 25, WorldSno.a3dun_crater_st_level04, Daughter, Heart)
        })
        {
            using var s = Start(o, quest, step, act);
            if (where != WorldSno.__NONE) Go(s, s.Game.GetWorld(where), s.Game.GetWorld(where).StartingPoints.First().Position);
            if (!At(s, quest, step)) Advance(s, quest, step);
            var triggers = s.Game.QuestProgress.QuestTriggers;
            s.WaitUntil(() => triggers.ContainsKey((int)second), Soon);
            ok &= Expect(triggers.TryGetValue((int)first, out var a) && triggers.TryGetValue((int)second, out var b) && a.TaskIndex == 0 && b.TaskIndex == 1,
                $"{quest}/{step}: {first} fills the first row and {second} the second ({Now(s)})");
        }
        return ok;
    }

    static bool SinHeart(Options o)
    {
        using var s = Start(o, 101758, 25);
        var tower = s.Game.GetWorld(WorldSno.a3dun_crater_st_level04);
        var heart = tower.GetActorBySNO(Heart, true) ?? tower.GetActorBySNO(Heart);
        Go(s, tower, heart.Position);
        var player = s.Bot0.Player;
        var dome = tower.GetActorBySNO(Dome);
        var daughters = tower.GetActorsBySNO(Daughter).Where(Shown).ToList();
        void Strike()
        {
            lock (s.Game.UpdateLock)
            {
                var attack = new AttackPayload(new PowerContext { User = player, World = tower });
                new HitPayload(attack, false, heart) { TotalDamage = 1e12f }.Apply();
            }
        }
        bool Guarded() => heart.Attributes[GameAttributes.Untargetable] && heart.Attributes[GameAttributes.Immunity] && Shown(dome) && dome.IsRevealedToPlayer(player);
        var ok = Expect(At(s, 101758, 25) && daughters.Count == 3, $"101758/25: three Daughters of Pain guard the Sin Heart ({daughters.Count}, {Now(s)})");
        ok &= Expect(s.WaitUntil(Guarded, Soon), "101758/25: the red dome covers it and it cannot be targeted");
        Kill(s, daughters[0]);
        Kill(s, daughters[1]);
        Strike();
        ok &= Expect(Guarded() && !heart.Dead && At(s, 101758, 25), "101758/25: nor hurt while one of them lives");
        Kill(s, daughters[2]);
        ok &= Expect(s.WaitUntil(() => !heart.Attributes[GameAttributes.Untargetable] && !heart.Attributes[GameAttributes.Immunity] && !Shown(dome) && !dome.IsRevealedToPlayer(player), Soon),
            "101758/25: the third death takes the dome away");
        Kill(s, heart);
        return ok & Expect(s.WaitUntil(() => At(s, 101758, 14), Soon), $"101758/25: and its death ends the step ({Now(s)})");
    }

    static bool BridgeOfKorsikk(Options o)
    {
        using var s = Start(o, 101756, 4);
        Advance(s, 101756, 9);
        if (!Expect(At(s, 101756, 9) || s.Game.CurrentQuest == 101756, $"101756/9: the way over the bridge ({Now(s)})")) return false;
        var hub = s.Game.GetWorld(WorldSno.a3dun_hub_keep);
        var field = s.Game.GetWorld(WorldSno.a3_battlefields_02);
        Go(s, hub, hub.GetActorsBySNO(ActorSno._waypoint).First().Position);
        var ok = Expect(!s.WaitUntil(() => !At(s, 101756, 9), TimeSpan.FromSeconds(2)), $"101756/9: the waypoint in town does not end the crossing ({Now(s)})");
        if (!At(s, 101756, 9)) return false;
        Go(s, field, field.GetActorBySNO(ActorSno._a3_battlefield_guard_sargeant).Position);
        ok &= Expect(!s.WaitUntil(() => s.Bot0.Player.Conversations.Plays(187146) > 0, TimeSpan.FromSeconds(2)) && At(s, 101756, 9), $"101756/9: no innkeeper gossip at the bridge ({Now(s)})");
        var across = field.GetActorBySNO(ActorSno._tyrael_act3).Position;
        Go(s, field, across);
        return ok & Expect(s.WaitUntil(() => At(s, 101756, 1), Soon), $"101756/9: level area {string.Join(",", Session.LevelAreasAt(field, across))} beyond it does ({Now(s)})");
    }

    static bool Betrayal(Options o)
    {
        using var s = Start(o, 101758, 46);
        var tower = s.Game.GetWorld(WorldSno.a3dun_hub_adria_tower);
        Advance(s, 101758, 34);
        var tyrael = tower.GetActorBySNO(ActorSno._tyrael_event47).Position;
        Go(s, tower, new Vector3D(tyrael.X, Math.Min(tyrael.Y, 130f), tyrael.Z));
        var player = s.Bot0.Player;
        var ok = true;
        var standIns = new HashSet<string>();
        foreach (var (line, cast) in new[]
        {
            (195719, ActorSno._tyrael_event47), (195721, ActorSno._adria_event47), (195723, ActorSno._adria_event47), (195725, ActorSno._tyrael_event47),
            (195739, ActorSno._adria_event47), (195741, ActorSno._adria_event47), (195743, ActorSno._adria_event47), (195745, ActorSno._adria_event47),
            (195749, ActorSno._leah_event47), (195764, ActorSno._leah_event47), (195767, ActorSno._leah_event47), (195769, ActorSno._leah_event47),
            (195776, ActorSno._leah_event47)
        })
        {
            var heard = s.WaitUntil(() => player.Conversations.IsOpen(line) && LineOf(s, line) != null, TimeSpan.FromSeconds(30));
            foreach (var a in tower.Actors.Values.Where(a => a.SNO is ActorSno._adria or ActorSno._tyrael_act3 or ActorSno._leah_party && a.Position.Z > player.Position.Z + 100f))
                standIns.Add($"{a.SNO} for {line}");
            var said = LineOf(s, line);
            ok &= Expect(heard && tower.GetActorsBySNO(cast).Any(a => a.IsRevealedToPlayer(player) && a.DynamicID(player) == said.ActorID),
                $"101758/34: {line} is spoken by {cast} ({(said == null ? "not heard" : (ActorSno)said.PlayLineParams.SNOSpeakerActor)})");
            if (!heard) return false;
            End(s, line);
        }
        return ok & Expect(standIns.Count == 0, $"101758/34: no unseen stand-in ({string.Join(", ", standIns)})");
    }
}
