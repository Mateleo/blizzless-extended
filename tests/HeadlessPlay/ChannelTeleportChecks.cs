using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;

namespace HeadlessPlay;

// #439: a teleport makes the client create the hero again, which ends the beam it was drawing. A button still held has to
// give the hero a new one.
internal static class ChannelTeleportChecks
{
    const int RayOfFrost = Skills.Wizard.Offensive.RayOfFrost, Disintegrate = Skills.Wizard.Offensive.Disintegrate;

    public static bool Run(Options o)
    {
        o.ToonClass = "Wizard";
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"beam{Guid.NewGuid():N}"), act: 0, quest: 87700, step: 50, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (bot, player) = (s.Bot0, s.Bot0.Player);
        Actor target;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            target = player.World.SpawnMonster(ActorSno._zombieskinny_a, new Vector3D(player.Position.X + 15f, player.Position.Y, player.Position.Z));
            ((Monster)target).Brain.DeActivate();
            target.Attributes[GameAttributes.Hitpoints_Max] = target.Attributes[GameAttributes.Hitpoints_Cur] = 1e9f;
        }
        s.WaitUntil(() => target.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));

        var ok = true;
        foreach (var power in new[] { RayOfFrost, Disintegrate })
        {
            var mark = bot.Client.MarkInbox();
            Hold(bot, power, target);
            ok &= Scenarios.Expect(Beams(bot, mark) > 0, $"power {power} gives the hero a beam");
            for (var jump = 0; jump < 2; jump++)
            {
                lock (s.Game.UpdateLock) player.Teleport(new Vector3D(player.Position.X, player.Position.Y + (jump == 0 ? 5f : -5f), player.Position.Z));
                mark = bot.Client.MarkInbox();
                Hold(bot, power, target);
                ok &= Scenarios.Expect(Beams(bot, mark) > 0, $"power {power} still held after teleport {jump + 1} gives the hero a new beam");
            }
        }
        return ok;
    }

    static void Hold(Bot bot, int power, Actor target)
    {
        for (var i = 0; i < 10; i++)
        {
            bot.Use(power, target);
            Thread.Sleep(100);
        }
    }

    static int Beams(Bot bot, GameMessage mark) => bot.Client.MessagesAfter(mark).OfType<ComplexEffectAddMessage>()
        .Count(m => m.SourceActorId == (int)bot.Player.DynamicID(bot.Player));
}
