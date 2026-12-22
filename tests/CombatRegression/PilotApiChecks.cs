using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.REST;

// The pilot API the scenario harness drives (tools/d3 in the d3offline workspace): its event trace, its argument
// lookups and its refusals. The tick-driven actions themselves run in HeadlessPlay and on test stacks.
static class PilotApiChecks
{
    static (Player Player, Actor Target) Arena()
    {
        var (world, player) = TargetingChecks.Fixture();
        var target = TargetingChecks.Target(world, 42, new Vector3D(10, 20, 3));
        foreach (var a in new Actor[] { player, target })
            TargetingChecks.SetField(a, "<ActorSNO>k__BackingField", new SNOHandle(0));
        return (player, target);
    }

    public static void Run(Action<string, Action> check)
    {
        PilotTrace.Enabled = true;
        check("pilot trace: events come back in order, filtered by kind, hero and power", () =>
        {
            PilotTrace.Clear();
            var (_, player) = TargetingChecks.Fixture();
            var since = PilotTrace.Last;
            PilotTrace.Add(player, "cast", new() { ["power"] = 377450 });
            PilotTrace.Add(player, "proj", new() { ["power"] = 377450 });
            PilotTrace.Add(player, "cast", new() { ["power"] = 1 });
            var casts = PilotTrace.Query(since, null, new HashSet<string> { "cast" }, null, 0).Events;
            if (casts.Count != 2 || casts[0].Seq >= casts[1].Seq) throw new Exception($"expected 2 casts in order, got {casts.Count}");
            if (PilotTrace.Query(since, null, null, 377450, 0).Events.Count != 2) throw new Exception("power filter");
            if (PilotTrace.Query(since, "someone else", null, null, 0).Events.Count != 0) throw new Exception("hero filter");
            var (all, next, dropped) = PilotTrace.Query(since, null, null, null, 0);
            if (all.Count != 3 || next != PilotTrace.Last || dropped) throw new Exception("cursor");
        });
        check("pilot trace: a full ring drops the oldest events and says so", () =>
        {
            PilotTrace.Clear();
            var (_, player) = TargetingChecks.Fixture();
            var since = PilotTrace.Last;
            for (var i = 0; i < PilotTrace.Capacity + 5; i++) PilotTrace.Add(player, "res", new());
            var (events, _, dropped) = PilotTrace.Query(since, null, null, null, 0, int.MaxValue);
            if (!dropped || events.Count != PilotTrace.Capacity) throw new Exception($"dropped={dropped} count={events.Count}");
            PilotTrace.Clear();
        });
        check("pilot trace: a long poll wakes on the first matching event, not at its deadline", () =>
        {
            var (_, player) = TargetingChecks.Fixture();
            var since = PilotTrace.Last;
            var clock = Stopwatch.StartNew();
            var poll = Task.Run(() => PilotTrace.Query(since, null, new HashSet<string> { "world" }, null, 5000));
            Task.Delay(150).Wait();
            PilotTrace.Add(player, "cast", new());
            PilotTrace.Add(player, "world", new() { ["to"] = "x1_tristram_adventure_mode_hub" });
            var got = poll.Result.Events;
            if (got.Count != 1 || got[0].Kind != "world") throw new Exception("wrong events");
            if (clock.ElapsedMilliseconds > 2000) throw new Exception($"woke after {clock.ElapsedMilliseconds} ms");
            if (PilotTrace.Query(PilotTrace.Last, null, null, null, 200).Events.Count != 0) throw new Exception("empty poll returned events");
        });
        check("pilot trace: an accepted cast is recorded with its power and target", () =>
        {
            var (player, target) = Arena();
            var since = PilotTrace.Last;
            TargetingChecks.WithProbe(() =>
            {
                if (!new PowerManager().RunPower(player, 0, 42)) throw new Exception("cast rejected");
            });
            var cast = PilotTrace.Query(since, null, new HashSet<string> { "cast" }, null, 0).Events.Single();
            if ((int)cast.Data["power"] != 0 || (uint?)cast.Data["target"] != target.GlobalID) throw new Exception("wrong cast data");
        });
        check("pilot trace: a hit for no damage is not counted as a hit", () =>
        {
            var (player, target) = Arena();
            var since = PilotTrace.Last;
            PilotTrace.OnHit(player, target, 377450, 0f, "Hit");
            PilotTrace.OnHit(player, target, 377450, 12f, "Hit");
            var outcomes = PilotTrace.Query(since, null, new HashSet<string> { "hit" }, null, 0).Events.Select(e => (string)e.Data["outcome"]);
            if (string.Join(",", outcomes) != "NoDamage,Hit") throw new Exception(string.Join(",", outcomes));
        });
        check("pilot API: interact refuses what the real client could not click, and says why", () =>
        {
            var (world, player) = TargetingChecks.Fixture();
            var portal = TargetingChecks.Target(world, 42, new Vector3D(5, 0, 0));
            string Why() => PilotActions.WhyNotClickable(player, portal, 15f) ?? "clickable";
            if (!Why().Contains("Visible = false")) throw new Exception(Why());
            TargetingChecks.SetField(portal, "<Visible>k__BackingField", true);
            if (!Why().Contains("never revealed")) throw new Exception(Why());
            player.RevealedObjects[42] = 7;
            if (Why() != "clickable") throw new Exception(Why());
            var click = PilotActions.Click(player, portal, -1);
            if (click.Consumer != Consumers.Player || click.TargetID != 7) throw new Exception($"click routes to {click.Consumer}, target {click.TargetID}");
            if (PilotActions.AssignSkill(0, -1, 0).Consumer != Consumers.Player) throw new Exception("skill assignment has no consumer");
            portal.Position = new Vector3D(50, 0, 0);
            if (!Why().Contains("tp actor=42")) throw new Exception(Why());
        });
        check("pilot API: waypoint finds the map index by level area, index or world name, refuses unused slots; the trip reaches the player", () =>
        {
            var rows = new List<Dictionary<string, object>>
            {
                new() { ["index"] = 0, ["world"] = "x1_tristram_adventure_mode_hub", ["la"] = 332339 },
                new() { ["index"] = 1, ["world"] = "trout_town", ["la"] = 19952 },
                new() { ["index"] = 2, ["world"] = "trout_town", ["la"] = 19953 },
                new() { ["index"] = 3, ["world"] = "__NONE", ["la"] = -1 },
            };
            int At(string to) => PilotActions.WaypointIndex(rows, to);
            if (At("19953") != 2 || At("1") != 1 || At("TROUT_TOWN") != 1 || At("x1_tristram_adventure_mode_hub") != 0)
                throw new Exception($"{At("19953")} {At("1")} {At("TROUT_TOWN")}");
            try { At("trout"); throw new Exception("no failure"); }
            catch (PilotActions.Failure f) when (f.Hint.Contains("trout_town")) { }
            foreach (var unused in new[] { "3", "-1", "__NONE" })
                try { At(unused); throw new Exception($"{unused}: no failure for an unused slot"); }
                catch (PilotActions.Failure) { }
            var trip = PilotActions.WaypointTrip(2);
            if (trip.Consumer != Consumers.Player || trip.nWaypoint != 2) throw new Exception($"trip routes to {trip.Consumer}, waypoint {trip.nWaypoint}");
        });
        check("fixed attributes: adding one twice replaces it, and it survives a reset like a loading screen's", () =>
        {
            var (_, player) = TargetingChecks.Fixture();
            for (var i = 0; i < 2; i++)
                player.Attributes.FixedMap.Add(FixedAttribute.Invulnerable, a => a[GameAttributes.Invulnerable] = true);
            player.Attributes[GameAttributes.Invulnerable] = false;
            player.Attributes.BroadcastChangedIfRevealed();
            if (!player.Attributes[GameAttributes.Invulnerable]) throw new Exception("the fixed value was not re-applied");
        });
        check("pilot API: invulnerable=1 sent twice keeps the hero invulnerable", () =>
        {
            var (_, player) = TargetingChecks.Fixture();
            PilotActions.SetInvulnerable(player, true);
            PilotActions.SetInvulnerable(player, true);
            player.Attributes[GameAttributes.Invulnerable] = false;
            player.Attributes.BroadcastChangedIfRevealed();
            if (!player.Attributes[GameAttributes.Invulnerable]) throw new Exception("the second call turned it off");
            PilotActions.SetInvulnerable(player, false);
            if (player.Attributes[GameAttributes.Invulnerable]) throw new Exception("off did not turn it off");
        });
        check("pilot API: a level up the server cannot do is refused, not looped on under the game lock", () =>
        {
            var (_, player) = TargetingChecks.Fixture();
            string Refusal(int level)
            {
                try { PilotActions.LevelUp(player, level); return "accepted"; }
                catch (PilotActions.Failure f) { return f.Message; }
            }
            if (!Refusal(71).Contains("above 70")) throw new Exception(Refusal(71));
            player.Dead = true;
            if (!Refusal(70).Contains("dead")) throw new Exception(Refusal(70));
        });
        check("pilot API: powers resolve by name, and an unknown name gets suggestions", () =>
        {
            if (PilotActions.PowerArg("EvasiveFire") != 377450 || PilotActions.PowerArg("evasivefire") != 377450 || PilotActions.PowerArg("377450") != 377450)
                throw new Exception("EvasiveFire did not resolve to 377450");
            try { PilotActions.PowerArg("Evasive"); throw new Exception("no failure"); }
            catch (PilotActions.Failure f) when (f.Hint.Contains("EvasiveFire")) { }
        });
        check("pilot API: errors are JSON with ok=false and a hint", () =>
        {
            var doc = JsonDocument.Parse(PilotActions.Handle("tp", new Dictionary<string, string> { ["name"] = "Nobody" })).RootElement;
            if (doc.GetProperty("ok").GetBoolean() || !doc.GetProperty("error").GetString()!.Contains("Nobody") || doc.GetProperty("hint").GetString() is not { Length: > 0 })
                throw new Exception(doc.ToString());
            var events = JsonDocument.Parse(PilotDebug.Handle($"{PilotDebug.Route}/events?since=0&kind=nothing")).RootElement;
            if (!events.GetProperty("ok").GetBoolean() || events.GetProperty("count").GetInt32() != 0) throw new Exception(events.ToString());
        });
        PilotTrace.Enabled = false;
    }
}
