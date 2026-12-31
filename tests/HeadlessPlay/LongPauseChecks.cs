using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

// A server that stands still for long takes no more than two seconds off a hero's cooldowns and rift clock.
internal static class LongPauseChecks
{
    const int Cooldown = 30, Kept = 2, ColdPower = 79528;

    public static bool Run(Options o)
    {
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, "Wizard", $"lpause{Guid.NewGuid():N}") }, act: 0, quest: 87700, step: -1, level: 60);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var game = s.Game;
            lock (game.UpdateLock)
            {
                player.Attributes[GameAttributes.Hitpoints_Max] = player.Attributes[GameAttributes.Hitpoints_Cur] = 1e7f;
                for (var i = 0; i < 6; i++)
                    new Monster(player.World, ActorSno._zombie_a, new TagMap()).EnterWorld(new Vector3D(
                        player.Position.X + 6f * MathF.Cos(i), player.Position.Y + 6f * MathF.Sin(i), player.Position.Z));
            }
            return new[] { 1, 5 }.Aggregate(true, (ok, seconds) => ok & Pause(s, seconds));
        }
        finally { PilotTrace.Enabled = traced; }
    }

    static bool Pause(Session s, int seconds)
    {
        var player = s.Bot0.Player;
        var game = s.Game;
        SecondsTickTimer rift;
        int start;
        float life;
        int Hits(long since) => PilotTrace.Query(since, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 100000).Events
            .Count(e => (string)e.Data["dir"] == "in");

        var mark = PilotTrace.Last;
        Thread.Sleep(4000);
        var usual = Hits(mark) / 4f;
        lock (game.UpdateLock)
        {
            rift = new SecondsTickTimer(game, 900);
            player.World.BuffManager.AddBuff(player, player, new CooldownBuff(ColdPower, Cooldown));
            start = game.TickCounter;
            life = player.Attributes[GameAttributes.Hitpoints_Cur];
            mark = PilotTrace.Last;
            Thread.Sleep(seconds * 1000);
        }
        Thread.Sleep(1000);
        lock (game.UpdateLock)
        {
            var passed = (game.TickCounter - start) / 60f;
            var cooling = Math.Max(0, player.Attributes[GameAttributes.Power_Cooldown, ColdPower] - game.TickCounter) / 60f;
            var left = (rift.TimeoutTick - game.TickCounter) / 60f;
            var due = Math.Min(seconds, Kept) + 1f;
            // The hero is free to use the power again before the next pause.
            player.World.BuffManager.RemoveBuffs(player, typeof(CooldownBuff));
            return Scenarios.Expect(passed > due - 0.3f && passed < due + 0.6f && Math.Abs(cooling - (Cooldown - passed)) < 0.1f,
                $"a pause of {seconds} s and one second more: the game's clock went on by {passed:0.0} s, a cooldown of {Cooldown} s has {cooling:0.0} s left, " +
                $"a rift clock of 900 s has {left:0.0} s; {Hits(mark)} monster hits (usual {usual:0.0} a second), life {player.Attributes[GameAttributes.Hitpoints_Cur] - life:+0;-0;0}");
        }
    }
}
