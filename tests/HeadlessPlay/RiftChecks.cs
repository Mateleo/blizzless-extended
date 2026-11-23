using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

/// <summary>
/// Nephalem rifts (#19, #20): every rift tileset is populated, and opening a rift from the obelisk gives a
/// portal that leads into a rift world with monsters and the rift's quest progress.
/// </summary>
internal static class RiftChecks
{
    static readonly WorldSno[] Tilesets =
    {
        WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_fortress_large, WorldSno.x1_lr_tileset_zoltruins,
        WorldSno.x1_lr_tileset_hexmaze, WorldSno.x1_lr_tileset_icecave, WorldSno.x1_lr_tileset_crypt,
        WorldSno.x1_lr_tileset_corruptspire,
    };

    static int Monsters(DiIiS_NA.GameServer.GSSystem.MapSystem.World world) =>
        world.Actors.Values.OfType<Monster>().Count(m => !m.Dead);

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"rift{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var hub = player.World;
        var ok = true;

        var mark = bot.Client.MarkInbox();
        bot.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
        Portal portal = null;
        ok &= Scenarios.Expect(s.WaitUntil(() => (portal = hub.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).OfType<Portal>()
                .FirstOrDefault(p => p.Visible)) != null, TimeSpan.FromSeconds(10)),
            $"accepting a Nephalem rift opens a portal in {hub.SNO}");
        if (portal == null) return false;
        var riftWorld = s.Game.WorldOfPortalNephalem;
        ok &= Scenarios.Expect(bot.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>().Any(m => m.snoQuest == 0x00052654),
            "the client is told the rift quest has started");

        if (!Scenarios.Expect(CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 6f, out var walk),
                $"the hero walked to the rift portal ({walk ?? "ok"})")) return false;
        if (!Scenarios.Expect(s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)), "the rift portal is revealed")) return false;
        bot.Use(-1, portal);
        ok &= Scenarios.Expect(s.WaitUntil(() => player.World?.SNO == riftWorld && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
            $"the portal leads into the rift world {riftWorld} (hero in {player.World?.SNO})");
        if (player.World?.SNO == riftWorld)
        {
            Thread.Sleep(2000);
            var count = Monsters(player.World);
            ok &= Scenarios.Expect(count > 0, $"the rift the hero entered ({riftWorld}) has {count} monsters");
        }

        // Every tileset a rift can pick: generate it and count its monsters.
        foreach (var tileset in Tilesets)
        {
            var world = s.Game.GetWorld(tileset);
            var count = world == null ? 0 : Monsters(world);
            ok &= Scenarios.Expect(count > 0, $"rift tileset {tileset} generates with {count} monsters");
        }
        return ok;
    }
}
