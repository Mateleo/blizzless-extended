using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace HeadlessPlay;

internal static class RiftFloorChecks
{
    static readonly WorldSno[] Maps =
    {
        WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_fortress_large, WorldSno.x1_lr_tileset_zoltruins,
        WorldSno.x1_lr_tileset_hexmaze, WorldSno.x1_lr_tileset_icecave, WorldSno.x1_lr_tileset_crypt,
        WorldSno.x1_lr_tileset_corruptspire,
    };

    static ResolvedPortalDestination Destination(Actor a) => a switch
    {
        Portal p => p.Destination,
        DungeonStonePortal st => typeof(DungeonStonePortal).GetProperty("Destination",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(st) as ResolvedPortalDestination,
        _ => null,
    };

    internal static bool FloorTold(Session s, Bot bot, GameMessage mark, WorldSno level, string what)
    {
        var world = bot.Player.World;
        RevealWorldMessage reveal = null;
        EnterWorldMessage enter = null;
        s.WaitUntil(() =>
        {
            var after = bot.Client.MessagesAfter(mark).ToArray();
            reveal = after.OfType<RevealWorldMessage>().LastOrDefault(m => m.WorldID == world.GlobalID);
            enter = after.OfType<EnterWorldMessage>().LastOrDefault(m => m.WorldID == world.GlobalID);
            return reveal != null && enter != null;
        }, TimeSpan.FromSeconds(5));
        return Scenarios.Expect(reveal?.WorldSNO == (int)level && enter?.WorldSNO == (int)level &&
                reveal.snoDungeonFinderSourceWorld == (int)world.SNO,
            $"{what}: the client is told {world.SNO} is {level} (revealed as {(WorldSno?)reveal?.WorldSNO} from {(WorldSno?)reveal?.snoDungeonFinderSourceWorld}, entered as {(WorldSno?)enter?.WorldSNO})");
    }

    internal static bool PortalTold(Session s, Bot bot, GameMessage mark, Actor portal, WorldSno level, string what)
    {
        PortalSpecifierMessage told = null;
        s.WaitUntil(() => (told = portal.TryGetDynamicID(bot.Player, out var id)
            ? bot.Client.MessagesAfter(mark).OfType<PortalSpecifierMessage>().LastOrDefault(m => m.ActorID == id) : null) != null,
            TimeSpan.FromSeconds(5));
        return Scenarios.Expect(told?.Destination.WorldSNO == (int)level,
            $"{what}: the client is told it leads to {level} ({(WorldSno?)told?.Destination.WorldSNO})");
    }

    public static bool Run(Options o)
    {
        var ok = true;
        var toons = HostSetup.EnsureToons(o, 1, $"rf{Guid.NewGuid():N}");
        foreach (var first in Maps)
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var errors = BotLogTarget.ErrorCount;
            var mark = s.Bots[0].Client.MarkInbox();
            Player.NextRiftFirstFloor = first;
            s.Bots[0].Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
            if (!Scenarios.Expect(s.WaitUntil(() => s.Game.WorldOfPortalNephalem == first, TimeSpan.FromSeconds(20)),
                    $"{first}: the rift opened on it (on {s.Game.WorldOfPortalNephalem})"))
            {
                ok = false;
                continue;
            }
            var town = s.Bots[0].Player.World;
            ok &= Scenarios.Expect(s.WaitUntil(() => town.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).Any(p => p.Visible),
                TimeSpan.FromSeconds(20)), $"{first}: the town rift portal opened");
            if (town.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).FirstOrDefault(p => p.Visible) is { } townPortal)
                ok &= PortalTold(s, s.Bots[0], mark, townPortal, WorldSno.x1_lr_level_01, $"{first}: the town rift portal");
            var world = s.Game.GetWorld(first);
            var second = WorldSno.__NONE;
            ResolvedPortalDestination way = null;
            var shown = false;
            s.WaitUntil(() =>
            {
                second = s.Game.WorldOfPortalNephalemSec;
                var exit = world.Actors.Values.FirstOrDefault(a => Destination(a)?.WorldSNO == (int)second);
                way = exit == null ? null : Destination(exit);
                shown = exit?.Visible == true;
                return way != null && way.StartingPointActorTag > 0;
            }, TimeSpan.FromSeconds(15));
            ok &= Scenarios.Expect(way != null, $"{first}: a portal or dungeon stone leads to the second floor ({second})");
            var exitActor = world.Actors.Values.FirstOrDefault(a => Destination(a)?.WorldSNO == (int)second);
            if (exitActor != null)
            {
                var bot = s.Bots[0];
                var near = world.NearestWalkable(exitActor.Position.X, exitActor.Position.Y, 4f, 20f) ?? exitActor.Position;
                lock (UpdateLock.GetValue(s.Game)!)
                    bot.Player.ChangeWorld(world, near);
                s.WaitUntil(() => bot.Player.World == world && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
                Thread.Sleep(1500);
                shown = exitActor.Visible;
                ok &= FloorTold(s, bot, mark, WorldSno.x1_lr_level_01, $"{first}: floor 1");
                ok &= PortalTold(s, bot, mark, exitActor, WorldSno.x1_lr_level_02, $"{first}: the way to the second floor");
                var floor2 = s.Game.GetWorld(second);
                lock (UpdateLock.GetValue(s.Game)!)
                    bot.Player.ChangeWorld(floor2, floor2.GetStartingPointById(Player.RiftEntryPoint(floor2)));
                s.WaitUntil(() => bot.Player.World == floor2 && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
                ok &= FloorTold(s, bot, mark, WorldSno.x1_lr_level_02, $"{first}: floor 2");
            }
            ok &= Scenarios.Expect(shown, $"{first}: the way to the second floor is shown (not hidden behind a door)");
            var campaign = world.Actors.Values.Count(a => a.SNO == ActorSno._x1_pand_hexmaze_en_eirenavo);
            ok &= Scenarios.Expect(campaign == 0, $"{first}: no campaign voice-over monsters ({campaign})");
            if (way != null)
                ok &= Scenarios.Expect(s.Game.GetWorld(second).GetStartingPointById(way.StartingPointActorTag) != null,
                    $"{first}: it arrives at a starting point of {second} (tag {way.StartingPointActorTag})");
            var newErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
            ok &= Scenarios.Expect(newErrors.Length == 0, $"{first}: no server errors ({string.Join(" | ", newErrors)})");
        }
        ok &= SecondFloorOnly(o, toons);
        ok &= SpawnTablesExist();
        ok &= WarpPortals(o, toons);
        return ok;
    }

    static bool WarpPortals(Options o, List<DiIiS_NA.LoginServer.Toons.Toon> toons)
    {
        for (var attempt = 1; attempt <= 8; attempt++)
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bots[0];
            var w = s.Game.GetWorld(WorldSno.x1_lr_tileset_westmarch);
            var warps = w.Actors.Values.OfType<WarpToPortal>().ToArray();
            if (warps.Length == 0) continue;
            Log.Info($"   westmarch floor {attempt} has {warps.Length} gateway portals");
            lock (UpdateLock.GetValue(s.Game)!)
                bot.Player.ChangeWorld(w, w.GetStartingPointById(Player.RiftEntryPoint(w)));
            s.WaitUntil(() => bot.Player.World == w && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
            Thread.Sleep(1500);
            var ok = true;
            foreach (var warp in warps)
            {
                var near = w.NearestWalkable(warp.Position.X, warp.Position.Y, 6f, 14f);
                if (near == null) continue;
                var exit = warp.FarSide(near);
                lock (UpdateLock.GetValue(s.Game)!) bot.Player.Teleport(near);
                s.WaitUntil(() => !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(5));
                s.WaitUntil(() => warp.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5));
                bot.Use(-1, warp);
                var moved = s.WaitUntil(() => DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement.MovementHelpers.GetDistance(bot.Player.Position, near) > 8f,
                    TimeSpan.FromSeconds(5));
                ok &= Scenarios.Expect(exit != null && moved,
                    $"gateway portal at {warp.Position}: used from {near}, came out at {bot.Player.Position} (expected {exit})");
            }
            return ok;
        }
        Log.Info("   no westmarch floor with gateway portals in 8 tries: skipped");
        return true;
    }

    static bool SpawnTablesExist()
    {
        var actors = DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[DiIiS_NA.GameServer.Core.Types.SNO.SNOGroup.Actor];
        var missing = DiIiS_NA.GameServer.GSSystem.GeneratorsSystem.SpawnGenerator.Spawns
            .SelectMany(kv => kv.Value.Melee.Concat(kv.Value.Range).Concat(kv.Value.Dangerous).Select(sno => (la: kv.Key, sno)))
            .Where(x => !actors.ContainsKey(x.sno)).ToArray();
        return Scenarios.Expect(missing.Length == 0,
            $"spawn tables: every monster exists ({string.Join(", ", missing.Select(x => $"{x.sno} in level area {x.la}"))})");
    }

    static readonly System.Reflection.FieldInfo UpdateLock = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game)
        .GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    static bool SecondFloorOnly(Options o, List<DiIiS_NA.LoginServer.Toons.Toon> toons)
    {
        using var s = new Session(o, toons, act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bots[0];
        var errors = BotLogTarget.ErrorCount;
        Player.NextRiftFirstFloor = WorldSno.x1_lr_tileset_crypt;
        bot.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
        if (!RiftPartyChecks.Enter(s, bot, ActorSno._x1_openworld_lootrunportal, "second floor only")) return false;
        var second = s.Game.GetWorld(s.Game.WorldOfPortalNephalemSec);
        lock (UpdateLock.GetValue(s.Game)!)
            bot.Player.ChangeWorld(second, second.GetStartingPointById(Player.RiftEntryPoint(second)));
        s.WaitUntil(() => bot.Player.World == second && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        Thread.Sleep(1500);
        var ok = true;
        for (var round = 0; round < 3000 && !s.Game.ActiveNephalemKilledMobs; round++)
        {
            lock (UpdateLock.GetValue(s.Game)!)
            {
                var left = second.Actors.Values.OfType<Monster>().Where(m => !m.Dead && m.Visible && !m.Hidden &&
                    !m.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.God] &&
                    !m.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Untargetable] &&
                    !m.SNO.ToString().Contains("_trap") && !m.SNO.ToString().Contains("trigger") &&
                    !m.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Is_Loot_Run_Boss]).Take(2).ToArray();
                if (left.Length == 0) break;
                s.Game.ActiveNephalemProgress = 100;
                if (left.Length == 1)
                    ok &= Scenarios.Expect(!s.Game.ActiveNephalemKilledMobs, "second floor only: not complete before the last monster");
                var death = new DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads.DeathPayload(null,
                    DiIiS_NA.GameServer.GSSystem.PowerSystem.DamageType.Physical, left[0], false);
                if (death.Successful) left[0].Dead = true;
                death.Apply();
            }
            Thread.Sleep(10);
        }
        ok &= Scenarios.Expect(s.Game.ActiveNephalemKilledMobs,
            $"second floor only: killing the last monster of the last floor completed the rift (progress {s.Game.ActiveNephalemProgress})");
        var newErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
        ok &= Scenarios.Expect(newErrors.Length == 0, $"second floor only: no server errors ({string.Join(" | ", newErrors)})");
        return ok;
    }
}
