using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneCainRescue
{
    public static string WatchIntro(Session s)
    {
        // This session has only one Cain encounter. The first camera packet may already have arrived
        // while the final bot was confirming entry, so include packets from the entry checkpoint.
        if (!s.WaitUntil(() => s.Bots.All(bot => bot.Client.Inbox
                .SkipWhile(m => m is not CameraCriptedSequenceStartMessage { Activate: true })
                .Any(m => m.Id == (int)Opcodes.CameraSriptedSequenceStopMessage)), TimeSpan.FromSeconds(45)))
        {
            var states = s.Bots.Select(bot => $"{bot.Name}: start={bot.Client.Inbox.Any(m => m is CameraCriptedSequenceStartMessage { Activate: true })}, stop={bot.Client.Inbox.Any(m => m.Id == (int)Opcodes.CameraSriptedSequenceStopMessage)}");
            return $"Cain's scripted camera did not start and stop for every bot ({string.Join("; ", states)})";
        }
        return null;
    }

    public static string DefeatSkeleton(Session s)
    {
        var leader = s.Bot0;
        var mark = leader.Client.MarkInbox();
        var world = leader.Player.World;
        var targets = world.GetActorsBySNO(ActorSno._skeleton_a_cain_unique).ToArray();
        Log.Info($"Cain's skeleton candidates: {targets.Length}; " + string.Join("; ", targets.Select(a =>
            $"{a.GetType().Name} at {a.Position} (visible={a.Visible}, hidden={a.Hidden}, dead={a.Dead}, " +
            $"god={a.Attributes[GameAttributes.God]}, revealed={a.IsRevealedToPlayer(leader.Player)})")));
        var failure = ActOne.Fight(s, 17, null, false, TimeSpan.FromSeconds(75), true, ActorSno._skeleton_a_cain_unique);
        if (failure != null) return failure;
        return s.WaitUntil(() => leader.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>().Any(m =>
                m.snoQuest == ActOneRescue.Quest && m.StepID == 17 && !m.Failed), TimeSpan.FromSeconds(5))
            ? null : "The skeleton died but the leader did not decode Rescue Cain step 17";
    }

    public static string TalkToCain(Session s) =>
        ActOneFallen.Talk(s, ActorSno._cain_intro, 17667, 19, ActOneRescue.Quest);

    public static string FollowCain(Session s)
    {
        const int cathedralGarden = 19938;
        var world = s.Bot0.Player.World;
        if (!s.WaitUntil(() => s.Bot0.Client.Inbox.OfType<PlayConvLineMessage>().Any(m =>
                m.PlayLineParams.SNOConversation == 72496) &&
            world.GetActorsBySNO(ActorSno._trdun_cath_bookcaseshelf_door_reverse).OfType<Door>()
                .Any(d => d.Visible && d.isOpened), TimeSpan.FromSeconds(15)))
            return "Cain did not speak and open the bookshelf exit";

        // The portal's origin is above the walkable floor at the end of the bookshelf passage.
        var portal = world.Actors.Values.OfType<Portal>().FirstOrDefault(p => p.Visible && !p.Hidden &&
            p.Destination?.WorldSNO == (int)WorldSno.trout_town && p.Destination.DestLevelAreaSNO == cathedralGarden);
        if (portal == null) return "No visible bookshelf portal leads to the Cathedral garden";
        if (!CampaignNavigation.ApproachWithRecovery(s, s.Bot0, portal.Position, 8f, out var pathFailure))
            return $"{s.Bot0.Name} could not reach the bookshelf portal: {pathFailure}";
        // Walkable ground is a few units below the portal origin; the reveal needs the scene, not the
        // marker centre, so record both positions when the near test fails.
        if (!s.WaitUntil(() => portal.TryGetDynamicID(s.Bot0.Player, out _), TimeSpan.FromSeconds(5)))
            Log.Info($"{s.Bot0.Name} reached {s.Bot0.Player.Position} but did not reveal {portal.SNO} at {portal.Position}; " +
                $"scene={portal.CurrentScene?.SceneSNO.Id}, revealed={portal.CurrentScene?.IsRevealedToPlayer(s.Bot0.Player)}");
        var at = s.Bot0.Player.Position;
        var stagingPoint = new Vector3D(at.X, at.Y, at.Z);
        foreach (var bot in s.Bots)
        {
            if (bot != s.Bot0 && !CampaignNavigation.ApproachWithRecovery(s, bot, stagingPoint, 1.5f, out pathFailure))
                return $"{bot.Name} could not reach the leader at the bookshelf portal: {pathFailure}";
            if (!s.WaitUntil(() => portal.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(3)))
                return $"The bookshelf portal was not revealed to {bot.Name} at {bot.Player.Position}; " +
                    $"portal at {portal.Position}, sceneRevealed={portal.CurrentScene?.IsRevealedToPlayer(bot.Player)}";
            // Standing at 8 units the portal can be revealed while the hero is still on the near side of
            // the doorway, and that reveal is dropped again a moment later. Walk to the closest point the
            // mesh allows (5.2 units is the best found so far) and require the reveal to survive there.
            CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 4f, out _);
            if (!s.WaitUntil(() => portal.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(3)))
                return $"The bookshelf portal was not revealed to {bot.Name} closer in at {bot.Player.Position}; " +
                    $"portal at {portal.Position}, sceneRevealed={portal.CurrentScene?.IsRevealedToPlayer(bot.Player)}";
        }

        var mark = s.Bot0.Client.MarkInbox();
        foreach (var bot in s.Bots)
        {
            var failure = ActOneFallen.UsePortal(s, bot, portal, WorldSno.trout_town);
            if (failure != null) return failure;
            if (!Session.LevelAreasAt(bot.Player.World, bot.Player.Position).Contains(cathedralGarden))
                return $"{bot.Name} did not arrive in the Cathedral garden";
        }
        return s.WaitUntil(() => s.Bot0.Client.MessagesAfter(mark).OfType<QuestUpdateMessage>().Any(m =>
                m.snoQuest == ActOneRescue.Quest && m.StepID == 32 && !m.Failed), TimeSpan.FromSeconds(5))
            ? null : "The party returned to the Cathedral garden but did not decode Rescue Cain step 32";
    }

    public static string Finish(Session s)
    {
        const int shatteredCrown = 72221;
        const int talkToHaedrig = 41;
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        // The ruins also contain a visible Leah copy with no conversation list.
        var failure = ActOneFallen.Talk(s, ActorSno._leah, 198617, talkToHaedrig, shatteredCrown, matches: actor =>
            actor.Tags?.ContainsKey(MarkerKeys.ConversationList) == true);
        if (failure != null) return failure;
        foreach (var bot in s.Bots)
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>().Any(m =>
                    m.snoQuest == shatteredCrown && m.StepID == talkToHaedrig && !m.Failed), TimeSpan.FromSeconds(5)))
                return $"{bot.Name} did not decode the A Shattered Crown objective";
        return null;
    }
}
