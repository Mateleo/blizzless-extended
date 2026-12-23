using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;

namespace HeadlessPlay;

// A scene's weather sets the light the client draws it in. trOUT_Town and caOUT_Town each hold several areas with their own;
// a world of one area, like the Hidden Camp, has the weather of its environment.
internal static class SceneLightChecks
{
    static readonly Dictionary<int, (string Area, int[] Weathers)> ActOne = new()
    {
        [19947] = ("New Tristram", new[] { 78368 }),
        [91324] = ("Old Tristram Road", new[] { 50549 }),
        [19954] = ("Weeping Hollow", new[] { 63337, 73997 }),
        [19953] = ("Festering Woods", new[] { 50551, 81143 }),
        [19940] = ("Southern Highlands", new[] { 50545 }),
    };

    static readonly Dictionary<int, (string Area, int[] Weathers)> ActTwo = new()
    {
        [19839] = ("Stinging Winds", new[] { 50489 }),
        [53834] = ("Desolate Sands", new[] { 50484 }),
        [57425] = ("Dahlgur Oasis", new[] { 50486 }),
    };

    static readonly Dictionary<int, (string Area, int[] Weathers)> Camp = new()
    {
        [168314] = ("Hidden Camp", new[] { 161974 }),
    };

    // Music and ambient sound, from the scenes' data and (*) matched with the sound of a retail video.
    static readonly Dictionary<int, (string Area, int Music, int Ambient)> ActOneSound = new()
    {
        [19947] = ("New Tristram", 132856, 160591), // * both
        [19952] = ("Fields of Misery", 141670, 161928), // * music
        [19953] = ("Festering Woods", 144265, 7114), // * music
        [19941] = ("Northern Highlands", 144268, 167050), // * both
        [72712] = ("Cemetery of the Forsaken", 144267, 162553),
    };

    static readonly Dictionary<int, (string Area, int Music, int Ambient)> ActTwoSound = new()
    {
        [19839] = ("Stinging Winds", 132839, 185249), // * music
        [53834] = ("Desolate Sands", 192404, 200007), // * music
        [57425] = ("Dahlgur Oasis", 192397, 197949), // * music
    };

    public static bool Run(Options o) => Lamps(o) & Check(o, 0, WorldSno.trout_town, ActOne, ActOneSound) & Check(o, 100, WorldSno.caout_town, ActTwo, ActTwoSound) &
        Check(o, 100, WorldSno.caout_refugeecamp, Camp) & Check(o, 100, WorldSno.caout_refugeecamp, Camp); // again: another game reuses the world's data

    // The client builds a scene's scenery itself: a lamp the server also sends shines twice.
    static bool Lamps(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var near = bot.Player.GetActorsInRange<Actor>(150f).Where(a => a.SNO == ActorSno._trout_oldtristram_lantern_on).ToList();
        var known = bot.Client.Inbox.OfType<ACDEnterKnownMessage>().ToList();
        var ok = Scenarios.Expect(near.Count > 0 && known.Count > 0, $"New Tristram has lamps near the hero ({near.Count}), and the client was told about {known.Count} actors");
        var scenery = known.Where(m => ((ActorData)MPQStorage.Data.Assets[SNOGroup.Actor][m.ActorSNOId].Data).Type == ActorType.Environment)
            .GroupBy(m => m.ActorSNOId).Select(g => $"{(ActorSno)g.Key} x{g.Count()}").ToList();
        return ok & Scenarios.Expect(scenery.Count == 0, $"no scenery the client builds itself is sent to it (sent: {string.Join(", ", scenery)})");
    }

    static bool Check(Options o, int actId, WorldSno world, Dictionary<int, (string Area, int[] Weathers)> expected,
        Dictionary<int, (string Area, int Music, int Ambient)> sounds = null)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: actId);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var specs = s.Game.GetWorld(world).Scenes.Values.Select(scene => scene.RevealMessage(bot.Player).SceneSpec).ToList();
        var ok = true;
        foreach (var (area, (name, weathers)) in expected)
        {
            var sent = specs.Where(x => x.SNOLevelAreas[0] == area).Select(x => x.SNOWeather).Distinct().OrderBy(w => w).ToList();
            ok &= Scenarios.Expect(sent.Count > 0 && sent.All(weathers.Contains),
                $"{name}'s scenes have the area's own weather, {string.Join(" or ", weathers)} (sent: {string.Join(", ", sent)})");
        }
        foreach (var (area, (name, music, ambient)) in sounds ?? new())
        {
            var here = specs.Where(x => x.SNOLevelAreas[0] == area).ToList();
            var right = here.Count(x => x.SNOMusic == music && x.SNOAmbient == ambient);
            ok &= Scenarios.Expect(right > here.Count / 2,
                $"{name} plays its own music {music} and ambient sound {ambient} ({right} of {here.Count} scenes; sent: {string.Join(", ", here.Select(x => (x.SNOMusic, x.SNOAmbient)).Distinct())})");
        }
        var unknown = specs.Select(x => x.SNOWeather).Where(w => !MPQStorage.Data.Assets[SNOGroup.Weather].ContainsKey(w)).Distinct().ToList();
        return ok & Scenarios.Expect(unknown.Count == 0,
            $"all {specs.Count} scenes of {world} have a weather that exists (unknown: {string.Join(", ", unknown)})");
    }
}
