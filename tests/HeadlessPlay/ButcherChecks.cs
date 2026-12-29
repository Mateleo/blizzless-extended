using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.LoginServer.Toons;

namespace HeadlessPlay;

// The Butcher's attacks (chain hook + pull, fan of spears, fiery charge + telegraph),
// staggered multi-panel floor fire, untargetable panels, and clean shutdown on death (campaign + Adventure Mode).
internal static class ButcherChecks
{
    const int Quest = 72801;
    const int HookPower = 83008;
    const int SpearsPower = 198671;
    const int ChargePower = 85001;
    const int FloorFirePower = 96925;
    const int HookChainRope = 30877;
    const int CommandSkeletons = 453801;

    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur, HpMax = GameAttributes.Hitpoints_Max,
        HpMaxTotal = GameAttributes.Hitpoints_Max_Total;

    public static bool Run(Options o)
    {
        var thrown = new ConcurrentQueue<string>();
        void Listen(object _, FirstChanceExceptionEventArgs e)
        {
            var at = new StackTrace(1).ToString();
            if (at.Contains("PowerSystem.Implementations") || at.Contains("PowerSystem.PowerManager._UpdateExecutingScripts"))
                thrown.Enqueue($"{e.Exception.GetType().Name}: {e.Exception.Message}");
        }
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        AppDomain.CurrentDomain.FirstChanceException += Listen;
        try
        {
            return (CampaignButcher(o) & AdventureButcher(o)) &&
                Scenarios.Expect(thrown.IsEmpty, $"no Butcher power threw ({string.Join(" | ", thrown.Distinct().Take(5))})");
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Listen;
            PilotTrace.Enabled = traced;
        }
    }

    static bool CampaignButcher(Options o)
    {
        var hero = HostSetup.EnsureToon(o, 0, "Necromancer", $"bch{Guid.NewGuid():N}");
        using var s = new Session(o, new List<Toon> { hero }, act: 0, quest: Quest, step: 7, level: 30);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = s.Game.GetWorld(WorldSno.trdun_butcherslair_02);
        if (!EnterLair(s, bot, world, new Vector3D(130f, 126f, 0.1f))) return false;

        var ok = true;
        ok &= Scenarios.Expect(s.WaitUntil(() => world.GetActorsBySNO(ActorSno._butcher).OfType<Boss>().Any(b => !b.Dead),
            TimeSpan.FromSeconds(5)), "Butcher spawned in trdun_butcherslair_02 at 72801/7");
        var butcher = world.GetActorsBySNO(ActorSno._butcher).OfType<Boss>().FirstOrDefault(b => !b.Dead);
        if (butcher == null) return false;

        var panels = world.Actors.Values.OfType<ButcherFloorPanel>().ToList();
        ok &= Scenarios.Expect(panels.Count == 7, $"7 ButcherFloorPanel actors exist in lair (got {panels.Count})");
        ok &= Scenarios.Expect(panels.All(p => p.Attributes[GameAttributes.Untargetable]),
            $"all 7 floor panels are Untargetable (untargetable={panels.Count(p => p.Attributes[GameAttributes.Untargetable])}/{panels.Count})");

        var preset = ((MonsterBrain)butcher.Brain).PresetPowers.Keys.ToHashSet();
        ok &= Scenarios.Expect(preset.Contains(HookPower) && preset.Contains(SpearsPower) && preset.Contains(ChargePower),
            $"Butcher declares Hook ({HookPower}), Fan of Spears ({SpearsPower}) and Charge ({ChargePower}) (has: {string.Join(", ", preset)})");

        lock (s.Game.UpdateLock)
        {
            player.Attributes[HpMax] = 1e9f;
            player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
            butcher.Attributes[HpMax] = 1e9f;
            butcher.Attributes[HpCur] = butcher.Attributes[HpMaxTotal];
            butcher.Brain.DeActivate();
        }

        ok &= CheckHook(s, bot, world, butcher);
        ok &= CheckFanOfSpears(s, bot, world, butcher);
        ok &= CheckFieryCharge(s, bot, world, butcher);
        ok &= CheckPanelTelegraphAndDamage(s, bot, world, butcher, panels);
        ok &= CheckStaggeredPanelsAndDeathCleanup(s, bot, world, butcher, panels);
        return ok;
    }

    static bool CheckHook(Session s, Bot bot, World world, Boss butcher)
    {
        var player = bot.Player;
        var ok = true;
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var inboxMark = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            butcher.Snap(new Vector3D(93f, 90f, 0.1f));
            player.Teleport(new Vector3D(115f, 112f, 0.1f));
            world.PowerManager.RunPower(butcher, PowerLoader.CreateImplementationForPowerSNO(HookPower), player, player.Position);
        }
        var startDist = PowerMath.Distance2D(butcher.Position, player.Position);
        var sawHook = false;
        var sawRope = false;
        var sawHit = false;
        var sawStun = false;
        float minDist = startDist;

        s.WaitUntil(() =>
        {
            if (world.GetActorsBySNO(ActorSno._butcher_hook).Any()) sawHook = true;
            if (bot.Client.MessagesAfter(inboxMark).OfType<RopeEffectMessageACDToACD>().Any(m => m.RopeSNO == HookChainRope)) sawRope = true;
            if (HitsOnHero(player, since).Any(h => h.Power == HookPower)) sawHit = true;
            if (player.Attributes[GameAttributes.Stunned]) sawStun = true;
            var d = PowerMath.Distance2D(butcher.Position, player.Position);
            if (d < minDist) minDist = d;
            return sawHook && sawRope && sawHit && sawStun && minDist <= startDist - 12f;
        }, TimeSpan.FromSeconds(5));

        ok &= Scenarios.Expect(sawHook && sawRope, $"Hook ({HookPower}) launches _butcher_hook with rope {HookChainRope} (hook={sawHook}, rope={sawRope})");
        ok &= Scenarios.Expect(sawHit, $"Hook ({HookPower}) hits the hero");
        ok &= Scenarios.Expect(minDist <= startDist - 12f, $"Hook ({HookPower}) pulls hero toward Butcher ({startDist:0.0}u -> {minDist:0.0}u)");
        ok &= Scenarios.Expect(sawStun, $"Hook ({HookPower}) stuns the hero");
        ok &= Scenarios.Expect(s.WaitUntil(() =>
            !world.GetActorsBySNO(ActorSno._butcher_hook).Any() && !world.GetActorsBySNO(ActorSno._butcher_hook_reversed).Any(),
            TimeSpan.FromSeconds(4)), "Hook leaves no leftover hook projectiles");
        return ok;
    }

    static bool CheckFanOfSpears(Session s, Bot bot, World world, Boss butcher)
    {
        if (!PowerLoader.HasImplementationForPowerSNO(SpearsPower))
            return Scenarios.Expect(false, $"Fan of Spears ({SpearsPower}) is implemented");

        var player = bot.Player;
        var ok = true;
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var inboxMark = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            butcher.Snap(new Vector3D(98f, 98f, 0.1f));
            player.Teleport(new Vector3D(115f, 115f, 0.1f));
            world.PowerManager.RunPower(butcher, PowerLoader.CreateImplementationForPowerSNO(SpearsPower), player, player.Position);
        }
        var heroStart = new Vector3D(player.Position);
        var spearIds = new HashSet<uint>();
        var angles = new List<float>();
        var ropeCount = 0;

        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
            {
                foreach (var p in world.GetActorsBySNO(ActorSno._butcher_ancientspear_projectile))
                    if (spearIds.Add(p.GlobalID))
                        angles.Add(MathF.Atan2(p.Position.Y - butcher.Position.Y, p.Position.X - butcher.Position.X));
            }
            ropeCount = bot.Client.MessagesAfter(inboxMark).OfType<RopeEffectMessageACDToACD>().Count();
            return spearIds.Count >= 10 && HitsOnHero(player, since).Any(h => h.Power == SpearsPower);
        }, TimeSpan.FromSeconds(5));

        var spearHits = HitsOnHero(player, since).Count(h => h.Power == SpearsPower);
        var moved = PowerMath.Distance2D(heroStart, player.Position);
        ok &= Scenarios.Expect(spearIds.Count >= 8, $"Fan of Spears ({SpearsPower}) fires a fan of spears (saw {spearIds.Count} projectiles)");
        ok &= Scenarios.Expect(ropeCount >= 8, $"Fan of Spears ({SpearsPower}) attaches chain ropes (saw {ropeCount} rope messages)");
        ok &= Scenarios.Expect(spearHits == 1, $"Fan of Spears ({SpearsPower}) hits hero once without multi-hitting (hits={spearHits})");
        ok &= Scenarios.Expect(moved < 2f, $"Fan of Spears ({SpearsPower}) does not pull hero (moved {moved:0.0}u)");
        ok &= Scenarios.Expect(s.WaitUntil(() =>
            !world.GetActorsBySNO(ActorSno._butcher_ancientspear_projectile).Any() &&
            !world.GetActorsBySNO(ActorSno._butcher_ancientspear_projectilereturn).Any(),
            TimeSpan.FromSeconds(4)), "Fan of Spears leaves no leftover spear projectiles");
        return ok;
    }

    static bool CheckFieryCharge(Session s, Bot bot, World world, Boss butcher)
    {
        if (!PowerLoader.HasImplementationForPowerSNO(ChargePower))
            return Scenarios.Expect(false, $"Fiery Charge ({ChargePower}) is implemented");

        var player = bot.Player;
        var ok = true;
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var startPos = new Vector3D(95f, 95f, 0.1f);
        lock (s.Game.UpdateLock)
        {
            butcher.Snap(startPos);
            player.Teleport(new Vector3D(118f, 118f, 0.1f));
            world.PowerManager.RunPower(butcher, PowerLoader.CreateImplementationForPowerSNO(ChargePower), player, player.Position);
        }

        var sawTelegraph = false;
        var telegraphBeforeCharge = false;
        float maxDisplacement = 0f;
        s.WaitUntil(() =>
        {
            var disp = PowerMath.Distance2D(startPos, butcher.Position);
            if (disp > maxDisplacement) maxDisplacement = disp;
            if (world.GetActorsBySNO(ActorSno._butcher_charge_trailactor).Any())
            {
                sawTelegraph = true;
                if (disp < 4f) telegraphBeforeCharge = true;
            }
            return sawTelegraph && maxDisplacement >= 18f && HitsOnHero(player, since).Any(h => h.Power == ChargePower);
        }, TimeSpan.FromSeconds(8));

        ok &= Scenarios.Expect(sawTelegraph && telegraphBeforeCharge,
            $"Fiery Charge ({ChargePower}) shows _butcher_charge_trailactor telegraph before charging (saw={sawTelegraph}, before={telegraphBeforeCharge})");
        ok &= Scenarios.Expect(maxDisplacement >= 18f,
            $"Fiery Charge ({ChargePower}) charges across the arena (moved {maxDisplacement:0.0}u)");
        ok &= Scenarios.Expect(HitsOnHero(player, since).Any(h => h.Power == ChargePower),
            $"Fiery Charge ({ChargePower}) hits hero on charge path");
        return ok;
    }

    static bool CheckPanelTelegraphAndDamage(Session s, Bot bot, World world, Boss butcher, List<ButcherFloorPanel> panels)
    {
        var player = bot.Player;
        var mid = panels.First(p => p.SNO == ActorSno._butcherlair_floorpanel_midmiddle_base);
        var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);

        lock (s.Game.UpdateLock)
        {
            world.PowerManager.CancelAllPowers(butcher);
            butcher.Snap(new Vector3D(90f, 90f, 0.1f));
            player.Teleport(new Vector3D(mid.Position.X, mid.Position.Y, 0.1f));
            foreach (var p in panels)
                world.BuffManager.RemoveBuffs(p, FloorFirePower);
            world.PowerManager.RunPower(mid, PowerLoader.CreateImplementationForPowerSNO(FloorFirePower), mid, mid.Position);
        }

        // Wait 1.3s inside the 2.0s honeycomb telegraph warning: must NOT hurt the hero yet.
        Thread.Sleep(1300);
        var earlyHits = HitsOnHero(player, since).Count(h => h.Power == FloorFirePower);
        var ok = Scenarios.Expect(earlyHits == 0,
            $"floor panel deals 0 damage during its 2.0s telegraph warning (got {earlyHits})");

        // After 2.0s the flames erupt and deal periodic fire damage (not 60 hits/sec).
        var gotFlameHit = s.WaitUntil(() => HitsOnHero(player, since).Any(h => h.Power == FloorFirePower), TimeSpan.FromSeconds(3));
        Thread.Sleep(1200);
        var flameHits = HitsOnHero(player, since).Count(h => h.Power == FloorFirePower);
        ok &= Scenarios.Expect(gotFlameHit && flameHits is >= 1 and <= 8,
            $"floor panel deals periodic fire damage once flames erupt (hits={flameHits})");

        lock (s.Game.UpdateLock)
            foreach (var p in panels)
                world.BuffManager.RemoveBuffs(p, FloorFirePower);
        return ok;
    }

    static bool CheckStaggeredPanelsAndDeathCleanup(Session s, Bot bot, World world, Boss butcher, List<ButcherFloorPanel> panels)
    {
        var player = bot.Player;
        var ok = true;

        // Assign Command Skeletons so player pets are active in the arena.
        player.Consume(player.InGameClient, new AssignSkillMessage { SNOSkill = CommandSkeletons, RuneIndex = -1, SkillIndex = 3 });
        s.WaitUntil(() => world.Actors.Values.OfType<Minion>().Any(m => m.Master == player && !m.Dead), TimeSpan.FromSeconds(8));

        // Activate Butcher's brain for a live fight and watch staggered multi-panel activations.
        lock (s.Game.UpdateLock)
        {
            player.Teleport(new Vector3D(121.35f, 121.4f, 0.1f));
            butcher.Snap(new Vector3D(95f, 95f, 0.1f));
            butcher.Attributes[HpCur] = butcher.Attributes[HpMaxTotal] * 0.5f;
            butcher.Brain.Activate();
        }

        var activatedAt = new Dictionary<ActorSno, long>();
        var usedPowers = new HashSet<int>();
        var brain = (MonsterBrain)butcher.Brain;
        var clock = Stopwatch.StartNew();
        s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
            {
                foreach (var p in panels)
                    if (world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p) && !activatedAt.ContainsKey(p.SNO))
                        activatedAt[p.SNO] = clock.ElapsedMilliseconds;
                foreach (var kv in brain.PresetPowers)
                    if (kv.Key != 30592 && kv.Value.CooldownTimer != null)
                        usedPowers.Add(kv.Key);
            }
            return activatedAt.Count >= 3 && usedPowers.Count >= 2;
        }, TimeSpan.FromSeconds(22));

        var distinctTimes = activatedAt.Values.Select(t => t / 500).Distinct().Count();
        ok &= Scenarios.Expect(usedPowers.Count >= 2,
            $"Butcher's own brain rotates through multiple signature powers in live combat ({string.Join(", ", usedPowers)})");
        ok &= Scenarios.Expect(activatedAt.Count >= 3,
            $"multiple distinct floor panels activate during combat, not only the one under the hero (got {activatedAt.Count}: {string.Join(", ", activatedAt.Keys)})");
        ok &= Scenarios.Expect(distinctTimes >= 2,
            $"floor panels activate on a staggered schedule (start ms: {string.Join(", ", activatedAt.Values)})");

        // Ensure at least one panel is burning right as Butcher dies, then kill Butcher.
        s.WaitUntil(() => panels.Any(p => world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p)), TimeSpan.FromSeconds(6));
        var inboxBeforeDeath = bot.Client.MarkInbox();
        ok &= Scenarios.Expect(Kill(s, world, player, butcher), "Butcher dies cleanly");

        // All active panel burns and proxies must extinguish right after Butcher dies.
        var extinguished = s.WaitUntil(() =>
        {
            lock (s.Game.UpdateLock)
                return panels.All(p => !world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p)) &&
                    !world.Actors.Values.OfType<EffectActor>().Any(e => e.Context?.PowerSNO == FloorFirePower);
        }, TimeSpan.FromSeconds(2));
        ok &= Scenarios.Expect(extinguished, "all active floor panels extinguish immediately when Butcher dies");

        // Let any in-flight swing on the dying Butcher finish, then watch for 4s post-death:
        // no new panels ignite, no floor-fire hits, and no pet attacks any floor panel ("Immune!").
        s.WaitUntil(() => world.Actors.Values.OfType<Minion>()
            .Where(m => m.Master == player && !m.Dead)
            .All(m => m.Brain?.CurrentAction is not DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction),
            TimeSpan.FromSeconds(2));
        var (_, afterDeathSince, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        var panelIds = panels.Select(p => p.GlobalID).ToHashSet();
        var reIgnited = false;
        var petTargetedPanel = false;
        var postClock = Stopwatch.StartNew();
        while (postClock.ElapsedMilliseconds < 4000)
        {
            lock (s.Game.UpdateLock)
            {
                if (panels.Any(p => world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p)))
                    reIgnited = true;
                foreach (var m in world.Actors.Values.OfType<Minion>().Where(m => m.Master == player && !m.Dead))
                    if (m.Brain?.CurrentAction is DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions.PowerAction)
                        petTargetedPanel = true;
            }
            Thread.Sleep(150);
        }
        var postFireHits = HitsOnHero(player, afterDeathSince).Count(h => h.Power == FloorFirePower);
        var panelTraceHits = PilotTrace.Query(afterDeathSince, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 100000)
            .Events.Count(e => e.Data.TryGetValue("target", out var t) && panelIds.Contains(Convert.ToUInt32(t)));
        var immuneFloatsOnPanels = bot.Client.MessagesAfter(inboxBeforeDeath)
            .OfType<FloatingNumberMessage>()
            .Count(m => m.Type == FloatingNumberMessage.FloatType.Immune &&
                panels.Any(p => p.TryGetDynamicID(player, out var did) && did == m.ActorID));

        ok &= Scenarios.Expect(!reIgnited && postFireHits == 0,
            $"no floor panels ignite or deal damage after Butcher dies (reIgnited={reIgnited}, postHits={postFireHits})");
        ok &= Scenarios.Expect(!petTargetedPanel && panelTraceHits == 0 && immuneFloatsOnPanels == 0,
            $"hero's pets never target floor panels or pop 'Immune!' (petAttacked={petTargetedPanel}, panelHits={panelTraceHits}, immuneFloats={immuneFloatsOnPanels})");
        return ok;
    }

    static bool AdventureButcher(Options o)
    {
        var hero = HostSetup.EnsureToon(o, 0, "Barbarian", $"badv{Guid.NewGuid():N}");
        using var s = new Session(o, new List<Toon> { hero }, act: 3000, level: 70, mode: Game.Mode.Bounties);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = s.Game.GetWorld(WorldSno.trdun_butcherslair_02);
        if (!EnterLair(s, bot, world, new Vector3D(121.35f, 121.4f, 0.1f))) return false;

        var ok = Scenarios.Expect(s.WaitUntil(() => world.GetActorsBySNO(ActorSno._butcher).OfType<Boss>().Any(b => !b.Dead),
            TimeSpan.FromSeconds(5)), "Adventure Mode spawns Butcher in trdun_butcherslair_02");
        var butcher = world.GetActorsBySNO(ActorSno._butcher).OfType<Boss>().FirstOrDefault(b => !b.Dead);
        if (butcher == null) return false;

        var preset = ((MonsterBrain)butcher.Brain).PresetPowers.Keys.ToHashSet();
        ok &= Scenarios.Expect(preset.Contains(HookPower) && preset.Contains(SpearsPower) && preset.Contains(ChargePower),
            $"Adventure Mode Butcher has Hook, Fan of Spears and Charge (has: {string.Join(", ", preset)})");

        var panels = world.Actors.Values.OfType<ButcherFloorPanel>().ToList();
        ok &= Scenarios.Expect(panels.Count == 7 && panels.All(p => p.Attributes[GameAttributes.Untargetable]),
            $"Adventure Mode floor panels are all Untargetable ({panels.Count(p => p.Attributes[GameAttributes.Untargetable])}/{panels.Count})");

        lock (s.Game.UpdateLock)
        {
            player.Attributes[HpMax] = 1e12f;
            player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
            butcher.Attributes[HpMax] = 1e12f;
            butcher.Attributes[HpCur] = butcher.Attributes[HpMaxTotal];
        }
        var ignited = s.WaitUntil(() => panels.Any(p => world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p)),
            TimeSpan.FromSeconds(12));
        ok &= Scenarios.Expect(ignited, "Adventure Mode Butcher arena ignites floor panels during combat");

        ok &= Scenarios.Expect(Kill(s, world, player, butcher), "Adventure Mode Butcher dies");
        ok &= Scenarios.Expect(s.WaitUntil(() => panels.All(p => !world.BuffManager.HasBuff<Butcher_FloorPanelFire.Burn>(p)),
            TimeSpan.FromSeconds(2)), "Adventure Mode floor panels extinguish when Butcher dies");

        // Verify Rift Guardian Butcher (_x1_lr_boss_butcher) presets and powers.
        Boss riftButcher;
        var (_, riftSince, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
        lock (s.Game.UpdateLock)
        {
            player.Teleport(new Vector3D(115f, 115f, 0.1f));
            riftButcher = (Boss)world.SpawnMonster(ActorSno._x1_lr_boss_butcher, new Vector3D(95f, 95f, 0.1f));
            riftButcher.Attributes[HpMax] = 1e12f;
            riftButcher.Attributes[HpCur] = riftButcher.Attributes[HpMaxTotal];
            riftButcher.Brain.DeActivate();
        }
        var riftPreset = ((MonsterBrain)riftButcher.Brain).PresetPowers.Keys.ToHashSet();
        ok &= Scenarios.Expect(riftPreset.Contains(HookPower) && riftPreset.Contains(416435) && riftPreset.Contains(364220),
            $"Rift Guardian Butcher declares Hook ({HookPower}), Rift Spears (416435) and Rift Charge (364220) (has: {string.Join(", ", riftPreset)})");
        foreach (var p in new[] { 416435, HookPower, 364220 })
        {
            lock (s.Game.UpdateLock)
            {
                riftButcher.Snap(new Vector3D(95f, 95f, 0.1f));
                player.Teleport(new Vector3D(115f, 115f, 0.1f));
                world.PowerManager.RunPower(riftButcher, PowerLoader.CreateImplementationForPowerSNO(p), player, player.Position);
            }
            ok &= Scenarios.Expect(s.WaitUntil(() => HitsOnHero(player, riftSince).Any(h => h.Power == p), TimeSpan.FromSeconds(6)),
                $"Rift Guardian Butcher power {p} hits hero");
        }
        ok &= Scenarios.Expect(Kill(s, world, player, riftButcher), "Rift Guardian Butcher dies cleanly");
        ok &= Scenarios.Expect(s.WaitUntil(() => !world.Actors.Values.OfType<Projectile>().Any(p => p.Context?.User == riftButcher),
            TimeSpan.FromSeconds(3)), "Rift Guardian Butcher leaves no leftover projectiles");
        return ok;
    }

    static bool EnterLair(Session s, Bot bot, World world, Vector3D pos)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(pos.X, pos.Y, pos.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered trdun_butcherslair_02"))
            return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        bot.MoveTo(new Vector3D(player.Position.X + 1f, player.Position.Y, player.Position.Z));
        return true;
    }

    static bool Kill(Session s, World world, Actor hero, Monster boss)
    {
        lock (s.Game.UpdateLock)
        {
            var attack = new AttackPayload(new PowerContext { World = world, User = hero, PowerSNO = 30592 }) { Targets = new TargetList { Actors = { boss } } };
            attack.AddDamage(1e15f, 0f, DamageType.Physical);
            new HitPayload(attack, false, boss).Apply();
        }
        return s.WaitUntil(() => boss.Dead, TimeSpan.FromSeconds(3));
    }

    static List<(int Power, string Dir)> HitsOnHero(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player, long since) =>
        PilotTrace.Query(since, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 100000)
            .Events.Where(e => (string)e.Data["dir"] == "in")
            .Select(e => ((int)e.Data["power"], (string)e.Data["dir"]))
            .ToList();
}
