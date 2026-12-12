using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;

namespace HeadlessPlay;

/// <summary>
/// Every rift tileset, as a normal rift's first floor, leads to the second floor: tilesets that end in a dungeon
/// stone instead of a portal (ice caves, crypt, corrupted spire) used to send the party back to town, leaving a
/// rift that could not be finished once the floor ran out of monsters.
/// </summary>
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

    public static bool Run(Options o)
    {
        var ok = true;
        var toons = HostSetup.EnsureToons(o, 1, $"rf{Guid.NewGuid():N}");
        foreach (var first in Maps)
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var errors = BotLogTarget.ErrorCount;
            Player.NextRiftFirstFloor = first;
            s.Bots[0].Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
            if (!Scenarios.Expect(s.WaitUntil(() => s.Game.WorldOfPortalNephalem == first, TimeSpan.FromSeconds(20)),
                    $"{first}: the rift opened on it (on {s.Game.WorldOfPortalNephalem})"))
            {
                ok = false;
                continue;
            }
            var world = s.Game.GetWorld(first);
            var second = WorldSno.__NONE;
            ResolvedPortalDestination way = null;
            // The rift is set up on the game loop: wait for its portals to be pointed
            s.WaitUntil(() =>
            {
                second = s.Game.WorldOfPortalNephalemSec;
                way = world.Actors.Values.Select(Destination).FirstOrDefault(d => d?.WorldSNO == (int)second);
                return way != null && way.StartingPointActorTag > 0;
            }, TimeSpan.FromSeconds(15));
            ok &= Scenarios.Expect(way != null, $"{first}: a portal or dungeon stone leads to the second floor ({second})");
            if (way != null)
                ok &= Scenarios.Expect(s.Game.GetWorld(second).GetStartingPointById(way.StartingPointActorTag) != null,
                    $"{first}: it arrives at a starting point of {second} (tag {way.StartingPointActorTag})");
            var newErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray();
            ok &= Scenarios.Expect(newErrors.Length == 0, $"{first}: no server errors ({string.Join(" | ", newErrors)})");
        }
        return ok;
    }
}
