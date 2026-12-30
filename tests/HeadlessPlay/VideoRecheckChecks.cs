using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Combat;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

// What the second comparison of Act I with the retail video (Pbs-B7Jci9g) turned up.
internal static class VideoRecheckChecks
{
    #region Massacres

    public static bool Massacres(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"mass{Guid.NewGuid():N}"[..20]), act: 0, quest: 87700, step: 27, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        // Retail shows "29 killed! 1.5X" at 2214 s and "95 killed! 2.5X" at 2566 s.
        return Streak(s, 14, 0f) & Streak(s, 15, 1.5f) & Streak(s, 29, 1.5f) & Streak(s, 30, 1.75f) & Streak(s, 95, 2.5f);
    }

    static bool Streak(Session s, int kills, float expected)
    {
        var player = s.Bot0.Player;
        var mark = BotClient.Now;
        long earned = 0, before;
        lock (s.Game.UpdateLock)
        {
            for (var i = 0; i < kills; i++)
            {
                before = Total(player);
                new DeathPayload(new PowerContext { User = player, World = player.World }, DamageType.Physical,
                    player.World.SpawnMonster(ActorSno._zombieskinny_a, player.Position)).Apply();
                earned += Total(player) - before;
            }
            before = Total(player);
        }
        KillCounterUpdateMessage Banner() => s.Bot0.Client.Since(mark).Select(e => e.Message).OfType<KillCounterUpdateMessage>()
            .FirstOrDefault(m => m.Expired && m.BonusType == 0);
        s.WaitUntil(() => Banner() != null, TimeSpan.FromSeconds(6));
        var banner = Banner();
        long bonus;
        lock (s.Game.UpdateLock) bonus = Total(player) - before;
        if (expected == 0f) return Expect(banner == null && bonus == 0, $"{kills} kills are no massacre ({banner?.XPMultiplier}, +{bonus})");
        var ok = Expect(banner?.KilledCount == kills && banner.XPMultiplier == expected, $"{kills} kills: {expected}X on the banner ({banner?.KilledCount} killed, {banner?.XPMultiplier}X)");
        var share = (expected - 1f) * earned;
        return ok & Expect(earned > 0 && Math.Abs(bonus - share) <= 1 + share * 0.01f, $"{kills} kills earned {earned}, and the bonus adds {share:0} ({bonus})");
    }

    // All the experience the hero ever got, whatever levels it brought.
    static long Total(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player)
    {
        long total = -player.ExperienceNext;
        for (var level = 0; level <= player.Level; level++) total += DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player.LevelBorders[level];
        return total;
    }

    #endregion

    #region Haedrig

    public static bool HaedrigLeads(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"haed{Guid.NewGuid():N}"[..20]), act: 0, quest: 72221, step: 41, level: 8);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var haedrig = town.GetActorBySNO(ActorSno._pt_blacksmith_nonvendor, true);
        var cellar = town.Portals.First(p => p.Destination?.WorldSNO == (int)WorldSno.trout_oldtristram_cellar_f);
        lock (s.Game.UpdateLock)
        {
            if (bot.Player.World != town) bot.Player.ChangeWorld(town, haedrig.Position);
            else bot.Player.Teleport(haedrig.Position);
        }
        s.WaitUntil(() => bot.Player.World == town && !bot.Player.BetweenWorlds && haedrig.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(15));
        var start = haedrig.Position;
        var way = MovementHelpers.GetDistance(start, cellar.Position);
        var ok = Expect(way > 80f, $"Haedrig waits up the street, {way:0} units from the cellar");

        // The hero has heard him out.
        lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(72221, 43);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(haedrig.Position, start) > 15f, TimeSpan.FromSeconds(3)), "\"Follow me\": he sets off");
        ok &= Expect(s.WaitUntil(() => MovementHelpers.GetDistance(haedrig.Position, cellar.Position) < 4f, TimeSpan.FromSeconds(12)),
            $"he runs to the cellar ({MovementHelpers.GetDistance(haedrig.Position, cellar.Position):0} units off)");
        var seconds = clock.Elapsed.TotalSeconds;
        ok &= Expect(seconds is > 5 and < 10, $"in about the seven seconds of retail ({seconds:0.0})");
        ok &= Expect(s.WaitUntil(() => cellar.GetActorsInRange<Door>(10f).All(d => !d.Visible || d.isOpened) && !haedrig.Visible, TimeSpan.FromSeconds(3)),
            "opens it and climbs down");

        ok &= Expect(ActOneCrown.EnterCellar(s) is not { } failure || Failed(failure), "the hero goes after him");
        // What waits for a hero in a world starts with their first step there.
        bot.MoveTo(MovementHelpers.OnGround(bot.Player.World, new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(bot.Player.Position.X + 1f, bot.Player.Position.Y, bot.Player.Position.Z)));
        ok &= Expect(s.WaitUntil(() => bot.Player.HaveFollower(ActorSno._pt_blacksmith_nonvendor), TimeSpan.FromSeconds(15)), "and follows the hero down there");
        return ok;
    }

    static bool Failed(string why)
    {
        Console.WriteLine(why);
        return false;
    }

    #endregion
}
