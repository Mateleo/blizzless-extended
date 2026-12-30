using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem;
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
        return Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 29, TimeSpan.FromSeconds(30)),
                $"clicking it takes the hero into the room and completes the step (in {player.World?.SNO}, step {s.Game.CurrentStep})")
            & Scenarios.Expect(!bot.Client.MessagesAfter(mark).Any(m => m is BossEncounterMessage),
                "a hero on their own is not asked to accept the encounter first");
    }

    // The Skeleton King's door as a party finds it: the hero who clicks starts the vote, the other joins it, and nobody goes
    // in before both have said yes.
    public static bool Party(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"bpp{Guid.NewGuid():N}"), act: 0, quest: 72061, step: 0, level: 15);
        s.JoinAll(TimeSpan.FromSeconds(120));
        var crypt = s.Game.GetWorld(WorldSno.a1trdun_level07);
        var portal = crypt.Actors.Values.OfType<BossPortal>().FirstOrDefault(p => p.SNO == ActorSno._boss_portal_skeletonking);
        if (!Scenarios.Expect(portal != null, "the Skeleton King's door stands in the crypt")) return false;
        foreach (var bot in s.Bots) bot.Player.ChangeWorld(crypt, new Vector3D(portal.Position.X, portal.Position.Y, portal.Position.Z));
        s.WaitUntil(() => s.Bots.All(b => !b.Player.BetweenWorlds && portal.TryGetDynamicID(b.Player, out _)), TimeSpan.FromSeconds(15));
        var marks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
        s.Bot0.Use(-1, portal);
        bool Asked(Bot bot, Opcodes how) => bot.Client.MessagesAfter(marks[bot]).Any(m => m is BossEncounterMessage boss && boss.Id == (int)how);
        var ok = Scenarios.Expect(s.WaitUntil(() => Asked(s.Bot0, Opcodes.BossStartEncounterMessage) && Asked(s.Bots[1], Opcodes.BossJoinEncounterMessage),
            TimeSpan.FromSeconds(10)), "in a party, the click asks both heroes");
        s.Bot0.Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossStartAcceptMessage });
        ok &= Scenarios.Expect(!s.WaitUntil(() => s.Bots.Any(b => b.Player.World != crypt), TimeSpan.FromSeconds(3)), "one yes moves nobody");
        s.Bots[1].Client.Send(new BossEncounterAcceptMessage { Id = (int)Opcodes.BossJoinAcceptMessage });
        return Scenarios.Expect(s.WaitUntil(() => s.Bots.All(b => b.Player.World != null && b.Player.World != crypt), TimeSpan.FromSeconds(30)),
            $"the second yes takes both in ({string.Join(", ", s.Bots.Select(b => b.Player.World?.SNO))})") && ok;
    }

    // Taking Belial's soul advances the quest, and that step removes the soul: the rest of the click must still run.
    public static bool BelialSoul(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sol{Guid.NewGuid():N}"), act: 100, quest: 57339, step: 12, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var room = s.Game.GetWorld(WorldSno.a2_belial_room_01);
        var soul = room.GetActorBySNO(ActorSno._belial_bss_soul);
        if (!Scenarios.Expect(soul != null, "Belial's soul lies in his room")) return false;
        s.Game.QuestManager.AdvanceTo(57339, 13);
        player.ChangeWorld(room, new Vector3D(soul.Position.X + 3f, soul.Position.Y, soul.Position.Z));
        bot.CompleteLoad();
        s.WaitUntil(() => bot.InWorld && soul.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(15));
        var heard = new HeardEvent();
        s.Game.SideQuestProgress.GlobalQuestTriggers[(int)soul.SNO] = new QuestRegistry.QuestTrigger
        {
            TriggerType = DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.InteractWithActor, Count = 1, QuestEvent = heard
        };
        bot.Use(-1, soul);
        // Adria speaks over it first.
        s.WaitUntil(() => player.Conversations.IsOpen(80312), TimeSpan.FromSeconds(10));
        lock (s.Game.UpdateLock) player.Conversations.Stop(80312);
        var ok = Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 27 && soul.World == null, TimeSpan.FromSeconds(10)),
            $"taking it completes the step and removes it (step {s.Game.CurrentStep})");
        return ok & Scenarios.Expect(s.WaitUntil(() => heard.World == room, TimeSpan.FromSeconds(5)),
            "the act's own trigger on the soul still hears the click");
    }

    sealed class HeardEvent() : QuestEvent(0)
    {
        public World World;
        public override void Execute(World world) => World = world;
    }
}
