using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.NPC;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace HeadlessPlay;

internal static class ActOneInn
{
    const int LeahIntro = 151123;

    public static string ReachLeah(Session s)
    {
        if (s.Game.CurrentQuest != 87700 || s.Game.CurrentStep != 42)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var travelFailure = VisitInn(s);
        if (travelFailure != null) return travelFailure;

        var leader = s.Bot0;
        var leah = leader.Player.World.GetActorBySNO(ActorSno._leah);
        if (leah == null) return "Leah is missing from the inn";
        if (!CampaignNavigation.Approach(s, leader, leah.Position, 5f) || !leah.TryGetDynamicID(leader.Player, out var actorId))
            return "Leah is not reachable in the inn";

        var seen = leader.Client.MarkInbox();
        leader.Use(-1, leah);
        var offered = false;
        var answered = false;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(25) && leader.Client.Connected)
        {
            foreach (var message in leader.Client.MessagesAfter(seen))
            {
                seen = message;
                if (!offered && message is NPCInteractOptionsMessage menu && menu.ActorID == actorId &&
                    menu.tNPCInteraction.Any(i => i.ConversationSNO == LeahIntro))
                {
                    leader.Client.Send(new NPCSelectConversationMessage { Id = (int)Opcodes.NPCSelectConversationMessage, ConversationSNO = LeahIntro });
                    offered = true;
                }
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != LeahIntro) continue;
                answered = true;
                Advance(leader, line);
            }
            if (answered && s.Game.CurrentQuest == 87700 && s.Game.CurrentStep == 75) return null;
            Thread.Sleep(50);
        }
        return answered ? "Leah replied, but the inn conversation did not advance the quest" : "Leah did not start the inn conversation";
    }

    public static string ClearZombies(Session s)
    {
        if (s.Game.CurrentQuest != 87700 || s.Game.CurrentStep != 75)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var leader = s.Bot0;
        var seen = leader.Client.MarkInbox();
        var travelFailure = VisitInn(s);
        if (travelFailure != null) return travelFailure;
        var answered = false;
        if (s.Options.ActOneStep == 75)
        {
            var leah = leader.Player.World.GetActorBySNO(ActorSno._leah);
            if (leah == null || !CampaignNavigation.Approach(s, leader, leah.Position, 5f))
                return "Could not walk to Leah from the inn checkpoint";
        }
        var failure = ActOne.Fight(s, 46, () =>
        {
            foreach (var message in leader.Client.MessagesAfter(seen))
            {
                seen = message;
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != 151156) continue;
                answered = true;
                Advance(leader, line);
            }
        }, ActorSno._zombieskinny_a_leahinn);
        return failure ?? (answered ? null : "The quest advanced without the barkeep's conversation packet");
    }

    static string VisitInn(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (player.World.SNO == WorldSno.trout_tristram_inn) continue;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)WorldSno.trout_tristram_inn && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return "No visible portal leads to the Tristram Inn";
            if (!CampaignNavigation.Approach(s, bot, portal.Position, 5f) || !portal.TryGetDynamicID(player, out _))
                return $"{bot.Name} could not walk to the inn door";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, portal);
            if (!s.WaitUntil(() => bot.InWorld && player.World.SNO == WorldSno.trout_tristram_inn &&
                    bot.Client.MessagesAfter(before).OfType<EnterWorldMessage>().Any(m => m.WorldSNO == (int)WorldSno.trout_tristram_inn),
                    TimeSpan.FromSeconds(10)))
                return $"{bot.Name} used {portal.SNO} but did not enter the inn";
            if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        }
        return null;
    }

    static void Advance(Bot bot, PlayConvLineMessage line) => bot.Client.Send(new AdvanceConvMessage
    {
        Id = (int)Opcodes.AdvanceConvMessage,
        SNOConversation = line.PlayLineParams.SNOConversation,
        PlayLineParamsId = line.PlayLineParams.LineID,
    });
}
