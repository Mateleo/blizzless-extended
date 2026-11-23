using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// The Act IV vendor scenes (a4dun_vendors_A_*) are revealed on the minimap like their neighbours; one ID
/// in Scene.MapRevealMessage's list was a duplicate of another (#23).
/// </summary>
internal static class MinimapChecks
{
    static readonly int[] VendorScenes = { 183502, 183505, 183507, 183519, 183545, 183553, 183555, 183556, 183557 };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 300);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var act = (Act)MPQStorage.Data.Assets[SNOGroup.Act][s.Game.CurrentActSnoId].Data;
        var infos = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1).ToList();
        var reveals = new List<MapRevealSceneMessage>();
        for (var i = 0; i < infos.Count; i++)
        {
            if (infos[i].SNOWorld == -1) continue;
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = i });
            s.WaitUntil(() => bot.Player.World?.SNO == (WorldSno)infos[i].SNOWorld && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(15));
            Thread.Sleep(500);
            reveals.AddRange(bot.Client.MessagesAfter(mark).OfType<MapRevealSceneMessage>().Where(m => VendorScenes.Contains(m.SceneSNO)));
        }
        var seen = reveals.Select(m => m.SceneSNO).Distinct().OrderBy(id => id).ToList();
        var hidden = reveals.Where(m => !m.MiniMapVisibility).Select(m => m.SceneSNO).Distinct().ToList();
        var ok = Scenarios.Expect(seen.Contains(183507), $"the vendor scenes were revealed to the bot ({string.Join(", ", seen)})");
        return ok & Scenarios.Expect(hidden.Count == 0,
            $"every revealed vendor scene is visible on the minimap (hidden: {string.Join(", ", hidden.DefaultIfEmpty(0))})");
    }
}
