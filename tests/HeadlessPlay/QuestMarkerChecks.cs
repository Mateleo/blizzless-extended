using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace HeadlessPlay;

internal static class QuestMarkerChecks
{
    const int AncientWaterway = 62752;
    static readonly HashSet<int> MarkerHashes = Enumerable.Range(0, 8)
        .Select(i => StringHashHelper.HashItemName(i == 0 ? "QuestMarker" : $"QuestMarker{i}")).ToHashSet();

    static List<Vector3D> ActiveMarkers(Bot bot, uint worldId)
    {
        var latest = new Dictionary<int, MapMarkerInfoMessage>();
        foreach (var m in bot.Client.Inbox.OfType<MapMarkerInfoMessage>())
            if (MarkerHashes.Contains(m.HashedName)) latest[m.HashedName] = m;
        return latest.Values.Where(m => m.Active && m.Place.WorldID == worldId).Select(m => m.Place.Position).ToList();
    }

    static bool Marked(List<Vector3D> markers, Actor actor) => markers.Any(p => MovementHelpers.GetDistance(p, actor.Position) < 1f);

    internal static bool Marked(Bot bot, Actor actor) => Marked(ActiveMarkers(bot, actor.World.GlobalID), actor);

    public static bool Run(Options o) => Levers(o) & BogPlace(o) & BossGates(o);

    // The way into a boss's lair that the objective wants taken has the quest's ring and the gate's own icon (#444).
    static bool BossGates(Options o)
    {
        const int gateIcon = 102320;
        var ok = true;
        foreach (var (act, quest, step, worldSno, sno, name) in new[]
                 {
                     (0, 72095, 11, WorldSno.a1trdun_level01, ActorSno._boss_portal_cainintro, "the gate to Cain"),
                     (0, 72061, 16, WorldSno.a1trdun_level07, ActorSno._boss_portal_skeletonking, "the gate to the Skeleton King"),
                     (100, 74128, 54, WorldSno.caout_town, ActorSno._boss_portal_maghda, "the gate to Maghda"),
                 })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gate{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 20);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var (bot, player) = (s.Bot0, s.Bot0.Player);
            var world = s.Game.GetWorld(worldSno);
            var gate = world.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible && !a.Hidden);
            if (!Scenarios.Expect(gate != null, $"{quest}/{step}: {name} is there"))
            {
                ok = false;
                continue;
            }
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                if (player.World == world) player.Teleport(gate.Position);
                else player.ChangeWorld(world, gate.Position);
            }
            ok &= Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && Marked(bot, gate), TimeSpan.FromSeconds(10)), $"{quest}/{step} rings {name}");
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.Inbox.OfType<MapMarkerInfoMessage>().Any(m => m.Active && m.ImageInfo == gateIcon &&
                m.Place.WorldID == world.GlobalID && MovementHelpers.GetDistance(m.Place.Position, gate.Position) < 1f), TimeSpan.FromSeconds(10)),
                $"{quest}/{step}: {name} has its icon on the minimap");
        }
        return ok;
    }

    // Walks the hero beside the actor and waits until it is a quest target on the client's minimap list.
    static bool Arrive(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Actor actor)
    {
        var (bot, player) = (s.Bot0, s.Bot0.Player);
        var beside = new Vector3D(actor.Position.X + 20f, actor.Position.Y, actor.Position.Z);
        lock (s.Game.UpdateLock)
        {
            if (player.World == world) player.Teleport(beside);
            else player.ChangeWorld(world, beside);
        }
        s.WaitUntil(() => !player.BetweenWorlds, TimeSpan.FromSeconds(10));
        // The scripts left for the world run at the first step of a hero.
        bot.MoveTo(new Vector3D(beside.X - 2f, beside.Y, beside.Z));
        return s.WaitUntil(() => Listed(s, actor), TimeSpan.FromSeconds(10));
    }

    static bool Listed(Session s, Actor a) => a.IsRevealedToPlayer(s.Bot0.Player) && a.Attributes[GameAttributes.Quest_Monster] &&
        s.Bot0.Client.Inbox.OfType<ACDCreateActorMessage>().Any(m => m.ActorId == a.DynamicID(s.Bot0.Player));

    // The red minimap dots of the monsters an objective or a waved event wants dead: the Corpse Piles of Souls of the
    // Dead, then every monster of a waved invasion.
    public static bool Dots(Options o) => PileDots(o) & KasadyaDot(o) & ThingDots(o);

    // The gold dot (#438), as the retail longplay shows it: on the Chancellor's altar while the hero looks for it and again
    // while the crown is to be taken, not during the fight in between; on the Cathedral's door; on the Northwest Gate.
    static bool ThingDots(Options o)
    {
        var ok = true;
        foreach (var (quest, step, sno, name) in new[]
                 {
                     (72095, 47, ActorSno._trdun_cath_cathedraldoorexterior, "the Cathedral's door"),
                     (72221, 35, ActorSno._trout_newtristram_gate_town_nw, "the Northwest Gate"),
                     (72221, 37, ActorSno._a1dun_crypts_leoric_crown_holder, "the Chancellor's altar"),
                 })
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gold{Guid.NewGuid():N}"), act: 0, quest: quest, step: step, level: 12);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
            var world = s.Game.GetWorld(sno == ActorSno._a1dun_crypts_leoric_crown_holder ? WorldSno.trdun_crypt_skeletonkingcrown_02 : WorldSno.trout_town);
            var thing = world.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible);
            if (!Scenarios.Expect(thing != null, $"{quest}/{step}: {name} is there"))
            {
                ok = false;
                continue;
            }
            ok &= Scenarios.Expect(Arrive(s, world, thing), $"{quest}/{step} puts a gold dot on {name}");
            var exits = world.Portals.Where(p => p.Attributes[GameAttributes.Quest_Monster]).ToList();
            ok &= Scenarios.Expect(exits.Count == 0, $"{quest}/{step}: ways out keep their own icon ({exits.Count} with a dot)");
            if (sno != ActorSno._a1dun_crypts_leoric_crown_holder) continue;

            lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
            ok &= Scenarios.Expect(s.Game.CurrentStep == 59 && !thing.Attributes[GameAttributes.Quest_Monster] &&
                !world.Actors.Values.Any(a => a is Gizmo && a.Attributes[GameAttributes.Quest_Monster]), "72221/59: no gold dot while the Chancellor fights");
            lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
            var crown = world.GetActorsBySNO(ActorSno._a1dun_crypts_leoric_crown_holder_crowntreasureclass).FirstOrDefault(a => a.Visible);
            ok &= Scenarios.Expect(crown != null && s.WaitUntil(() => Listed(s, crown), TimeSpan.FromSeconds(10)), $"72221/61 puts a gold dot on the crown ({(crown == null ? "absent" : "present")})");
        }
        return ok;
    }

    static bool KasadyaDot(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"kasadya{Guid.NewGuid():N}"), act: 400, quest: 251355, step: 57, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var cathedral = s.Game.GetWorld(WorldSno.x1_westmarch_cath_int);
        lock (s.Game.UpdateLock)
        {
            s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
            s.Bot0.Player.ChangeWorld(cathedral, cathedral.StartingPoints.First().Position);
        }
        s.WaitUntil(() => !s.Bot0.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        // Step 57 ends in the cathedral.
        lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
        List<Actor> Found() => cathedral.GetActorsBySNO(ActorSno._x1_deathmaiden_unique_b);
        s.WaitUntil(() => Found().Count > 0, TimeSpan.FromSeconds(10));
        var kasadya = Found().FirstOrDefault();
        return Scenarios.Expect(kasadya != null && Arrive(s, cathedral, kasadya),
            $"251355/18 puts a red dot on Kasadya (step {s.Game.CurrentStep}, {(kasadya == null ? "absent" : "present")})");
    }

    static bool PileDots(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"dots{Guid.NewGuid():N}"), act: 400, quest: 284683, step: 57, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (bot, player) = (s.Bot0, s.Bot0.Player);
        var court = s.Game.GetWorld(WorldSno.x1_westm_deathorb_gideonscourt);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        List<Actor> Piles() => court.GetActorsBySNO(ActorSno._x1_deathorb_bodypile);
        s.WaitUntil(() => Piles().Count > 0, TimeSpan.FromSeconds(10));
        var pile = Piles().FirstOrDefault();
        if (!Scenarios.Expect(pile != null, "Gideon's Court has Corpse Piles")) return false;
        var ok = Scenarios.Expect(Arrive(s, court, pile), $"284683/57 puts a red dot on a Corpse Pile ({Piles().Count} piles)");

        var before = court.Actors.Values.Select(a => a.GlobalID).ToHashSet();
        lock (s.Game.UpdateLock)
            new WavedInvasion(player.Position, 20f, new List<ActorSno> { ActorSno._ghoul_a }, ActorSno.__NONE).Execute(court);
        List<Actor> Wave() => court.Actors.Values.Where(a => a.SNO == ActorSno._ghoul_a && !before.Contains(a.GlobalID)).ToList();
        return ok & Scenarios.Expect(s.WaitUntil(() => Wave().Count >= 10 && Wave().All(m => Listed(s, m)), TimeSpan.FromSeconds(10)),
            $"every monster of a waved invasion has a red dot ({Wave().Count(m => Listed(s, m))}/{Wave().Count})");
    }

    // Act V names a place of its own when A Rescue starts, which the objective's markers must not wipe.
    static bool BogPlace(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"bog{Guid.NewGuid():N}"), act: 400, quest: 257120, step: -1, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var hub = s.Game.GetWorld(WorldSno.x1_westmarch_hub);
        var place = new Vector3D(435.1377f, 439.43f, -0.96f);
        lock (s.Game.UpdateLock)
        {
            bot.Player.Attributes[GameAttributes.Invulnerable] = true;
            bot.Player.ArriveAt(hub, new Vector3D(place.X + 20f, place.Y, place.Z));
        }
        s.WaitUntil(() => !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        lock (s.Game.UpdateLock)
        {
            s.Game.CurrentStep = -1;
            s.Game.QuestManager.Advance();
        }
        List<Vector3D> markers = null;
        return Scenarios.Expect(s.WaitUntil(() => (markers = ActiveMarkers(bot, hub.GlobalID))
                .Any(p => MovementHelpers.GetDistance(p, place) < 1f), TimeSpan.FromSeconds(10)),
            $"257120/67 marks {place} (step {s.Game.CurrentStep}, markers: {string.Join(" ", markers ?? new())})");
    }

    static bool Levers(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gate{Guid.NewGuid():N}"), act: 100, quest: 57335, step: 34, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var town = s.Game.GetWorld(WorldSno.caout_town);
        var entrance = town.Portals.FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == AncientWaterway);
        if (!Scenarios.Expect(entrance != null && s.Game.CurrentStep == 34, $"caout_town has the Ancient Waterway entrance (step {s.Game.CurrentStep})")) return false;
        player.ChangeWorld(town, new Vector3D(entrance.Position.X, entrance.Position.Y, entrance.Position.Z));
        List<Vector3D> markers = null;
        var ok = Scenarios.Expect(s.WaitUntil(() => Marked(markers = ActiveMarkers(bot, town.GlobalID), entrance), TimeSpan.FromSeconds(10)),
            $"57335/34 marks the entrance {entrance.SNO} at {entrance.Position} (markers: {string.Join(" ", markers ?? new())})");

        var grate = town.Actors.Values.OfType<Door>().FirstOrDefault(d => d.Hides(entrance));
        if (grate != null && s.WaitUntil(() => grate.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10))) bot.Use(-1, grate);
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && entrance.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10)),
                "the entrance is revealed to the hero next to it")) return false;
        bot.Use(-1, entrance);
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == WorldSno.a2dun_aqd_special_01 && s.Game.CurrentStep == 40,
                TimeSpan.FromSeconds(30)), $"the portal leads into a2dun_aqd_special_01 at step 40 (in {player.World?.SNO}, step {s.Game.CurrentStep})")) return false;
        var aqd = player.World;
        var levers = new[] { ActorSno._a2dun_aqd_act_waterwheel_lever_a_01, ActorSno._a2dun_aqd_act_waterwheel_lever_b_01 }
            .Select(sno => aqd.GetActorsBySNO(sno).FirstOrDefault()).ToList();
        if (!Scenarios.Expect(levers.All(l => l != null), "both Flow Control levers exist")) return false;
        return ok & Scenarios.Expect(s.WaitUntil(() => levers.All(l => Marked(markers = ActiveMarkers(bot, aqd.GlobalID), l)), TimeSpan.FromSeconds(10)),
            $"57335/40 marks both levers at {string.Join(" and ", levers.Select(l => l.Position))} (markers: {string.Join(" ", markers)})");
    }
}
