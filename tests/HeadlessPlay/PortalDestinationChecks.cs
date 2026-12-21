using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace HeadlessPlay;

internal static class PortalDestinationChecks
{
    static readonly WorldSno[] Entrances =
    {
        WorldSno.x1_catacombs_level01, WorldSno.x1_catacombs_fakeentrance_02,
        WorldSno.x1_catacombs_fakeentrance_03, WorldSno.x1_catacombs_fakeentrance_04,
    };

    static bool CathedralEntry(Options o)
    {
        var landed = new List<string>();
        var eventPortals = new List<string>();
        var deadEnds = 0;
        for (var n = 0; n < 10; n++)
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: 72095, step: 23, level: 5);
            var cath = s.Game.GetWorld(WorldSno.a1trdun_level01);
            var sp = cath.GetStartingPointById(172);
            landed.Add(cath.QuadTree.Query<DiIiS_NA.GameServer.GSSystem.MapSystem.Scene>(sp.Bounds).First().SceneSNO.Name);
            foreach (var sno in new[] { WorldSno.a1trdun_level01, WorldSno.a1trdun_level04, WorldSno.a1trdun_level05_templar, WorldSno.a1trdun_level06 })
            {
                var level = s.Game.GetWorld(sno);
                deadEnds += level.Scenes.Values.Count(scene => scene.SceneSNO.Id == 32999);
                eventPortals.AddRange(level.GetActorsBySNO(ActorSno._g_portal_townportal_red).Select(p => $"{sno} at {p.Position}"));
            }
            if (n > 0) continue;
            var tristram = s.Game.GetWorld(WorldSno.p43_ad_oldtristram);
            if (!Scenarios.Expect(tristram.GetActorsBySNO(ActorSno._trout_griswold_sign).Count > 0,
                    "the event's Old Tristram keeps its own markers (Griswold's sign)")) return false;
        }
        // The dead end trDun_Cath_W_Dead_End_01 also holds the event's red portal, which leads nowhere here (#245).
        return Scenarios.Expect(deadEnds > 0 && eventPortals.Count == 0,
                $"no Darkening of Tristram portal in the campaign Cathedrals, {deadEnds} dead ends generated ({string.Join(", ", eventPortals)})") &&
            Scenarios.Expect(landed.All(n => n == "trDun_Cath_S_02_Stranger"),
            $"the ruins portal lands in the Stranger's room in 10 generated Cathedrals ({string.Join(", ", landed.Distinct())})");
    }

    public static bool Run(Options o)
    {
        if (!CathedralEntry(o)) return false;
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
