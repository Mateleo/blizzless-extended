using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

/// <summary>Adventure Mode, Crypt of the Skeleton King: open gate, one throne, one Skeleton King per use.</summary>
internal static class SkeletonKingChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sking{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;

        var crypt = s.Game.GetWorld(WorldSno.a1trdun_king_level08);
        var start = crypt.StartingPoints.First().Position;
        player.ChangeWorld(crypt, new Vector3D(start.X, start.Y, start.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => bot.InWorld && player.World == crypt, TimeSpan.FromSeconds(15)), "the hero enters the crypt"))
            return false;
        bot.MoveTo(new Vector3D(start.X + 2f, start.Y, start.Z)); // on-load actions run on the first move

        var gates = crypt.GetAllDoors().Where(d => d.SNO is ActorSno._trdun_cath_gate_b_skeletonking or ActorSno._trdun_cath_gate_b_skeletonking_lion).ToList();
        var ok = Scenarios.Expect(gates.Count > 0 && s.WaitUntil(() => gates.All(g => g.isOpened), TimeSpan.FromSeconds(5)), "the throne room gate is open");

        var thrones = crypt.GetActorsBySNO(ActorSno._skeletonkinggizmo);
        var seat = thrones[0].Position;
        player.Teleport(new Vector3D(seat.X + 8f, seat.Y, seat.Z));
        s.WaitUntil(() => thrones.Any(t => t.IsRevealedToPlayer(player)), TimeSpan.FromSeconds(5));
        var shown = thrones.Where(t => t.IsRevealedToPlayer(player)).ToList();
        if (!Scenarios.Expect(shown.Count == 1, $"one throne shown ({shown.Count} of {thrones.Count})")) return false;

        var throne = shown[0];
        bot.Use(-1, throne);
        Thread.Sleep(300);
        bot.Use(-1, throne); // a double click
        ok &= Scenarios.Expect(s.WaitUntil(() => throne.Attributes[GameAttributes.Gizmo_Has_Been_Operated], TimeSpan.FromSeconds(2)), "the throne is marked used");
        s.WaitUntil(() => crypt.GetActorsBySNO(ActorSno._skeletonking).Count > 0, TimeSpan.FromSeconds(25));
        ok &= Scenarios.Expect(!s.WaitUntil(() => crypt.GetActorsBySNO(ActorSno._skeletonking).Count != 1, TimeSpan.FromSeconds(2)), "exactly one Skeleton King rises");
        return ok;
    }
}
