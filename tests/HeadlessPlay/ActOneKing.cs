using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;

namespace HeadlessPlay;

internal static class ActOneKing
{
    internal const int Quest = 72061;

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
            var waypoint = world.GetWayPointById(townWaypoint);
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
        return s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 28 &&
            s.Bots.All(bot => bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 28 && !m.Failed)), TimeSpan.FromSeconds(5))
            ? null : $"Not every bot decoded Reign of the Black King step 28 (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})";
    }
}
