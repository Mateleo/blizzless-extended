using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

internal static class DifficultyChecks
{
    static GameBalance Table(int id) => (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][id].Data;
    static readonly int[] Rates = { 15, 18, 21, 25, 31, 37, 44, 53, 64, 75, 90, 115, 125, 150, 190, 212, 225, 275, 305, 350 };

    public static bool Run(Options o)
    {
        var heroes = HostSetup.EnsureToons(o, 1, $"diff{Guid.NewGuid():N}");
        var ok = Scenarios.Expect(heroes[0].HighestUnlockedDifficulty.Value == 9, "Torment VI before level 70");
        using (var setup = new Session(o, heroes, act: 3000, difficulty: 9))
        {
            setup.JoinAll(TimeSpan.FromSeconds(90));
            setup.Bot0.Client.Send(new RaiseGameDifficulty());
            ok &= Scenarios.Expect(!setup.WaitUntil(() => setup.Game.Difficulty > 9, TimeSpan.FromMilliseconds(500)),
                "raising past Torment VI refused before 70");
            EndgameChecks.LevelTo(setup.Bot0.Player, 70);
            ok &= Scenarios.Expect(heroes[0].HighestUnlockedDifficulty.Value == 19, "Torment XVI at 70");
        }
        for (var d = 0; d < 20; d++)
        {
            using var s = new Session(o, heroes, act: 3000, difficulty: d);
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= Check(s, d);
            if (d != 3) continue;
            foreach (var target in new[] { 4, 3 })
            {
                var client = s.Bot0.Client;
                var mark = client.MarkInbox();
                if (target == 4) client.Send(new RaiseGameDifficulty());
                else client.Send(new LowGameDifficulty());
                ok &= Scenarios.Expect(s.WaitUntil(() => client.MessagesAfter(mark).OfType<HandicapMessage>().Any(m => m.Difficulty == target),
                    TimeSpan.FromSeconds(4)), $"difficulty confirmation reports {target}");
                ok &= Check(s, target);
            }
        }
        return ok;
    }

    static bool Check(Session s, int d)
    {
        var row = Table(256027).HandicapLevelTables[d + 1];
        var hp = d == 0 ? 1f : row.HPMod;
        var damage = d == 0 ? 1f : row.DmgMod;
        var game = s.Game;
        var p = s.Bot0.Player;
        var mods = GameModsConfig.Instance.Rate;
        var ok = Scenarios.Expect(p.Level == 70 && game.Difficulty == d && mods.HealthByDifficulty[d] == 1 && mods.GetDamageByDifficulty(d) == 1
            && game.HpModifier == hp && game.DmgModifier == damage && game.XpModifier == 1 + row.XPMod && game.GoldModifier == 1 + row.GoldMod,
            $"difficulty {d}: HP x{game.HpModifier}, damage x{game.DmgModifier}, XP x{game.XpModifier}, gold x{game.GoldModifier}");
        // Torment XVI as players know it: 7,000% more gold and 17,000% more experience.
        if (d == 19) ok &= Scenarios.Expect(row.GoldMod == 70 && row.XPMod == 170, $"Torment XVI: gold +{row.GoldMod:P0}, XP +{row.XPMod:P0}");
        var mob = new Monster(p.World, ActorSno._zombie_a, new TagMap());
        mob.EnterWorld(p.Position);
        var level = Table(19760).MonsterLevel[70];
        var roll = mob.Attributes[GameAttributes.Hitpoints_Max] / (hp * mob.HpMultiplier);
        var ratio = mob.Attributes[GameAttributes.Damage_Weapon_Min, 0] / (level.Dmg * mob.DmgMultiplier * damage);
        ok &= Scenarios.Expect(mob.Attributes[GameAttributes.Level] == 70 && roll >= level.HPMin * .9999f &&
            roll <= (level.HPMin + level.HPDelta) * 1.0001f && Math.Abs(ratio - 1) < .001,
            $"new zombie HP roll {roll}, damage level adjustment {ratio}");
        mob.Destroy();
        var pool = ItemGenerator.LegendaryPool(70, null, p.Toon.Class, torment: d >= 4);
        var breaths = Enumerable.Range(0, 100).Sum(r => LootManager.DeathsBreathCount(70, d, r));
        return ok & Scenarios.Expect(pool.Any(i => (i.Flags & 0x100000) != 0) == (d >= 4) &&
            LootManager.DeathsBreathCount(60, d, 0) == 0 && breaths == Rates[d],
            $"difficulty {d}: {pool.Count} legendaries, {breaths} Death's Breaths per 100 elite rolls");
    }
}
