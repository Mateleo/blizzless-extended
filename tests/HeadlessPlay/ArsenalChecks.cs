using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class ArsenalChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, [HostSetup.EnsureToon(o, 0, nameof(ToonClass.DemonHunter))]);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        const int multishot = Skills.DemonHunter.HatredSpenders.Multishot;
        const float health = 1e6f;
        Actor target;
        lock (s.Game.UpdateLock)
        {
            foreach (var other in player.GetMonstersInRange(100f).ToList()) other.Destroy();
            target = player.World.SpawnMonster(ActorSno._zombieskinny_a, new Vector3D(player.Position.X + 40f, player.Position.Y, player.Position.Z));
            target.Attributes[GameAttributes.Hitpoints_Max] = health;
            target.Attributes[GameAttributes.Hitpoints_Cur] = health;
            player.Attributes[GameAttributes.Rune_C, multishot] = 1;
            // Aimed away from the monster, so that only the rockets can reach it.
            var away = new Vector3D(player.Position.X - 40f, player.Position.Y, player.Position.Z);
            player.World.PowerManager.RunPower(player, new Multishot { User = player, World = player.World, PowerSNO = multishot }, null, away);
        }
        var hurt = s.WaitUntil(() => target.Attributes[GameAttributes.Hitpoints_Cur] < health, TimeSpan.FromSeconds(4));
        return Scenarios.Expect(hurt, $"an Arsenal rocket hurts a monster 40 yards away ({health - target.Attributes[GameAttributes.Hitpoints_Cur]:0.#} damage)");
    }
}
