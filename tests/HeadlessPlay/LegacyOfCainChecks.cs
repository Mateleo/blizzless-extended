using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

// The Legacy of Cain (#307): how Leah joins the hero.
internal static class LegacyOfCainChecks
{
    const int Quest = 72095;

    static Session Load(Options o, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"cain{Guid.NewGuid():N}"), act: 0, quest: Quest, step: step, level: 7);
        s.JoinAll(TimeSpan.FromSeconds(90));
        lock (s.Game.UpdateLock) s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
        return s;
    }

    public static bool Run(Options o)
    {
        var ok = FollowerJoinsWhereTheNpcStands(o);
        return ok;
    }

    static bool FollowerJoinsWhereTheNpcStands(Options o)
    {
        using var s = Load(o, -1);
        var player = s.Bot0.Player;
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var leah = town.GetActorsBySNO(ActorSno._leah).FirstOrDefault(l => l.Visible && !l.Hidden);
        if (!Scenarios.Expect(leah != null, "Leah stands in town")) return false;
        lock (s.Game.UpdateLock) player.ArriveAt(town, new Vector3D(leah.Position.X + 3f, leah.Position.Y + 7f, leah.Position.Z));
        var post = new Vector3D(leah.Position);
        Actor follower;
        lock (s.Game.UpdateLock)
        {
            player.AddFollower(leah);
            follower = player.Followers.Keys.Select(town.GetActorByGlobalId).FirstOrDefault(a => a?.SNO == ActorSno._leah);
        }
        var ok = Scenarios.Expect(follower != null && MovementHelpers.GetDistance(follower.Position, post) < 1f,
            $"the follower takes Leah's place at {post} (at {follower?.Position}, hero at {player.Position})");
        return ok;
    }
}
