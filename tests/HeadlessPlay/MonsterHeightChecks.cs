using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using Act = DiIiS_NA.Core.MPQ.FileFormats.Act;

namespace HeadlessPlay;

/// <summary>
/// Monsters spawned in the act's waypoint worlds stand on the navmesh: their Z matches the height of the
/// navmesh cell under them. #38 reported packs stacked 3-18 units above each other at the same spot.
/// </summary>
internal static class MonsterHeightChecks
{
    const float Tolerance = 5f;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var act = (Act)MPQStorage.Data.Assets[SNOGroup.Act][s.Game.CurrentActSnoId].Data;
        var infos = act.WayPointInfo.Where(w => w.Flags == 3 || w.Flags == 1).ToList();
        int checkedMonsters = 0;
        var off = new List<string>();
        var stacked = new List<string>();
        var worlds = new HashSet<WorldSno>();
        for (var i = 0; i < infos.Count; i++)
        {
            if (infos[i].SNOWorld == -1) continue;
            bot.Client.Send(new TryWaypointMessage { Id = (int)Opcodes.TryWaypointMessage, ActorDyID = 0, nWaypoint = i });
            if (!s.WaitUntil(() => bot.Player.World?.SNO == (WorldSno)infos[i].SNOWorld && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(15)))
                continue;
            Thread.Sleep(1000);
            var world = bot.Player.World;
            if (!worlds.Add(world.SNO)) continue;
            var monsters = world.Actors.Values.OfType<Monster>().Where(m => !m.Dead).ToList();
            foreach (var monster in monsters)
            {
                var ground = world.GetZForLocation(monster.Position, float.NaN);
                if (float.IsNaN(ground)) continue;
                checkedMonsters++;
                if (Math.Abs(monster.Position.Z - ground) > Tolerance)
                    off.Add($"{monster.SNO} [{monster.GetType().Name} g{monster.GroupId}] in {world.SNO} at {monster.Position} (navmesh {ground:0.0}) scene {monster.CurrentScene?.SceneSNO.Name}");
            }
            // The reported symptom: monsters at the same spot, one above the other.
            for (var a = 0; a < monsters.Count; a++)
                for (var b = a + 1; b < monsters.Count; b++)
                {
                    var (p, q) = (monsters[a].Position, monsters[b].Position);
                    if (MathF.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y)) < 3f && Math.Abs(p.Z - q.Z) > Tolerance)
                        stacked.Add($"{monsters[a].SNO} at {p} and {monsters[b].SNO} at {q} in {world.SNO}");
                }
        }
        Log.Info($"checked {checkedMonsters} monsters in {worlds.Count} worlds; {off.Count} are more than {Tolerance} units off the navmesh height:");
        foreach (var line in off.Take(40)) Log.Info($"   {line}");
        foreach (var line in stacked.Take(10)) Log.Info($"   stacked: {line}");
        return Scenarios.Expect(checkedMonsters > 0 && stacked.Count == 0,
            $"no two of {checkedMonsters} monsters stand at the same spot more than {Tolerance} units apart in height ({stacked.Count} pairs)");
    }
}
