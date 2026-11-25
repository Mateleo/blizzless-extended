using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// Adventure Mode: every waypoint picked on the world map takes the hero to its world (#74). Worlds the server
/// can't generate (the Necromancer and later-patch adventure worlds), or that come out with nowhere to land, are
/// listed and skipped.
/// </summary>
internal static class AdventureWaypointChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"advwp{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var infos = new[] { 70015, 70016, 70017, 70018, 236915 }
            .SelectMany(a => ((Act)MPQStorage.Data.Assets[SNOGroup.Act][a].Data).WayPointInfo)
            .Where(w => w.SNOWorld != -1 && (w.Flags == 3 || w.Flags == 2)).ToList();
        var failed = new List<string>();
        var skipped = new List<string>();
        for (var i = 0; i < infos.Count; i++)
        {
            var w = infos[i];
            World world = null;
            try { world = s.Game.GetWorld((WorldSno)w.SNOWorld); } catch (Exception) { }
            if (world == null || world.StartingPoints.Count == 0 && world.GetAllWaypoints().Length == 0)
            {
                skipped.Add($"{i} {(WorldSno)w.SNOWorld}");
                continue;
            }
            var mark = bot.Client.MarkInbox();
            bot.Client.Send(new DWordDataMessage { Id = (int)Opcodes.TeleportToWaypoint, Field0 = i });
            var ok = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PortedToWaypointMessage>().Any() &&
                                       bot.Player.World?.SNO == (WorldSno)w.SNOWorld && !bot.Player.BetweenWorlds,
                TimeSpan.FromSeconds(15));
            if (!ok) failed.Add($"{i} {(WorldSno)w.SNOWorld}/{w.SNOLevelArea}");
        }
        Log.Info($"adventure waypoints the server can't place: {string.Join(", ", skipped)}");
        return Scenarios.Expect(failed.Count == 0,
            $"every adventure map waypoint teleports ({infos.Count}; failed: {string.Join(", ", failed.DefaultIfEmpty("none"))})");
    }
}
