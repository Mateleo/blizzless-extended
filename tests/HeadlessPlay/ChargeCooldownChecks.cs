using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

internal static class ChargeCooldownChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, [HostSetup.EnsureToon(o, 0, nameof(ToonClass.Barbarian))]);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        const int charge = Skills.Barbarian.FuryGenerators.FuriousCharge;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Power_Cooldown_Reduction_Percent_All] = 0.8f;
            player.SkillSet.ActiveSkills[0].snoSkill = charge; // charges of a skill not on the bar are taken away
            player.Attributes[GameAttributes.Skill_Charges, charge] = 0;
            player.World.BuffManager.AddBuff(player, player, new FuriousCharge.FuriousChargeCountBuff());
        }
        var shown = 0;
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                shown = player.Attributes[GameAttributes.Next_Charge_Gained_time, charge] - player.Attributes[GameAttributes.Recharge_Start_Time, charge];
            return shown > 0;
        }, TimeSpan.FromSeconds(5));
        var gained = s.WaitUntil(() => player.Attributes[GameAttributes.Skill_Charges, charge] == 1, TimeSpan.FromSeconds(4));
        return Scenarios.Expect(Math.Abs(shown - 120) <= 6, $"80% cooldown reduction shows a 10 s recharge as 2 s ({shown / 60f:0.##} s)")
             & Scenarios.Expect(gained, "and the charge is back within 4 s");
    }
}
