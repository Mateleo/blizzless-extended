using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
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

        // Every tileset a rift can pick, generated in several new games (DRLG tilesets lay out differently each
        // time): monsters, and the start point the rift portal enters at (Player.RiftEntryPoint, 172 when present).
        var generations = int.TryParse(System.Environment.GetEnvironmentVariable("HEADLESS_RIFT_GENERATIONS"), out var n) ? n : 8;
        foreach (var tileset in Tilesets)
        {
            int empty = 0, without172 = 0, noEntry = 0;
            for (var g = 0; g < generations; g++)
            {
                using var fresh = new Session(o, HostSetup.EnsureToons(o, 1, $"rift{Guid.NewGuid():N}"), act: 3000);
                var world = fresh.Game.GetWorld(tileset);
                if (world == null || Monsters(world) == 0) empty++;
                if (world?.GetStartingPointById(172) == null) without172++;
                if (world == null || world.GetStartingPointById(Player.RiftEntryPoint(world)) == null) noEntry++;
            }
            ok &= Scenarios.Expect(empty == 0 && noEntry == 0,
                $"rift tileset {tileset}: {generations} generations, {empty} without monsters, {noEntry} without an entry start point " +
                $"({without172} without start point 172)");
        }

        // A crypt layout without start point 172: the rift portal still takes the hero in.
        for (var attempt = 0; attempt < 16; attempt++)
        {
            using var fresh = new Session(o, HostSetup.EnsureToons(o, 1, $"rift{Guid.NewGuid():N}"), act: 3000);
            var world = fresh.Game.GetWorld(WorldSno.x1_lr_tileset_crypt);
            if (world.GetStartingPointById(172) != null) continue;
            fresh.JoinAll(TimeSpan.FromSeconds(90));
            var hero = fresh.Bot0.Player;
            var tags = new TagMap();
            tags.Add(new TagKeySNO(526850), new TagMapEntry(526850, (int)WorldSno.x1_lr_tileset_crypt, 0));
            tags.Add(new TagKeySNO(526853), new TagMapEntry(526853, 288482, 0));
            tags.Add(new TagKeySNO(526851), new TagMapEntry(526851, Player.RiftEntryPoint(world), 0));
            var riftPortal = new Portal(hero.World, ActorSno._x1_openworld_lootrunportal, tags);
            riftPortal.EnterWorld(new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(hero.Position.X + 3f, hero.Position.Y, hero.Position.Z));
            fresh.WaitUntil(() => riftPortal.TryGetDynamicID(hero, out _), TimeSpan.FromSeconds(5));
            fresh.Bot0.Use(-1, riftPortal);
            return ok & Scenarios.Expect(fresh.WaitUntil(() => hero.World?.SNO == WorldSno.x1_lr_tileset_crypt && !hero.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"a rift portal into a crypt layout without start point 172 (entry {Player.RiftEntryPoint(world)}, attempt {attempt + 1}) " +
                $"takes the hero in (hero in {hero.World?.SNO} at {hero.Position})");
        }
        Log.Info("   no crypt layout without start point 172 came up in 16 generations");
        return ok;
    }
}
