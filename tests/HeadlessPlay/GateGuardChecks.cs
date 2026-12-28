using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;

namespace HeadlessPlay;

// #334: the guards at New Tristram's gate are archers. They carry a bow and draw it, shoot from it, shoot only at
// monsters, stop when none is left, and the two on the towers fight only while the data has them there.
internal static class GateGuardChecks
{
    const int FallenStar = 87700;

    public static bool Run(Options o)
    {
        // 87700 step 42: the gate is safe, all four guards at their places. Step 55: past GateAttack_Guards (#-1..#27).
        var ok = OnDuty(o);
        return TowersEmpty(o) && ok;
    }

    static bool OnDuty(Options o)
    {
        using var s = Start(o, 42, out var player, out var guards);
        var world = player.World;
        var ok = Scenarios.Expect(guards.Count == 4 && guards.All(g => g.Visible), $"four gate guards are on duty ({Describe(guards)})");
        Clear(s, world, guards);

        // 33 units from a tower: inside a bow's range and past the 30 at which a shot used to pick another target.
        var tower = guards.First(g => g.SNO == ActorSno._tristramgateguardr);
        var spot = Enumerable.Range(0, 72).Select(i => i * MathF.PI / 36f)
            .Select(a => new Vector3D(tower.Position.X + 33f * MathF.Cos(a), tower.Position.Y + 33f * MathF.Sin(a), 24f))
            .FirstOrDefault(p => world.HasClearShot(tower.Position, p));
        if (!Scenarios.Expect(spot != null, "there is a clear shot 33 units from the tower")) return false;
        Monster monster;
        lock (s.Game.UpdateLock)
        {
            monster = (Monster)world.SpawnMonster(ActorSno._zombieskinny_a, spot);
            monster.Brain.DeActivate();
            monster.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Hitpoints_Max] = 1e9f;
            monster.Attributes[DiIiS_NA.GameServer.MessageSystem.GameAttributes.Hitpoints_Cur] = 1e9f;
        }

        // The hero within 30 units of the tower: where an arrow with no target of its own used to go.
        lock (s.Game.UpdateLock) player.Teleport(new Vector3D(tower.Position.X, tower.Position.Y + 20f, 24f));
        var shots = Watch(world, guards, TimeSpan.FromSeconds(8));
        var shooters = shots.Select(a => a.Guard).Distinct().ToList();
        ok &= Scenarios.Expect(shooters.Contains(tower), $"the tower guard shoots at a monster 33 units away ({shots.Count} arrows)");
        ok &= Scenarios.Expect(shots.All(a => a.Target == monster),
            $"every arrow is aimed at the monster, none at the hero (aimed at {string.Join(", ", shots.Select(a => a.Target?.SNO).Distinct())})");
        ok &= Scenarios.Expect(shots.All(a => a.Height >= 4f),
            $"arrows leave at bow height (lowest {shots.Select(a => a.Height).DefaultIfEmpty().Min():0.0} above the guard's feet)");

        // Retail (#436): the towers' arrows burn, the ground guards' don't.
        ok &= Scenarios.Expect(shots.Any() && shots.All(a => a.Sno == (a.Guard.SNO == tower.SNO ? ActorSno._ranger_bombarrow : ActorSno._d3arrow)),
            $"the towers' arrows burn, the others don't ({string.Join(", ", shots.Select(a => $"{a.Guard.SNO}:{a.Sno}").Distinct())})");

        var inbox = s.Bot0.Client.Inbox.ToList();
        foreach (var guard in shooters)
        {
            var id = player.RevealedObjects.GetValueOrDefault(guard.GlobalID);
            var flags = inbox.OfType<ACDEnterKnownMessage>().LastOrDefault(m => m.ActorID == id)?.Flags ?? 0;
            var bow = inbox.OfType<VisualInventoryMessage>()
                .Any(m => m.ActorID == id && m.EquipmentList.Equipment[4].GbId == StringHashHelper.HashItemName("Bow_001"));
            var drawn = inbox.OfType<PlayAnimationMessage>().Count(m => m.ActorID == id &&
                m.tAnim.Any(a => a.AnimationSNO == (int)AnimationSno.omninpc_male_bow_attack_ranged_01));
            ok &= Scenarios.Expect((flags & 1) != 0 && bow && drawn > 0,
                $"{guard.SNO} carries a bow and draws it (flags {flags}, bow {bow}, draws {drawn})");
        }

        lock (s.Game.UpdateLock) monster.Destroy();
        Thread.Sleep(2000); // an arrow already drawn still leaves
        var after = Watch(world, guards, TimeSpan.FromSeconds(5));
        return Scenarios.Expect(after.Count == 0, $"no arrows once no monster is left ({after.Count})") && ok;
    }

    static bool TowersEmpty(Options o)
    {
        using var s = Start(o, 55, out var player, out var guards);
        var world = player.World;
        var towers = guards.Where(g => g.SNO == ActorSno._tristramgateguardr).ToList();
        var ok = Scenarios.Expect(towers.Count == 2 && towers.All(g => !g.Visible), $"the towers are empty ({Describe(towers)})");
        Clear(s, world, guards);
        lock (s.Game.UpdateLock)
        {
            var monster = (Monster)world.SpawnMonster(ActorSno._zombieskinny_a,
                new Vector3D(towers[0].Position.X + 8f, towers[0].Position.Y + 20f, 24f));
            monster.Brain.DeActivate();
        }
        var shots = Watch(world, towers, TimeSpan.FromSeconds(8));
        return Scenarios.Expect(shots.Count == 0, $"nobody shoots from an empty tower ({shots.Count} arrows)") && ok;
    }

    static Session Start(Options o, int step, out DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player, out List<Actor> guards)
    {
        var s = new Session(o, HostSetup.EnsureToons(o, 1, $"gg{step}{Guid.NewGuid():N}"), act: 0, quest: FallenStar, step: step);
        s.JoinAll(TimeSpan.FromSeconds(90));
        player = s.Bot0.Player;
        var hero = player;
        Thread.Sleep(2000);
        guards = player.World.GetActorsBySNO(ActorSno._tristramguard_c, ActorSno._tristramguard_c_gateattack,
            ActorSno._tristramgateguardr).ToList();
        var ground = guards.First(g => g.SNO == ActorSno._tristramguard_c);
        lock (s.Game.UpdateLock) hero.Teleport(new Vector3D(ground.Position.X, ground.Position.Y + 12f, 24f));
        s.WaitUntil(() => hero.RevealedObjects.ContainsKey(ground.GlobalID), TimeSpan.FromSeconds(10));
        return s;
    }

    static void Clear(Session s, World world, List<Actor> guards)
    {
        lock (s.Game.UpdateLock)
            foreach (var monster in world.Actors.Values.OfType<Monster>()
                         .Where(m => guards.Any(g => PowerMath.Distance2D(m.Position, g.Position) < 60f)).ToList())
                monster.Destroy();
    }

    record Arrow(Actor Guard, Actor Target, float Height, ActorSno Sno);

    static List<Arrow> Watch(World world, List<Actor> guards, TimeSpan time)
    {
        var seen = new Dictionary<Projectile, Arrow>();
        var until = DateTime.UtcNow + time;
        while (DateTime.UtcNow < until)
        {
            foreach (var p in world.Actors.Values.OfType<Projectile>())
                if (p.Context is PowerScript power && guards.Contains(power.User) && !seen.ContainsKey(p))
                    seen[p] = new Arrow(power.User, power.Target, p.Position.Z - power.User.Position.Z, p.SNO);
            Thread.Sleep(20);
        }
        return seen.Values.ToList();
    }

    static string Describe(IEnumerable<Actor> actors) => string.Join(", ", actors.Select(a => $"{a.SNO} visible={a.Visible}"));
}
