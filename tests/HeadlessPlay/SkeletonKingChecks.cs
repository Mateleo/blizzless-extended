using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

/// <summary>
/// Adventure Mode, Crypt of the Skeleton King: the gate to Leoric's throne room is open (it only opened on a
/// campaign quest step, so the "Kill the Skeleton King" bounty met a closed gate); the hero sees one throne, not the
/// campaign's and Adventure Mode's stacked on the same spot; and using it, even twice as a double click does,
/// marks it used and raises one Skeleton King.
/// </summary>
internal static class SkeletonKingChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sking{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;

        // Same as the !tp command: into the crypt at its first starting point.
        var crypt = s.Game.GetWorld(WorldSno.a1trdun_king_level08);
        if (!Scenarios.Expect(crypt != null && crypt.StartingPoints.Count > 0, "the Crypt of the Skeleton King generates"))
            return false;
        var start = crypt.StartingPoints.First().Position;
        player.ChangeWorld(crypt, new Vector3D(start.X, start.Y, start.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => bot.InWorld && player.World == crypt, TimeSpan.FromSeconds(15)),
                "the hero arrives in the crypt"))
            return false;
        // The server runs a world's on-load actions on the player's first move there, as the client sends one.
        bot.MoveTo(new Vector3D(start.X + 2f, start.Y, start.Z));

        var gates = crypt.GetAllDoors().Where(d => d.SNO is ActorSno._trdun_cath_gate_b_skeletonking
            or ActorSno._trdun_cath_gate_b_skeletonking_lion).ToList();
        Log.Info($"throne-room gates: {string.Join(", ", gates.Select(g => $"{g.SNO} opened={g.isOpened}"))}");
        var ok = Scenarios.Expect(gates.Count > 0, "the crypt has a throne-room gate");
        ok &= Scenarios.Expect(s.WaitUntil(() => gates.All(g => g.isOpened), TimeSpan.FromSeconds(5)),
            "every throne-room gate is open in Adventure Mode");

        // The crypt holds the campaign's throne and Adventure Mode's on the same spot: the hero must see only one.
        var thrones = crypt.GetActorsBySNO(ActorSno._skeletonkinggizmo);
        if (!Scenarios.Expect(thrones.Count > 0, "Leoric sits on his throne")) return false;
        var seat = thrones[0].Position;
        player.Teleport(new Vector3D(seat.X + 8f, seat.Y, seat.Z));
        s.WaitUntil(() => thrones.Any(t => t.IsRevealedToPlayer(player)), TimeSpan.FromSeconds(5));
        Thread.Sleep(500); // let the reveal pass finish
        var shown = thrones.Where(t => t.IsRevealedToPlayer(player)).ToList();
        ok &= Scenarios.Expect(shown.Count == 1, $"the hero sees one throne (sees {shown.Count} of {thrones.Count})");
        if (shown.Count == 0) return false;
        var throne = shown[0];

        // Two uses of the throne, as a double click sends.
        bot.Use(-1, throne);
        Thread.Sleep(300);
        bot.Use(-1, throne);
        ok &= Scenarios.Expect(s.WaitUntil(() => throne.Attributes[GameAttributes.Gizmo_Has_Been_Operated], TimeSpan.FromSeconds(2)),
            "the throne reports it has been used, so the client lets the hero move on");

        // The throne raises Leoric after its 16-second animation.
        s.WaitUntil(() => crypt.GetActorsBySNO(ActorSno._skeletonking).Count > 0, TimeSpan.FromSeconds(25));
        Thread.Sleep(3000); // a second, queued rise would land within a few hundred milliseconds of the first
        var kings = crypt.GetActorsBySNO(ActorSno._skeletonking).Count;
        ok &= Scenarios.Expect(kings == 1, $"the throne raises exactly one Skeleton King (got {kings})");
        ok &= Scenarios.Expect(throne.World == null, "the throne is gone once Leoric has risen");
        return ok;
    }
}
