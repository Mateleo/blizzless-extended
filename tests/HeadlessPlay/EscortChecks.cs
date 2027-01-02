using System.Text.Json;
using DiIiS_NA.REST;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Pet;

namespace HeadlessPlay;

internal static class EscortChecks
{
    public static bool Adria(Options options)
    {
        var toons = HostSetup.EnsureToons(options, 2);
        var ok = true;
        foreach (var (quest, step, range) in new[] { (93595, 8, 231026), (101758, 10, 231027) })
        {
            using var s = new Session(options, toons, act: 200, quest: quest, step: step);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var world = s.Game.GetWorld(WorldSno.a3dun_keep_hub_inn);
            var variants = world.GetActorsBySNO(ActorSno._adria);
            var expected = variants.Single(a => a._questRange?.Header.SNOId == range);
            var marks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            lock (s.Game.UpdateLock)
                foreach (var b in s.Bots)
                    b.Player.ChangeWorld(world, new Vector3D(expected.Position));
            foreach (var b in s.Bots)
                ok &= Scenarios.Expect(s.WaitUntil(() => expected.TryGetDynamicID(b.Player, out var id) &&
                    b.Client.MessagesAfter(marks[b]).OfType<ACDEnterKnownMessage>().Any(m =>
                        m.ActorID == id && m.ActorSNOId == (int)ActorSno._adria), TimeSpan.FromSeconds(5)) &&
                    variants.Count(a => a.IsRevealedToPlayer(b.Player)) == 1,
                    $"{quest}/{step}: {b.Name} received just the active Adria");
            var visible = variants.Where(a => a.Visible && !a.Hidden).ToArray();
            ok &= Scenarios.Expect(s.Game.CurrentQuest == quest && s.Game.CurrentStep == step &&
                variants.Count >= 2 && visible.Length == 1 && visible[0]._questRange?.Header.SNOId == range,
                $"{quest}/{step}: only Adria range {range} is visible in the armory " +
                $"(visible ranges: {string.Join(", ", visible.Select(a => a._questRange?.Header.SNOId))})");
        }
        return ok;
    }

    public static bool Run(Options options)
    {
        var toons = HostSetup.EnsureToons(options, 2);
        var ok = true;
        foreach (var act in new[] { 0, 100, 200, 300, 400 })
        {
            using var s = new Session(options, toons, act: act, deferCampaignTrace: true);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var owner = s.Bot0.Player;
            var world = owner.World;
            var source = world.Actors.Values.OfType<InteractiveNPC>()
                .Where(a => a.Visible && !a.Hidden && s.Bots.All(b => a.IsRevealedToPlayer(b.Player)))
                .OrderBy(a => a.GlobalID).FirstOrDefault();
            if (source == null)
            {
                source = new InteractiveNPC(world, ActorSno._tyrael_act3, new TagMap());
                lock (s.Game.UpdateLock) source.EnterWorld(owner.Position);
            }
            if (!Scenarios.Expect(s.WaitUntil(() => s.Bots.All(b => source.IsRevealedToPlayer(b.Player)),
                TimeSpan.FromSeconds(4)), $"{act}/{world.SNO}: shared NPC for escort test"))
            {
                ok = false;
                continue;
            }
            var before = s.Bots.ToDictionary(b => b, b => (mark: b.Client.MarkInbox(), id: source.DynamicID(b.Player)));
            lock (s.Game.UpdateLock) owner.AddFollower(source);
            var followers = world.GetActorsBySNO(source.SNO).OfType<Minion>()
                .Where(m => m.QuestFollower && m.Master == owner).ToArray();
            if (!Scenarios.Expect(followers.Length == 1, $"{act}: exactly one {source.SNO} escort"))
            {
                ok = false;
                continue;
            }
            var escort = followers[0];
            foreach (var b in s.Bots)
            {
                var (mark, id) = before[b];
                ok &= Scenarios.Expect(s.WaitUntil(() => !source.IsRevealedToPlayer(b.Player) &&
                    b.Client.MessagesAfter(mark).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == id) &&
                    escort.TryGetDynamicID(b.Player, out var pet) &&
                    b.Client.MessagesAfter(mark).OfType<PetMessage>().Any(m => m.PetId == pet && m.Type == 24),
                    TimeSpan.FromSeconds(4)), $"{act}/{b.Name}: replaced {source.SNO} on wire");
                using var snapshot = JsonDocument.Parse(PilotDebug.Handle(
                    $"{PilotDebug.Route}?campaign=1&name={Uri.EscapeDataString(b.Name)}"));
                var actors = snapshot.RootElement.GetProperty("actors").EnumerateArray();
                ok &= Scenarios.Expect(actors.Any(a => a.GetProperty("id").GetUInt32() == escort.GlobalID &&
                    a.GetProperty("escort").GetBoolean() && a.GetProperty("known").GetBoolean() &&
                    a.GetProperty("dynamicId").GetUInt32() == escort.DynamicID(b.Player)) &&
                    !actors.Any(a => a.GetProperty("id").GetUInt32() == source.GlobalID && a.GetProperty("known").GetBoolean()),
                    $"{act}/{b.Name}: pilot snapshot agrees with the client");
            }
            // A blink leaves the escort walking after the hero, a longer jump brings them along; neither announces them again.
            var tpMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            lock (s.Game.UpdateLock) owner.Teleport(new Vector3D(owner.Position));
            Thread.Sleep(500);
            foreach (var b in s.Bots)
                ok &= Scenarios.Expect(escort.IsRevealedToPlayer(b.Player) && !b.Client.MessagesAfter(tpMarks[b]).OfType<PetMessage>().Any(),
                    $"{act}/{b.Name}: a blink leaves {source.SNO} and the portrait alone");
            tpMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            lock (s.Game.UpdateLock)
            {
                var spot = new Vector3D(owner.Position);
                owner.Teleport(new Vector3D(spot.X + 40f, spot.Y, spot.Z));
                owner.Teleport(spot);
            }
            foreach (var b in s.Bots)
                ok &= Scenarios.Expect(s.WaitUntil(() => escort.TryGetDynamicID(b.Player, out var pet) &&
                    b.Client.MessagesAfter(tpMarks[b]).OfType<PetMessage>().Any(m => m.PetId == pet && m.Type == 27),
                    TimeSpan.FromSeconds(4)) &&
                    !b.Client.MessagesAfter(tpMarks[b]).OfType<PetMessage>().Any(m => m.Type == 24),
                    $"{act}/{b.Name}: a jump keeps {source.SNO} portrait without re-announcing");

            if (act == 0)
            {
                var inn = s.Game.GetWorld(WorldSno.trout_tristram_inn);
                var innPos = inn.StartingPoints.First().Position;
                var returnPos = new Vector3D(owner.Position);
                var cwMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
                lock (s.Game.UpdateLock)
                    foreach (var b in s.Bots)
                        b.Player.ChangeWorld(inn, new Vector3D(innPos));
                foreach (var b in s.Bots)
                    ok &= Scenarios.Expect(s.WaitUntil(() => escort.World == inn &&
                        escort.TryGetDynamicID(b.Player, out var pet) &&
                        b.Client.MessagesAfter(cwMarks[b]).OfType<PetMessage>().Any(m => m.PetId == pet && m.Type == 27),
                        TimeSpan.FromSeconds(5)) &&
                        !b.Client.MessagesAfter(cwMarks[b]).OfType<PetMessage>().Any(m => m.Type == 24),
                        $"{act}/{b.Name}: world change keeps {source.SNO} portrait without re-announcing");

                var backMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
                lock (s.Game.UpdateLock)
                    foreach (var b in s.Bots)
                        b.Player.ChangeWorld(world, new Vector3D(returnPos));
                foreach (var b in s.Bots)
                    ok &= Scenarios.Expect(s.WaitUntil(() => escort.World == world &&
                        escort.TryGetDynamicID(b.Player, out var pet) &&
                        b.Client.MessagesAfter(backMarks[b]).OfType<PetMessage>().Any(m => m.PetId == pet && m.Type == 27),
                        TimeSpan.FromSeconds(5)) &&
                        !b.Client.MessagesAfter(backMarks[b]).OfType<PetMessage>().Any(m => m.Type == 24),
                        $"{act}/{b.Name}: return world change keeps {source.SNO} portrait without re-announcing");
            }

            var uniqueMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            lock (s.Game.UpdateLock) s.Game.QuestProgress.AddUniqueFollower(world, source.SNO);
            ok &= Scenarios.Expect(world.GetActorsBySNO(source.SNO).OfType<Minion>()
                .Count(m => m.QuestFollower && m.Master == owner) == 1 &&
                escort.World == world &&
                s.Bots.All(b => !b.Client.MessagesAfter(uniqueMarks[b]).OfType<PetMessage>().Any(m => m.Type == 24)),
                $"{act}: AddUniqueFollower keeps existing {source.SNO} without re-announcing");

            var ids = s.Bots.ToDictionary(b => b, b => escort.TryGetDynamicID(b.Player, out var id) ? id : 0);
            var start = new Vector3D(owner.Position.X + 55, owner.Position.Y, owner.Position.Z);
            var catchUp = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            // Reproduce a lost combat target while both clients are stationary.
            // A stale attack must not prevent the follower from rejoining its owner.
            lock (s.Game.UpdateLock)
            {
                escort.Brain.DeActivate();
                MovementAudit.Stage(escort, new Vector3D(start));
                var attack = new PowerAction(escort, 30592, owner);
                attack.Start(s.Game.TickCounter);
                ok &= Scenarios.Expect(attack.Done, $"{act}: out-of-range escort attack released");
                s.StartCampaignTrace();
                escort.Brain.Activate();
            }
            ok &= Scenarios.Expect(s.WaitUntil(() => MovementHelpers.GetDistance(owner.Position, escort.Position) < 15,
                TimeSpan.FromSeconds(5)), $"{act}: escort caught up after losing target");
            foreach (var b in s.Bots)
            {
                var previous = start;
                var longest = 0f;
                foreach (var move in b.Client.MessagesAfter(catchUp[b]).OfType<ACDTranslateNormalMessage>())
                {
                    if (move.ActorId != ids[b] || move.Position == null) continue;
                    longest = Math.Max(longest, MovementHelpers.GetDistance(previous, move.Position));
                    previous = move.Position;
                    if (MovementHelpers.GetDistance(previous, owner.Position) < 15) break;
                }
                ok &= Scenarios.Expect(longest > 0 && longest <= SceneScript.MaxClientStep + 0.1f &&
                    MovementHelpers.GetDistance(previous, owner.Position) < 15,
                    $"{act}/{b.Name}: catch-up packets reach owner in short legs (longest {longest:0.0})");
            }
            var destroyMarks = s.Bots.ToDictionary(b => b, b => b.Client.MarkInbox());
            lock (s.Game.UpdateLock) owner.DestroyFollower(source.SNO);
            foreach (var b in s.Bots)
                ok &= Scenarios.Expect(s.WaitUntil(() => ids[b] != 0 &&
                    b.Client.MessagesAfter(destroyMarks[b]).OfType<PetDetachMessage>().Any(m => m.PetId == ids[b]) &&
                    b.Client.MessagesAfter(destroyMarks[b]).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == ids[b]),
                    TimeSpan.FromSeconds(3)), $"{act}/{b.Name}: detached and removed {source.SNO}");
        }
        return ok;
    }
}
