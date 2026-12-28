using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;

namespace HeadlessPlay;

// #443: a zombie that leaves a crawler behind breaks in two (its animset's 71424), and the crawler is the half that fell off.
internal static class TornZombieChecks
{
    const int LeavesCrawler = 30550;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"torn{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 50, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = true;
        foreach (var (zombie, crawler) in new[] { (ActorSno._zombie_a, ActorSno._zombiecrawler_a), (ActorSno._zombie_b, ActorSno._zombiecrawler_b) })
            ok &= Tears(s, zombie, crawler);
        return ok;
    }

    static bool Tears(Session s, ActorSno zombie, ActorSno crawler)
    {
        var (bot, player) = (s.Bot0, s.Bot0.Player);
        Monster body;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            foreach (var other in player.World.Actors.Values.OfType<Monster>().Where(m => MovementHelpers.GetDistance(m.Position, player.Position) < 80f).ToList()) other.Destroy();
            body = (Monster)player.World.SpawnMonster(zombie, new Vector3D(player.Position.X + 12f, player.Position.Y, player.Position.Z));
            body.Brain.DeActivate();
            body.World.PowerManager.RunPower(body, PowerLoader.CreateImplementationForPowerSNO(LeavesCrawler), player, player.Position);
        }
        uint id = 0;
        s.WaitUntil(() => body.TryGetDynamicID(player, out id), TimeSpan.FromSeconds(5));
        Thread.Sleep(500);
        var (at, scale, tear) = (new Vector3D(body.Position), body.Scale, body.AnimationSet.TagMapAnimDefault[DiIiS_NA.GameServer.Core.Types.TagMap.AnimationSetKeys.DeathInTwo]);
        var died = BotClient.Now;
        lock (s.Game.UpdateLock) body.Kill();
        s.WaitUntil(() => Crawler() != null, TimeSpan.FromSeconds(3));

        ACDEnterKnownMessage Crawler() => bot.Client.Since(died).Select(e => e.Message).OfType<ACDEnterKnownMessage>().FirstOrDefault(m => m.ActorSNOId == (int)crawler);
        var played = bot.Client.Since(died).Select(e => e.Message).OfType<PlayAnimationMessage>().Where(m => m.ActorID == id).SelectMany(m => m.tAnim).Select(a => a.AnimationSNO).ToList();
        var ok = Scenarios.Expect(played.SequenceEqual([tear]), $"{zombie} dies in two ({tear}; played {string.Join(", ", played)})");
        var after = bot.Client.Since(died).Where(e => e.Message is ACDEnterKnownMessage m && m.ActorSNOId == (int)crawler).Select(e => (e.At - died).TotalSeconds).FirstOrDefault();
        if (!Scenarios.Expect(Crawler() != null, $"{crawler} comes out of it")) return false;
        var place = Crawler().WorldLocation;
        var away = MovementHelpers.GetDistance(place.Transform.Vector3D, at);
        ok &= Scenarios.Expect(after is > 0.6 and < 1.3, $"when the upper half has fallen off ({after:0.00} s after the blow)");
        ok &= Scenarios.Expect(MathF.Abs(away - 4.1f * scale) < 1f, $"where that half lies ({away:0.0} units from the body)");
        ok &= Scenarios.Expect(MathF.Abs(place.Scale - scale) < 0.01f, $"at the body's size ({place.Scale:0.00}, body {scale:0.00})");
        return ok;
    }
}
