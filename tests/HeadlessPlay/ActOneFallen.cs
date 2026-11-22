using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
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

    internal static string Travel(Session s, WorldSno destination)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (player.World.SNO == destination) continue;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)destination && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return $"No visible portal from {player.World.SNO} leads to {destination}";
            if (!CampaignNavigation.Approach(s, bot, portal.Position, 5f) || !portal.TryGetDynamicID(player, out _))
                return $"{bot.Name} could not walk to {portal.SNO}";
            var before = bot.Client.Inbox.Count;
            bot.Use(-1, portal);
            if (!s.WaitUntil(() => bot.InWorld && player.World.SNO == destination &&
                    bot.Client.Inbox.Skip(before).OfType<EnterWorldMessage>().Any(m => m.WorldSNO == (int)destination),
                    TimeSpan.FromSeconds(10)))
                return $"{bot.Name} used {portal.SNO} but did not enter {destination}";
            if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        }
        return null;
    }

    internal static string Talk(Session s, ActorSno actorSno, int conversation, int nextStep)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var npc = player.World.GetActorBySNO(actorSno);
        if (npc == null) return $"{actorSno} is missing from {player.World.SNO}";
        if (!CampaignNavigation.Approach(s, bot, npc.Position, 5f) ||
            !s.WaitUntil(() => npc.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return $"{actorSno} is not reachable in {player.World.SNO}";
        if (!npc.TryGetDynamicID(player, out var actorId)) return $"{actorSno} lost its reveal";

        var seen = bot.Client.Inbox.Count;
        var offered = false;
        var answered = false;
        bot.Use(-1, npc);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(25) && bot.Client.Connected)
        {
            foreach (var message in bot.Client.Inbox.ToArray().Skip(seen))
            {
                seen++;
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
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != conversation) continue;
                answered = true;
                bot.Client.Send(new AdvanceConvMessage
                {
                    Id = (int)Opcodes.AdvanceConvMessage,
                    SNOConversation = conversation,
                    PlayLineParamsId = line.PlayLineParams.LineID,
                });
            }
            if (answered && s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == nextStep) return null;
            Thread.Sleep(50);
        }
        return answered ? $"{actorSno} replied, but the quest did not advance" : $"{actorSno} did not offer or start conversation {conversation}";
    }
}
