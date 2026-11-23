using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneCrown
{
    internal const int Quest = 72221;

    public static string TalkToHaedrig(Session s) =>
        ActOneFallen.Talk(s, ActorSno._pt_blacksmith_nonvendor, 198292, 43, Quest);

    public static string ClearCellar(Session s)
    {
        var leader = s.Bot0;
        // The cellar is entered through the door next to Haedrig, not through a portal: the
        // quest's own trigger is the breakable door inside, so the way in has to be a door use.
        var entrances = new[] { ActorSno._trout_oldtristram_cellardoor_open, ActorSno._trout_oldtristram_cellardoor_boarded };
        var entrance = leader.Player.World.Actors.Values
            .FirstOrDefault(actor => entrances.Contains(actor.SNO) && actor.Visible && !actor.Hidden);
        if (entrance == null)
        {
            var travelFailure = ActOneFallen.Travel(s, WorldSno.trout_oldtristram_cellar_f, recover: true);
            if (travelFailure != null) return "The cellar entrance in town is missing; " + travelFailure;
        }
        else
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, leader, entrance.Position, 9f, out var pathFailure))
                return $"Could not approach the cellar entrance: {pathFailure}";
            if (!s.WaitUntil(() => entrance.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
                return $"The cellar entrance {entrance.SNO} was not revealed";
            leader.Use(-1, entrance);
            if (!s.WaitUntil(() => leader.InWorld && leader.Player.World.SNO == WorldSno.trout_oldtristram_cellar_f,
                    TimeSpan.FromSeconds(10)))
                return $"{entrance.SNO} (global ID {entrance.GlobalID}) was used but the cellar never loaded; " +
                    $"still in {leader.Player.World?.SNO}";
        }

        var door = leader.Player.World.GetActorBySNO(ActorSno._trdun_blacksmith_cellardoor_breakable);
        if (door == null) return "The blacksmith's cellar door is missing";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, door.Position, 9f, out var doorFailure))
            return $"Could not approach the blacksmith's cellar door: {doorFailure}";
        if (!s.WaitUntil(() => door.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return "The blacksmith's cellar door was not revealed";
        var seen = leader.Client.MarkInbox();
        leader.Use(-1, door);
        return ActOne.Fight(s, 51, () => AdvanceLines(leader, ref seen, 131339, 131774),
            true, TimeSpan.FromSeconds(100), true, ActorSno._zombieskinny_a_leahinn);
    }

    public static string DefeatMira(Session s)
    {
        var leader = s.Bot0;
        var seen = leader.Client.MarkInbox();
        var wife = leader.Player.World.GetActorBySNO(ActorSno._blacksmithwife);
        if (wife == null) return "Mira is missing before her transformation";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, wife.Position, 5f, out var pathFailure))
            return $"Could not approach Mira: {pathFailure}";
        return ActOne.Fight(s, 45, () => AdvanceLines(leader, ref seen, 131345, 193264),
            false, TimeSpan.FromSeconds(75), true, ActorSno._zombiefemale_a_blacksmitha);
    }

    public static string ReassureHaedrig(Session s)
    {
        var mark = s.Bot0.Client.MarkInbox();
        var failure = ActOneFallen.Talk(s, ActorSno._pt_blacksmith_nonvendor, 198312, 35, Quest);
        return failure ?? (s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>()
            .Any(m => m.snoQuest == Quest && m.StepID == 35 && !m.Failed), TimeSpan.FromSeconds(5))
                ? null : "Haedrig replied but the leader did not decode the north-gate objective");
    }

    static void AdvanceLines(Bot bot, ref GameMessage seen, int first, int second)
    {
        foreach (var message in bot.Client.MessagesAfter(seen))
        {
            seen = message;
            if (message is not PlayConvLineMessage line ||
                (line.PlayLineParams.SNOConversation != first && line.PlayLineParams.SNOConversation != second)) continue;
            bot.Client.Send(new AdvanceConvMessage
            {
                Id = (int)Opcodes.AdvanceConvMessage,
                SNOConversation = line.PlayLineParams.SNOConversation,
                PlayLineParamsId = line.PlayLineParams.LineID,
            });
        }
    }
}
