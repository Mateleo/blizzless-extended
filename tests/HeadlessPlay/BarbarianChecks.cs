using DiIiS_NA.GameServer.MessageSystem;

namespace HeadlessPlay;

/// <summary>
/// Barbarian checks from #18. Attack speed: a buff that adds attack speed (Frenzy: +0.15 Attacks_Per_Second_Bonus per stack) keeps it across a gear
/// refresh, and taking it back on Remove returns the hero to the base speed, not below it (#18 item 3). Revenge: casting it without a target resets the free cast instead of throwing (#18 item 4).
/// </summary>
internal static class BarbarianChecks
{
    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1));
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var ok = true;
        // Hold the game loop off while the attributes change, as a message handler would.
        var gate = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game).GetField("_updateLock",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s.Game)!;
        lock (gate)
        {
            player.SetAttributesByItems();
            var bonus = player.Attributes[GameAttributes.Attacks_Per_Second_Bonus];
            var percent = player.Attributes[GameAttributes.Attacks_Per_Second_Percent];
            var total = player.Attributes[GameAttributes.Attacks_Per_Second_Total];

            // Three Frenzy stacks, as FrenzyBuff._AddFrenzy applies them, and a passive-style percent buff.
            player.Attributes[GameAttributes.Attacks_Per_Second_Bonus] += 3 * 0.15f;
            player.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.1f;
            player.SetAttributesByItems(); // what an equip change, level up or paragon point does
            ok &= Scenarios.Expect(Math.Abs(player.Attributes[GameAttributes.Attacks_Per_Second_Bonus] - (bonus + 0.45f)) < 1e-4f,
                $"the Frenzy bonus survives a gear refresh ({player.Attributes[GameAttributes.Attacks_Per_Second_Bonus]:0.###}, expected {bonus + 0.45f:0.###})");
            ok &= Scenarios.Expect(Math.Abs(player.Attributes[GameAttributes.Attacks_Per_Second_Percent] - (percent + 0.1f)) < 1e-4f,
                $"a percent buff survives a gear refresh ({player.Attributes[GameAttributes.Attacks_Per_Second_Percent]:0.###}, expected {percent + 0.1f:0.###})");

            // The buffs end: FrenzyBuff.Remove takes StackCount * 0.15 back.
            player.Attributes[GameAttributes.Attacks_Per_Second_Bonus] -= 3 * 0.15f;
            player.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= 0.1f;
            ok &= Scenarios.Expect(Math.Abs(player.Attributes[GameAttributes.Attacks_Per_Second_Total] - total) < 1e-4f,
                $"after the buffs end the hero attacks at the base speed ({player.Attributes[GameAttributes.Attacks_Per_Second_Total]:0.###}, base {total:0.###})");

            // Revenge is self-cast: the client sends no target. It used to clear Free_Cast on Target (null).
            var revenge = DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Barbarian.Situational.Revenge;
            player.Attributes[GameAttributes.Free_Cast, revenge] = 1;
            player.World.PowerManager.RunPower(player, revenge);
        }
        Thread.Sleep(500);
        ok &= Scenarios.Expect(player.Attributes[GameAttributes.Free_Cast, revenge2()] == 0,
            "casting Revenge without a target uses up the free cast");
        return ok;
    }

    static int revenge2() => DiIiS_NA.GameServer.GSSystem.SkillsSystem.Skills.Barbarian.Situational.Revenge;
}
