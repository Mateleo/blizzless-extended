using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace HeadlessPlay;

internal static class ActOneCrown
{
    internal const int Quest = 72221;

    public static string TalkToHaedrig(Session s) =>
        ActOneFallen.Talk(s, ActorSno._pt_blacksmith_nonvendor, 198292, 43, Quest);

    public static string EnterCellar(Session s)
    {
        var leader = s.Bot0;
        const WorldSno cellar = WorldSno.trout_oldtristram_cellar_f;
        var portal = leader.Player.World.Actors.Values.OfType<Portal>()
            .Where(p => p.Destination?.WorldSNO == (int)cellar)
            .OrderBy(p => MovementHelpers.GetDistance(leader.Player.Position, p.Position)).FirstOrDefault();
        if (portal == null) return "No town portal leads to the blacksmith's cellar";

        // Portal.OnTargeted refuses to warp while a nearby visible door is closed.
        foreach (var entrance in portal.GetActorsInRange<Door>(10f).Where(d => d.Visible && !d.isOpened))
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, leader, entrance.Position, 9f, out var pathFailure))
                return $"Could not approach {entrance.SNO} blocking the cellar portal: {pathFailure}";
            if (!s.WaitUntil(() => entrance.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
                return $"The cellar entrance {entrance.SNO} was not revealed";
            leader.Use(-1, entrance);
            if (!s.WaitUntil(() => entrance.isOpened, TimeSpan.FromSeconds(5)))
                return $"{entrance.SNO} did not open (disabled={entrance.Attributes[GameAttributes.Disabled]})";
        }
        if (!s.WaitUntil(() => portal.Visible && !portal.Hidden, TimeSpan.FromSeconds(5)))
            return $"The cellar portal {portal.SNO} did not become visible";
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 5f, out var failure))
                return $"{bot.Name} could not reach the cellar portal: {failure}";
            var travelFailure = ActOneFallen.UsePortal(s, bot, portal, cellar);
            if (travelFailure != null) return travelFailure;
        }
        return null;
    }

    public static string ClearCellar(Session s)
    {
        var leader = s.Bot0;
        var door = leader.Player.World.GetActorBySNO(ActorSno._trdun_blacksmith_cellardoor_breakable);
        if (door == null) return "The blacksmith's cellar door is missing";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, door.Position, 9f, out var doorFailure))
            return $"Could not approach the blacksmith's cellar door: {doorFailure}";
        if (!s.WaitUntil(() => door.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return "The blacksmith's cellar door was not revealed";
        var seen = leader.Client.MarkInbox();
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        leader.Use(-1, door);
        var failure = ActOne.Fight(s, 51, () => AdvanceLines(leader, ref seen, 131339, 131774),
            true, TimeSpan.FromSeconds(150), true, ActorSno._zombieskinny_a_leahinn);
        return failure ?? ExpectStep(s, marks, 51);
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

    public static string OpenNorthGate(Session s)
    {
        var failure = ActOneFallen.Travel(s, WorldSno.trout_town, recover: true);
        if (failure != null) return failure;
        var leader = s.Bot0;
        var gate = leader.Player.World.GetActorBySNO(ActorSno._trout_newtristram_gate_town_nw, true);
        if (gate == null) return "The New Tristram north gate is missing";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, gate.Position, 9f, out var pathFailure))
            return $"Could not reach the New Tristram north gate: {pathFailure}";
        if (!s.WaitUntil(() => gate.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return "The New Tristram north gate was not revealed";
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        leader.Use(-1, gate);
        return ExpectStep(s, marks, 25);
    }

    public static string ReachCemetery(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        return WalkToCemetery(s) ?? ExpectStep(s, marks, 37);
    }

    public static string EnterCrypt(Session s, bool fromCemetery)
    {
        var failure = fromCemetery ? null : DescendToWeepingHollow(s);
        if (failure != null) return failure;
        const WorldSno crypt = WorldSno.trdun_crypt_skeletonkingcrown_00;
        const int storyCrypt = 145182;
        var world = s.Bot0.Player.World;
        // The quest assigns a story destination. Co-located adventure portals can have
        // the same world SNO but retain area 154588, which Portal.OnReveal suppresses.
        var portal = world.Actors.Values.OfType<Portal>().FirstOrDefault(p => p.Visible && !p.Hidden &&
            p.Destination?.WorldSNO == (int)crypt && p.Destination.DestLevelAreaSNO == storyCrypt);
        if (portal == null) return "No quest-assigned entrance to the Defiled Crypt";
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not approach the Defiled Crypt portal at {portal.Position}: {pathFailure}";
            if (!s.WaitUntil(() => portal.TryGetDynamicID(player, out var id) &&
                    bot.Client.Inbox.OfType<PortalSpecifierMessage>().Any(m => m.ActorID == id &&
                        m.Destination.WorldSNO == (int)crypt && m.Destination.DestLevelAreaSNO == storyCrypt),
                    TimeSpan.FromSeconds(5)))
                return $"{bot.Name} did not decode the quest-assigned crypt portal at {portal.Position}";
            failure = ActOneFallen.UsePortal(s, bot, portal, crypt);
            if (failure != null) return failure;
        }
        return null;
    }

    public static string FindCrownHolder(Session s)
    {
        var failure = ActOneFallen.Travel(s, WorldSno.trdun_crypt_skeletonkingcrown_01, recover: true) ??
            ActOneFallen.Travel(s, WorldSno.trdun_crypt_skeletonkingcrown_02, recover: true);
        return failure ?? InteractWithCrown(s, ActorSno._a1dun_crypts_leoric_crown_holder, 59);
    }

    public static string DefeatChancellor(Session s)
    {
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var failure = ActOne.Fight(s, 61, null, requireQuestMarker: false,
            timeout: TimeSpan.FromSeconds(100), recover: true, ActorSno._ghost_a_unique_chancellor);
        return failure ?? ExpectStep(s, marks, 61);
    }

    public static string TakeCrown(Session s) =>
        InteractWithCrown(s, ActorSno._a1dun_crypts_leoric_crown_holder_crowntreasureclass, 54);

    public static string ReturnToTown(Session s)
    {
        const int townPortal = 191590;
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            if (player.Dead && !CampaignNavigation.TryReviveAtCorpse(s, bot))
                return $"{bot.Name} could not revive before using the town portal";
            var mark = bot.Client.MarkInbox();
            bot.Use(townPortal, null);
            if (!s.WaitUntil(() => bot.InWorld && player.World.SNO == WorldSno.trout_town &&
                    bot.Client.MessagesAfter(mark).OfType<EnterWorldMessage>().Any(m => m.WorldSNO == (int)WorldSno.trout_town),
                    TimeSpan.FromSeconds(12)))
                return $"{bot.Name} used the town portal but did not decode New Tristram entry";
            if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        }
        return null;
    }

    public static string TurnInCrown(Session s)
    {
        const int nextQuest = 72061;
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        var failure = ActOneFallen.Talk(s, ActorSno._pt_blacksmith, 196041, 30, nextQuest, approachRadius: 8f);
        if (failure != null) return $"{failure}; leader's artisan unlocked={s.Bot0.Player.BlacksmithUnlocked}";
        return s.WaitUntil(() => s.Bots.All(bot =>
            bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == nextQuest && m.StepID == 30 && !m.Failed)), TimeSpan.FromSeconds(5))
            ? null : "Not every bot decoded Reign of the Black King after the crown turn-in";
    }

    static string InteractWithCrown(Session s, ActorSno sno, int nextStep)
    {
        var leader = s.Bot0;
        var holder = leader.Player.World.GetActorsBySNO(sno)
            .FirstOrDefault(a => a.Visible && !a.Hidden);
        if (holder == null) return $"No visible {sno} in the Chancellor's Tomb";
        if (!CampaignNavigation.ApproachWithRecovery(s, leader, holder.Position, 6f, out var pathFailure))
            return $"Could not approach {sno}: {pathFailure}";
        if (!s.WaitUntil(() => holder.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
            return $"{sno} was not revealed";
        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        leader.Use(-1, holder);
        return ExpectStep(s, marks, nextStep);
    }

    static string WalkToCemetery(Session s)
    {
        var world = s.Bot0.Player.World;
        var gate = world.GetActorsBySNO(ActorSno._cemetary_gate_trout_wilderness_no_lock)
            .Where(a => a.Visible && !a.Hidden)
            .MinBy(a => MovementHelpers.GetDistance(s.Bot0.Player.Position, a.Position));
        if (gate == null) return "No visible gate leads to the Cemetery of the Forsaken";
        var failure = DescendToWeepingHollow(s);
        if (failure != null) return failure;
        foreach (var bot in s.Bots)
        {
            // The quest's EnterTrigger listener checks nearby actors within 20 units.
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, gate.Position, 15f, out var pathFailure))
                return $"{bot.Name} could not walk from {bot.Player.Position} to {gate.SNO} at {gate.Position}: {pathFailure}";
        }
        return null;
    }

    static string DescendToWeepingHollow(Session s)
    {
        var world = s.Bot0.Player.World;
        const int weepingHollow = 19954;
        var ladder = world.Actors.Values.OfType<Portal>().FirstOrDefault(p =>
            p.SNO == ActorSno._g_portal_ladder_orange_offcenter && p.Visible && !p.Hidden &&
            p.Destination?.WorldSNO == (int)world.SNO && p.Destination.DestLevelAreaSNO == weepingHollow);
        if (ladder == null) return "No visible ladder descends into the Weeping Hollow";
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, ladder.Position, 9f, out var ladderFailure))
                return $"{bot.Name} could not approach the Weeping Hollow ladder: {ladderFailure}";
            var player = bot.Player;
            if (!s.WaitUntil(() => ladder.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
                return $"The Weeping Hollow ladder was not revealed to {bot.Name}";
            var destination = world.GetStartingPointById(ladder.Destination.StartingPointActorTag);
            if (destination == null) return "The Weeping Hollow ladder has no destination starting point";
            var before = bot.Client.MarkInbox();
            bot.Use(-1, ladder);
            if (!s.WaitUntil(() => player.World == world && player.TryGetDynamicID(player, out var id) &&
                    Session.LevelAreasAt(world, player.Position).Contains(weepingHollow) &&
                    bot.Client.MessagesAfter(before).OfType<ACDTranslateSyncMessage>().Any(m =>
                        m.ActorId == id && MovementHelpers.GetDistance(m.Position, destination.Position) < 1f),
                    TimeSpan.FromSeconds(5)))
                return $"{bot.Name} did not decode the ladder descent into the Weeping Hollow (at {player.Position})";
            Log.Info($"{bot.Name} used the Weeping Hollow ladder and decoded arrival at {player.Position}");
        }
        return null;
    }

    static string ExpectStep(Session s, Dictionary<Bot, GameMessage> marks, int step) =>
        s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == step &&
            s.Bots.All(bot => bot.Client.MessagesAfter(marks[bot]).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == step && !m.Failed)), TimeSpan.FromSeconds(5))
            ? null : $"Not every bot decoded A Shattered Crown step {step} (server at {s.Game.CurrentQuest}/{s.Game.CurrentStep})";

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
