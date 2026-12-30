using System.Text.RegularExpressions;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using static HeadlessPlay.EndgameActorChecks;
using MapScene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// The marker sets of an event that plays in worlds of its own load there and nowhere else; the closed door of a cellar
// loads only where the cellar doesn't (#391).
internal static class EventMarkerChecks
{
    // The label, a world of the event (none: no world, quest or bounty of the game data has it) and ordinary worlds with its scenes.
    static readonly (string Label, WorldSno Home, WorldSno[] Elsewhere)[] Events =
    {
        (@"Date|DateDungeon|DateEvent|P2_DateDungeon_Event", WorldSno.p2_datedungeon_01, new[] { WorldSno.trdun_crypt_falsepassage_01, WorldSno.trdun_crypt_skeletonkingcrown_00, WorldSno.x1_westm_graveyard_deathorb, WorldSno.x1_lr_tileset_crypt }),
        (@"Scoundrel.*", WorldSno.p2_scoundrelevent, new[] { WorldSno.x1_westm_zone_01, WorldSno.trdun_jail_level01 }),
        (@"Scoundrel.*", WorldSno.x1_westm_scoundrelevent, new[] { WorldSno.x1_westm_zone_03 }),
        (@"Tower of Power|Event_Tower_Of_Power", WorldSno.a1trdun_cath_tower_of_power, new[] { WorldSno.a1trdun_level04, WorldSno.a1trdun_level06 }),
        (@"TemplarIntro", WorldSno.a1trdun_level05_templar, new[] { WorldSno.a1trdun_level04, WorldSno.a1trdun_level06 }),
        (@"NoCrown", WorldSno.trdun_crypt_falsepassage_02, new[] { WorldSno.trdun_crypt_skeletonkingcrown_02 }),
        (@"PvP Starts", WorldSno.pvp_caout_arena_01, new[] { WorldSno.trdun_jail_level01 }),
        (@"Loot ?Runs?|LOOTRUN EXIT|LootRunDoor", WorldSno.x1_lr_tileset_keep_war, new[] { WorldSno.trout_town, WorldSno.a2dun_zolt_sw_random01, WorldSno.a3_battlefields_02, WorldSno.a3dun_keep_level04, WorldSno.x1_pand_ext_2_battlefields }),
        (@"MysticEntrance|ShenAdventure2?|TimedDungeon|Disabled", WorldSno.__NONE, new[] { WorldSno.caout_town, WorldSno.trdun_crypt_falsepassage_02, WorldSno.x1_lr_tileset_crypt }),
        // A rift has the scenes but no cellar behind the door.
        (@"NoCellar|NoRandomCellar|WestNoCellar|EastNoCellar|Closed Cellar", WorldSno.x1_lr_tileset_exterior_tristramfields, new[] { WorldSno.trout_town, WorldSno.caout_town, WorldSno.a3_battlefields_02 }),
        // The Darkening of Tristram and a rift of cows borrow crypts of Act I and catacombs of Act V, Act III's ancient city their exits.
        (@"TheCurseOfKingLeoric|HallsOfTheBlind|ChamberOfBone", WorldSno.p43_ad_level03_sidedungeon_leoricstomb, new[] { WorldSno.trdun_crypt_falsepassage_01, WorldSno.trdun_crypt_skeletonkingcrown_02, WorldSno.x1_lr_tileset_crypt }),
        (@"JarOfCows", WorldSno.x1_lr_tileset_event_crypt_udderchaos, new[] { WorldSno.trdun_crypt_falsepassage_01, WorldSno.x1_lr_tileset_crypt }),
        (@" ?Ancient (City|Lich) Adventure ?", WorldSno.x1_p4_forest_ancient_city_crypt_03b, new[] { WorldSno.trdun_crypt_falsepassage_01, WorldSno.trdun_crypt_skeletonkingcrown_02 }),
        (@"NoEvent", WorldSno.__NONE, new[] { WorldSno.trout_town, WorldSno.trdun_leoric_level01 }),
    };

    // Events of the open world, bounties, the only way from the Blood Marsh to the Catacombs and the entrance of the Tower of Power.
    static readonly (string Label, WorldSno World)[] Kept =
    {
        (@".*Cursed.*", WorldSno.trout_town), (@"EliteStrike", WorldSno.a4dun_spire_level_01), (@"Cube Encounter", WorldSno.trout_town), (@"LootRun", WorldSno.x1_bog_01), (@"Tower of Power", WorldSno.trout_town),
        (@"Cellar|RandomCellar|RandonCellar|WestCellar|EastCellar|Vendor_Collector|Zakarwa Merchant|Oasis Cellars A", WorldSno.caout_town),
        (@"FireGrateEvent|The Descent Event|Scare Zombie Event|Iron Maiden Event", WorldSno.trout_town),
    };

    static Regex Set(string label) => new($@"^(?!p43_|p76_).* ?\(({label})\)\s*$", RegexOptions.IgnoreCase);

    // The actors only these sets have, of the scenes that load them in this world and of those that don't.
    static (int Loaded, int Missing) Count(WorldSno world, Regex sets, Func<int, bool> scenes)
    {
        int loaded = 0, missing = 0;
        foreach (var (id, asset) in MPQStorage.Data.Assets[SNOGroup.Scene])
        {
            if (!MapScene.PreCachedMarkers.ContainsKey(id) || asset.Name.StartsWith("p76_", StringComparison.OrdinalIgnoreCase) || !scenes(id)) continue;
            var all = ((Scene)asset.Data).MarkerSets.Distinct().ToLookup(s => sets.IsMatch(SetName(s)));
            var others = all[false].SelectMany(ActorsOf).Select(Spot).ToHashSet();
            var made = MapScene.MarkersIn(world, id, out _).Select(Spot).ToHashSet();
            foreach (var spot in all[true].SelectMany(ActorsOf).Select(Spot).Where(s => !others.Contains(s)).Distinct())
                if (made.Contains(spot)) loaded++;
                else missing++;
        }
        return (loaded, missing);
    }

    static bool Data()
    {
        var ok = true;
        foreach (var (label, home, elsewhere) in Events)
        {
            foreach (var world in elsewhere)
            {
                var (loaded, missing) = Count(world, Set(label), _ => true);
                ok &= Scenarios.Expect(loaded == 0 && missing > 0, $"({label}) stays out of {world} ({loaded} of its {loaded + missing} actors load)");
            }
            if (home == WorldSno.__NONE) continue;
            var there = Count(home, Set(label), _ => true);
            ok &= Scenarios.Expect(there.Loaded > 0 && there.Missing == 0, $"({label}) loads in {home} ({there.Loaded} actors, {there.Missing} missing)");
        }
        foreach (var (label, world) in Kept)
        {
            var scenes = label switch { "LootRun" => "x1_Bog_", "Tower of Power" => "trOut_", _ => "" };
            var (loaded, missing) = Count(world, Set(label), id => MPQStorage.Data.Assets[SNOGroup.Scene][id].Name.StartsWith(scenes));
            ok &= Scenarios.Expect(loaded > 0 && missing == 0, $"({label}) still loads in {world} ({loaded} actors, {missing} missing)");
        }
        return ok;
    }

    static bool InWorlds(int act, List<World> worlds)
    {
        var found = (from world in worlds
            where !world.SNO.ToString().StartsWith("x1_lr_")
            from e in Events
            where e.Home != world.SNO && !(e.Label == "NoCrown" && world.SNO == WorldSno.trdun_crypt_falsepassage_01) && !(e.Label.StartsWith("Loot") && world.SNO == WorldSno.x1_bog_01) &&
                !(e.Label.StartsWith("Tower") && world.SNO == WorldSno.trout_town)
            from f in OfSets(world, Set(e.Label)).Where(f => !Shared(world, f.Actor, Set(e.Label)))
            select f).Distinct().ToList();
        foreach (var g in found.GroupBy(f => (f.World, f.Actor.SNO, f.Why))) Log.Info($"   EVENT act {act} {g.Key.World} {g.Key.SNO} x{g.Count()} at {g.First().Actor.Position}: {g.Key.Why}");
        return Scenarios.Expect(worlds.Count > 5 && found.Count == 0, $"act {act} has no actors of other worlds' events in its {worlds.Count} worlds ({found.Count} found)");
    }

    // Another set of the scene places the same actor on the same spot.
    static bool Shared(World world, DiIiS_NA.GameServer.GSSystem.ActorSystem.Actor actor, Regex sets) => world.Scenes.Values.Any(scene =>
        scene.MarkerSets.Where(s => !sets.IsMatch(SetName(s))).SelectMany(ActorsOf).Any(m => m.SNOHandle.Id == (int)actor.SNO &&
            m.PRTransform.Vector3D.X + scene.Position.X == actor.Position.X && m.PRTransform.Vector3D.Y + scene.Position.Y == actor.Position.Y));

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var (act, asset) in Acts)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: act, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            if (act == 0) ok &= Data();
            ok &= InWorlds(act, Reachable(s, asset));
        }
        using var adventure = new Session(o, HostSetup.EnsureToons(o, 1), act: 3000);
        adventure.JoinAll(TimeSpan.FromSeconds(90));
        return ok & InWorlds(3000, Acts.SelectMany(a => Reachable(adventure, a.Asset)).Distinct().ToList());
    }
}
