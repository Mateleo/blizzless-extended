using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;

namespace HeadlessPlay;

internal static class BossPortalChecks
{
    // The End of the Road: the hero enters Belial's room through the boss portal at the end of the uprising. The pilot
    // and the client are told which level area it leads to; the other portals on that spot stay shut at this step.
    public static bool Belial(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"bel{Guid.NewGuid():N}"), act: 100, quest: 57339, step: 12, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var uprising = s.Game.GetWorld(WorldSno.a2dun_cald_uprising);
        var portal = uprising.Actors.Values.OfType<BossPortal>().FirstOrDefault(p => p.SNO == ActorSno._boss_portal_belial);
        if (!Scenarios.Expect(portal?.Destination.DestLevelAreaSNO == 60757,
                $"the uprising's boss portal leads to level area 60757 ({portal?.Destination.DestLevelAreaSNO})")) return false;
        player.ChangeWorld(uprising, new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(10)),
                "it is revealed to the hero next to it")) return false;
        var mark = bot.Client.MarkInbox();
        bot.Use(-1, portal);
        if (!Scenarios.Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m is BossEncounterMessage { Id: (int)Opcodes.BossStartEncounterMessage }), TimeSpan.FromSeconds(10)),
                "clicking it offers the encounter")) return false;
        bot.Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossStartAcceptMessage });
        return Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 29, TimeSpan.FromSeconds(30)),
            $"accepting it takes the hero into the room and completes the step (in {player.World?.SNO}, step {s.Game.CurrentStep})");
    }
}
