using System.Text.RegularExpressions;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using MapScene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Set Dungeon totems, their tome and the other Adventure Mode copies of a scene's actors carry no tag of their own: only
// the label of their marker set says so (#365).
internal static class EndgameActorChecks
{
    static readonly Regex Label = new(@"\((Set ?Dung.*|Adventure ?Mode.*|.*- Adventure( Mode)?|Open ?World.*)\)$", RegexOptions.IgnoreCase);
    // The uber realms' own sets: Act III's battlefield has them too, and no game mode wants them there.
    static readonly Regex UberLabel = new(@"\(UberBoss\)$", RegexOptions.IgnoreCase);
    static readonly Regex Name = new("setdung|adventuremode|openworld|bounty|horadric_?cache|randomitemnpc", RegexOptions.IgnoreCase);

    internal static readonly (int Act, int Asset)[] Acts = { (0, 70015), (100, 70016), (200, 70017), (300, 70018), (400, 236915) };

    internal static string SetName(int id) => MPQStorage.Data.Assets[SNOGroup.MarkerSet].TryGetValue(id, out var set) ? set.Name : "";

    internal static IEnumerable<Marker> ActorsOf(int set) =>
        MPQStorage.Data.Assets[SNOGroup.MarkerSet].TryGetValue(set, out var asset) && asset.Data is MarkerSet { Markers: { } markers }
            ? markers.Where(m => m.Type == MarkerType.Actor) : Enumerable.Empty<Marker>();

    internal static (int, int, int, int) Spot(Marker m) => (m.SNOHandle.Id, (int)(m.PRTransform.Vector3D.X * 10), (int)(m.PRTransform.Vector3D.Y * 10), (int)(m.PRTransform.Vector3D.Z * 10));

    // The markers only the labelled sets of a scene have: the "- Adventure" sets repeat most of their campaign twin.
    static List<(string Set, Marker Marker)> OnlyLabelled(IReadOnlyCollection<int> sets)
    {
        var labelled = sets.Distinct().Where(s => Label.IsMatch(SetName(s))).ToList();
        if (labelled.Count == 0) return new();
        var story = sets.Except(labelled).SelectMany(ActorsOf).Select(Spot).ToHashSet();
        return labelled.SelectMany(s => ActorsOf(s).Where(m => !story.Contains(Spot(m))).Select(m => (SetName(s), m))).ToList();
    }

    // Every world a hero of this act can get into: the waypoints' worlds and whatever their portals lead to.
    internal static List<World> Reachable(Session s, int asset)
    {
        var seen = new HashSet<WorldSno>();
        var worlds = new List<World>();
        var next = new Queue<WorldSno>(((Act)MPQStorage.Data.Assets[SNOGroup.Act][asset].Data).WayPointInfo
            .Select(w => (WorldSno)w.SNOWorld).Prepend(s.Bot0.Player.World.SNO));
        while (next.TryDequeue(out var sno))
        {
            if (sno == WorldSno.__NONE || !seen.Add(sno)) continue;
            World world = null;
            try { world = s.Game.GetWorld(sno); } catch (Exception e) { Log.Info($"   {sno}: {e.Message}"); }
            if (world == null || worlds.Contains(world)) continue;
            worlds.Add(world);
            foreach (var portal in world.Portals)
                if (portal.Destination is { } to) next.Enqueue((WorldSno)to.WorldSNO);
        }
        return worlds;
    }

    // What the sets with this label place in a world.
    internal static List<(WorldSno World, Actor Actor, string Why)> OfSets(World world, Regex label)
    {
        var actors = world.Actors.Values.ToLookup(a => (int)a.SNO);
        return (from scene in world.Scenes.Values
            from set in scene.MarkerSets.Distinct().Where(set => label.IsMatch(SetName(set)))
            from marker in ActorsOf(set)
            let at = marker.PRTransform.Vector3D + scene.Position
            from actor in actors[marker.SNOHandle.Id].Where(a => a is not StartingPoint && a.Position.X == at.X && a.Position.Y == at.Y).Take(1)
            select (world.SNO, actor, SetName(set))).ToList();
    }

    static bool NoUbers(int act, List<World> worlds)
    {
        var found = worlds.Where(w => !w.SNO.IsUberWorld()).SelectMany(w => OfSets(w, UberLabel)).ToList();
        foreach (var (world, actor, why) in found) Log.Info($"   UBER act {act} {world} {actor.SNO} at {actor.Position}: {why}");
        return Scenarios.Expect(worlds.Count > 5 && found.Count == 0, $"act {act} has no actors of the uber realms in its {worlds.Count} worlds ({found.Count} found)");
    }

    // The server has no layout for the boss realms, so ask for the markers their scenes get there.
    static bool UberRealm(Session s)
    {
        var ok = true;
        var realm = s.Game.GetWorld(WorldSno.uber_portalworld);
        foreach (var (world, scene, field, bosses) in new[]
                 {
                     (WorldSno.uber_bossworld2, 257209, WorldSno.a3dun_keep_level05, new[] { ActorSno._uber_gluttony, ActorSno._uber_despair }),
                     (WorldSno.uber_bossworld3, 258151, WorldSno.a3_battlefields_02, new[] { ActorSno._uber_siegebreakerdemon, ActorSno._uber_zoltunkulle }),
                     (WorldSno.uber_bossworld3, 104649, WorldSno.a3_battlefields_02, new[] { ActorSno._uber_siegebreakerdemon, ActorSno._uber_zoltunkulle }),
                 })
        {
            var made = MapScene.MarkersIn(world, scene, out _).Where(m => bosses.Contains((ActorSno)m.SNOHandle.Id) && ActorFactory.Create(realm, (ActorSno)m.SNOHandle.Id, m.TagMap) != null).ToList();
            var outside = MapScene.MarkersIn(field, scene, out _).Count(m => bosses.Contains((ActorSno)m.SNOHandle.Id));
            ok &= Scenarios.Expect(made.Count == 2 && outside == 0, $"act {s.Game.CurrentAct}: scene {scene} has its bosses in {world} ({made.Count} of 2) and not in {field} ({outside})");
        }
        return ok;
    }

    static List<(WorldSno World, Actor Actor, string Why)> Find(World world)
    {
        var found = new List<(WorldSno, Actor, string)>();
        var actors = world.Actors.Values.ToList();
        foreach (var scene in world.Scenes.Values)
            foreach (var (set, marker) in OnlyLabelled(scene.MarkerSets))
            {
                var at = marker.PRTransform.Vector3D + scene.Position;
                if (actors.FirstOrDefault(a => (int)a.SNO == marker.SNOHandle.Id && a.Position.DistanceSquared(ref at) < 1f) is { } actor)
                    found.Add((world.SNO, actor, set));
            }
        found.AddRange(actors.Where(a => Name.IsMatch(a.SNO.ToString()) && found.All(f => f.Item2 != a)).Select(a => (world.SNO, a, "server code or an unlabelled set")));
        return found;
    }

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var (act, asset) in Acts)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: act, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var worlds = Reachable(s, asset);
            var found = worlds.SelectMany(Find).ToList();
            foreach (var g in found.GroupBy(f => (f.World, f.Actor.SNO, f.Why)).OrderBy(g => g.Key.World.ToString()))
                Log.Info($"   ENDGAME act {act} {g.Key.World} {g.Key.SNO} x{g.Count()} at {g.First().Actor.Position} revealed={g.First().Actor.IsRevealedToPlayer(s.Bot0.Player)}: {g.Key.Why}");
            ok &= Scenarios.Expect(worlds.Count > 5 && found.Count == 0, $"campaign act {act} has no Adventure Mode actors in {worlds.Count} worlds ({found.Count} found)");
            ok &= NoUbers(act, worlds);
            if (act == 0) ok &= EveryScene(s.Bot0.Player.World, false) & Twins(s.Bot0.Player.World, false) & UberRealm(s);
        }
        using var adventure = new Session(o, HostSetup.EnsureToons(o, 1), act: 3000);
        adventure.JoinAll(TimeSpan.FromSeconds(90));
        return ok & EveryScene(adventure.Bot0.Player.World, true) & Twins(adventure.Bot0.Player.World, true) & UberRealm(adventure) &
               NoUbers(3000, Acts.SelectMany(a => Reachable(adventure, a.Asset)).Distinct().ToList());
    }

    // Actors a scene has twice at one place, in a story set and in its Adventure Mode copy: each mode gets one of them.
    static bool Twins(World world, bool adventure)
    {
        int twins = 0, doubled = 0, lost = 0;
        foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
        {
            if (!MapScene.PreCachedMarkers.TryGetValue(id, out var loaded)) continue;
            var sets = ((Scene)asset.Data).MarkerSets.Distinct().ToList();
            var labelled = sets.Where(s => Label.IsMatch(SetName(s))).SelectMany(ActorsOf).Select(Spot).ToHashSet();
            if (labelled.Count == 0) continue;
            foreach (var story in sets.Where(s => !Label.IsMatch(SetName(s))).SelectMany(ActorsOf).Where(m => labelled.Contains(Spot(m)) && m.SNOHandle.Id != (int)ActorSno._waypoint).DistinctBy(Spot))
            {
                twins++;
                var made = loaded.Count(m => m.Type == MarkerType.Actor && Spot(m) == Spot(story) && ActorFactory.Create(world, (ActorSno)m.SNOHandle.Id, m.TagMap) != null);
                if (made > 1 && adventure) { doubled++; Log.Info($"   TWIN x{made} {(ActorSno)story.SNOHandle.Id} in {asset.Name}"); }
                if (made == 0 && ActorFactory.Create(world, (ActorSno)story.SNOHandle.Id, story.TagMap) != null) { lost++; Log.Info($"   LOST {(ActorSno)story.SNOHandle.Id} in {asset.Name}"); }
            }
        }
        return Scenarios.Expect(twins > 100 && doubled == 0 && lost == 0,
            $"{(adventure ? "Adventure Mode" : "the campaign")} gets one of each of the {twins} actors a scene has in a story and an Adventure Mode set ({doubled} doubled, {lost} lost)");
    }

    // Random layouts leave out scenes, so ask for every labelled marker of the game data, as Scene.LoadMarkers does.
    static bool EveryScene(World world, bool adventure)
    {
        var made = new List<string>();
        var asked = 0;
        foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
        {
            if (!MapScene.PreCachedMarkers.TryGetValue(id, out var loaded)) continue;
            var labelled = OnlyLabelled(((Scene)asset.Data).MarkerSets).Select(m => Spot(m.Marker)).ToHashSet();
            foreach (var marker in loaded.Where(m => m.Type == MarkerType.Actor && labelled.Contains(Spot(m))))
            {
                asked++;
                if (ActorFactory.Create(world, (ActorSno)marker.SNOHandle.Id, marker.TagMap) is { } actor) made.Add(actor.SNO.ToString());
            }
        }
        var totems = SetDungeons.All.Where(d => made.Contains(d.Totem.ToString())).ToList();
        var what = $"{made.Count} of the {asked} actors only labelled marker sets have, {totems.Count} Set Dungeon totems";
        if (adventure) return Scenarios.Expect(totems.Count == 28 && made.Contains(ActorSno._p4_setdung_clue_pedestal.ToString()), $"Adventure Mode gets {what}");
        foreach (var g in made.GroupBy(m => m)) Log.Info($"   ENDGAME data {g.Key} x{g.Count()}");
        return Scenarios.Expect(asked > 28 && made.Count == 0, $"the campaign gets {what}");
    }
}
