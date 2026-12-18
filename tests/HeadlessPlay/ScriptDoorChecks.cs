using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;

namespace HeadlessPlay;

/// <summary>
/// Doors the client can't click must not be shown shut where nothing will open them: the server's navmesh walks
/// through them, so only the client would stop the hero (#188). Each door is spawned next to the hero from one of its
/// markers in the game data, as loading its scene does (some of those scenes turn up rarely or never in a layout).
/// </summary>
internal static class ScriptDoorChecks
{
    // (door, whether the marker used says it starts operated)
    static readonly (ActorSno Door, bool Operated)[] Open =
    {
        (ActorSno._trdun_cath_gate_d_udderchaos, true),
        (ActorSno._a2dun_zolt_sandbridgebase, true),
        (ActorSno._x1_westm_bridge_scoundrel, true),
        (ActorSno._x1_keep_door_irongate_a_scoundrelentrance, true),
        (ActorSno._x1_bog_wickerman_barricade, true),
        (ActorSno._p4_ruins_frost_door_raising, true),
        (ActorSno._trout_graveyard_gates_non_op, true),
        (ActorSno._a3dun_crater_st_demon_chainpylon_fire_azmodan, true),
        (ActorSno._a3dun_crater_st_demon_chainpylon_fire_mistressofpain, true),
        (ActorSno._a4dun_diablo_bone_gate, true),
        (ActorSno._trdun_cath_gate_b_skeletonking, true),
        // Only an encounter the server doesn't run would open these.
        (ActorSno._p43_ad_westm_door_giant_lowering, false),
        (ActorSno._x1_fortress_crystal_prison_shield, false),
    };

    static readonly (ActorSno Door, bool Operated, string Why)[] Shut =
    {
        (ActorSno._a4dun_diablo_bone_gate, false, "Diablo's arena has a gate that doesn't start open"),
        (ActorSno._trout_graveyard_gates_non_op, false, "its marker doesn't say it starts open"),
        (ActorSno._cemetary_gate_trout_wilderness_no_lock, false, "a quest opens it"),
        (ActorSno._trdun_cath_gate_d, false, "the hero can click it"),
    };

    static readonly System.Reflection.FieldInfo UpdateLock = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game)
        .GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    public static bool Run(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sd{Guid.NewGuid():N}"), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = true;
        foreach (var (sno, operated) in Open)
            ok &= ShownOpen(s, sno, operated);
        foreach (var (sno, operated, why) in Shut)
        {
            var (door, _) = Spawn(s, sno, operated);
            ok &= Scenarios.Expect(door is { isOpened: false } && door.CollFlags != 0, $"{sno} stays shut: {why}");
            Remove(s, door);
        }
        return ok;
    }

    static bool ShownOpen(Session s, ActorSno sno, bool operated)
    {
        var (door, mark) = Spawn(s, sno, operated);
        if (!Scenarios.Expect(door != null, $"{sno} has a marker (starts operated: {operated})")) return false;
        var bot = s.Bots[0];
        uint id = 0;
        s.WaitUntil(() => door.TryGetDynamicID(bot.Player, out id) &&
                          bot.Client.MessagesAfter(mark).OfType<SetIdleAnimationMessage>().Any(m => m.ActorID == id), TimeSpan.FromSeconds(5));
        var messages = bot.Client.MessagesAfter(mark).ToArray();
        var collision = messages.OfType<ACDCollFlagsMessage>().LastOrDefault(m => m.ActorID == id)?.CollFlags;
        var idle = messages.OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.AnimationSNO;
        var ok = Scenarios.Expect(door.isOpened && collision == 0 && idle == AnimationSetKeys.Open.ID,
            $"{sno}: the client is shown it open (opened {door.isOpened}, collision flags {collision}, idle animation {idle})");

        // A quest step that still opens it must not make the client play the opening again from shut.
        var opened = bot.Client.MarkInbox();
        lock (UpdateLock.GetValue(s.Game)!)
            door.Open();
        Thread.Sleep(200);
        ok &= Scenarios.Expect(!bot.Client.MessagesAfter(opened).OfType<PlayAnimationMessage>().Any(m => m.ActorID == id),
            $"{sno}: opening it again plays nothing");
        Remove(s, door);
        return ok;
    }

    static (Door Door, GameMessage Mark) Spawn(Session s, ActorSno sno, bool operated)
    {
        var marker = Scene.PreCachedMarkers.Values.SelectMany(m => m).FirstOrDefault(m =>
            m.Type == MarkerType.Actor && m.SNOHandle.Id == (int)sno &&
            (m.TagMap.ContainsKey(MarkerKeys.StartsOperated) && m.TagMap[MarkerKeys.StartsOperated] == 1) == operated);
        if (marker == null) return (null, null);
        var bot = s.Bots[0];
        var mark = bot.Client.MarkInbox();
        lock (UpdateLock.GetValue(s.Game)!)
        {
            var door = (Door)ActorFactory.Create(bot.Player.World, sno, marker.TagMap);
            door.EnterWorld(bot.Player.Position);
            return (door, mark);
        }
    }

    static void Remove(Session s, Door door)
    {
        lock (UpdateLock.GetValue(s.Game)!)
            door?.Destroy();
    }
}
