using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace HeadlessPlay;

internal static class ActOneFallen
{
    public static string ReassureLeah(Session s)
    {
        var travelFailure = Travel(s, WorldSno.trout_tristram_inn);
        return travelFailure ?? Talk(s, ActorSno._leah, 151167, 50);
    }

    public static string ReportToRumford(Session s)
    {
        var travelFailure = Travel(s, WorldSno.trout_town);
        return travelFailure ?? Talk(s, ActorSno._captainrumfoord, 198503, 60);
    }

    public static string KillWretchedMother(Session s) =>
        ActOne.Fight(s, 27, null, ActorSno._zombiefemale_a_tristramquest_unique);

    public static string KillWretchedQueen(Session s) =>
        ActOne.Fight(s, 55, null, false, TimeSpan.FromSeconds(100), true, ActorSno._zombiefemale_unique_wretchedqueen);

    public static string Finish(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var waypoint = player.World.GetActorBySNO(ActorSno._waypoint_oldtristram);
            if (waypoint == null) return $"The Old Tristram waypoint is missing from {player.World.SNO}";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, waypoint.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to the Old Tristram waypoint: {pathFailure}";
            if (!s.WaitUntil(() => waypoint.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
                return $"The Old Tristram waypoint was not revealed to {bot.Name}";
            if (!waypoint.TryGetDynamicID(player, out var waypointId)) return "The Old Tristram waypoint lost its reveal";
            var before = bot.Client.MarkInbox();
            var dropped = Volatile.Read(ref bot.Client.DroppedMessages);
            if (dropped > 0) Log.Info($"{bot.Name} has evicted {dropped} old messages before the Old Tristram waypoint");
            bot.Use(-1, waypoint);
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<ANNDataMessage>()
                    .Any(m => m.Id == (int)Opcodes.OpenWaypointSelectionWindowMessage && m.ActorID == waypointId),
                    TimeSpan.FromSeconds(5))) return $"The Old Tristram waypoint did not open for {bot.Name}";
            if (bot == s.Bot0 && !s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<QuestCounterMessage>()
                    .Any(m => m.snoQuest == 87700 && m.StepID == 55 && m.TaskIndex == 0 && m.Checked == 1) &&
                    s.Game.QuestManager.Quests[87700].Steps[55].Objectives[0].Counter == 1,
                    TimeSpan.FromSeconds(5))) return "Activating the Old Tristram waypoint did not complete the quest objective";
            bot.Client.Send(new TryWaypointMessage { ActorDyID = unchecked((int)waypointId), nWaypoint = 0 });
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>().Any(m => m.LevelAreaSNO == 19947) &&
                    Session.LevelAreasAt(player.World, player.Position).Contains(19947), TimeSpan.FromSeconds(10)))
                return $"{bot.Name} did not arrive at the New Tristram waypoint";
        }
        if (!s.Bots.Any(bot => bot.Client.Inbox.OfType<WaypointActivatedMessage>().Any(m => m.SNOLevelArea == 91133)))
            return "No bot decoded the Old Tristram waypoint activation";
        return TurnIn(s, ActorSno._captainrumfoord, 198521, ActorSno._leah, 198541, 7, 72095);
    }

    internal static string WaypointToTown(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var waypoint = player.World.GetAllWaypoints().Where(w => w.Visible)
                .OrderBy(w => MovementHelpers.GetDistance(player.Position, w.Position)).FirstOrDefault();
            if (waypoint == null) return $"No waypoint in {player.World.SNO}";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, waypoint.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to the waypoint: {pathFailure}";
            if (!s.WaitUntil(() => waypoint.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)) ||
                !waypoint.TryGetDynamicID(player, out var waypointId)) return $"The waypoint was not revealed to {bot.Name}";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, waypoint);
            bot.Client.Send(new TryWaypointMessage { ActorDyID = unchecked((int)waypointId), nWaypoint = 0 });
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<PortedToWaypointMessage>().Any(m => m.LevelAreaSNO == 19947) &&
                    Session.LevelAreasAt(player.World, player.Position).Contains(19947), TimeSpan.FromSeconds(10)))
                return $"{bot.Name} did not arrive at the New Tristram waypoint";
        }
        return null;
    }

    internal static string Travel(Session s, WorldSno destination, float approachRadius = 5f, bool recover = false)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (player.World.SNO == destination) continue;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)destination && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return $"No visible portal from {player.World.SNO} leads to {destination}";
            var reachedPortal = recover
                ? CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, approachRadius, out var pathFailure)
                : CampaignNavigation.Approach(s, bot, portal.Position, approachRadius, out pathFailure);
            if (!reachedPortal)
                return $"{bot.Name} could not walk from {player.Position} to {portal.SNO} at {portal.Position}: {pathFailure}";
            var failure = UsePortal(s, bot, portal, destination);
            if (failure != null) return failure;
        }
        return null;
    }

    internal static string UsePortal(Session s, Bot bot, Portal portal, WorldSno destination)
    {
        var player = bot.Player;
        if (!s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return $"{portal.SNO} (global ID {portal.GlobalID}) was not revealed to {bot.Name} at {player.Position}; " +
                $"visible={portal.Visible}, hidden={portal.Hidden}, scene {portal.CurrentScene?.SceneSNO.Id} " +
                $"revealed={portal.CurrentScene?.IsRevealedToPlayer(player)}; " +
                $"portal world {portal.World?.SNO} (id {portal.World?.GlobalID}), player world {player.World?.SNO} " +
                $"(id {player.World?.GlobalID}), sameInstance={ReferenceEquals(portal.World, player.World)}, " +
                $"actorsAround={player.GetActorsInRange(200f).Count(actor => actor.GlobalID == portal.GlobalID)}";
        var before = bot.Client.MarkInbox();
        bot.Use(-1, portal);
        if (!s.WaitUntil(() => bot.InWorld && player.World.SNO == destination &&
                bot.Client.MessagesAfter(before).OfType<EnterWorldMessage>().Any(m => m.WorldSNO == (int)destination),
                TimeSpan.FromSeconds(10)))
            return $"{bot.Name} used {portal.SNO} but did not enter {destination}";
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        return null;
    }

    /// <summary>
    /// Hands a quest in and takes the next one. The finished quest's reward window must stay up: the client closes it when
    /// a conversation starts, so the next quest waits on its unassigned step until its giver is talked to (#251).
    /// </summary>
    internal static string TurnIn(Session s, ActorSno receiver, int conversation, ActorSno giver, int assigning, int firstStep,
        int nextQuest, float approachRadius = 5f)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var failure = Talk(s, receiver, conversation, -1, nextQuest, approachRadius);
        if (failure != null) return failure;
        if (s.WaitUntil(() => s.Game.CurrentStep != -1 || s.Bots.Any(bot => bot.Client.MessagesAfter(marks[bot])
                .OfType<PlayConvLineMessage>().Any(line => line.PlayLineParams.SNOConversation == assigning)), TimeSpan.FromSeconds(3)))
            return $"Quest {nextQuest} started conversation {assigning} by itself, which closes the reward window";
        foreach (var bot in s.Bots)
            if (bot.Client.MessagesAfter(marks[bot]).OfType<QuestStepCompleteMessage>().Count(m => m.QuestStepComplete.IsQuestComplete) != 1)
                return $"{bot.Name} did not get exactly one quest reward window";
        return Talk(s, giver, assigning, firstStep, nextQuest);
    }

    internal static string Talk(Session s, ActorSno actorSno, int conversation, int nextStep, int nextQuest = 87700,
        float approachRadius = 5f)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var candidates = player.World.GetActorsBySNO(actorSno).ToArray();
        var npc = candidates.Where(a => a.Visible && !a.Hidden && !a.Dead)
            .OrderBy(a => MovementHelpers.GetDistance(player.Position, a.Position)).FirstOrDefault();
        if (npc == null) return $"No visible {actorSno} in {player.World.SNO} ({candidates.Length} matching actors)";
        if (!CampaignNavigation.Approach(s, bot, npc.Position, approachRadius, out var pathFailure))
            return $"{bot.Name} could not walk from {player.Position} to {actorSno} at {npc.Position}: {pathFailure}";
        if (!s.WaitUntil(() => npc.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return $"{actorSno} was not revealed to {bot.Name} (visible={npc.Visible}, hidden={npc.Hidden}, " +
                $"botDead={player.Dead}, connected={bot.Client.Connected}, sameWorld={player.World == npc.World}, " +
                $"botAt={player.Position}, npcAt={npc.Position}, inRange={player.GetActorsInRange<Actor>(200f).Contains(npc)}, " +
                $"sceneRevealed={npc.CurrentScene?.IsRevealedToPlayer(player)})";
        if (!npc.TryGetDynamicID(player, out var actorId)) return $"{actorSno} lost its reveal";

        var seen = bot.Client.MarkInbox();
        var offered = false;
        var answered = false;
        bot.Use(-1, npc);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(25) && bot.Client.Connected)
        {
            foreach (var message in bot.Client.MessagesAfter(seen))
            {
                seen = message;
                if (!offered && message is NPCInteractOptionsMessage menu && menu.ActorID == actorId &&
                    menu.tNPCInteraction.Any(i => i.ConversationSNO == conversation))
                {
                    bot.Client.Send(new NPCSelectConversationMessage
                    {
                        Id = (int)Opcodes.NPCSelectConversationMessage,
                        ConversationSNO = conversation,
                    });
                    offered = true;
                }
                if (message is not PlayConvLineMessage line || (line.PlayLineParams.SNOConversation != conversation &&
                    !(conversation == 196041 && line.PlayLineParams.SNOConversation is 195714 or 195804 or 196043))) continue;
                answered = true;
                bot.Client.Send(new AdvanceConvMessage
                {
                    Id = (int)Opcodes.AdvanceConvMessage,
                    SNOConversation = line.PlayLineParams.SNOConversation,
                    PlayLineParamsId = line.PlayLineParams.LineID,
                });
            }
            if (answered && s.Game.CurrentQuest == nextQuest && s.Game.CurrentStep == nextStep) return null;
            Thread.Sleep(50);
        }
        return answered ? $"{actorSno} replied, but the quest did not advance" : $"{actorSno} did not offer or start conversation {conversation}";
    }
}
