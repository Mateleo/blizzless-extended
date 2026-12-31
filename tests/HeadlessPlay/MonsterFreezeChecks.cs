using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using static HeadlessPlay.Scenarios;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace HeadlessPlay;

// Non-boss monsters must not freeze in PowerAction when their target is beyond 30 units:
// an attack without a reachable target ends for every actor type, a walk that stops out of
// range does not start FastAttack, ranged attackers fire at 30-40 u, stationary monsters do
// not freeze or burn cooldowns out of range, and Nigel's wave charges into the Old Mill yard.
internal static class MonsterFreezeChecks
{
    const int BrokenBlade = 72738;
    const int OldMillScene = 78212;
    const int MeleePower = 30592;
    const int GraveRobberThrow = 30258;
    const int RangedProjectile = 30334;
    const int SummonFleshPitFlyers = 117580;

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        PowerActionAndWalkMechanism(o) &
        NigelsGangReachesOldMillYard(o);

    static void Kill(Session s, World world, params Actor[] actors)
    {
        var player = s.Bot0.Player;
        lock (s.Game.UpdateLock)
        {
            foreach (var actor in actors)
            {
                if (actor == null || actor.Dead) continue;
                var attack = new AttackPayload(new PowerContext { World = world, User = player, PowerSNO = MeleePower })
                {
                    Targets = new TargetList { Actors = { actor } }
                };
                attack.AddDamage(1e15f, 0f, DamageType.Physical);
                new HitPayload(attack, false, actor).Apply();
            }
        }
        s.WaitUntil(() => actors.All(a => a == null || a.Dead), TimeSpan.FromSeconds(5));
    }

    static bool PowerActionAndWalkMechanism(Options o)
    {
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"mfrz{Guid.NewGuid():N}"[..20]),
                act: 200, level: 70, mode: Game.Mode.Bounties);
            s.JoinAll(TimeSpan.FromSeconds(90));

            // Azmodan's arena is flat and open once we pick a walkable spot away from Azmodan's pit.
            var arena = s.Game.GetWorld(WorldSno.a3dun_azmodan_arena);
            Vector3D center;
            lock (s.Game.UpdateLock)
            {
                var azmodan = arena.GetActorsBySNO(ActorSno._azmodan).First().Position;
                center = Enumerable.Range(0, 2000)
                    .Select(i => new Vector3D(azmodan.X + MathF.Sqrt(i) * 2f * MathF.Cos(i * 2.4f), azmodan.Y + MathF.Sqrt(i) * 2f * MathF.Sin(i * 2.4f), azmodan.Z))
                    .First(at => EliteAffixChecks.OpenAround(arena, at, 25f));
                foreach (var m in arena.Actors.Values.OfType<Monster>().ToList()) m.Destroy();
            }
            var player = s.Bot0.Player;
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.ChangeWorld(arena, center);
            }
            s.Bot0.CompleteLoad();
            if (!Expect(s.WaitUntil(() => s.Bot0.InWorld && player.World == arena, TimeSpan.FromSeconds(20)),
                    "entered Azmodan's arena"))
                return false;

            var ok = true;

            // 1. Plain Monster and Unique given PowerAction targets beyond 30 u (and beyond power range) must end immediately.
            Monster plain, unique, noTarget;
            lock (s.Game.UpdateLock)
            {
                plain = (Monster)arena.SpawnMonster(ActorSno._graverobber_b, new Vector3D(center.X + 45f, center.Y, center.Z));
                unique = (Monster)arena.SpawnMonster(ActorSno._graverobber_c_nigel, new Vector3D(center.X - 65f, center.Y, center.Z));
                noTarget = (Monster)arena.SpawnMonster(ActorSno._zombie_a, new Vector3D(center.X, center.Y + 45f, center.Z));
                plain.Brain.DeActivate();
                unique.Brain.DeActivate();
                noTarget.Brain.DeActivate();
                var tick = s.Game.TickCounter;
                var a1 = new PowerAction(plain, MeleePower, player);
                a1.Start(tick);
                plain.Brain.CurrentAction = a1.Done ? null : a1;
                var a2 = new PowerAction(unique, GraveRobberThrow, player);
                a2.Start(tick);
                unique.Brain.CurrentAction = a2.Done ? null : a2;
                var a3 = new PowerAction(noTarget, MeleePower, null);
                a3.Start(tick);
                noTarget.Brain.CurrentAction = a3.Done ? null : a3;
            }
            ok &= Expect(plain.Brain.CurrentAction == null,
                $"plain Monster ends PowerAction when melee target is 45 u away (action={plain.Brain.CurrentAction?.GetType().Name ?? "null"})");
            ok &= Expect(unique.Brain.CurrentAction == null,
                $"Unique ends PowerAction when ranged target is 65 u away (action={unique.Brain.CurrentAction?.GetType().Name ?? "null"})");
            ok &= Expect(noTarget.Brain.CurrentAction == null,
                $"plain Monster ends PowerAction when target is null and hero is 45 u away (action={noTarget.Brain.CurrentAction?.GetType().Name ?? "null"})");

            lock (s.Game.UpdateLock)
            {
                plain.Destroy();
                unique.Destroy();
                noTarget.Destroy();
            }

            // 2. Ranged Monster at 34 u (> 30 u, < 35 u + Ax2) executes its ranged attack instead of freezing,
            // and one at 50 u (> attack range, < LookupRange) walks closer and fires.
            var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
            Monster archer;
            lock (s.Game.UpdateLock)
            {
                archer = (Monster)arena.SpawnMonster(ActorSno._skeletonarcher_a, new Vector3D(center.X + 34f, center.Y, center.Z));
            }
            var archerBrain = (MonsterBrain)archer.Brain;
            var archerHit = s.WaitUntil(() =>
                PilotTrace.Query(since, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 1000)
                    .Events.Any(e => (string)e.Data["dir"] == "in" && (int)e.Data["power"] == RangedProjectile),
                TimeSpan.FromSeconds(10));
            ok &= Expect(archerHit,
                $"ranged Monster at 34 u fires and hits the hero instead of freezing (action={archerBrain.CurrentAction?.GetType().Name ?? "null"}, dist={PowerMath.Distance2D(archer.Position, player.Position):0.0}u)");
            lock (s.Game.UpdateLock) archer.Destroy();

            var (_, sinceFar, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
            Monster farArcher;
            lock (s.Game.UpdateLock)
            {
                farArcher = (Monster)arena.SpawnMonster(ActorSno._skeletonarcher_a, new Vector3D(center.X + 50f, center.Y, center.Z));
            }
            var farArcherHit = s.WaitUntil(() =>
                PilotTrace.Query(sinceFar, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 1000)
                    .Events.Any(e => (string)e.Data["dir"] == "in" && (int)e.Data["power"] == RangedProjectile),
                TimeSpan.FromSeconds(12));
            ok &= Expect(farArcherHit && PowerMath.Distance2D(farArcher.Position, player.Position) < 40f,
                $"ranged Monster at 50 u walks into range and hits the hero (dist={PowerMath.Distance2D(farArcher.Position, player.Position):0.0}u)");
            lock (s.Game.UpdateLock) farArcher.Destroy();

            // 3. MoveToTargetWithPathfindAction stopping because no player is within chase range must NOT start FastAttack.
            Monster walker;
            var farPos = new Vector3D(center.X + 150f, center.Y, center.Z);
            lock (s.Game.UpdateLock)
            {
                player.Teleport(farPos);
                walker = (Monster)arena.SpawnMonster(ActorSno._graverobber_b, new Vector3D(center));
                walker.Brain.CurrentAction = new MoveToTargetWithPathfindAction(walker, player, 12f, MeleePower);
            }
            // Drive the monster's brain past its 30-tick step even though the hero is beyond the 100 u world update radius.
            var walkEnded = s.WaitUntil(() =>
            {
                lock (s.Game.UpdateLock)
                {
                    walker.Brain.Update(s.Game.TickCounter);
                    return walker.Brain.CurrentAction is not MoveToTargetWithPathfindAction;
                }
            }, TimeSpan.FromSeconds(5));
            ok &= Expect(walkEnded && walker.Brain.CurrentAction == null,
                $"walk stopping with no player near does not start FastAttack/PowerAction (action={walker.Brain.CurrentAction?.GetType().Name ?? "null"}, dist={PowerMath.Distance2D(walker.Position, player.Position):0.0}u, nearPlayers={walker.GetObjectsInRange<DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player>(100f).Count})");
            lock (s.Game.UpdateLock)
            {
                walker.Destroy();
                player.Teleport(new Vector3D(center));
            }

            // An ordinary monster 80 u away waits where it stands, without an action, and comes once the hero is within 60 u;
            // one that was hit comes from there at once.
            Monster idle, provoked;
            Vector3D idleFrom, provokedFrom;
            lock (s.Game.UpdateLock)
            {
                idle = (Monster)arena.SpawnMonster(ActorSno._graverobber_b, new Vector3D(center.X + 80f, center.Y, center.Z));
                provoked = (Monster)arena.SpawnMonster(ActorSno._graverobber_b, new Vector3D(center.X, center.Y + 80f, center.Z));
                ((MonsterBrain)provoked.Brain).AttackedBy = player;
                idleFrom = new Vector3D(idle.Position);
                provokedFrom = new Vector3D(provoked.Position);
            }
            ok &= Expect(s.WaitUntil(() => PowerMath.Distance2D(provoked.Position, provokedFrom) > 15f, TimeSpan.FromSeconds(8)),
                $"a monster that was hit comes from 80 u (moved {PowerMath.Distance2D(provoked.Position, provokedFrom):0.0}u)");
            ok &= Expect(idle.Brain.CurrentAction == null && PowerMath.Distance2D(idle.Position, idleFrom) < 1f,
                $"an ordinary monster 80 u away waits where it stands (action={idle.Brain.CurrentAction?.GetType().Name ?? "null"}, moved {PowerMath.Distance2D(idle.Position, idleFrom):0.0}u)");
            lock (s.Game.UpdateLock) player.Teleport(new Vector3D(center.X + 30f, center.Y, center.Z));
            ok &= Expect(s.WaitUntil(() => PowerMath.Distance2D(idle.Position, idleFrom) > 15f, TimeSpan.FromSeconds(8)),
                $"it comes once the hero is 50 u away (moved {PowerMath.Distance2D(idle.Position, idleFrom):0.0}u)");
            lock (s.Game.UpdateLock)
            {
                idle.Destroy();
                provoked.Destroy();
                player.Teleport(new Vector3D(center));
            }

            // 4. Stationary monster (WalkSpeed == 0, power 117580 AttackRadius=60) with hero at 80 u does not freeze in
            // PowerAction or burn its cooldown, and casts once the hero walks within range (50 u).
            Monster nest;
            lock (s.Game.UpdateLock)
            {
                nest = (Monster)arena.SpawnMonster(ActorSno._fleshpitflyerspawner_a, new Vector3D(center.X + 80f, center.Y, center.Z));
            }
            Thread.Sleep(2500);
            var nestBrain = (MonsterBrain)nest.Brain;
            var nestStuckOrBurned = nestBrain.CurrentAction is PowerAction ||
                (nestBrain.PresetPowers.TryGetValue(SummonFleshPitFlyers, out var ncd) && ncd.CooldownTimer != null);
            ok &= Expect(!nestStuckOrBurned,
                $"stationary monster at 80 u neither freezes in PowerAction nor burns cooldown (action={nestBrain.CurrentAction?.GetType().Name ?? "null"}, dist={PowerMath.Distance2D(nest.Position, player.Position):0.0}u)");
            lock (s.Game.UpdateLock) player.Teleport(new Vector3D(center.X + 30f, center.Y, center.Z));
            var nestCast = s.WaitUntil(() =>
                nestBrain.PresetPowers.TryGetValue(SummonFleshPitFlyers, out var cd2) && cd2.CooldownTimer != null,
                TimeSpan.FromSeconds(6));
            ok &= Expect(nestCast, "stationary monster casts once hero enters range (50 u)");
            lock (s.Game.UpdateLock) nest.Destroy();

            return ok;
        }
        finally
        {
            PilotTrace.Enabled = traced;
        }
    }

    static bool NigelsGangReachesOldMillYard(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"nigl{Guid.NewGuid():N}"[..20]),
            act: 0, quest: BrokenBlade, step: 92, level: 18);
        s.JoinAll(TimeSpan.FromSeconds(90));

        var town = s.Game.GetWorld(WorldSno.trout_town);
        var player = s.Bot0.Player;
        var mill = town.Scenes.Values.First(sc => sc.SceneSNO.Id == OldMillScene).Position;
        // Same Old Mill yard spot as real-client repro (1491, 826): ~83.5 u south of Nigel's spawn and ~95 u south of Wave02SpawnerA.
        var yard = MovementHelpers.OnGround(town, mill + new Vector3D(51.3f, 106.2f, 40f));

        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            player.Teleport(yard);
        }
        // First movement in trout_town runs the step 92 arrival action (BrigandsAttack).
        s.Bot0.MoveTo(MovementHelpers.OnGround(town, new Vector3D(yard.X + 0.5f, yard.Y, yard.Z)));

        // Wait for Wave 1 brigands, then kill them while the hero stays in the yard.
        var wave1Ready = s.WaitUntil(() =>
            town.Actors.Values.OfType<Monster>().Count(m => !m.Dead && m.Attributes[GameAttributes.Quest_Monster] && m.SNO != ActorSno._graverobber_c_nigel) >= 5,
            Soon);
        if (!Expect(wave1Ready, "72738/92: Wave 1 brigands spawn at the Old Mill"))
            return false;

        var wave1 = town.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[GameAttributes.Quest_Monster] && m.SNO != ActorSno._graverobber_c_nigel)
            .Cast<Actor>().ToArray();
        Kill(s, town, wave1);

        var wave2Ready = s.WaitUntil(() =>
            town.Actors.Values.OfType<Monster>().Any(m => !m.Dead && m.SNO == ActorSno._graverobber_c_nigel) &&
            town.Actors.Values.OfType<Monster>().Count(m => !m.Dead && m.Attributes[GameAttributes.Quest_Monster]) >= 5,
            Soon);
        if (!Expect(wave2Ready, "72738/92: Nigel Cutthroat and his 4 brigands spawn"))
            return false;

        var gang = town.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[GameAttributes.Quest_Monster])
            .ToList();
        var nigel = gang.First(m => m.SNO == ActorSno._graverobber_c_nigel);
        var spawnDist = PowerMath.Distance2D(nigel.Position, player.Position);

        // Hero stays put in the yard: Nigel and his entire gang must charge into the yard without freezing.
        var reached = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
            {
                return PowerMath.Distance2D(nigel.Position, player.Position) < 35f &&
                       gang.All(m => m.Dead || PowerMath.Distance2D(m.Position, player.Position) < 40f);
            }
        }, TimeSpan.FromSeconds(25));

        string Summary()
        {
            lock (s.Game.UpdateLock)
            {
                return string.Join(", ", gang.Select(m =>
                    $"{m.SNO} d={PowerMath.Distance2D(m.Position, player.Position):0.0}u act={m.Brain?.CurrentAction?.GetType().Name ?? "null"}"));
            }
        }

        var ok = Expect(spawnDist > 60f, $"72738/92: Nigel spawns north of the yard ({spawnDist:0.0}u from hero)");
        ok &= Expect(reached, $"72738/92: Nigel's gang charges into the Old Mill yard ({Summary()})");

        // Nigel must close all the way into the yard (not stop at >30u after one throw).
        var nigelClosedIn = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                return nigel.Dead || PowerMath.Distance2D(nigel.Position, player.Position) < 25f;
        }, TimeSpan.FromSeconds(10));
        ok &= Expect(nigelClosedIn, $"72738/92: Nigel closes into the yard ({Summary()})");

        return ok;
    }
}
