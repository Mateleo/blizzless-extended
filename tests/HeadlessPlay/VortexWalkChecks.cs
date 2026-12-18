using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

/// <summary>
/// #159: the act1 walk from Old Tristram's gate to Adria's cellar failed whenever a Vortex pack stood near the road,
/// because the bot planned its route again only once. Here the hero is pulled back several times on that same walk.
/// </summary>
internal static class VortexWalkChecks
{
    const int VortexCast = 120305;
    const int Pulls = 4;
    const float PullDistance = 25f;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, quest: ActOneRescue.Quest, step: 28, level: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = player.World;
        var gate = world.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true);
        if (!Scenarios.Expect(gate != null, "the Old Tristram exit gate exists")) return false;

        lock (s.Game.UpdateLock)
        {
            // The pulls are the test, not whether a level-one hero survives them.
            player.Attributes[GameAttributes.Hitpoints_Max] = 500000f;
            player.Attributes[GameAttributes.Hitpoints_Cur] = player.Attributes[GameAttributes.Hitpoints_Max_Total];
            player.Attributes.BroadcastChangedIfRevealed();
            player.Teleport(new Vector3D(gate.Position.X + 8f, gate.Position.Y, gate.Position.Z));
        }
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds, TimeSpan.FromSeconds(5)), "the hero stands at the gate"))
            return false;
        if (!CampaignNavigation.Approach(s, s.Bot0, gate.Position, 5f, out var gateFailure))
            return Scenarios.Expect(false, $"the hero walks up to the gate ({gateFailure})");
        if (!Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 49, TimeSpan.FromSeconds(10)),
                $"the gate starts 72095/49 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})")) return false;

        var pulled = 0;
        var walking = true;
        var puller = Task.Run(() =>
        {
            // Each champion appears where the hero walked past a moment ago and casts the real Vortex at them.
            var anchor = new Vector3D(player.Position);
            while (Volatile.Read(ref walking) && pulled < Pulls)
            {
                lock (s.Game.UpdateLock)
                    if (!player.Dead && player.World == world && MovementHelpers.GetDistance(anchor, player.Position) >= PullDistance)
                    {
                        var before = new Vector3D(player.Position);
                        var champion = new Champion(world, ActorSno._zombie_a, new TagMap());
                        champion.EnterWorld(anchor);
                        world.PowerManager.RunPower(champion, PowerLoader.CreateImplementationForPowerSNO(VortexCast), player);
                        if (MovementHelpers.GetDistance(before, player.Position) > 10f) pulled++;
                        champion.Destroy();
                        anchor = new Vector3D(player.Position);
                    }
                Thread.Sleep(20);
            }
        });
        var failure = ActOneRescue.FindCellar(s);
        Volatile.Write(ref walking, false);
        puller.Wait();
        return Scenarios.Expect(pulled >= 2, $"Vortex pulled the hero off the route {pulled} times") &
               Scenarios.Expect(failure == null, $"the hero still walks to Adria's cellar ({failure ?? "arrived"})");
    }
}
