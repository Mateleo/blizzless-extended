using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace HeadlessPlay;

internal static class ActOneCain
{
    const int Encounter = 168925;
    const int LevelArea = 60714;

    public static TimeSpan Entered { get; private set; }

    public static string EnterEncounter(Session s)
    {
        var leader = s.Bot0;
        var world = leader.Player.World;
        if (world.SNO != WorldSno.a1trdun_level01)
            return $"Expected Cathedral Level 1, got {world.SNO}";

        var portal = world.GetActorsBySNO(ActorSno._boss_portal_cainintro).OfType<BossPortal>()
            .Where(a => a.Visible && !a.Hidden)
            .OrderBy(a => MovementHelpers.GetDistance(leader.Player.Position, a.Position)).FirstOrDefault();
        if (portal == null)
        {
            var exits = world.Actors.Values.OfType<Portal>().Where(p => p.Visible && !p.Hidden)
                .Select(p => $"{p.SNO} → {p.Destination?.WorldSNO}/{p.Destination?.DestLevelAreaSNO}");
            return $"No visible Cain encounter portal in {world.SNO}; ordinary exits: {string.Join(", ", exits)}";
        }

        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 8f, out var reason))
                return $"{bot.Name} could not reach the Cain encounter portal: {reason}";
            if (!s.WaitUntil(() => portal.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(5)))
                return $"{bot.Name} did not see the Cain encounter portal";
        }

        var marks = s.Bots.ToDictionary(bot => bot, bot => bot.Client.MarkInbox());
        Entered = BotClient.Now;
        leader.Use(-1, portal);
        var alone = s.Bots.Count == 1;
        foreach (var bot in alone ? [] : s.Bots)
        {
            if (!s.WaitUntil(() => bot.Client.MessagesAfter(marks[bot]).OfType<BossEncounterMessage>().Any(m =>
                    m.Id == (int)(bot == leader ? Opcodes.BossStartEncounterMessage : Opcodes.BossJoinEncounterMessage) && m.snoEncounter == Encounter &&
                    m.PlayerIndex == bot.Player.PlayerIndex), TimeSpan.FromSeconds(5)))
                return $"{bot.Name} did not receive the Cain encounter invitation";
        }
        foreach (var bot in alone ? [] : s.Bots)
            bot.Client.Send(new BossEncounterAcceptMessage { Id = (int)(bot == leader ? Opcodes.BossStartAcceptMessage : Opcodes.BossJoinAcceptMessage) });

        foreach (var bot in s.Bots)
        {
            if (!s.WaitUntil(() => bot.InWorld && bot.Player.World.SNO == WorldSno.trdun_cain_intro &&
                    bot.Client.MessagesAfter(marks[bot]).OfType<EnterWorldMessage>().Any(m =>
                        m.WorldSNO == (int)WorldSno.trdun_cain_intro), TimeSpan.FromSeconds(15)))
                return $"{bot.Name} did not enter Cain's world";
            if (alone && bot.Client.MessagesAfter(marks[bot]).Any(m => m is BossEncounterMessage))
                return "A hero on their own is asked to accept the encounter";
            if (bot.Player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
            if (!Session.LevelAreasAt(bot.Player.World, bot.Player.Position).Contains(LevelArea))
                return $"{bot.Name} entered Cain's world outside level area {LevelArea}";
        }

        Thread.Sleep(1500);
        return s.Game.CurrentQuest == ActOneRescue.Quest && s.Game.CurrentStep == 11
            ? null : $"Entering Cain's encounter already moved the quest to {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
    }
}
