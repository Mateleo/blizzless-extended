using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

internal static class KillScopeChecks
{
    const ActorSno Mira = ActorSno._zombiefemale_a_blacksmitha;
    const ActorSno Haedrig = ActorSno._pt_blacksmith_nonvendor;

    public static bool Run(Options o)
    {
        var ok = Expect(!SpawnGenerator.UniquePool(19954, adventure: false).Contains((int)Mira), "Campaign excludes Mira from Weeping Hollow");
        ok &= Expect(SpawnGenerator.UniquePool(19954, adventure: true).Contains((int)Mira), "Adventure keeps the Mira bounty target");
        foreach (var area in new[] { 360494, 360797, 331389 })
            ok &= Expect(!SpawnGenerator.UniquePool(area, adventure: false).Contains(360241), $"Campaign excludes the Soul Grinder guardian from {area}");
        return ok & Check(o, 0, 72221, 51, Mira, 1) & Check(o, 100, 57335, 54, ActorSno._fastmummy_a, 3);
    }

    static bool Check(Options o, int act, int quest, int step, ActorSno actor, int count)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"scope{Guid.NewGuid():N}"),
            act: act, quest: quest, step: actor == Mira ? 41 : step, level: 20);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var game = s.Game;
        lock (game.UpdateLock)
        {
            if (actor == Mira)
            {
                game.QuestManager.AdvanceTo(quest, 43);
                var cellar = game.GetWorld(WorldSno.trout_oldtristram_cellar_f);
                player.ChangeWorld(cellar, cellar.StartingPoints.First().Position);
                if (!player.HaveFollower(Haedrig)) player.AddFollower(cellar.GetActorBySNO(Haedrig));
            }
            game.QuestManager.AdvanceTo(quest, step);
            if (actor == Mira)
            {
                var tristram = game.GetWorld(WorldSno.trout_town);
                player.ChangeWorld(tristram, tristram.StartingPoints.First().Position);
            }
            var town = player.World;
            var ok = Expect(game.CurrentStep == step && game.QuestProgress.QuestTriggers.ContainsKey((int)actor),
                $"{quest}/{step} listening in {town.SNO}");
            if (actor == Mira)
            {
                ok &= Expect(town.SNO == WorldSno.trout_town && player.HaveFollower(Haedrig), "Haedrig follows in town");
            }
            for (int i = 0; i < count; i++)
                new DeathPayload(new PowerContext { User = player, World = town }, DamageType.Physical,
                    town.SpawnMonster(actor, player.Position)).Apply();
            ok &= Expect(game.CurrentStep == step, $"{actor} kills in {town.SNO} leave step {step} unchanged (now {game.CurrentStep})");
            if (actor == Mira)
            {
                if (game.CurrentStep == step) game.QuestManager.Advance();
                ok &= Expect(game.CurrentStep == 45 && !player.HaveFollower(Haedrig), "Step 45 dismisses Haedrig outside the cellar");
            }
            return ok;
        }
    }
}
