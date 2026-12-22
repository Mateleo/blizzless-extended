using DiIiS_NA.GameServer;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;

namespace HeadlessPlay;

internal static class AfkChecks
{
    const int Timeout = 4;

    static bool Removed(Bot bot) => bot.Client.Inbox.OfType<QuitGameMessage>().Any(m => m.Reason == QuitGameMessage.RemovedFromGame);

    static void KeepMoving(Bot bot, double seconds)
    {
        var start = bot.Player.Position;
        var until = DateTime.UtcNow.AddSeconds(seconds);
        for (var i = 0; DateTime.UtcNow < until; i++)
        {
            bot.MoveTo(new Vector3D(start.X + (i % 2 == 0 ? 2f : 0f), start.Y, start.Z));
            Thread.Sleep(400);
        }
    }

    public static bool Run(Options o)
    {
        var config = GameServerConfig.Instance;
        bool enabled = config.AfkDisconnect;
        int timeout = config.AfkTimeoutSeconds;
        try
        {
            config.AfkDisconnect = true;
            config.AfkTimeoutSeconds = Timeout;
            var ok = true;
            var toons = HostSetup.EnsureToons(o, 2, $"afk{Guid.NewGuid():N}");

            using (var s = new Session(o, toons.Take(1).ToList(), act: 3000))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                ok &= Scenarios.Expect(s.WaitUntil(() => Removed(s.Bot0), TimeSpan.FromSeconds(Timeout + 6)),
                    $"a solo player idle for {Timeout} s is removed from the game");
            }

            using (var s = new Session(o, toons, act: 3000))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                var (idle, active) = (s.Bots[0], s.Bots[1]);
                KeepMoving(active, Timeout + 4);
                ok &= Scenarios.Expect(Removed(idle) && !Removed(active),
                    "no rift: an idle party member is removed while the other plays");
            }

            // The first rift of a process can take longer to open than the short timeout.
            config.AfkTimeoutSeconds = 120;
            using (var s = new Session(o, toons, act: 3000))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                var (idle, active) = (s.Bots[0], s.Bots[1]);
                idle.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
                ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.ActiveNephalemPortal, TimeSpan.FromSeconds(20)), "the rift opened");
                KeepMoving(active, 1);
                config.AfkTimeoutSeconds = Timeout;
                KeepMoving(active, 2 * Timeout + 4);
                ok &= Scenarios.Expect(!Removed(idle) && !Removed(active),
                    $"open rift: the idle member stays while the other plays ({2 * Timeout + 4} s)");
                ok &= Scenarios.Expect(s.WaitUntil(() => Removed(idle) && Removed(active), TimeSpan.FromSeconds(Timeout + 6)),
                    "open rift: once nobody plays, both are removed");
            }

            config.AfkTimeoutSeconds = 0;
            using (var s = new Session(o, toons.Take(1).ToList(), act: 3000))
            {
                s.JoinAll(TimeSpan.FromSeconds(90));
                Thread.Sleep(TimeSpan.FromSeconds(Timeout + 4));
                ok &= Scenarios.Expect(!Removed(s.Bot0), "AfkTimeoutSeconds = 0: an idle player stays");
            }
            return ok;
        }
        finally
        {
            config.AfkDisconnect = enabled;
            config.AfkTimeoutSeconds = timeout;
        }
    }
}
