using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

// The Legacy of Cain (#307): how Leah joins and follows.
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

        ok &= FollowerKeepsToTheFloor(s, follower);
        return ok;
    }

    // Two places of the town with a wall between them: the follower has to go around it.
    static bool FollowerKeepsToTheFloor(Session s, Actor follower)
    {
        var (player, town) = (s.Bot0.Player, follower.World);
        bool Floor(Vector3D p) => town.CheckLocationForFlag(p, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk);
        // Either side of a wall of Adria's hut.
        Vector3D from = new(1741.2f, 2939.85f, 20.07f), to = new(1765.2f, 2929.9f, 20.23f);
        if (!Scenarios.Expect(Floor(from) && Floor(to) && !MovementHelpers.IsWalkableLine(town, from, to),
                "a wall of Adria's hut is between the two places")) return false;

        lock (s.Game.UpdateLock)
        {
            player.ArriveAt(town, to);
            // Nothing for the follower to stop and fight.
            foreach (var monster in town.Actors.Values.OfType<Monster>().Where(m => MovementHelpers.GetDistance(m.Position, from) < 100f).ToList())
                monster.Destroy();
            follower.Teleport(from);
        }
        var off = new List<Vector3D>();
        var arrived = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                if (!Floor(follower.Position)) off.Add(new Vector3D(follower.Position));
            return MovementHelpers.GetDistance(follower.Position, player.Position) < 15f;
        }, TimeSpan.FromSeconds(30));
        return Scenarios.Expect(arrived && off.Count == 0,
            $"the follower walks from {from} to {to} on the floor (arrived {arrived}, {off.Count} places off it{(off.Count > 0 ? $", first {off[0]}" : "")})");
    }
}
