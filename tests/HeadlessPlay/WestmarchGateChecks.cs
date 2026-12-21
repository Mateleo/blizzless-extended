using MarkerType = DiIiS_NA.Core.MPQ.FileFormats.MarkerType;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;

namespace HeadlessPlay;

internal static class WestmarchGateChecks
{
    static readonly WorldSno[] Floors = { WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_westmarch_large, WorldSno.x1_lr_tileset_westmarchfire,
        WorldSno.x1_lr_tileset_westmarchfire_large };


    // The rift floors roll their gates at random, and a soul gate can stay out of a dozen generations: a kind no floor rolled
    // is placed on a floor from its own scene marker, so both kinds are checked on every run.
    public static bool Run(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"wg{Guid.NewGuid():N}");
        var ok = true;
        using (var s = new Session(o, toons, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            ok &= QuestGate(s, open: true, "in Adventure Mode");
            var floors = Floors.Select(f => s.Game.GetWorld(f)).Where(w => w != null).ToArray();
            ok &= Scenarios.Expect(floors.Length > 0, $"rift floors were generated ({floors.Length})");
            foreach (var sno in new[] { ActorSno._x1_westm_door_gate, ActorSno._x1_westm_door_gate_soul })
            {
                var (w, gate) = floors.SelectMany(f => f.Actors.Values.OfType<Door>().Where(d => d.SNO == sno).Select(d => (f, d))).FirstOrDefault();
                var placed = gate == null && floors.Length > 0;
                if (placed) (w, gate) = (floors[0], Place(s, floors[0], sno));
                ok &= Scenarios.Expect(gate != null, $"{sno}: {(placed ? "placed from its scene marker" : "generated on a rift floor")}") &&
                      ShownOpen(s, w, gate);
                if (placed) lock (s.Game.UpdateLock) gate?.Destroy();
            }
        }
        using (var campaign = new Session(o, toons, act: 400, level: 60))
        {
            campaign.JoinAll(TimeSpan.FromSeconds(90));
            ok &= QuestGate(campaign, open: false, "at the start of the Act V campaign");
        }
        return ok;
    }

    static Door Place(Session s, World w, ActorSno sno)
    {
        var marker = Scene.PreCachedMarkers.Values.SelectMany(m => m).FirstOrDefault(m => m.Type == MarkerType.Actor && m.SNOHandle.Id == (int)sno &&
            !m.TagMap.ContainsKey(MarkerKeys.OpenQuestRange));   // a rift-floor gate, not a quest's
        if (marker == null) return null;
        var spot = w.StartingPoints.FirstOrDefault()?.Position ?? w.Actors.Values.FirstOrDefault()?.Position;
        if (spot == null) return null;
        lock (s.Game.UpdateLock)
        {
            var gate = (Door)ActorFactory.Create(w, sno, marker.TagMap);
            gate.EnterWorld(w.NearestWalkable(spot.X + 12f, spot.Y, 0f, 20f) ?? spot);
            return gate;
        }
    }

    static bool ShownOpen(Session s, World w, Door gate)
    {
        var bot = s.Bots[0];
        var near = w.NearestWalkable(gate.Position.X, gate.Position.Y, 6f, 20f) ?? gate.Position;
        // Out of the floor first, so the gate's reveal (and its collision flags) comes after the inbox mark.
        if (bot.Player.World == w)
        {
            var town = s.Game.StartingWorld;
            lock (s.Game.UpdateLock) bot.Player.ChangeWorld(town, town.StartingPoints.First().Position);
            s.WaitUntil(() => bot.Player.World == town && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
        }
        var mark = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
            bot.Player.ChangeWorld(w, near);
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

    // Its OpenQuestRange A5_Westm_DeathOrbA_GateOpen (343330) runs from X1_WestmHub_Survivor_Rescue step 32 to the end:
    // shut until the campaign gets there (ActV opens it), open in Adventure Mode, which comes after the campaign.
    static bool QuestGate(Session s, bool open, string when)
    {
        var gate = s.Game.GetWorld(WorldSno.x1_westm_deathorb_gideonscourt)?.GetAllDoors(ActorSno._x1_westm_door_gate).FirstOrDefault();
        return Scenarios.Expect(gate != null && gate.isOpened == open && (gate.CollFlags == 0) == open,
            $"Gideon's Court: the quest's gate starts {(open ? "open" : "shut")} {when}");
    }
}
