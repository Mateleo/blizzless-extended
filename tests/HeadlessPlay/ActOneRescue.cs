using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneRescue
{
    public const int Quest = 72095;
    const int OldTristramRuins = 101351;
    const int CathedralLevelOne = 19780;
    // The entrance marker is below the collapsed floor, outside the connected walkable mesh.
    const float CathedralPortalApproach = 27.5f;

    public static string ReachRuins(Session s)
    {
        var world = s.Bot0.Player.World;
        var gate = world.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true);
        if (gate == null) return "The Old Tristram exit gate is missing";
        foreach (var bot in s.Bots)
        {
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, gate.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not walk to the ruins: {pathFailure}";
            var areas = Session.LevelAreasAt(world, bot.Player.Position);
            if (!areas.Contains(OldTristramRuins))
                return $"{bot.Name} reached the gate in level areas [{string.Join(", ", areas)}], not {OldTristramRuins}";
        }
        return ExpectStep(s, 28);
    }

    /// <summary>From the waypoint, through the gate Leah opened meanwhile.</summary>
    public static string ReachGate(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var gate = bot.Player.World.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true);
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, gate.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not walk to the Old Tristram gate: {pathFailure}";
        }
        return ExpectStep(s, 49);
    }

    public static string OpenGate(Session s)
    {
        if (s.Options.ActOneQuest == Quest && s.Options.ActOneStep == 28)
        {
            var bot = s.Bot0;
            var gate = bot.Player.World.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true);
            if (gate == null) return "The Old Tristram exit gate is missing";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, gate.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not walk to the Old Tristram gate: {pathFailure}";
        }
        return ExpectStep(s, 49) ?? ActOneStory.LeahOpenedTheGate(s, TimeSpan.Zero);
    }

    public static string FindCellar(Session s)
    {
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var portal = player.World.Actors.Values.OfType<Portal>()
                .Where(p => p.Destination?.WorldSNO == (int)WorldSno.trout_adriascellar && p.Visible && !p.Hidden)
                .OrderBy(p => MovementHelpers.GetDistance(player.Position, p.Position)).FirstOrDefault();
            if (portal == null) return "Adria's cellar portal is missing";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 5f, out var pathFailure))
                return $"{bot.Name} could not walk to Adria's cellar: {pathFailure}";
        }
        return ExpectStep(s, 39);
    }

    public static string InspectHouse(Session s) => ExpectStep(s, 41) ?? ActOneStory.LeahCameAlong(s);

    static TimeSpan _enteredCellar;

    public static string EnterCellar(Session s)
    {
        _enteredCellar = BotClient.Now;
        return ActOneFallen.Travel(s, WorldSno.trout_adriascellar) ?? ExpectStep(s, 51) ?? ActOneStory.LeahIsInTheCellar(s);
    }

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
        return ExpectStep(s, 43) ?? ActOneStory.DaltynAndTheRisenAttack(s);
    }

    public static string TalkToLeah(Session s) =>
        ExpectStep(s, 45) ?? LeahRevealed(s) ?? ActOneStory.LeahFoughtAndWentToTheBook(s, _enteredCellar) ?? ActOneFallen.Talk(s, ActorSno._leah_adriacellar, 198588, 47, Quest, approachRadius: 8f);

    // Leah steps out when Daltyn dies; a player who stands still must see her as well (#58).
    static string LeahRevealed(Session s)
    {
        foreach (var bot in s.Bots.Where(b => b.Player.World.SNO == WorldSno.trout_adriascellar))
        {
            var leah = bot.Player.World.GetActorsBySNO(ActorSno._leah_adriacellar).FirstOrDefault(a => a.Visible && !a.Hidden);
            if (leah == null) return $"No visible _leah_adriacellar in the cellar for {bot.Name}";
            if (!s.WaitUntil(() => leah.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(3)))
                return $"_leah_adriacellar appeared at {leah.Position} but was not revealed to {bot.Name}, standing at " +
                    $"{bot.Player.Position} ({MovementHelpers.GetDistance(bot.Player.Position, leah.Position):0.0} units away)";
        }
        return null;
    }

    public static string ReachCathedral(Session s)
    {
        var exitFailure = ActOneFallen.Travel(s, WorldSno.trout_town);
        if (exitFailure != null) return exitFailure;
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var door = player.World.GetActorBySNO(ActorSno._trdun_cath_cathedraldoorexterior, true);
            if (door == null) return "The Cathedral exterior door is missing";
            if (!CampaignNavigation.ApproachWithRecovery(s, bot, door.Position, 10f, out var pathFailure))
                return $"{bot.Name} could not reach the Cathedral exterior door: {pathFailure}";
        }
        return ExpectStep(s, 23);
    }

    public static string EnterCathedral(Session s)
    {
        var leader = s.Bot0;
        var town = leader.Player.World;
        bool PortalVisible() => town.Actors.Values.OfType<Portal>().Any(p =>
            p.Destination?.WorldSNO == (int)WorldSno.a1trdun_level01 && p.Visible && !p.Hidden);

        var entrance = town.GetActorBySNO(ActorSno._trdun_cath_cathedraldoorexterior, true);
        if (entrance is Door { isOpened: false } || !PortalVisible())
        {
            if (entrance == null) return "The Cathedral exterior door is missing";
            if (!s.WaitUntil(() => entrance.TryGetDynamicID(leader.Player, out _), TimeSpan.FromSeconds(5)))
                return "The Cathedral exterior door was not revealed to the party leader";
            leader.Use(-1, entrance);
            if (!s.WaitUntil(() => entrance is not Door { isOpened: false } && PortalVisible(), TimeSpan.FromSeconds(8)))
            {
                var nearby = town.Actors.Values.OfType<Portal>()
                    .Where(p => MovementHelpers.GetDistance(entrance.Position, p.Position) <= 150f)
                    .Select(p => $"{p.SNO} → {p.Destination?.WorldSNO}/{p.Destination?.DestLevelAreaSNO}, visible={p.Visible}, hidden={p.Hidden}");
                return $"The Cathedral door ({entrance.GetType().Name}) did not open or expose the entrance; nearby portals: {string.Join("; ", nearby)}";
            }
        }
        var travelFailure = ActOneFallen.Travel(s, WorldSno.a1trdun_level01, approachRadius: CathedralPortalApproach, recover: true);
        if (travelFailure != null)
        {
            var nearby = town.Actors.Values.Where(a => a is Portal || a.SNO == ActorSno._trout_oldtristram_cathedral_collapsingfloor_a)
                .Where(a => MovementHelpers.GetDistance(entrance?.Position ?? leader.Player.Position, a.Position) <= 160f)
                .OrderBy(a => MovementHelpers.GetDistance(entrance?.Position ?? leader.Player.Position, a.Position))
                .Select(a => $"{a.SNO} at {a.Position} ({(a as Portal)?.Destination?.WorldSNO}/{(a as Portal)?.Destination?.DestLevelAreaSNO}, visible={a.Visible}, hidden={a.Hidden})");
            return $"{travelFailure}; nearby: {string.Join("; ", nearby)}";
        }
        foreach (var bot in s.Bots)
        {
            var player = bot.Player;
            var areas = Session.LevelAreasAt(player.World, player.Position);
            if (!areas.Contains(CathedralLevelOne))
                return $"{bot.Name} entered the Cathedral in level areas [{string.Join(", ", areas)}], not {CathedralLevelOne}";
        }
        return ExpectStep(s, 11);
    }

    static string ExpectStep(Session s, int step) => s.WaitUntil(() =>
        s.Bot0.Client.Inbox.OfType<QuestUpdateMessage>().Any(m => m.snoQuest == Quest && m.StepID == step && !m.Failed),
        TimeSpan.FromSeconds(5)) ? null : $"Expected Rescue Cain checkpoint {Quest}/{step}; current {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
}
