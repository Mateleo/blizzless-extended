using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;

namespace HeadlessPlay;

/// <summary>
/// Westmarch's iron gates can't be clicked on the client: only an encounter script opens them, and the server runs
/// none of those. A rift floor must show them open (#160), or the client stops the hero at a gate the server's
/// navmesh walks through. The gate in Gideon's Court belongs to an Act V quest step and stays shut until then.
/// </summary>
internal static class WestmarchGateChecks
{
    static readonly WorldSno[] Floors = { WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_westmarch_large, WorldSno.x1_lr_tileset_westmarchfire,
        WorldSno.x1_lr_tileset_westmarchfire_large };

    static readonly System.Reflection.FieldInfo UpdateLock = typeof(DiIiS_NA.GameServer.GSSystem.GameSystem.Game)
        .GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    public static bool Run(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"wg{Guid.NewGuid():N}");
        var ok = true;
        bool gateSeen = false, soulSeen = false;
        for (var attempt = 1; attempt <= 12 && !(gateSeen && soulSeen); attempt++)
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            if (attempt == 1) ok &= QuestGateStaysShut(s);
            foreach (var floor in Floors)
            {
                var w = s.Game.GetWorld(floor);
                if (w == null) continue;
                // One gate of each kind not checked yet
                foreach (var gate in w.Actors.Values.OfType<Door>().Where(d =>
                             (d.SNO == ActorSno._x1_westm_door_gate && !gateSeen) || (d.SNO == ActorSno._x1_westm_door_gate_soul && !soulSeen))
                             .GroupBy(d => d.SNO).Select(g => g.First()).ToArray())
                {
                    if (gate.SNO == ActorSno._x1_westm_door_gate) gateSeen = true; else soulSeen = true;
                    ok &= ShownOpen(s, w, gate);
                }
            }
        }
        ok &= Scenarios.Expect(gateSeen && soulSeen, $"rift floors with both kinds of gate were generated (gate {gateSeen}, soul gate {soulSeen})");
        return ok;
    }

    static bool ShownOpen(Session s, World w, Door gate)
    {
        var bot = s.Bots[0];
        var near = w.NearestWalkable(gate.Position.X, gate.Position.Y, 6f, 20f) ?? gate.Position;
        var mark = bot.Client.MarkInbox();
        lock (UpdateLock.GetValue(s.Game)!)
            if (bot.Player.World == w) bot.Player.Teleport(near); else bot.Player.ChangeWorld(w, near);
        var revealed = s.WaitUntil(() => bot.Player.World == w && !bot.Player.BetweenWorlds && gate.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(10));
        if (!Scenarios.Expect(revealed, $"{w.SNO}: {gate.SNO} at {gate.Position} is revealed")) return false;
        gate.TryGetDynamicID(bot.Player, out var id);
        s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<SetIdleAnimationMessage>().Any(m => m.ActorID == id), TimeSpan.FromSeconds(2));
        var messages = bot.Client.MessagesAfter(mark).ToArray();
        var collision = messages.OfType<ACDCollFlagsMessage>().LastOrDefault(m => m.ActorID == id)?.CollFlags;
        var idle = messages.OfType<SetIdleAnimationMessage>().LastOrDefault(m => m.ActorID == id)?.AnimationSNO;
        return Scenarios.Expect(gate.isOpened && gate.Attributes[GameAttributes.Gizmo_State] == 1, $"{w.SNO}: {gate.SNO} starts open") &
               Scenarios.Expect(collision == 0, $"{w.SNO}: the client is told {gate.SNO} doesn't block (collision flags {collision})") &
               Scenarios.Expect(idle == AnimationSetKeys.Open.ID, $"{w.SNO}: the client is told to show {gate.SNO} open (idle animation {idle})");
    }

    static bool QuestGateStaysShut(Session s)
    {
        var gate = s.Game.GetWorld(WorldSno.x1_westm_deathorb_gideonscourt)?.GetAllDoors(ActorSno._x1_westm_door_gate).FirstOrDefault();
        return Scenarios.Expect(gate is { isOpened: false } && gate.CollFlags != 0, "Gideon's Court: the quest's gate starts shut");
    }
}
