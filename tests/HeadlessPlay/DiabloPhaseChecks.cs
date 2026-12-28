using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

internal static class DiabloPhaseChecks
{
    public static bool Run(Options o) => Fight(o, false) & Fight(o, true) & Adventure(o);

    static bool Adventure(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"adv{Guid.NewGuid():N}"), act: 3000, mode: Game.Mode.Bounties);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var arena = s.Game.GetWorld(WorldSno.a4dun_diablo_arena);
        var boss = (Monster)arena.GetActorBySNO(ActorSno._diablo);
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            player.ChangeWorld(arena, boss.Position);
            var before = (s.Game.CurrentQuest, s.Game.CurrentStep);
            boss.Attributes[GameAttributes.Hitpoints_Cur] = 1;
            boss.Update(s.Game.TickCounter);
            return Scenarios.Expect(before == (s.Game.CurrentQuest, s.Game.CurrentStep) && player.World == arena &&
                player.Conversations.Plays(220040) == 0, "Adventure arena leaves bounty state intact");
        }
    }

    static bool Fight(Options o, bool burst)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"arch{Guid.NewGuid():N}"), act: 300, quest: 112498, step: 15, level: 45);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var player = s.Bot0.Player;
        var arena = game.GetWorld(WorldSno.a4dun_diablo_arena);
        var boss = (Monster)arena.GetActorBySNO(ActorSno._diablo);
        var lines = player.Conversations;
        var other = s.Bots[1].Player;
        var origin = other.World;
        var mark = s.Bot0.Client.MarkInbox();
        var ok = true;
        void Hit(Monster target)
        {
            var attack = new AttackPayload(new PowerContext { World = player.World, User = player, PowerSNO = 30592 })
                { Targets = new TargetList { Actors = { target } } };
            attack.AddDamage(1e15f, 0f, DamageType.Physical);
            new HitPayload(attack, false, target).Apply();
        }
        lock (game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            if (!burst)
            {
                player.ChangeWorld(arena, boss.Position);
                var before = (game.CurrentQuest, game.CurrentStep);
                boss.Attributes[GameAttributes.Hitpoints_Cur] = 1;
                boss.Update(game.TickCounter);
                ok &= Scenarios.Expect(before == (game.CurrentQuest, game.CurrentStep), "unrelated quest unchanged");
                boss.Attributes[GameAttributes.Hitpoints_Cur] = boss.Attributes[GameAttributes.Hitpoints_Max_Total];
            }
            game.QuestManager.AdvanceTo(114901, 1);
            if (burst)
            {
                player.ChangeWorld(arena, boss.Position);
                other.Attributes[GameAttributes.Invulnerable] = true;
                other.ChangeWorld(arena, boss.Position);
            }
            if (!burst)
            {
                game.CurrentAct = 3000;
                boss.Attributes[GameAttributes.Hitpoints_Cur] = 1;
                boss.Update(game.TickCounter);
                game.CurrentAct = 300;
                ok &= Scenarios.Expect(game.CurrentStep == 1 && player.World == arena, "Adventure mode ignores story transition");
            }
            else
            {
                boss.Attributes[GameAttributes.Hitpoints_Cur] = 1;
                Hit(boss);
                if (!Scenarios.Expect(!boss.Dead && boss.Attributes[GameAttributes.Hitpoints_Cur] > 0, "lethal hit leaves phase one alive")) return false;
            }

            boss.Update(game.TickCounter);
            boss.Update(game.TickCounter);
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => lines.IsOpen(220040) || player.World != arena, TimeSpan.FromSeconds(5)) &&
            player.World == arena && lines.IsOpen(220040), "banishment plays before transfer");
        if (!Scenarios.Expect(s.WaitUntil(() => player.World.SNO == WorldSno.a4dun_diablo_shadowrealm_01 && game.CurrentStep == 6,
                TimeSpan.FromSeconds(25)), "reached phase two")) return false;
        lock (game.UpdateLock)
        {
            ok &= Scenarios.Expect(lines.Plays(220040) == 1 && !lines.IsOpen(220040), "banishment finished once");
            ok &= Scenarios.Expect(other.World == (burst ? player.World : origin) && other.Conversations.Plays(220040) == (burst ? 1 : 0),
                "only arena participants hear banishment and transfer");
            Hit((Monster)player.World.GetActorBySNO(ActorSno._terrordiablo));
        }
        if (!Scenarios.Expect(s.WaitUntil(() => player.World.SNO == WorldSno.a4dun_diablo_arena_phase3, TimeSpan.FromSeconds(10)),
                "returned to the Arch")) return false;
        ok &= Scenarios.Expect(s.WaitUntil(() => lines.IsOpen(132638), TimeSpan.FromSeconds(5)) && lines.Plays(132640) == 0, "interruption first");
        ok &= Scenarios.Expect(s.WaitUntil(() => lines.Plays(132640) == 1, TimeSpan.FromSeconds(25)) &&
            !lines.IsOpen(132638) && lines.Plays(132638) == 1 && game.CurrentStep == 12, "one ordered phase three sequence");
        ok &= Scenarios.Expect(other.World == (burst ? player.World : origin) && other.Conversations.Plays(132638) == (burst ? 1 : 0),
            "only Shadow Realm participants return");
        bool OrderedLines() => s.Bot0.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
            .Where(m => m.ActorID != 0 && m.ActorID != uint.MaxValue)
            .Select(m => m.PlayLineParams.SNOConversation).Where(id => id is 220040 or 132638 or 132640)
            .SequenceEqual(new[] { 220040, 132638, 132640 });
        return ok & Scenarios.Expect(s.WaitUntil(OrderedLines, TimeSpan.FromSeconds(5)), "client receives each Diablo line once with a speaker");
    }
}
