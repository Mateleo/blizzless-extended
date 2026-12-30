using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.Core.Helpers.Hash;

namespace HeadlessPlay;

// A Town Portal cast that arrives twice still opens one portal, and that portal leads back to where it was cast.
internal static class TownPortalChecks
{
    const int TownTeleport = 191590;

    public static bool Run(Options o)
    {
        var ok = CastTwice(o, "campaign", act: 0, level: 7);
        ok &= CastTwice(o, "adventure", act: 3000, level: 70);
        return ok;
    }

    static bool CastTwice(Options o, string mode, int act, int level)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tp{Guid.NewGuid():N}"), act: act, level: level);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var gate = s.Game.UpdateLock;
        var zone = s.Game.GetWorld(WorldSno.trout_town);
        var waypoint = zone.Actors.Values.OfType<Waypoint>()
            .OrderByDescending(w => MovementHelpers.GetDistance(w.Position, zone.StartingPoints.First().Position)).First();
        var spot = new Vector3D(waypoint.Position);
        lock (gate) player.ArriveAt(zone, spot);
        bot.CompleteLoad();
        s.WaitUntil(() => player.World == zone && !player.BetweenWorlds && !player.Attributes[GameAttributes.Disabled], TimeSpan.FromSeconds(20));
        lock (gate) player.World.PowerManager.RunPower(player, TownTeleport);
        Thread.Sleep(100);
        lock (gate) player.World.PowerManager.RunPower(player, TownTeleport);

        HearthPortal portal = null;
        s.WaitUntil(() => !player.BetweenWorlds && (portal = player.World.Actors.Values.OfType<HearthPortal>()
            .FirstOrDefault(p => p.Visible && p.Owner == player)) != null, TimeSpan.FromSeconds(20));
        if (!Scenarios.Expect(portal != null, $"{mode}: the hero is in town beside the return portal (in {player.World?.SNO})")) return false;
        Thread.Sleep(1500);
        var ok = Scenarios.Expect(portal.ReturnWorld == zone.SNO && MovementHelpers.GetDistance(portal.ReturnPosition, spot) < 5f,
            $"{mode}: the portal leads back to {spot} in {zone.SNO} (to {portal.ReturnPosition} in {portal.ReturnWorld})");

        bot.Use(-1, portal);
        s.WaitUntil(() => player.World == zone && MovementHelpers.GetDistance(player.Position, spot) < 5f, TimeSpan.FromSeconds(10));
        Thread.Sleep(1500);
        return ok & Scenarios.Expect(player.World == zone && MovementHelpers.GetDistance(player.Position, spot) < 5f,
            $"{mode}: the hero is back at the spot and stays there (at {player.Position} in {player.World?.SNO})");
    }

    // The button stays locked until the hero takes the Skeleton King's crown (retail Pbs-B7Jci9g, 2953 s); who has it keeps it.
    public static bool LockedUntilTheCrown(Options o)
    {
        var name = $"tl{Guid.NewGuid():N}"[..20];
        var ok = true;
        using (var s = new Session(o, HostSetup.EnsureToons(o, 2, name), act: 0, quest: 87700, step: 66, level: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(s.Bots.All(b => !HasIt(b)), "new heroes find the button locked");
            lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(72095, 32);
            ok &= Scenarios.Expect(s.Bots.All(b => !HasIt(b)), "bringing Cain back does not open it");
            lock (s.Game.UpdateLock) s.Game.QuestManager.AdvanceTo(72221, 61);
            var cellar = s.Game.GetWorld(WorldSno.trout_oldtristram_cellar_f);
            lock (s.Game.UpdateLock) s.Bot0.Player.ChangeWorld(cellar, cellar.StartingPoints.First().Position);
            s.WaitUntil(() => s.Bot0.Player.World == cellar && !s.Bot0.Player.BetweenWorlds, TimeSpan.FromSeconds(15));
            ok &= Scenarios.Expect(s.Bots.All(b => !HasIt(b)), "nor does another world, with the crown still on the altar");
            var mark = BotClient.Now;
            lock (s.Game.UpdateLock) s.Game.QuestManager.Advance();
            ok &= Scenarios.Expect(s.Game.CurrentStep == 54 && s.Bots.All(HasIt), "the crown gives it to every hero of the party");
            ok &= Scenarios.Expect(s.WaitUntil(() => s.Bots.All(b => b.Client.Since(mark).Any(e => e.Message is QuestStepCompleteMessage m &&
                m.QuestStepComplete.Reward.ItemGranted.GbHandle.Gbid == StringHashHelper.HashItemName("StoneOfRecall"))), TimeSpan.FromSeconds(5)),
                "and shows it in a box");
        }
        using (var s = new Session(o, HostSetup.EnsureToons(o, 2, name), act: 0, quest: 87700, step: 66, level: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(s.Bots.All(HasIt), "a hero who has it keeps it in a new campaign");
        }
        foreach (var (act, quest, step, where) in new[] { (0, 72061, 30, "past the crown"), (100, 80322, 91, "in Act II"), (3000, -1, -1, "in Adventure Mode") })
        {
            var toons = HostSetup.EnsureToons(o, 1, $"tl{Guid.NewGuid():N}"[..20]);
            using var s = quest == -1 ? new Session(o, toons, act: act, level: 20) : new Session(o, toons, act: act, quest: quest, step: step, level: 20);
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Scenarios.Expect(HasIt(s.Bot0), $"a hero who starts {where} has it");
        }
        return ok;
    }

    static bool HasIt(Bot bot) => bot.Player.Attributes[GameAttributes.Skill, TownTeleport] == 1;
}
