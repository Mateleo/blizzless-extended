using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;

namespace HeadlessPlay;

internal static class QuestScriptSpawnChecks
{
    // Restoration of Hope: Itherael appears where The Thousand Monster died. The world is generated during the fight,
    // before the step that needs him, as it is for a hero playing the act through.
    public static bool Itherael(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"fate{Guid.NewGuid():N}"), act: 300, quest: 112498, step: 15, level: 45);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = s.Game.GetWorld(WorldSno.a4dun_heaven_1000_monsters_fight);
        s.Game.QuestManager.AdvanceTo(113910, 66);
        var spawner = world.GetActorBySNO(ActorSno._spawner_itherael);
        var fate = world.GetActorBySNO(ActorSno._fate);
        if (!Scenarios.Expect(spawner != null && fate != null && fate.Visible && !fate.Hidden,
                $"113910/66 puts Itherael in the arena (spawner {spawner?.Position}, fate {fate?.Position})")) return false;
        player.ChangeWorld(world, new Vector3D(fate.Position.X, fate.Position.Y, fate.Position.Z));
        return Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentStep == 58, TimeSpan.FromSeconds(15)),
            $"reaching him completes the step (step {s.Game.CurrentStep})") &
            Scenarios.Expect(fate is InteractiveNPC npc && s.WaitUntil(() => npc.Conversations.Any(c => c.ConversationSNO == 112763), TimeSpan.FromSeconds(5)),
                "and he offers the conversation of the next step");
    }
}
