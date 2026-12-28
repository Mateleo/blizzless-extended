using System.Reflection;
using System.Runtime.CompilerServices;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

static class RiftAndGoblinChecks
{
    static T Empty<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    static void Set(object target, string field, object value)
    {
        for (var type = target.GetType(); type != null; type = type.BaseType)
        {
            var f = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f != null) { f.SetValue(target, value); return; }
        }
        throw new MissingFieldException(target.GetType().FullName, field);
    }

    static World MakeWorld(Game game, WorldSno sno)
    {
        var world = Empty<World>();
        Set(world, "<Game>k__BackingField", game);
        Set(world, "<WorldSNO>k__BackingField", new SNOHandle(SNOGroup.Worlds, (int)sno));
        return world;
    }

    public static void Run(Action<string, Action> check)
    {
        check("Treasure Goblin uses Normal UI quality while keeping Unique loot quality", () =>
        {
            var goblin = Empty<Goblin>();
            if (goblin.Quality != (int)SpawnType.Normal)
                throw new Exception($"Expected Goblin.Quality == Normal ({(int)SpawnType.Normal}), got {goblin.Quality}");
            if (DeathPayload.LootQualityFor(goblin) != (int)SpawnType.Unique)
                throw new Exception($"Expected DeathPayload.LootQualityFor(goblin) == Unique ({(int)SpawnType.Unique})");
        });

        check("DeathPayload.ScaleExperience avoids int overflow on high XP multipliers", () =>
        {
            if (DeathPayload.ScaleExperience(10_000, 1_000_000d) != 10_000_000_000L)
                throw new Exception("Expected exact long XP scaling for 10,000 * 1,000,000");
            if (DeathPayload.ScaleExperience(1_000_000_000, 10_000d) != 1_000_000_000_000L)
                throw new Exception("Expected XP scaling to clamp at 1e12");
            if (DeathPayload.ScaleExperience(0, 10d) != 10L)
                throw new Exception("Expected minimum base XP of 1");
        });

        check("Rift NPC filter hides stray town NPCs while keeping Urshi", () =>
        {
            var game = Empty<Game>();
            game.WorldOfPortalNephalem = WorldSno.x1_lr_level_01;
            game.WorldOfPortalNephalemSec = WorldSno.x1_lr_level_02;
            var riftWorld = MakeWorld(game, WorldSno.x1_lr_level_01);
            var townWorld = MakeWorld(game, WorldSno.trout_town);

            var vendor = Empty<Vendor>();
            Set(vendor, "<ActorSNO>k__BackingField", new SNOHandle(SNOGroup.Actor, (int)ActorSno._pt_blacksmith));
            var mystic = Empty<Monster>();
            Set(mystic, "<ActorSNO>k__BackingField", new SNOHandle(SNOGroup.Actor, (int)ActorSno._pt_mystic_novendor));
            var urshi = Empty<InteractiveNPC>();
            Set(urshi, "<ActorSNO>k__BackingField", new SNOHandle(SNOGroup.Actor, (int)ActorSno._p1_lr_tieredrift_nephalem));

            if (!Actor.IsHiddenRiftNpc(riftWorld, vendor))
                throw new Exception("Vendor should be hidden inside a Rift");
            if (!Actor.IsHiddenRiftNpc(riftWorld, mystic))
                throw new Exception("Mystic should be hidden inside a Rift");
            if (Actor.IsHiddenRiftNpc(riftWorld, urshi))
                throw new Exception("Urshi must remain visible inside a Rift");
            var follower = Empty<Templar>();
            Set(follower, "<ActorSNO>k__BackingField", new SNOHandle(SNOGroup.Actor, (int)ActorSno._templar));
            if (Actor.IsHiddenRiftNpc(riftWorld, follower))
                throw new Exception("Followers must remain visible inside a Rift");
            if (Actor.IsHiddenRiftNpc(townWorld, vendor))
                throw new Exception("Vendor must remain visible in town");
        });

        check("MonsterBrain rejects dead, cross-world, loading, and out-of-range priority targets", () =>
        {
            var game = Empty<Game>();
            var worldA = MakeWorld(game, WorldSno.trout_town);
            var worldB = MakeWorld(game, WorldSno.x1_lr_level_01);

            var body = Empty<Monster>();
            body.World = worldA;
            body.Position = new Vector3D(0, 0, 0);
            var brain = Empty<MonsterBrain>();
            Set(brain, "<Body>k__BackingField", body);

            var player = Empty<Player>();
            player.World = worldA;
            player.Position = new Vector3D(10, 0, 0);
            Set(player, "<Attributes>k__BackingField", new GameAttributeMap(player));

            if (brain.IsInvalidPriorityTarget(player, 50f))
                throw new Exception("Live, nearby, same-world player was rejected");

            player.Position = new Vector3D(60, 0, 0);
            if (!brain.IsInvalidPriorityTarget(player, 50f))
                throw new Exception("Out-of-range player was accepted");

            player.Position = new Vector3D(10, 0, 0);
            player.Attributes[GameAttributes.Loading] = true;
            if (!brain.IsInvalidPriorityTarget(player, 50f))
                throw new Exception("Loading player was accepted");

            player.Attributes[GameAttributes.Loading] = false;
            player.World = worldB;
            if (!brain.IsInvalidPriorityTarget(player, 50f))
                throw new Exception("Cross-world player was accepted");

            player.World = worldA;
            player.Dead = true;
            if (!brain.IsInvalidPriorityTarget(player, 50f))
                throw new Exception("Dead player was accepted");

            Set(brain, "<Target>k__BackingField", player);
            brain.PriorityTarget = player;
            brain.AttackedBy = player;
            brain.RefreshPriorityTarget();
            var targetField = typeof(MonsterBrain).GetField("<Target>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            if (targetField?.GetValue(brain) != null || brain.PriorityTarget != null || brain.AttackedBy != null)
                throw new Exception("RefreshPriorityTarget left a stale Target, PriorityTarget, or AttackedBy");
        });
    }
}
