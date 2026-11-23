using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneRescue
{
    public const int Quest = 72095;
    const int OldTristramRuins = 101351;

    public static string ReachRuins(Session s)
    {
        var world = s.Bot0.Player.World;
        var gate = world.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true);
        if (gate == null) return "The Old Tristram exit gate is missing";
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.Approach(s, bot, gate.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not walk to the ruins: {pathFailure}";
            var areas = Session.LevelAreasAt(world, bot.Player.Position);
            if (!areas.Contains(OldTristramRuins))
                return $"{bot.Name} reached the gate in level areas [{string.Join(", ", areas)}], not {OldTristramRuins}";
        }
        return ExpectStep(s, 28);
    }

    public static string OpenGate(Session s) => ExpectStep(s, 49);

    public static string FindCellar(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)WorldSno.trout_adriascellar && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return "Adria's cellar portal is missing";
            if (!CampaignNavigation.Approach(s, bot, portal.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to Adria's cellar: {pathFailure}";
        }
        return ExpectStep(s, 39);
    }

    public static string InspectHouse(Session s) => ExpectStep(s, 41);

    public static string EnterCellar(Session s) =>
        ActOneFallen.Travel(s, WorldSno.trout_adriascellar) ?? ExpectStep(s, 51);

    public static string InspectCauldron(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        var cauldron = player.World.GetActorsBySNO(ActorSno._trout_oldtristram_adriacellar_cauldron)
            .Where(a => a.Visible && !a.Hidden).OrderBy(a => MovementHelpers.GetDistance(player.Position, a.Position)).FirstOrDefault();
        if (cauldron == null) return "Adria's cauldron is missing";
        if (!CampaignNavigation.Approach(s, bot, cauldron.Position, 12f, out var pathFailure))
            return $"{bot.Name} could not walk from {player.Position} to the cauldron at {cauldron.Position}: {pathFailure}";
        if (!s.WaitUntil(() => cauldron.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return "Adria's cauldron was not revealed";
        bot.Use(-1, cauldron);
        return ExpectStep(s, 43);
    }

    static string ExpectStep(Session s, int step) => s.WaitUntil(() =>
        s.Bot0.Client.Inbox.OfType<QuestUpdateMessage>().Any(m => m.snoQuest == Quest && m.StepID == step && !m.Failed),
        TimeSpan.FromSeconds(5)) ? null : $"Expected Rescue Cain checkpoint {Quest}/{step}; current {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
}
