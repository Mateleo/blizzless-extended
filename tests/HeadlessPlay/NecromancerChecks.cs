using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

/// <summary>
/// Necromancer checks from #35 (upstream 38): commanding the golem starts the Command Golem cooldown the power data
/// gives (45 s), whatever the rune. Bone Golem and Blood Golem used to have none, and the other runes 5 s.
/// </summary>
internal static class NecromancerChecks
{
    const int CommandGolem = 451537;
    static readonly string[] RuneNames = { "rune A (Bone Golem)", "rune B (Blood Golem)", "rune C", "rune D", "rune E (Ice Golem)" };

    public static bool Run(Options o)
    {
        var heroClass = o.ToonClass;
        o.ToonClass = "Necromancer";
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"nec{Guid.NewGuid():N}"));
            s.JoinAll(TimeSpan.FromSeconds(90));
            var player = s.Bot0.Player;
            var ok = Scenarios.Expect(player.Toon.Class == ToonClass.Necromancer, $"the hero is a Necromancer ({player.Toon.Class})");
            player.Attributes[GameAttributes.Level] = 70;
            for (var rune = 0; rune < RuneNames.Length; rune++)
            {
                player.Consume(player.InGameClient, new AssignSkillMessage { SNOSkill = CommandGolem, RuneIndex = rune, SkillIndex = 1 });
                // A spent golem comes back once the cooldown is over; clear it so each rune starts with a golem.
                player.Attributes[GameAttributes.Power_Cooldown, CommandGolem] = 0;
                var summoned = s.WaitUntil(() => player.ActiveGolem != null && player.ActiveGolem.World == player.World, TimeSpan.FromSeconds(20));
                ok &= Scenarios.Expect(summoned, $"{RuneNames[rune]}: the golem is summoned");
                if (!summoned) continue;
                ScriptFormulaEvaluator.Evaluate(CommandGolem, PowerKeys.CooldownTime, player.Attributes, new Random(1), out var dataSeconds);
                var target = new Vector3D(player.Position.X + 8, player.Position.Y, player.Position.Z);
                player.World.PowerManager.RunPower(player, CommandGolem, uint.MaxValue, target);
                Thread.Sleep(500);
                var seconds = (player.Attributes[GameAttributes.Power_Cooldown, CommandGolem] - s.Game.TickCounter) / 60f;
                ok &= Scenarios.Expect(dataSeconds > 0 && seconds > dataSeconds - 2 && seconds <= dataSeconds,
                    $"{RuneNames[rune]}: commanding the golem starts its cooldown ({seconds:0.#} s left, data {dataSeconds} s)");
                // Let the command finish before the next rune replaces the skill.
                Thread.Sleep(6000);
            }
            return ok;
        }
        finally
        {
            o.ToonClass = heroClass;
        }
    }
}
