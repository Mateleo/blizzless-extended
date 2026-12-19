using System.Text.Json;
using NavCellFlags = DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.REST;

namespace HeadlessPlay;

/// <summary>
/// The pilot endpoint's reach=1 on every rift tileset: monsters come ordered by walking distance over the navmesh,
/// each walk is at least the straight line, the nearest one has a route, a bot walks to it, and a monster placed
/// where no walk gets (outside the navmesh) is reported unreachable instead of being the next target. Every tile of
/// the layout with walkable ground is walked to from the start (#189).
/// </summary>
internal static class PilotReachChecks
{
    static readonly WorldSno[] Maps =
    {
        WorldSno.x1_lr_tileset_westmarch, WorldSno.x1_lr_tileset_fortress_large, WorldSno.x1_lr_tileset_zoltruins,
        WorldSno.x1_lr_tileset_hexmaze, WorldSno.x1_lr_tileset_icecave, WorldSno.x1_lr_tileset_crypt,
        WorldSno.x1_lr_tileset_corruptspire,
    };

    static readonly System.Reflection.FieldInfo UpdateLock = typeof(Game)
        .GetField("_updateLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

    static JsonElement Pilot(Bot bot, string query) =>
        JsonDocument.Parse(PilotDebug.Handle($"{PilotDebug.Route}?name={bot.Name}&{query}")).RootElement;

    /// <summary>A spot inside the world's scenes with no walkable cell within <paramref name="clear"/> of it.</summary>
    static Vector3D Unwalkable(World world, Vector3D from, float clear)
    {
        bool Walk(float x, float y) => world.CheckLocationForFlag(new Vector3D(x, y, 0), NavCellFlags.AllowWalk);
        foreach (var scene in world.Scenes.Values.OrderBy(sc => DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement.MovementHelpers
                     .GetDistance(sc.Position, from)))
        {
            var b = scene.Bounds;
            for (var x = b.Left + clear; x < b.Right - clear; x += 2.5f)
                for (var y = b.Top + clear; y < b.Bottom - clear; y += 2.5f)
                {
                    var free = true;
                    for (var dx = -clear; dx <= clear && free; dx += 2.5f)
                        for (var dy = -clear; dy <= clear && free; dy += 2.5f)
                            free = !Walk(x + dx, y + dy);
                    if (free) return new Vector3D(x, y, from.Z);
                }
        }
        return null;
    }

    /// <summary>
    /// Top-level tiles of the world's layout that have walkable ground but none a walk from the flood's start reaches:
    /// hexmaze edges used to grow branches from their closed side, so each such floor had tiles (and monsters, often
    /// the exit) cut off (#189).
    /// </summary>
    static string[] CutOffTiles(World world, Dictionary<(int X, int Y), int> flood)
    {
        var cut = new List<string>();
        foreach (var sc in world.Scenes.Values.Where(sc => sc.Parent == null))
        {
            var b = sc.Bounds;
            bool walkable = false, reached = false;
            for (var x = (int)MathF.Floor(b.Left / 2.5f); x * 2.5f < b.Right && !reached; x++)
                for (var y = (int)MathF.Floor(b.Top / 2.5f); y * 2.5f < b.Bottom && !reached; y++)
                    if (flood.ContainsKey((x, y))) reached = true;
                    else if (!walkable) walkable = world.CheckLocationForFlag(new Vector3D(x * 2.5f + 1.25f, y * 2.5f + 1.25f, 0), NavCellFlags.AllowWalk);
            if (walkable && !reached) cut.Add($"{sc.SceneSNO.Name} at {sc.Position.X:0},{sc.Position.Y:0}");
        }
        return cut.ToArray();
    }

    public static bool Run(Options o)
    {
        var ok = true;
        var toons = HostSetup.EnsureToons(o, 1, $"pr{Guid.NewGuid():N}");
        var only = System.Environment.GetEnvironmentVariable("PILOTREACH_MAPS");
        foreach (var first in Maps.Where(m => string.IsNullOrEmpty(only) || only.Split(',').Any(x => m.ToString().Contains(x))))
        {
            using var s = new Session(o, toons, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bots[0];
            Player.NextRiftFirstFloor = first;
            bot.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
            if (!Scenarios.Expect(s.WaitUntil(() => s.Game.WorldOfPortalNephalem == first, TimeSpan.FromSeconds(20)),
                    $"{first}: the rift opened on it"))
            {
                ok = false;
                continue;
            }
            var world = s.Game.GetWorld(first);
            s.WaitUntil(() => s.Game.ActiveNephalemPortal, TimeSpan.FromSeconds(20)); // the portal opens 3.5 s later
            lock (UpdateLock.GetValue(s.Game)!)
                bot.Player.ChangeWorld(world, world.GetStartingPointById(Player.RiftEntryPoint(world)));
            s.WaitUntil(() => bot.Player.World == world && !bot.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
            Thread.Sleep(1500);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var state = Pilot(bot, "mr=5000&reach=1");
            var ms = watch.ElapsedMilliseconds;
            var rift = state.GetProperty("rift");
            ok &= Scenarios.Expect(rift.GetProperty("open").GetBoolean() && !rift.GetProperty("guardian").GetBoolean(),
                $"{first}: the state shows the open rift ({rift})");
            var reach = state.GetProperty("reach");
            int cells = reach.GetProperty("cells").GetInt32(), total = reach.GetProperty("monsters").GetInt32(),
                unreachable = reach.GetProperty("unreachable").GetInt32();
            Log.Info($"   {first}: {cells} cells flooded in {ms} ms, {total} monsters, {unreachable} unreachable");
            var monsters = state.GetProperty("monsters").EnumerateArray().ToArray();
            if (System.Environment.GetEnvironmentVariable("PILOTREACH_DIAG") == "1")
            {
                var flat = PilotDebug.Flood(world, bot.Player.Position, PilotDebug.FloodBudget, 1e9f);
                var ms_ = world.Actors.Values.OfType<Monster>().Where(m => !m.Dead).ToArray();
                Log.Info($"   diag: no height limit floods {flat.Count} cells, reaches {ms_.Count(m => PilotDebug.WalkDistance(world, flat, m.Position) != null)} of {ms_.Length}");
                var fl = PilotDebug.Flood(world, bot.Player.Position, PilotDebug.FloodBudget);
                foreach (var m in ms_.Where(m => PilotDebug.WalkDistance(world, fl, m.Position) == null).Take(30))
                {
                    var c = ((int)MathF.Floor(m.Position.X / 2.5f), (int)MathF.Floor(m.Position.Y / 2.5f));
                    var nearest = fl.Keys.Select(k => MathF.Sqrt((k.X - c.Item1) * (k.X - c.Item1) + (k.Y - c.Item2) * (k.Y - c.Item2)) * 2.5f).Min();
                    var walkable = world.CheckLocationForFlag(m.Position, NavCellFlags.AllowWalk);
                    var ground = world.GetZForLocation(m.Position, float.NaN);
                    Log.Info($"   diag: unreachable {m.SNO} at {m.Position} walkable {walkable} ground {ground} nearest flooded {nearest:0.0} scene {world.Scenes.Values.FirstOrDefault(sc => sc.Bounds.Contains(m.Position.X, m.Position.Y))?.SceneSNO.Name}");
                }
            }
            ok &= Scenarios.Expect(cells > 2000 && ms < 3000, $"{first}: the flood covers the floor quickly ({cells} cells, {ms} ms)");
            var cut = CutOffTiles(world, PilotDebug.Flood(world, bot.Player.Position, PilotDebug.FloodBudget));
            ok &= Scenarios.Expect(cut.Length == 0,
                $"{first}: every tile with walkable ground is walked to from the start ({cut.Length} cut off: {string.Join(", ", cut.Take(8))})");
            ok &= Scenarios.Expect(total > unreachable && unreachable * 2 < total,
                $"{first}: most monsters can be walked to ({total - unreachable} of {total})");
            float? Pd(JsonElement m) => m.GetProperty("pd").ValueKind == JsonValueKind.Null ? null : m.GetProperty("pd").GetSingle();
            var order = monsters.Select(Pd).ToArray();
            var sorted = order.Zip(order.Skip(1)).All(p => p.First == null ? p.Second == null : p.Second == null || p.First <= p.Second);
            ok &= Scenarios.Expect(sorted, $"{first}: monsters ordered by walking distance, unreachable last");
            var shortcut = monsters.Where(m => Pd(m) is { } pd && pd < m.GetProperty("d").GetSingle() - 6f).ToArray();
            ok &= Scenarios.Expect(shortcut.Length == 0, $"{first}: no walk is shorter than the straight line ({shortcut.Length})");
            if (monsters.Length == 0 || Pd(monsters[0]) == null) continue;

            // The nearest by walk (25 or more away) has a route, and the bot gets there along the navmesh
            // (one standing next to the hero would put the hero inside the blocked ring below)
            var target = monsters.FirstOrDefault(m => Pd(m) is > 25f);
            if (target.ValueKind != JsonValueKind.Object) target = monsters[0];
            var id = target.GetProperty("id").GetUInt32();
            var route = Pilot(bot, $"actor={id}&near=8");
            ok &= Scenarios.Expect(route.GetProperty("path").ValueKind == JsonValueKind.Array,
                $"{first}: a route leads to the nearest monster by walk ({target.GetProperty("sno")}, {Pd(target)} walk, {target.GetProperty("d")} straight)");
            // A spot the script reports it can't pass (block=X:Y:R) is walked around: a ring around the monster cuts it off
            var block = $"{target.GetProperty("x").GetSingle().ToString(System.Globalization.CultureInfo.InvariantCulture)}:" +
                        $"{target.GetProperty("y").GetSingle().ToString(System.Globalization.CultureInfo.InvariantCulture)}:10";
            var blocked = Pilot(bot, $"mr=5000&reach=1&block={block}");
            // (unreachable monsters come after the 25 listed: count them)
            var stillListed = blocked.GetProperty("monsters").EnumerateArray().Any(m => m.GetProperty("id").GetUInt32() == id && Pd(m) != null);
            var cutOff = blocked.GetProperty("reach").GetProperty("unreachable").GetInt32() - unreachable;
            ok &= Scenarios.Expect(!stillListed && cutOff >= 1 &&
                    Pilot(bot, $"actor={id}&near=8&block={block}").GetProperty("path").ValueKind == JsonValueKind.Null,
                $"{first}: blocking the ground around it (block={block}) leaves it unreachable ({cutOff} cut off), with no route");
            if (world.Actors.TryGetValue(id, out var actor))
            {
                var walked = CampaignNavigation.ApproachWithRecovery(s, bot, actor.Position, 12f, out var why);
                ok &= Scenarios.Expect(walked, $"{first}: bot walked to it ({why ?? "ok"})");
            }

            // A monster where no walk gets is listed as unreachable
            var spot = Unwalkable(world, bot.Player.Position, 10f);
            if (!Scenarios.Expect(spot != null, $"{first}: found a spot off the navmesh")) { ok = false; continue; }
            Actor stray;
            lock (UpdateLock.GetValue(s.Game)!)
            {
                // A spawn is moved onto walkable ground and its brain walks it about: put it back and keep it there
                stray = world.SpawnMonster(ActorSno._zombieskinny_a, spot);
                (stray as Living)?.Brain?.Kill();
                if (stray != null) stray.Position = spot;
            }
            Thread.Sleep(300);
            var after = Pilot(bot, "mr=5000&reach=1");
            var flood = PilotDebug.Flood(world, bot.Player.Position, PilotDebug.FloodBudget);
            var walk = stray == null ? null : PilotDebug.WalkDistance(world, flood, stray.Position);
            var nowUnreachable = after.GetProperty("reach").GetProperty("unreachable").GetInt32();
            ok &= Scenarios.Expect(stray != null && walk == null && nowUnreachable >= unreachable + 1,
                $"{first}: a monster off the navmesh at {spot.X:0},{spot.Y:0} is reported unreachable " +
                $"(at {stray?.Position}, walk {walk}, {unreachable} -> {nowUnreachable} unreachable, " +
                $"visible {stray?.Visible}, dead {stray?.Dead})");
            ok &= Scenarios.Expect(stray == null || after.GetProperty("monsters").EnumerateArray()
                    .TakeWhile(m => Pd(m) != null).All(m => m.GetProperty("id").GetUInt32() != stray.GlobalID),
                $"{first}: it is not among the reachable targets");
        }
        return ok;
    }
}
