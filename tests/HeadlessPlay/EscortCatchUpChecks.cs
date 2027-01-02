using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;

namespace HeadlessPlay;

// #400: a hero who outran their companion lost them for the rest of the way, in every act.
internal static class EscortCatchUpChecks
{
    const float RunLength = 400f, LongestGap = 110f;
    // With enemies about, a companion this close stays where it is.
    const float Regroup = 21f;

    public static bool Run(Options o)
    {
        var was = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var toons = HostSetup.EnsureToons(o, 1, $"esc{Guid.NewGuid():N}"[..20]);
            var ok = true;
            // Every companion the campaign gives the hero: where Lorath was lost, and the open country of Act I for all.
            foreach (var (act, worlds, escorts) in new[]
                     {
                         (400, new[] { WorldSno.x1_fortress_level_02, WorldSno.x1_fortress_level_01, WorldSno.x1_bog_01, WorldSno.x1_catacombs_level02 }, new[] { ActorSno._x1_npc_lorathnahr }),
                         (0, new[] { WorldSno.trout_town }, new[]
                         {
                             ActorSno._leah, ActorSno._leah_adriacellar, ActorSno._pt_blacksmith_nonvendor, ActorSno._templarnpc_imprisoned,
                             ActorSno._scoundrelnpc, ActorSno._enchantressnpc, ActorSno._a2c2poltahr, ActorSno._intro_jeweler, ActorSno._adria,
                             ActorSno._caldeumpoor_male_f_ambient, ActorSno._pt_mystic_novendor_nonglobalfollower, ActorSno._x1_npc_lorathnahr,
                         }),
                     })
            {
                using var s = new Session(o, toons, act: act);
                s.JoinAll(TimeSpan.FromSeconds(90));
                // Act V's levels are laid out at random: the first with a long straight will do.
                World world = null;
                (Vector3D From, Vector3D To)? found = null;
                foreach (var candidate in worlds)
                    if ((found = LongRun(world = s.Game.GetWorld(candidate))) != null) break;
                if (found is not { } run)
                {
                    ok = Scenarios.Expect(false, $"one of {string.Join(", ", worlds)} has a straight walk of {RunLength} units");
                    continue;
                }
                foreach (var escort in escorts) ok &= KeepsUp(s, world, run.From, run.To, escort);
                if (world.SNO == WorldSno.trout_town) ok &= ShortAndLongTeleport(s, world, run.From, run.To);
                var findings = PlaythroughWatch.Findings(s.Game)
                    .Where(f => f.Rule is "npc-jump" or "npc-off-navmesh" or "npc-inside-hero").ToList();
                ok &= Scenarios.Expect(findings.Count == 0, $"{world.SNO}: the detectors find no jump or wall-clipping ({string.Join("; ", findings)})");
            }
            return ok;
        }
        finally { PilotTrace.Enabled = was; }
    }

    static bool KeepsUp(Session s, World world, Vector3D from, Vector3D to, ActorSno sno)
    {
        var player = s.Bot0.Player;
        Minion escort;
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            player.ArriveAt(world, new Vector3D(from));
            player.AddFollower(world.SpawnMonster(sno, from));
            escort = world.GetActorsBySNO(sno).OfType<Minion>().Single();
        }
        var ok = Scenarios.Expect(s.WaitUntil(() => player.World == world && escort.IsRevealedToPlayer(player), TimeSpan.FromSeconds(10)),
            $"{sno} follows the hero in {world.SNO}");
        ok &= HurriesAroundCorners(s, escort);

        // Faster than any companion runs, as with a movement skill.
        var longest = 0f;
        var hidden = 0;
        var steps = (int)(RunLength / 14f);
        for (var i = 1; i <= steps; i++)
        {
            s.Bot0.MoveTo(MovementHelpers.OnGround(world, Vector(from, to, (float)i / steps)));
            for (var wait = 0; wait < 4; wait++)
            {
                Thread.Sleep(50);
                longest = Math.Max(longest, MovementHelpers.GetDistance(player.Position, escort.Position));
                if (!escort.IsRevealedToPlayer(player)) hidden++;
            }
        }
        var ran = MovementHelpers.GetDistance(from, player.Position);
        ok &= Scenarios.Expect(ran > RunLength - 20f && longest < LongestGap && hidden == 0,
            $"{sno} keeps up with a hero running {ran:0} units (at most {longest:0} behind, unseen in {hidden} samples)");
        var joined = s.WaitUntil(() => MovementHelpers.GetDistance(player.Position, escort.Position) < Regroup, TimeSpan.FromSeconds(4));
        ok &= Scenarios.Expect(joined && MovementHelpers.IsWalkableLine(world, escort.Position, escort.Position),
            $"{sno} is with the hero at the end ({MovementHelpers.GetDistance(player.Position, escort.Position):0} away)");
        lock (s.Game.UpdateLock) player.DestroyFollower(sno);
        return ok;
    }

    // A companion left behind runs, in legs the client walks, and never faster than a run.
    static bool HurriesAroundCorners(Session s, Minion escort)
    {
        var player = s.Bot0.Player;
        var world = escort.World;
        Vector3D away = null;
        lock (s.Game.UpdateLock)
        {
            escort.Brain.DeActivate();
            foreach (var turn in Enumerable.Range(0, 8))
            {
                var angle = turn * MathF.PI / 4f;
                var spot = new Vector3D(player.Position.X + MathF.Cos(angle) * 30f, player.Position.Y + MathF.Sin(angle) * 30f, player.Position.Z);
                if (world.Nav.LineClear(player.Position, spot, 1f)) { away = world.Nav.OnGround(spot); break; }
            }
            if (away != null) escort.Locomotor.Go(away, 0.5f, scripted: true);
        }
        if (away == null) return Scenarios.Expect(false, $"{escort.SNO}: open ground 30 units from the hero");
        s.WaitUntil(() => !escort.Walking, TimeSpan.FromSeconds(5));
        var mark = s.Bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock) escort.Brain.Activate();
        s.WaitUntil(() => MovementHelpers.GetDistance(escort.Position, player.Position) < 9f, TimeSpan.FromSeconds(6));
        var legs = s.Bot0.Client.MessagesAfter(mark).OfType<ACDTranslateNormalMessage>()
            .Where(m => escort.TryGetDynamicID(player, out var id) && m.ActorId == id && m.MovementSpeed > 0f).ToList();
        var fastest = legs.Select(m => m.MovementSpeed ?? 0f).DefaultIfEmpty(0f).Max();
        return Scenarios.Expect(legs.Count > 0 && fastest >= Locomotor.RunSpeed && fastest < Locomotor.RunSpeed * 2f,
            $"{escort.SNO} runs back to the hero from 30 units ({legs.Count} legs, fastest {fastest:0.00})");
    }

    // A short same-world hero teleport across open ground leaves the quest companion walking instead of snapping it.
    static bool ShortAndLongTeleport(Session s, World world, Vector3D from, Vector3D to)
    {
        var player = s.Bot0.Player;
        var near = MovementHelpers.OnGround(world, Vector(from, to, 15f / RunLength));
        var far = MovementHelpers.OnGround(world, Vector(from, to, 80f / RunLength));
        Minion escort;
        Vector3D beforeShort, afterShort, afterLong;
        lock (s.Game.UpdateLock)
        {
            player.ArriveAt(world, new Vector3D(from));
            player.AddFollower(world.SpawnMonster(ActorSno._leah, from));
            escort = world.GetActorsBySNO(ActorSno._leah).OfType<Minion>().Single();
            beforeShort = new Vector3D(escort.Position);
            player.Teleport(near);
            afterShort = new Vector3D(escort.Position);
            player.Teleport(far);
            afterLong = new Vector3D(escort.Position);
            player.DestroyFollower(ActorSno._leah);
        }
        return Scenarios.Expect(MovementHelpers.GetDistance(beforeShort, afterShort) < 1f,
                   $"short teleport leaves {ActorSno._leah} walking instead of snapping ({MovementHelpers.GetDistance(beforeShort, afterShort):0.0}u)")
               & Scenarios.Expect(MovementHelpers.GetDistance(afterLong, far) is > 1.5f and < 10f,
                   $"long teleport moves {ActorSno._leah} beside the hero ({MovementHelpers.GetDistance(afterLong, far):0.0}u away)");
    }

    static Vector3D Vector(Vector3D from, Vector3D to, float t) =>
        new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Z + (to.Z - from.Z) * t);

    static (Vector3D From, Vector3D To)? LongRun(World world)
    {
        foreach (var scene in world.Scenes.Values.OrderBy(scene => scene.GlobalID))
            for (var x = 10f; x < scene.Size.Width; x += 10f)
                for (var y = 10f; y < scene.Size.Height; y += 10f)
                {
                    var from = new Vector3D(scene.Position.X + x, scene.Position.Y + y, scene.Position.Z);
                    if (!MovementHelpers.IsWalkableLine(world, from, from)) continue;
                    from = MovementHelpers.OnGround(world, from);
                    for (var turn = 0; turn < 16; turn++)
                    {
                        var angle = turn * MathF.PI / 8f;
                        var to = new Vector3D(from.X + MathF.Cos(angle) * RunLength, from.Y + MathF.Sin(angle) * RunLength, from.Z);
                        if (MovementHelpers.IsWalkableLine(world, from, to)) return (from, MovementHelpers.OnGround(world, to));
                    }
                }
        return null;
    }
}
