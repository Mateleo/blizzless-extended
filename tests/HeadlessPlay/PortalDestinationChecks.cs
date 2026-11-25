using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace HeadlessPlay;

/// <summary>
/// "Portal's destination world does not exist (WorldSNO = -1)" on the way from the Path to Corvus (#35): the Blood
/// Marsh opens onto the real Path to Corvus or one of three dead-end copies, and the copies' ladder back up led nowhere.
/// Every copy has a ladder back to the marsh, and it takes the hero there.
/// </summary>
internal static class PortalDestinationChecks
{
    static readonly WorldSno[] Entrances =
    {
        WorldSno.x1_catacombs_level01, WorldSno.x1_catacombs_fakeentrance_02,
        WorldSno.x1_catacombs_fakeentrance_03, WorldSno.x1_catacombs_fakeentrance_04,
    };

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 400, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var ok = true;
        foreach (var sno in Entrances)
        {
            var world = s.Game.GetWorld(sno);
            if (!Scenarios.Expect(world != null, $"{sno} is generated")) { ok = false; continue; }
            foreach (var p in world.Actors.Values.OfType<Portal>())
                Log.Info($"   {sno}: {p.SNO} at {p.Position} -> {(WorldSno)(p.Destination?.WorldSNO ?? -1)}/{p.Destination?.DestLevelAreaSNO} tag {p.Destination?.StartingPointActorTag}");
            var up = world.Actors.Values.OfType<Portal>().FirstOrDefault(p => p.Destination?.WorldSNO == (int)WorldSno.x1_bog_01);
            if (!Scenarios.Expect(up != null, $"{sno} has a portal back to the Blood Marsh")) { ok = false; continue; }
            player.ChangeWorld(world, new Vector3D(up.Position.X, up.Position.Y, up.Position.Z));
            var revealed = s.WaitUntil(() => player.World == world && !player.BetweenWorlds && up.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(15));
            if (revealed) s.Bot0.Use(-1, up);
            ok &= Scenarios.Expect(revealed && s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == WorldSno.x1_bog_01, TimeSpan.FromSeconds(15)),
                $"{up.SNO} in {sno} takes the hero to the Blood Marsh (now in {player.World?.SNO} at {player.Position})");
        }
        return ok;
    }
}
