using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// A door whose marker names the quest steps it stands open in (MarkerKeys.OpenQuestRange): shut before them, open from the
// first one on, whoever opened it or nobody, and open for a hero who resumes the game in them without having opened it.
internal static class OpenDoorChecks
{
    sealed record Row(int Act, int Quest, int Before, int Inside, WorldSno World, ActorSno Door, int LaterQuest = 0, int LaterStep = 0, int QuestBefore = 0);

    static readonly Row[] Doors =
    {
        new(0, 87700, -1, 0, WorldSno.trout_town, ActorSno._trout_newtristram_gate_town, 72095, 28),
        new(0, 72221, 35, 25, WorldSno.trout_town, ActorSno._trout_newtristram_gate_town_nw, 73236, 34),
        new(0, 72546, 36, 10, WorldSno.trout_town, ActorSno._trout_highlands_goatmen_chokepoint_gate, 72801, 1),
        new(0, 72546, 34, 43, WorldSno.a1dun_leor_manor, ActorSno._a1dun_leor_manor_deathofcain_door, 72801, 1),
        new(0, 72801, 19, 36, WorldSno.trdun_jail_level01, ActorSno._a1dun_leor_jail_door_a_exit, 136656, -1),
        new(0, 72738, 99, 103, WorldSno.trdun_cave_nephalem_03, ActorSno._a1dun_caves_drownedtemple_walldoor, 73236, 34),
        new(100, 57335, 34, 40, WorldSno.caout_town, ActorSno._caout_oasis_aqd_door, 57337, -1),
        new(100, 57335, 54, 56, WorldSno.a2dun_aqd_special_01, ActorSno._a2dun_aqd_special_01_waterfall, 57337, -1),
        new(200, 93684, 26, 18, WorldSno.a3dun_rmpt_level01, ActorSno._a3dun_rmpt_frozendoor_a_startdisabled, 101758, 1, QuestBefore: 93595),
        new(200, 101750, 1, 17, WorldSno.a3_battlefields_02, ActorSno._a3_battlefield_siegebreakergate_a, 101758, 1),
        new(200, 101750, 17, 0, WorldSno.a3dun_crater_st_level04b, ActorSno._a3dun_crater_st_demon_chainpylon_fire_mistressofpain, 101758, 1),
        new(300, 114901, 7, 20, WorldSno.a4dun_spire_diabloentrance, ActorSno._a4dun_spire_sigil_door_tyrael, 114901, 17),
        new(400, 284683, 30, 32, WorldSno.x1_westm_deathorb_gideonscourt, ActorSno._x1_westm_door_gate, 285098, 1),
    };

    public static bool Run(Options o)
    {
        var ok = true;
        foreach (var row in Doors)
        {
            Console.WriteLine($"-- {row.Door}");
            if (row.Inside != 0)
            {
                ok &= Shut(o, row);
                ok &= Resumed(o, row, row.Quest, row.Inside);
            }
            ok &= Resumed(o, row, row.LaterQuest, row.LaterStep);
        }
        return ok & AqueductsTakeHimIn(o);
    }

    static Session Start(Options o, int act, int quest, int step)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"od{Guid.NewGuid():N}"), act: act, quest: quest, step: step, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        return s;
    }

    static Door[] Placed(World world, ActorSno sno) => world.GetAllDoors(sno).Where(d => d.Visible && d.Tags?.ContainsKey(MarkerKeys.OpenQuestRange) == true).ToArray();

    static string Seen(Door[] doors) => $"{doors.Length} there, {doors.Count(d => d.isOpened)} open";

    static bool Shut(Options o, Row row)
    {
        var quest = row.QuestBefore != 0 ? row.QuestBefore : row.Quest;
        using var s = Start(o, row.Act, quest, row.Before);
        var doors = Placed(s.Game.GetWorld(row.World), row.Door);
        var ok = Expect(doors.Length > 0 && doors.All(d => !d.isOpened && d.CollFlags != 0), $"{quest}/{row.Before}: {row.Door} is shut ({Seen(doors)})");
        lock (s.Game.UpdateLock)
            for (var i = 0; i < 5 && !(s.Game.CurrentQuest == row.Quest && s.Game.CurrentStep == row.Inside); i++) s.Game.QuestManager.Advance();
        var open = s.WaitUntil(() => doors.All(d => d.isOpened && d.CollFlags == 0), TimeSpan.FromSeconds(3));
        return ok & Expect(open, $"{row.Quest}/{row.Inside} begins: {row.Door} opens ({Seen(doors)}, now {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
    }

    static bool Resumed(Options o, Row row, int quest, int step)
    {
        using var s = Start(o, row.Act, quest, step);
        var doors = Placed(s.Game.GetWorld(row.World), row.Door);
        return Expect(doors.Length > 0 && doors.All(d => d.isOpened && d.CollFlags == 0), $"resumed at {quest}/{step}: {row.Door} is open ({Seen(doors)})");
    }

    // The way into the aqueducts stands behind its door, and a shut door refuses the click on the portal.
    static bool AqueductsTakeHimIn(Options o)
    {
        using var s = Start(o, 100, 57335, 56);
        var oasis = s.Game.GetWorld(WorldSno.caout_town);
        var bot = s.Bot0;
        var door = Placed(oasis, ActorSno._caout_oasis_aqd_door).First();
        var portal = oasis.Actors.Values.OfType<Portal>().Where(p => p.Destination?.WorldSNO == (int)WorldSno.a2dun_aqd_special_01)
            .MinBy(p => PowerMath.Distance2D(p.Position, door.Position));
        lock (s.Game.UpdateLock)
        {
            if (bot.Player.World == oasis) bot.Player.Teleport(portal.Position);
            else bot.Player.ChangeWorld(oasis, portal.Position);
        }
        s.WaitUntil(() => bot.Player.World == oasis && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        if (bot.Player.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => portal.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(10));
        bot.Use(30022, portal);
        return Expect(s.WaitUntil(() => bot.Player.World.SNO == WorldSno.a2dun_aqd_special_01, TimeSpan.FromSeconds(10)),
            $"resumed at 57335/56: the portal behind the aqueduct door takes the hero in ({bot.Player.World.SNO})");
    }
}
