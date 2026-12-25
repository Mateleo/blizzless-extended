using System.Text.RegularExpressions;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Set Dungeon totems, their tome and the other Adventure Mode copies of a scene's actors carry no tag of their own: only
// the label of their marker set says so (#365).
internal static class EndgameActorChecks
{
    static readonly Regex Label = new(@"\((Set ?Dung.*|Adventure ?Mode.*|.*- Adventure( Mode)?|Open ?World.*)\)$", RegexOptions.IgnoreCase);
    static readonly Regex Name = new("setdung|adventuremode|openworld|bounty|horadric_?cache|randomitemnpc", RegexOptions.IgnoreCase);

    static readonly (int Act, int Asset)[] Acts = { (0, 70015), (100, 70016), (200, 70017), (300, 70018), (400, 236915) };

    static string SetName(int id) => MPQStorage.Data.Assets[SNOGroup.MarkerSet].TryGetValue(id, out var set) ? set.Name : "";

    static IEnumerable<Marker> ActorsOf(int set) =>
        MPQStorage.Data.Assets[SNOGroup.MarkerSet].TryGetValue(set, out var asset) && asset.Data is MarkerSet { Markers: { } markers }
            ? markers.Where(m => m.Type == MarkerType.Actor) : Enumerable.Empty<Marker>();

    static (int, int, int, int) Spot(Marker m) => (m.SNOHandle.Id, (int)(m.PRTransform.Vector3D.X * 10), (int)(m.PRTransform.Vector3D.Y * 10), (int)(m.PRTransform.Vector3D.Z * 10));

    // The markers only the labelled sets of a scene have: the "- Adventure" sets repeat most of their campaign twin.
    static List<(string Set, Marker Marker)> OnlyLabelled(IReadOnlyCollection<int> sets)
    {
        var labelled = sets.Distinct().Where(s => Label.IsMatch(SetName(s))).ToList();
        if (labelled.Count == 0) return new();
        var story = sets.Except(labelled).SelectMany(ActorsOf).Select(Spot).ToHashSet();
        return labelled.SelectMany(s => ActorsOf(s).Where(m => !story.Contains(Spot(m))).Select(m => (SetName(s), m))).ToList();
    }

    // Every world a hero of this act can get into: the waypoints' worlds and whatever their portals lead to.
    static List<World> Reachable(Session s, int asset)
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
            if (act == 0) ok &= EveryScene(s.Bot0.Player.World, false);
        }
        using var adventure = new Session(o, HostSetup.EnsureToons(o, 1), act: 3000);
        adventure.JoinAll(TimeSpan.FromSeconds(90));
        return ok & EveryScene(adventure.Bot0.Player.World, true);
    }

    // Random layouts leave out scenes, so ask for every labelled marker of the game data, as Scene.LoadMarkers does.
    static bool EveryScene(World world, bool adventure)
    {
        var made = new List<string>();
        var asked = 0;
        foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
        {
            if (!DiIiS_NA.GameServer.GSSystem.MapSystem.Scene.PreCachedMarkers.TryGetValue(id, out var loaded)) continue;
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
