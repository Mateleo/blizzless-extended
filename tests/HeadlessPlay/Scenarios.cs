using DiIiS_NA.Core.MPQ;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

public static class Scenarios
{
    public delegate bool Scenario(Options o);

    public static readonly Dictionary<string, Scenario> All = new()
    {
        ["smoke"] = Smoke,
        ["waypoints"] = Waypoints,
    };
    public static IEnumerable<string> Names => All.Keys;
    static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(90);
    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur, HpMax = GameAttributes.Hitpoints_Max_Total;

    /// <summary>Join over the wire, enter the world, receive ticks and the hero's own actor.</summary>
    static bool Smoke(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Expect(s.WaitUntil(() => bot.Client.Received.ContainsKey("GameTickMessage"), TimeSpan.FromSeconds(10)), "server ticks reach the bot");
        ok &= Expect(s.WaitUntil(() => bot.Client.Received.ContainsKey("ACDEnterKnownMessage"), TimeSpan.FromSeconds(10)), "actors are revealed to the bot");
        ok &= Expect(player.Attributes[HpCur] > 1f, $"hero has hit points ({player.Attributes[HpCur]:0.#})");
        Log.Info($"{bot.Name} lvl {bot.Toon.Level} in {player.World.SNO} at {Fmt(player.Position)}, level areas [{string.Join(",", Session.LevelAreasAt(player.World, player.Position))}]");
        Log.Info($"bot received {bot.Client.Packets} packets, {bot.Client.BytesIn} bytes, {bot.Client.UndecodedPackets} not fully decoded; top: " +
                 string.Join(", ", bot.Client.Received.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key}={kv.Value}")));
        return ok;
    }

    /// <summary>
    /// Uses every waypoint of the act through TryWaypointMessage (the waypoint window) and checks the
    /// hero lands in the waypoint's world and level area, as listed in the act's WayPointInfo.
    /// </summary>
    static bool Waypoints(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(JoinTimeout);
        var bot = s.Bot0;
        var act = (Act)MPQStorage.Data.Assets[SNOGroup.Act][s.Game.CurrentActSnoId].Data;
        // Same filter as Game.GetWayPointWorldById; the table is padded with SNOWorld = -1 entries.
        var infos = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1).ToList();
        var used = infos.Count(w => w.SNOWorld != -1);
        Log.Info($"act {s.Game.CurrentAct} (SNO {s.Game.CurrentActSnoId}) has {used} waypoints");
        var failures = 0;
        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            if (info.SNOWorld == -1) continue;
            var expectWorld = (WorldSno)info.SNOWorld;
            var before = bot.Client.Inbox.Count;
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = i });
            var arrived = s.WaitUntil(() =>
                    bot.Client.Inbox.Skip(before).Any(m => m.GetType().Name == "PortedToWaypointMessage") &&
                    bot.Player.World?.SNO == expectWorld && !bot.Player.BetweenWorlds,
                TimeSpan.FromSeconds(60));
            var player = bot.Player;
            var areas = player.World == null ? Array.Empty<int>() : Session.LevelAreasAt(player.World, player.Position);
            var detail = $"waypoint #{i,-2} expect {expectWorld}/LA {info.SNOLevelArea} -> {(arrived ? "" : "NO ARRIVAL, ")}" +
                         $"{player.World?.SNO}/LA [{string.Join(",", areas)}] at {Fmt(player.Position)}";
            if (arrived && areas.Contains(info.SNOLevelArea)) { Log.Pass(detail); continue; }
            failures++;
            Log.Fail(detail);
            var target = s.Game.GetWorld(expectWorld);
            foreach (var wp in target?.GetAllWaypointsInWorld(target) ?? Array.Empty<Waypoint>())
                Log.Info($"      {expectWorld} waypoint actor id {wp.WaypointId} LA {wp.SNOLevelArea} at {Fmt(wp.Position)}");
        }
        Log.Info($"waypoints: {used - failures}/{used} landed where the act data says");
        return failures == 0;
    }

    static Monster NearestMonster(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player p, float range) =>
        p.World.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[HpCur] > 0 && m.Attributes[GameAttributes.TeamID] is 9 or 10 && !m.Attributes[GameAttributes.Untargetable] && !m.Attributes[GameAttributes.Invulnerable] && Dist(m.Position, p.Position) <= range)
            .OrderBy(m => Dist(m.Position, p.Position)).FirstOrDefault();

    static float Dist(Vector3D a, Vector3D b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    static string Fmt(Vector3D v) => v == null ? "?" : $"({v.X:0},{v.Y:0},{v.Z:0})";

    public static bool Expect(bool cond, string what)
    {
        if (cond) Log.Pass(what); else Log.Fail(what);
        return cond;
    }
}
