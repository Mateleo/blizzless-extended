using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

internal static class ActOneKing
{
    internal const int Quest = 72061;
    const int CathedralLevelOne = 19780;
    const int HallOfLeoric = 60714;

    public static string ReachGarden(Session s)
    {
        const int townWaypoint = 0;
        const int gardenWaypoint = 2;
        const int gardenArea = 19938;
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var world = player.World;
            if (world.SNO != WorldSno.trout_town) return $"{bot.Name} is not in New Tristram";
            var waypoint = world.GetAllWaypoints().FirstOrDefault(wp => wp.WaypointId == townWaypoint);
            if (waypoint == null) return "The New Tristram waypoint is missing";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, waypoint.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to the New Tristram waypoint: {pathFailure}";
            if (!s.WaitUntil(() => waypoint.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)) ||
                !waypoint.TryGetDynamicID(player, out var id))
                return $"The New Tristram waypoint was not revealed to {bot.Name}";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, waypoint);
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<ANNDataMessage>()
                    .Any(m => m.Id == (int)Opcodes.OpenWaypointSelectionWindowMessage && m.ActorID == id),
                    TimeSpan.FromSeconds(5))) return $"The New Tristram waypoint did not open for {bot.Name}";
            bot.Client.Send(new TryWaypointMessage { ActorDyID = unchecked((int)id), nWaypoint = gardenWaypoint });
            if (!s.WaitUntil(() => player.World == world && Session.LevelAreasAt(world, player.Position).Contains(gardenArea) &&
                    bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>().Any(m => m.LevelAreaSNO == gardenArea),
                    TimeSpan.FromSeconds(10))) return $"{bot.Name} did not arrive at the Cathedral Garden waypoint";
        }
        return ExpectStep(s, marks, 28);
    }

    public static string EnterHall(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        // The Cathedral Garden carries its own doorway into the Hall of Leoric, so the party
        // never needs Cathedral Level 1. Only fall back to that level if the door is absent.
        if (FindHallPortal(s.Bot0) == null && s.Bots.Any(bot => bot.Player.World.SNO != WorldSno.a1trdun_level01))
        {
            var leader = s.Bot0;
            var world = leader.Player.World;
            bool LevelOneVisible() => world.Actors.Values.OfType<Portal>().Any(p =>
                p.Destination?.WorldSNO == (int)WorldSno.a1trdun_level01 && p.Visible && !p.Hidden);
            var entrance = world.GetActorBySNO(ActorSno._trdun_cath_cathedraldoorexterior, true);
            if (entrance == null) return $"The Cathedral exterior door is missing from {world.SNO}";
            if (!LevelOneVisible())
            {
                if (!s.WaitUntil(() => entrance.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
                    return "The Cathedral exterior door was not revealed to the party leader";
                leader.Use(-1, entrance);
                if (!s.WaitUntil(LevelOneVisible, TimeSpan.FromSeconds(8)))
                    return $"The Cathedral exterior door ({entrance.GetType().Name}, opened={(entrance as Door)?.isOpened}) " +
                        $"did not expose the entrance from {world.SNO}; {Describe(world, entrance.Position)}";
            }
            var travel = ActOneFallen.Travel(s, WorldSno.a1trdun_level01, approachRadius: 6f, recover: true);
            if (travel != null) return $"{travel}; {Describe(world, entrance.Position)}";
        }

        var hall = s.Bot0.Player.World;
        var door = FindHallPortal(s.Bot0);
        if (door == null)
            return $"No visible portal in {hall.SNO} leads to the Hall of Leoric ({HallOfLeoric}); " +
                Describe(hall, s.Bot0.Player.Position);
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, door.Position, 4f, out var reason))
                return $"{bot.Name} could not reach {door.SNO}: {reason}";
            var failure = ActOneFallen.UsePortal(s, bot, door, WorldSno.trdun_cain_intro);
            if (failure != null) return failure;
            if (!Session.LevelAreasAt(bot.Player.World, bot.Player.Position).Contains(HallOfLeoric))
                return $"{bot.Name} entered {bot.Player.World.SNO} outside level area {HallOfLeoric}";
        }
        return ExpectStep(s, marks, 3);
    }

    public static string Descend(Session s, int area, int step)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var world = s.Bot0.Player.World;
        var portal = world.Actors.Values.OfType<Portal>()
            .Where(p => p.Destination?.DestLevelAreaSNO == area && !p.Hidden)
            .OrderBy(p => MovementHelpers.GetDistance(s.Bot0.Player.Position, p.Position)).FirstOrDefault();
        if (portal == null)
            return $"No visible portal in {world.SNO} leads to level area {area}; " +
                Describe(world, s.Bot0.Player.Position);
        // A closed door in front of a portal hides that portal on reveal, so the party has to
        // operate the door before the way down becomes usable.
        var door = world.Actors.Values.OfType<Door>()
            .Where(d => MovementHelpers.GetDistance(portal.Position, d.Position) <= 10f && !d.isOpened)
            .OrderBy(d => MovementHelpers.GetDistance(portal.Position, d.Position)).FirstOrDefault();
        if (door != null)
        {
            foreach (var bot in s.Bots)
            {
                if (!CampaignNavigation.ApproachWithRecovery(s, bot, door.Position, 4f, out var reason))
                    return $"{bot.Name} could not walk to {door.SNO}: {reason}; " + DescribeDoors(world, door.Position);
                if (!s.WaitUntil(() => door.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)))
                    return $"{door.SNO} was not revealed to {bot.Name} at {door.Position} " +
                        $"(operable={door.Attributes[GameAttributes.NPC_Is_Operatable]}, " +
                        $"disabled={door.Attributes[GameAttributes.Disabled]}); " + DescribeDoors(world, door.Position);
                bot.Use(-1, door);
                if (!s.WaitUntil(() => door.isOpened, TimeSpan.FromSeconds(8)))
                    return $"{bot.Name} operated {door.SNO} but it stayed closed " +
                        $"(disabled={door.Attributes[GameAttributes.Disabled]}, " +
                        $"operable={door.Attributes[GameAttributes.NPC_Is_Operatable]}); " + DescribeDoors(world, door.Position);
            }
            s.WaitUntil(() => portal.Visible, TimeSpan.FromSeconds(4));
        }
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 6f, out var reason))
                return $"{bot.Name} could not walk to {portal.SNO} for level area {area}: {reason}; " +
                    Describe(world, portal.Position) + "; " + DescribeDoors(world, portal.Position);
            if (!portal.Visible && !s.WaitUntil(() => portal.Visible && !portal.Hidden, TimeSpan.FromSeconds(6)))
                return $"{portal.SNO} to level area {area} stayed hidden after {bot.Name} walked to it " +
                    $"(scene {portal.CurrentScene?.SceneSNO.Id}, " +
                    $"revealed={portal.CurrentScene?.IsRevealedToPlayer(bot.Player)}); " +
                    Describe(world, portal.Position) + "; " + DescribeDoors(world, portal.Position);
        }
        foreach (var bot in s.Bots)
            if (UsePortalTo(s, bot, portal, area) is { } failure) return failure;
        return ExpectStep(s, marks, step);
    }

    public static string FreeTemplar(Session s) =>
        ActOne.Fight(s, 40, null, false, TimeSpan.FromSeconds(75), true, ActorSno._triunecultist_a_templar);

    public static string OpenStash(Session s) => Interact(s, ActorSno._templarintro_stash, 42);

    // Step 56 unlocks the templar and advances straight to 44 (enter the King's crypt).
    public static string KillJondar(Session s) =>
        ActOne.Fight(s, 44, null, false, TimeSpan.FromSeconds(90), true, ActorSno._adventurer_d_templarintrounique);

    static string Interact(Session s, ActorSno sno, int nextStep)
    {
        var leader = s.Bot0;
        var target = leader.Player.World.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible && !a.Hidden);
        if (target == null)
            return $"No visible {sno} in {leader.Player.World.SNO}";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, target.Position, 6f, out var pathFailure))
            return $"Could not approach {sno}: {pathFailure}";
        if (!s.WaitUntil(() => target.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return $"{sno} was not revealed to {leader.Name} at {target.Position}";
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        leader.Use(-1, target);
        return ExpectStep(s, marks, nextStep);
    }

    static Portal? FindHallPortal(Bot bot) =>
        bot.Player.World.Actors.Values.OfType<Portal>()
            .Where(p => p.Destination?.DestLevelAreaSNO == HallOfLeoric && p.Visible && !p.Hidden)
            .OrderBy(p => MovementHelpers.GetDistance(bot.Player.Position, p.Position)).FirstOrDefault();

    static string UsePortalTo(Session s, Bot bot, Portal portal, int levelArea)
    {
        var player = bot.Player;
        if (!s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return $"{portal.SNO} was not revealed to {bot.Name} at {player.Position}";
        var before = bot.Client.MarkInbox();
        bot.Use(-1, portal);
        if (!s.WaitUntil(() => bot.InWorld && Session.LevelAreasAt(player.World, player.Position).Contains(levelArea) &&
                bot.Client.MessagesAfter(before).OfType<EnterWorldMessage>().Any(),
                TimeSpan.FromSeconds(10)))
            return $"{bot.Name} used {portal.SNO} but did not arrive in level area {levelArea} " +
                $"(now {player.World.SNO} at {player.Position})";
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        return null;
    }

    static string Describe(World world, Vector3D origin) =>
        "visible portals: " + string.Join("; ", world.Actors.Values.OfType<Portal>()
            .Where(p => MovementHelpers.GetDistance(origin, p.Position) <= 200f)
            .OrderBy(p => MovementHelpers.GetDistance(origin, p.Position))
            .Select(p => $"{p.SNO}->{p.Destination?.WorldSNO}/{p.Destination?.DestLevelAreaSNO} at {p.Position} " +
                $"(visible={p.Visible}, hidden={p.Hidden})")
            .DefaultIfEmpty("none"));

    static string DescribeDoors(World world, Vector3D origin) =>
        "doors: " + string.Join("; ", world.Actors.Values.OfType<Door>()
            .Where(d => MovementHelpers.GetDistance(origin, d.Position) <= 200f)
            .OrderBy(d => MovementHelpers.GetDistance(origin, d.Position))
            .Select(d => $"{d.SNO} at {d.Position} (opened={d.isOpened}, visible={d.Visible}, hidden={d.Hidden})")
            .DefaultIfEmpty("none"));

    static string ExpectStep(Session s, Dictionary<Bot, GameMessage> marks, int step) =>
        s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == step &&
            s.Bots.All(bot => bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == step && !m.Failed)), TimeSpan.FromSeconds(5))
            ? null : $"Not every bot decoded Reign of the Black King step {step} (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})";
}
