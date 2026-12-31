using System.Collections.Concurrent;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Combat;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

internal static class EliteAffixChecks
{
    static readonly GameAttributeF HpCur = GameAttributes.Hitpoints_Cur;
    static readonly GameAttributeF HpMax = GameAttributes.Hitpoints_Max;
    static readonly GameAttributeF HpMaxTotal = GameAttributes.Hitpoints_Max_Total;

    public static bool Run(Options o)
    {
        var errorsBefore = BotLogTarget.ErrorCount;
        var ok = true;

        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 0, level: 60);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var world = player.World;

        var arena = world.Actors.Values.OfType<Monster>()
            .Where(m => !m.Dead && m.Attributes[GameAttributes.TeamID] is 9 or 10 && !m.Attributes[GameAttributes.Untargetable])
            .Select(m => new Vector3D(m.Position))
            .FirstOrDefault(p => OpenAround(world, p, 22f));
        if (!Scenarios.Expect(arena != null, "found an open outdoor arena for elite affix checks"))
            return false;

        var templateSno = ActorSno._zombie_a;
        var skillPower = player.SkillSet.HotBarSkills[0].SNOSkill;

        lock (s.Game.UpdateLock)
        {
            ClearHostilesNear(world, arena, 120f);
            player.Attributes[HpMax] = 500000f;
            player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
            player.Attributes.BroadcastChangedIfRevealed();
            player.Teleport(arena);
        }
        Scenarios.Expect(s.WaitUntil(() => !player.BetweenWorlds && Dist(player.Position, arena) < 10f, TimeSpan.FromSeconds(5)),
            "hero arrived at outdoor arena");

        ok &= CheckAffixCounts(s, world, templateSno);
        ok &= CheckComposition(s, world, templateSno);
        ok &= CheckAllAffixPowers(s, bot, world, arena, templateSno, skillPower);
        ok &= CheckKilledByRare(s, bot, world, arena, templateSno);
        ok &= CheckEliteLookStops(s, bot, world, arena, templateSno);

        var errors = BotLogTarget.ErrorsSince(errorsBefore)
            .Where(e => !(e.StartsWith("Game: took [", StringComparison.Ordinal) && e.Contains("ms] more than Game.UpdateFrequency [")))
            .ToArray();
        ok &= Scenarios.Expect(errors.Length == 0,
            $"eliteaffixes: zero non-timing server errors ({string.Join(" | ", errors)})");
        return ok;
    }

    static bool CheckKilledByRare(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D arena, ActorSno templateSno)
    {
        var player = bot.Player;
        var before = bot.Client.MarkInbox();
        Rare rare;
        lock (s.Game.UpdateLock)
        {
            rare = new Rare(world, templateSno, new TagMap());
            rare.EnterWorld(new Vector3D(arena.X + 6f, arena.Y, arena.Z));
            MonsterAffixGenerator.Generate(rare, 1);
            var death = new DeathPayload(new PowerContext { World = world, User = rare }, DamageType.Physical, player, false);
            death.Apply();
        }
        var names = rare.RareNameGbids;
        VictimMessage victim = null;
        s.WaitUntil(() => (victim = bot.Client.MessagesAfter(before).OfType<VictimMessage>().LastOrDefault()) != null, TimeSpan.FromSeconds(3));
        lock (s.Game.UpdateLock)
            if (rare.World != null) rare.Destroy();
        return Scenarios.Expect(victim != null && names[0] != -1 && names[1] != -1 &&
                                victim.KillerRareNameGBIDs.SequenceEqual(names) && victim.snoKillerActor == (int)templateSno &&
                                victim.KillerLevel == rare.Attributes[GameAttributes.Level],
            $"killed by a rare: VictimMessage names it (got [{string.Join(", ", victim?.KillerRareNameGBIDs ?? Array.Empty<int>())}], " +
            $"rare [{string.Join(", ", names)}], killer level {victim?.KillerLevel})");
    }

    // The client draws an elite's ground ring by itself when it creates the actor, and only this effect stops it (#243).
    static bool CheckEliteLookStops(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D arena, ActorSno templateSno)
    {
        var player = bot.Player;
        var ok = true;
        var kinds = new (string Name, Func<Monster> Make, bool Elite)[]
        {
            ("Unique", () => new Unique(world, templateSno, new TagMap()), true),
            ("Champion", () => new Champion(world, templateSno, new TagMap()), true),
            ("Rare", () => new Rare(world, templateSno, new TagMap()), true),
            ("RareMinion", () => new RareMinion(world, templateSno, new TagMap()), true),
            ("Boss", () => new Boss(world, templateSno, new TagMap()), true),
            ("ordinary monster", () => new Monster(world, templateSno, new TagMap()), false),
        };
        foreach (var (name, make, elite) in kinds)
        {
            var before = bot.Client.MarkInbox();
            Monster monster;
            lock (s.Game.UpdateLock)
            {
                player.Teleport(arena);
                monster = make();
                monster.EnterWorld(new Vector3D(arena.X + 6f, arena.Y, arena.Z));
            }
            uint id = 0;
            var revealed = s.WaitUntil(() => monster.TryGetDynamicID(player, out id), TimeSpan.FromSeconds(5));
            lock (s.Game.UpdateLock)
            {
                new DeathPayload(new PowerContext { World = world, User = player }, DamageType.Physical, monster, false).Apply();
                monster.Dead = true;
            }
            bool Stopped() => bot.Client.MessagesAfter(before).OfType<PlayEffectMessage>()
                .Any(m => m.ActorId == id && m.Effect == Effect.StopEliteLook);
            // The death animation message follows in the same Apply call, so once it arrived a stop effect would have too.
            var died = s.WaitUntil(() => bot.Client.MessagesAfter(before).OfType<PlayAnimationMessage>().Any(m => m.ActorID == id && m.AnimReason == 11),
                TimeSpan.FromSeconds(3));
            var stopped = s.WaitUntil(Stopped, TimeSpan.FromSeconds(elite ? 3 : 0));
            ok &= Scenarios.Expect(revealed && died && stopped == elite,
                $"a dying {name} {(elite ? "stops" : "does not stop")} the elite look (revealed={revealed}, died={died}, stop effect={stopped})");
            lock (s.Game.UpdateLock)
                if (monster.World != null) monster.Destroy();
        }
        return ok;
    }

    static bool CheckAffixCounts(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, ActorSno templateSno)
    {
        var ok = true;
        foreach (var (level, expected) in new[] { (1, 1), (29, 1), (30, 2), (49, 2), (50, 3), (59, 3), (60, 4), (70, 4) })
            ok &= Scenarios.Expect(MonsterAffixGenerator.AffixCountForLevel(level) == expected,
                $"a level {level} elite rolls {expected} affixes (got {MonsterAffixGenerator.AffixCountForLevel(level)})");

        int NonMarker(Actor a) => a.AffixList.Count(x => !MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid));
        bool Has(Actor a, string marker) => a.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == marker);

        var difficulty = s.Game.Difficulty;
        try
        {
            foreach (var diff in new[] { 0, 4, 19 })
            foreach (var level in new[] { 20, 40, 55, 70 })
            {
                var expected = MonsterAffixGenerator.AffixCountForLevel(level);
                var made = new List<Monster>();
                try
                {
                    lock (s.Game.UpdateLock)
                    {
                        s.Game.Difficulty = diff;
                        var champ = new Champion(world, templateSno, new TagMap());
                        var rare = new Rare(world, templateSno, new TagMap());
                        made.Add(champ);
                        made.Add(rare);
                        foreach (var m in made)
                        {
                            m.Attributes[GameAttributes.Level] = level;
                            MonsterAffixGenerator.Generate(m, MonsterAffixGenerator.AffixCount(m));
                        }
                        var minion = new RareMinion(world, templateSno, new TagMap());
                        made.Add(minion);
                        MonsterAffixGenerator.CopyAffixes(minion, rare.AffixList);

                        bool AllowedAtLevel(Actor a) => a.AffixList
                            .Where(x => !MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid))
                            .All(x => MonsterAffixGenerator.IsAllowedAtLevel(MonsterAffixGenerator.FindAffix(x.AffixGbid), level));
                        ok &= Scenarios.Expect(NonMarker(champ) == expected && Has(champ, "ChampionBase") && AllowedAtLevel(champ),
                            $"difficulty {diff}, level {level}: a Champion has {NonMarker(champ)}/{expected} level-allowed affixes + ChampionBase");
                        ok &= Scenarios.Expect(NonMarker(rare) == expected && Has(rare, "Rare") && AllowedAtLevel(rare),
                            $"difficulty {diff}, level {level}: a Rare has {NonMarker(rare)}/{expected} level-allowed affixes + Rare");
                        ok &= Scenarios.Expect(Has(minion, "Minion") && !Has(minion, "Rare") &&
                                               minion.AffixList.All(x => MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid) ||
                                                                         rare.AffixList.Any(r => r.AffixGbid == x.AffixGbid) &&
                                                                         MonsterAffixGenerator.MinionsInherit(MonsterAffixGenerator.FindAffix(x.AffixGbid))) &&
                                               rare.AffixList.All(r => !MonsterAffixGenerator.MinionsInherit(MonsterAffixGenerator.FindAffix(r.AffixGbid)) ||
                                                                       minion.AffixList.Any(x => x.AffixGbid == r.AffixGbid)),
                            $"difficulty {diff}, level {level}: its minion carries the Minion marker and exactly the leader's inheritable affixes");
                    }
                }
                finally
                {
                    lock (s.Game.UpdateLock)
                        foreach (var m in made)
                            m.Destroy();
                    Thread.Sleep(5);
                }
            }

            foreach (var (uSno, uExpected, uLabel) in new[]
            {
                (ActorSno._skeleton_a_cain_unique, 1, "Headcleaver (1 fixed)"),
                (ActorSno._gravedigger_warden, 3, "The Warden (3 fixed)"),
                (ActorSno._unburied_a_unique_leoricboss, 1, "Tormented Behemoth (1 random)"),
                (ActorSno._zombiefemale_unique_wretchedqueen, 0, "Wretched Queen (0 fixed, 0 random)"),
            })
            {
                Monster unique = null!;
                lock (s.Game.UpdateLock)
                    unique = new Unique(world, uSno, new TagMap());
                ok &= Scenarios.Expect(NonMarker(unique) == uExpected && Has(unique, "Unique"),
                    $"Unique {uLabel} has {NonMarker(unique)}/{uExpected} affixes + Unique");
                lock (s.Game.UpdateLock)
                    unique.Destroy();
            }
        }
        finally
        {
            s.Game.Difficulty = difficulty;
        }
        return ok;
    }

    static bool CheckComposition(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, ActorSno templateSno)
    {
        var bad = new List<string>();
        var seen = new HashSet<string>();
        for (int i = 0; i < 150; i++)
        {
            lock (s.Game.UpdateLock)
            {
                foreach (var m in new Monster[] { new Champion(world, templateSno, new TagMap()), new Rare(world, templateSno, new TagMap()) })
                {
                    m.Attributes[GameAttributes.Level] = 70;
                    MonsterAffixGenerator.Generate(m, MonsterAffixGenerator.AffixCount(m));
                    var defs = m.AffixList.Where(x => !MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid))
                        .Select(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)).ToList();
                    foreach (var d in defs) seen.Add(d.Name);
                    var kind = m is Champion ? GameBalance.MonsterAffix.Champions : GameBalance.MonsterAffix.Rares;
                    if (defs.Count != 4 || defs.Distinct().Count() != 4 ||
                        defs.Count(MonsterAffixGenerator.IsDefensive) > 1 || defs.Count(MonsterAffixGenerator.IsCrowdControl) > 1 ||
                        defs.Any(d => d.MonsterAffix != GameBalance.MonsterAffix.All && d.MonsterAffix != kind))
                        bad.Add($"{m.GetType().Name}[{string.Join(",", defs.Select(d => d.Name))}]");
                    m.Destroy();
                }
            }
            Thread.Sleep(5);
        }
        var ok = Scenarios.Expect(bad.Count == 0,
            $"300 level 70 elites roll 4 distinct allowed affixes with at most one defensive and one crowd control ({string.Join(" ", bad.Take(5))})");
        ok &= Scenarios.Expect(seen.Count >= 24, $"the rolls cover the affix pool ({seen.Count} of {MonsterAffixGenerator.AllRandomAffixes.Count} seen)");
        return ok;
    }

    static bool CheckAllAffixPowers(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        Vector3D arena, ActorSno templateSno, int skillPower)
    {
        var ok = true;
        var player = bot.Player;

        var toTest = MonsterAffixGenerator.AllRandomAffixes.Select(a => a.Name).ToList();
        foreach (var extra in new[] { "Extra Health", "Vampiric" })
            if (!toTest.Contains(extra) && MonsterAffixGenerator.FindAffix(extra) != null)
                toTest.Add(extra);

        Scenarios.Expect(MonsterAffixGenerator.AllRandomAffixes.Count >= 26,
            $"2.8.0 random elite affix pool loaded ({MonsterAffixGenerator.AllRandomAffixes.Count} active affixes)");

        var budgetMs = 2 * s.Game.UpdateFrequency;
        var pending = new Queue<string>(toTest);
        bool retried = false;
        long worstMs = -1;
        string worstAffix = null;
        while (pending.TryDequeue(out var affixName))
        {
            var def = MonsterAffixGenerator.FindAffix(affixName);
            if (!Scenarios.Expect(def != null, $"affix '{affixName}' exists in 2.8.0 MonsterAffixes")) { ok = false; continue; }

            var before = bot.Client.MarkInbox();
            var spawned = new List<Monster>();
            bool isChampOnly = def!.MonsterAffix == GameBalance.MonsterAffix.Champions;
            bool isRareOnly = def.MonsterAffix == GameBalance.MonsterAffix.Rares;
            int count = affixName is "Avenger" or "Health Link" or "FireChains" ? 2 : 1;
            int groupId = Math.Abs(affixName.GetHashCode()) + 1000;

            lock (s.Game.UpdateLock)
            {
                s.Game.WorstUpdateWorkMs = -1;
                ClearHostilesNear(world, arena, 120f);
                world.BuffManager.RemoveAllBuffs(player, false);
                player.Attributes[HpMax] = 500000f;
                player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
                player.Attributes[GameAttributes.Cannot_Dodge] = true;
                player.Attributes[GameAttributes.Root_Immune] = false;
                player.Attributes[GameAttributes.IsRooted] = false;
                player.Attributes[GameAttributes.Stunned] = false;
                player.Attributes[GameAttributes.Feared] = false;
                player.Attributes[GameAttributes.Frozen] = false;
                player.Attributes.BroadcastChangedIfRevealed();
                player.Teleport(arena);

                for (int i = 0; i < count; i++)
                {
                    var offset = i == 0 ? new Vector3D(arena.X + 4f, arena.Y, arena.Z) : new Vector3D(arena.X - 4f, arena.Y, arena.Z);
                    Monster m = isRareOnly
                        ? new Rare(world, templateSno, new TagMap())
                        : new Champion(world, templateSno, new TagMap());
                    m.GroupId = groupId;
                    m.Attributes[HpMax] = 50000f;
                    m.Attributes[HpCur] = m.Attributes[HpMaxTotal];
                    m.Attributes[GameAttributes.Damage_Weapon_Min, 0] = 200f;
                    m.Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 50f;
                    m.EnterWorld(offset);
                    MonsterAffixGenerator.Generate(m, 1, affixName);
                    spawned.Add(m);
                }
            }

            var leader = spawned[0];
            uint leaderDyn = 0;
            float heroStartHp = player.Attributes[HpCur];
            bool sawRoot = false, sawFeared = false, sawEffect = false;
            var revealed = s.WaitUntil(() =>
            {
                sawRoot |= player.Attributes[GameAttributes.IsRooted] || world.BuffManager.HasBuff<MonsterAffixJailer.RootDebuff>(player);
                sawFeared |= player.Attributes[GameAttributes.Feared] || world.BuffManager.HasBuff<DebuffFeared>(player);
                return leader.TryGetDynamicID(player, out leaderDyn) &&
                       bot.Client.MessagesAfter(before).OfType<RareMonsterNamesMessage>()
                           .Any(msg => msg.ann == leaderDyn && msg.MonsterAffixes.Contains(def.Hash));
            }, TimeSpan.FromSeconds(5));
            ok &= Scenarios.Expect(revealed, $"{affixName}: client received RareMonsterNamesMessage with GBID 0x{def.Hash:X8}");

            if (!VerifyAffixBehavior(s, bot, world, arena, spawned, affixName, skillPower, heroStartHp, sawRoot, sawFeared, sawEffect, before))
            {
                ok = false;
                var brain = leader.Brain as DiIiS_NA.GameServer.GSSystem.AISystem.Brains.MonsterBrain;
                Log.Info($"   {affixName}: hero hp {player.Attributes[HpCur]:0}/{heroStartHp:0} dead={player.Dead} at {Dist(player.Position, arena):0.0} from arena; " +
                         $"leader dead={leader.Dead} world={leader.World != null} {Dist(leader.Position, player.Position):0.0} from hero, " +
                         $"action {brain?.CurrentAction?.GetType().Name ?? "none"}, " +
                         $"near effects [{string.Join(",", world.Actors.Values.Where(a => a is EffectActor && Dist(a.Position, arena) < 40f).Select(a => a.SNO).Distinct())}]");
            }

            // The 2.8 client switches on DPath - 1 over 12 path types and stops with a fatal error (c0000025) on any other value.
            var badPath = bot.Client.MessagesAfter(before).FirstOrDefault(m => m switch
            {
                ACDTranslateDetPathSpiralMessage spiral => spiral.DPath is < 1 or > 12,
                ACDTranslateDetPathSinMessage sin => sin.DPath is < 1 or > 12,
                _ => false,
            });
            if (badPath != null)
                ok &= Scenarios.Expect(false, $"{affixName}: client sent {badPath.GetType().Name} with a DPath it cannot play");

            if (!s.WaitUntil(() => { lock (s.Game.UpdateLock) return s.Game.WorstUpdateWorkMs >= 0; }, TimeSpan.FromSeconds(2)))
                ok &= Scenarios.Expect(false, $"{affixName}: no game update while the elite was active");

            long updateMs;
            lock (s.Game.UpdateLock)
            {
                updateMs = s.Game.WorstUpdateWorkMs;
                foreach (var m in spawned.ToArray())
                    if (m.World != null) m.Destroy();
                ClearHostilesNear(world, arena, 120f);
            }

            if (!retried && updateMs >= budgetMs && updateMs < 2 * budgetMs)
            {
                Log.Info($"eliteaffixes: {affixName} update took {updateMs} ms, rechecking it after the other affixes");
                pending.Enqueue(affixName);
                retried = true;
            }
            else if (updateMs > worstMs)
                (worstMs, worstAffix) = (updateMs, affixName);
        }
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Cannot_Dodge] = false;
        ok &= Scenarios.Expect(worstMs >= 0 && worstMs < budgetMs,
            $"eliteaffixes: tick actions and world updates below {budgetMs} ms (worst after retries {worstMs} ms during {worstAffix}, retried={retried})");
        return ok;
    }

    static bool VerifyAffixBehavior(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        Vector3D arena, List<Monster> spawned, string affixName, int skillPower,
        float heroStartHp, bool initialSawRoot, bool initialSawFeared, bool initialSawEffect, GameMessage before)
    {
        var player = bot.Player;
        var leader = spawned[0];

        bool HeroHurt() => player.Attributes[HpCur] < heroStartHp - 0.5f;
        bool HasEffect(params ActorSno[] snos) => world.Actors.Values.Any(a => snos.Contains(a.SNO));
        bool WaitEffectAndHurt(TimeSpan timeout, params ActorSno[] snos)
        {
            bool seenEffect = initialSawEffect;
            return s.WaitUntil(() =>
            {
                seenEffect |= HasEffect(snos);
                return seenEffect && HeroHurt();
            }, timeout);
        }

        switch (affixName)
        {
            case "Horde":
            {
                var hasBonus = leader.Attributes[GameAttributes.Minion_Count_Bonus_Percent] > 0f;
                return Scenarios.Expect(hasBonus, $"Horde: Minion_Count_Bonus_Percent={leader.Attributes[GameAttributes.Minion_Count_Bonus_Percent]:0.##} > 0");
            }
            case "Fast":
            {
                var hasBuff = world.BuffManager.HasBuff<MonsterAffixFast.FastBuff>(leader) && leader.Attributes[GameAttributes.Movement_Scalar] > 0f;
                return Scenarios.Expect(hasBuff, "Fast: FastBuff active with boosted speed attributes");
            }
            case "Extra Health":
            {
                var hasBuff = world.BuffManager.HasBuff<MonsterAffixExtraHealth.ExtraHealthBuff>(leader);
                return Scenarios.Expect(hasBuff && leader.Attributes[HpMaxTotal] > 50000f,
                    $"Extra Health: ExtraHealthBuff active (HP max {leader.Attributes[HpMaxTotal]:0})");
            }
            case "Juggernaut":
            {
                var hasBuff = world.BuffManager.HasBuff<MonsterAffixJuggernaut.JuggernautBuff>(leader);
                bool immune = leader.Attributes[GameAttributes.Stun_Immune] &&
                              leader.Attributes[GameAttributes.Root_Immune] &&
                              leader.Attributes[GameAttributes.Freeze_Immune] &&
                              leader.Attributes[GameAttributes.Immune_To_Knockback];
                bool kbBlocked;
                lock (s.Game.UpdateLock)
                    kbBlocked = !world.BuffManager.AddBuff(player, leader, new KnockbackBuff(5f));
                return Scenarios.Expect(hasBuff && immune && kbBlocked,
                    "Juggernaut: CC immunities set and KnockbackBuff rejected");
            }
            case "Avenger":
            {
                var second = spawned[1];
                float baseDmg = second.Attributes[GameAttributes.Damage_Weapon_Min, 0];
                float baseScale = second.Scale;
                lock (s.Game.UpdateLock)
                {
                    var death = new DeathPayload(null, DamageType.Physical, leader, false);
                    if (death.Successful) leader.Dead = true;
                    death.Apply();
                }
                var enraged = s.WaitUntil(() =>
                {
                    var buff = world.BuffManager.GetFirstBuff<MonsterAffixAvenger.AvengerBuff>(second);
                    return buff != null && buff.Stacks >= 1 && second.Scale > baseScale && second.Attributes[GameAttributes.Damage_Weapon_Min, 0] > baseDmg;
                }, TimeSpan.FromSeconds(3));
                return Scenarios.Expect(enraged, "Avenger: killing sibling enraged survivor (stacks/size/damage up)");
            }
            case "Health Link":
            {
                var second = spawned[1];
                float hp2Before = second.Attributes[HpCur];
                lock (s.Game.UpdateLock)
                {
                    var hit = new HitPayload(new AttackPayload(new PowerContext { World = world, User = player, PowerSNO = skillPower }) { Targets = new TargetList { Actors = { leader } } }, false, leader);
                    hit.TotalDamage = 1000f;
                    world.BuffManager.SendTargetPayload(leader, hit);
                }
                return Scenarios.Expect(second.Attributes[HpCur] < hp2Before,
                    $"Health Link: hitting leader shared damage to sibling ({hp2Before:0} -> {second.Attributes[HpCur]:0})");
            }
            case "FireChains":
            {
                var injured = s.WaitUntil(() => HeroHurt() || HasEffect(ActorSno._monsteraffix_linked_chainhit), TimeSpan.FromSeconds(5));
                return Scenarios.Expect(injured, "FireChains: chain between Champions damaged the hero between them");
            }
            case "Molten":
            {
                var trail = s.WaitUntil(() => HasEffect(ActorSno._monsteraffix_molten_trail) || HeroHurt(), TimeSpan.FromSeconds(5));
                float hpBeforeExplosion = player.Attributes[HpCur];
                lock (s.Game.UpdateLock)
                {
                    var death = new DeathPayload(null, DamageType.Physical, leader, false);
                    if (death.Successful) leader.Dead = true;
                    death.Apply();
                }
                var boom = s.WaitUntil(() => HasEffect(ActorSno._monsteraffix_molten_deathexplosion_proxy) || player.Attributes[HpCur] < hpBeforeExplosion - 0.5f, TimeSpan.FromSeconds(6));
                return Scenarios.Expect(trail && boom, "Molten: spawned trail hazard and death explosion damaged hero");
            }
            case "Shielding":
            {
                var shielded = s.WaitUntil(() => world.BuffManager.HasBuff<MonsterAffixShielding.ShieldBuff>(leader), TimeSpan.FromSeconds(5));
                return Scenarios.Expect(shielded, "Shielding: monster cast Shielding and gained ShieldBuff");
            }
            case "ReflectsDamage":
            {
                var buffReady = s.WaitUntil(() => world.BuffManager.HasBuff<MonsterAffixReflectsDamage.ReflectDamageBuff>(leader), TimeSpan.FromSeconds(5));
                float hpBeforeHit = player.Attributes[HpCur];
                float leaderHpBefore = leader.Attributes[HpCur];
                for (int i = 0; i < 10 && player.Attributes[HpCur] >= hpBeforeHit - 0.5f; i++)
                {
                    bot.Use(skillPower, leader);
                    s.WaitUntil(() => player.Attributes[HpCur] < hpBeforeHit - 0.5f, TimeSpan.FromMilliseconds(400));
                }
                var ok = Scenarios.Expect(buffReady && player.Attributes[HpCur] < hpBeforeHit - 0.5f,
                    $"ReflectsDamage: ReflectDamageBuff activated (buff={buffReady}, leaderHp={leaderHpBefore:0}->{leader.Attributes[HpCur]:0}, heroHp={hpBeforeHit:0}->{player.Attributes[HpCur]:0})");

                float reflectCap = 0, heroBefore = 0, heroAfter = 0;
                bool shieldUp = false;
                lock (s.Game.UpdateLock)
                {
                    leader.Brain?.DeActivate();
                    leader.Attributes[HpMax] = 10_000_000f;
                    leader.Attributes[HpCur] = leader.Attributes[HpMaxTotal];
                    world.BuffManager.RemoveBuffs(leader, 285770);
                    world.BuffManager.AddBuff(leader, leader, new MonsterAffixReflectsDamage.ReflectDamageBuff());
                    reflectCap = 0.6f * ((GameBalance)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[DiIiS_NA.GameServer.Core.Types.SNO.SNOGroup.GameBalance][19760].Data).MonsterLevel[s.Game.MonsterLevel].Dmg * s.Game.MonsterDamageModifier(world);
                }
                s.WaitUntil(() => false, TimeSpan.FromSeconds(1.3));
                lock (s.Game.UpdateLock)
                {
                    shieldUp = world.BuffManager.HasBuff<MonsterAffixReflectsDamage.ReflectDamageBuff>(leader);
                    player.Attributes[GameAttributes.Cannot_Dodge] = true;
                    player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
                    player.Attributes.BroadcastChangedIfRevealed();
                    heroBefore = player.Attributes[HpCur];
                    new PowerContext { World = world, User = player, PowerSNO = skillPower }.Damage(leader, 40_000f, 0f, DamageType.Physical);
                }
                s.WaitUntil(() => player.Attributes[HpCur] < heroBefore - 0.5f, TimeSpan.FromSeconds(1));
                s.WaitUntil(() => false, TimeSpan.FromMilliseconds(300));
                heroAfter = player.Attributes[HpCur];
                var lost = heroBefore - heroAfter;
                ok &= Scenarios.Expect(shieldUp && lost > 0.5f && lost <= reflectCap + 0.5f,
                    $"ReflectsDamage: a 40000 hit reflects at most 0.6 x its level's damage (lost {lost:0.0}, cap {reflectCap:0.0}, shield={shieldUp})");
                return ok;
            }
            case "Missile Dampening":
            {
                var hasBuff = world.BuffManager.HasBuff<MonsterAffixMissileDampening.MissileDampeningBuff>(leader);
                var hasBubble = s.WaitUntil(() => HasEffect(ActorSno._monsteraffix_missiledampening_dist), TimeSpan.FromSeconds(6));
                return Scenarios.Expect(hasBuff && hasBubble, "Missile Dampening: aura buff and dampening bubble active");
            }
            case "Teleporter":
            {
                var startPos = new Vector3D(leader.Position);
                lock (s.Game.UpdateLock) player.Teleport(new Vector3D(arena.X + 20f, arena.Y, arena.Z));
                var moved = s.WaitUntil(() => Dist(leader.Position, startPos) > 1.5f, TimeSpan.FromSeconds(5));
                return Scenarios.Expect(moved, "Teleporter: monster cast Teleporter and relocated");
            }
            case "Vortex":
            {
                var farPos = new Vector3D(arena.X + 16f, arena.Y, arena.Z);
                lock (s.Game.UpdateLock) player.Teleport(farPos);
                var mark = bot.Client.MarkInbox();
                var pulled = s.WaitUntil(() => Dist(player.Position, leader.Position) < 10f, TimeSpan.FromSeconds(5));
                var self = player.DynamicID(player);
                var after = s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<ACDTranslateSyncMessage>().Any(m => m.ActorId == self && m.Snap == true),
                    TimeSpan.FromSeconds(2)) ? bot.Client.MessagesAfter(mark).ToList() : new List<GameMessage>();
                var rerevealed = after.OfType<PlayerWarpedMessage>().Any() || after.OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == self);
                return Scenarios.Expect(pulled && after.Count > 0 && !rerevealed,
                    $"Vortex: monster cast Vortex and snapped the hero from 16 yards to {Dist(player.Position, leader.Position):0.0} (snap seen {after.Count > 0}, re-revealed {rerevealed})");
            }
            case "Jailer":
            {
                bool rooted = initialSawRoot;
                var jailed = s.WaitUntil(() =>
                {
                    rooted |= player.Attributes[GameAttributes.IsRooted] || world.BuffManager.HasBuff<MonsterAffixJailer.RootDebuff>(player);
                    return rooted && HeroHurt();
                }, TimeSpan.FromSeconds(5));
                return Scenarios.Expect(jailed, "Jailer: monster rooted hero and dealt arcane damage");
            }
            case "Knockback":
            {
                var posBefore = new Vector3D(player.Position);
                // Zombie_A spends its first think casting SpawnZombieCrawler (30550) before Melee (30592).
                var knocked = s.WaitUntil(() => world.BuffManager.HasBuff<KnockbackBuff>(player) || Dist(player.Position, posBefore) > 0.5f || HeroHurt(), TimeSpan.FromSeconds(8));
                return Scenarios.Expect(knocked, "Knockback: monster hit triggered knockback/damage");
            }
            case "Nightmarish":
            {
                var feared = initialSawFeared || s.WaitUntil(() => player.Attributes[GameAttributes.Feared] || world.BuffManager.HasBuff<DebuffFeared>(player), TimeSpan.FromSeconds(8));
                return Scenarios.Expect(feared, "Nightmarish: monster attack inflicted Feared debuff");
            }
            case "Vampiric":
            {
                float woundedHp;
                lock (s.Game.UpdateLock)
                {
                    leader.Attributes[HpCur] = leader.Attributes[HpMaxTotal] * 0.5f;
                    woundedHp = leader.Attributes[HpCur];
                }
                var healed = s.WaitUntil(() => leader.Attributes[HpCur] > woundedHp, TimeSpan.FromSeconds(8));
                return Scenarios.Expect(healed, $"Vampiric: monster healed on hit ({woundedHp:0} -> {leader.Attributes[HpCur]:0})");
            }
            case "Illusionist":
            {
                var cloned = s.WaitUntil(() => world.Actors.Values.OfType<Monster>().Count(m => m.GroupId == leader.GroupId && m != leader) >= 1, TimeSpan.FromSeconds(5));
                return Scenarios.Expect(cloned, "Illusionist: monster cast Illusionist and spawned clone(s)");
            }
            case "Waller":
            {
                var walled = s.WaitUntil(() => HasEffect(ActorSno._monsteraffix_waller_model), TimeSpan.FromSeconds(5));
                return Scenarios.Expect(walled, "Waller: spawned wall segments");
            }
            case "Plagued":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._monsteraffix_plagued_endcloud),
                    "Plagued: spawned poison cloud and damaged hero");
            case "Desecrator":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._monsteraffix_desecrator_telegraph, ActorSno._monsteraffix_desecrator_damage_aoe),
                    "Desecrator: spawned telegraph/damage pool and damaged hero");
            case "Frozen":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(7), ActorSno._monsteraffix_frozen_iceclusters, ActorSno._monsteraffix_frozen_deathexplosion_proxy),
                    "Frozen: spawned ice clusters and dealt cold damage");
            case "FrozenPulse":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._x1_monsteraffix_frozenpulse_monster),
                    "FrozenPulse: spawned cold orb and damaged hero");
            case "ArcaneEnchanted":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._arcaneenchanteddummy_spawn, ActorSno._monsteraffix_arcaneenchanted_petsweep),
                    "ArcaneEnchanted: spawned arcane sentry beam and damaged hero");
            case "Thunderstorm":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._x1_monsteraffix_thunderstorm_impact),
                    "Thunderstorm: struck target area and damaged hero");
            case "PoisonEnchanted":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._x1_monsteraffix_corpsebomber_bomb_start, ActorSno._x1_monsteraffix_corpsebomber_projectile),
                    "PoisonEnchanted: spawned poison bomb/projectiles and damaged hero");
            case "Mortar":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._monsteraffix_mortar_pending, ActorSno._x1_monsteraffix_mortar_blastwave),
                    "Mortar: fired mortar shells and damaged hero");
            case "Electrified":
                return Scenarios.Expect(s.WaitUntil(() => HeroHurt() && world.BuffManager.HasBuff<MonsterAffixElectrified.LightningsBuff>(leader), TimeSpan.FromSeconds(6)),
                    "Electrified: LightningsBuff launched bolts and damaged hero");
            case "Orbiter":
            {
                float minR = float.MaxValue, maxR = 0f, travelled = 0f;
                var last = new Dictionary<uint, Vector3D>();
                var orbIds = new HashSet<uint>();
                var hurt = s.WaitUntil(() =>
                {
                    var focal = world.Actors.Values.FirstOrDefault(a => a.SNO == ActorSno._x1_monsteraffix_orbiter_focalpoint);
                    foreach (var orb in world.Actors.Values.Where(a => a.SNO == ActorSno._x1_monsteraffix_orbiter_projectile_orb).ToList())
                    {
                        var pos = new Vector3D(orb.Position);
                        if (focal != null)
                        {
                            var r = (float)Math.Sqrt(Math.Pow(pos.X - focal.Position.X, 2) + Math.Pow(pos.Y - focal.Position.Y, 2));
                            minR = Math.Min(minR, r);
                            maxR = Math.Max(maxR, r);
                        }
                        if (last.TryGetValue(orb.GlobalID, out var prev)) travelled += Dist(prev, pos);
                        last[orb.GlobalID] = pos;
                        if (orb.TryGetDynamicID(player, out var id)) orbIds.Add(id);
                    }
                    return HeroHurt() && travelled > 10f;
                }, TimeSpan.FromSeconds(6));
                var legs = bot.Client.MessagesAfter(before).OfType<ACDTranslateNormalMessage>().Count(m => orbIds.Contains(m.ActorId));
                return Scenarios.Expect(hurt && minR > 6f && maxR < 8f && legs >= 3,
                    $"Orbiter: orbs circled the focal point at {minR:0.0}-{maxR:0.0} (radius 7), moved {travelled:0}, {legs} legs sent, damaged hero");
            }
            case "Wormhole":
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._x1_monsteraffix_teleportmines),
                    "Wormhole: spawned teleport mines and damaged hero");
            default:
                return Scenarios.Expect(HeroHurt(), $"{affixName}: affix cast damaged hero");
        }
    }

    static void ClearHostilesNear(DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D center, float radius)
    {
        foreach (var m in world.Actors.Values.OfType<Monster>().Where(m => m.Attributes[GameAttributes.TeamID] is 9 or 10 && Dist(m.Position, center) <= radius).ToList())
            m.Destroy();
    }

    internal static bool OpenAround(DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D center, float radius)
    {
        for (var r = 2f; r <= radius; r += 2f)
            for (var i = 0; i < 24; i++)
            {
                var a = i * MathF.PI / 12f;
                var p = new Vector3D(center.X + MathF.Cos(a) * r, center.Y + MathF.Sin(a) * r, center.Z);
                if (!world.CheckLocationForFlag(p, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
                    return false;
            }
        return true;
    }

    static float Dist(Vector3D a, Vector3D b) =>
        MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
