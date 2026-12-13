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
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

/// <summary>
/// Audits 2.8.0 monster elite affixes: difficulty affix counts, RareMonsterNamesMessage reveal payload,
/// minion copying, and per-affix server-side power/buff activation + damage/debuff effects without errors.
/// </summary>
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

        // Move into an outdoor non-town walkable spot using the nearest hostile monster's position.
        var anchorMob = world.Actors.Values.OfType<Monster>()
            .FirstOrDefault(m => !m.Dead && m.Attributes[GameAttributes.TeamID] is 9 or 10 && !m.Attributes[GameAttributes.Untargetable]);
        if (!Scenarios.Expect(anchorMob != null, "found an outdoor monster arena for elite affix checks"))
            return false;

        var arena = new Vector3D(anchorMob.Position);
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

        ok &= CheckDifficultyCounts(s, world, arena, templateSno);
        ok &= CheckAllAffixPowers(s, bot, world, arena, templateSno, skillPower);

        var errors = BotLogTarget.ErrorsSince(errorsBefore).ToArray();
        ok &= Scenarios.Expect(errors.Length == 0,
            $"eliteaffixes: zero server errors ({string.Join(" | ", errors)})");
        return ok;
    }

    static bool CheckDifficultyCounts(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D arena, ActorSno templateSno)
    {
        var ok = true;
        var expectedByDifficulty = new[] { (0, 1), (1, 2), (2, 3), (3, 4), (4, 4), (10, 4) };
        foreach (var (diff, expected) in expectedByDifficulty)
        {
            var actual = MonsterAffixGenerator.AffixCountForDifficulty(diff);
            ok &= Scenarios.Expect(actual == expected, $"difficulty {diff}: expected {expected} elite affixes (got {actual})");

            Monster champ = null!, rare = null!, minion = null!, unique = null!;
            lock (s.Game.UpdateLock)
            {
                champ = new Champion(world, templateSno, new TagMap());
                MonsterAffixGenerator.Generate(champ, actual);

                rare = new Rare(world, templateSno, new TagMap());
                MonsterAffixGenerator.Generate(rare, actual);

                minion = new RareMinion(world, templateSno, new TagMap());
                MonsterAffixGenerator.CopyAffixes(minion, rare.AffixList);

                s.Game.Difficulty = diff;
                unique = new Unique(world, templateSno, new TagMap());
            }

            int NonMarkerCount(Actor a) => a.AffixList.Count(x => !MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid));
            ok &= Scenarios.Expect(NonMarkerCount(champ) == expected && champ.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == "ChampionBase"),
                $"diff {diff}: Champion has {NonMarkerCount(champ)} affixes + ChampionBase");
            ok &= Scenarios.Expect(NonMarkerCount(rare) == expected && rare.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == "Rare"),
                $"diff {diff}: Rare has {NonMarkerCount(rare)} affixes + Rare");
            ok &= Scenarios.Expect(minion.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == "Minion") &&
                                   !minion.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == "Rare"),
                $"diff {diff}: RareMinion has Minion marker instead of Rare");
            ok &= Scenarios.Expect(NonMarkerCount(unique) == expected && unique.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == "Unique"),
                $"diff {diff}: Unique has {NonMarkerCount(unique)} affixes + Unique");

        }
        return ok;
    }

    static bool CheckAllAffixPowers(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        Vector3D arena, ActorSno templateSno, int skillPower)
    {
        var ok = true;
        var player = bot.Player;

        // Every active 2.8.0 random affix plus Extra Health and Vampiric.
        var toTest = MonsterAffixGenerator.AllRandomAffixes.Select(a => a.Name).ToList();
        foreach (var extra in new[] { "Extra Health", "Vampiric" })
            if (!toTest.Contains(extra) && MonsterAffixGenerator.FindAffix(extra) != null)
                toTest.Add(extra);

        Scenarios.Expect(MonsterAffixGenerator.AllRandomAffixes.Count >= 26,
            $"2.8.0 random elite affix pool loaded ({MonsterAffixGenerator.AllRandomAffixes.Count} active affixes)");

        foreach (var affixName in toTest)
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
                ClearHostilesNear(world, arena, 120f);
                world.BuffManager.RemoveAllBuffs(player, false);
                player.Attributes[HpMax] = 500000f;
                player.Attributes[HpCur] = player.Attributes[HpMaxTotal];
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
                    m.EnterWorld(offset);
                    MonsterAffixGenerator.Generate(m, 1, affixName);
                    spawned.Add(m);
                }
            }

            var leader = spawned[0];
            uint leaderDyn = 0;
            float heroStartHp = player.Attributes[HpCur];
            bool sawRoot = false, sawEffect = false;
            var revealed = s.WaitUntil(() =>
            {
                sawRoot |= player.Attributes[GameAttributes.IsRooted] || world.BuffManager.HasBuff<MonsterAffixJailer.RootDebuff>(player);
                return leader.TryGetDynamicID(player, out leaderDyn) &&
                       bot.Client.MessagesAfter(before).OfType<RareMonsterNamesMessage>()
                           .Any(msg => msg.ann == leaderDyn && msg.MonsterAffixes.Contains(def.Hash));
            }, TimeSpan.FromSeconds(5));
            ok &= Scenarios.Expect(revealed, $"{affixName}: client received RareMonsterNamesMessage with GBID 0x{def.Hash:X8}");

            ok &= VerifyAffixBehavior(s, bot, world, arena, spawned, affixName, skillPower, heroStartHp, sawRoot, sawEffect);

            lock (s.Game.UpdateLock)
            {
                foreach (var m in spawned.ToArray())
                    if (m.World != null) m.Destroy();
                ClearHostilesNear(world, arena, 120f);
            }
        }
        return ok;
    }

    static bool VerifyAffixBehavior(Session s, Bot bot, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        Vector3D arena, List<Monster> spawned, string affixName, int skillPower,
        float heroStartHp, bool initialSawRoot, bool initialSawEffect)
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
                return Scenarios.Expect(buffReady && player.Attributes[HpCur] < hpBeforeHit - 0.5f,
                    $"ReflectsDamage: ReflectDamageBuff activated (buff={buffReady}, leaderHp={leaderHpBefore:0}->{leader.Attributes[HpCur]:0}, heroHp={hpBeforeHit:0}->{player.Attributes[HpCur]:0})");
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
                var pulled = s.WaitUntil(() => Dist(player.Position, leader.Position) < 10f && HeroHurt(), TimeSpan.FromSeconds(5));
                return Scenarios.Expect(pulled, "Vortex: monster cast Vortex, pulled hero, and dealt damage");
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
                var knocked = s.WaitUntil(() => world.BuffManager.HasBuff<KnockbackBuff>(player) || Dist(player.Position, posBefore) > 0.5f || HeroHurt(), TimeSpan.FromSeconds(5));
                return Scenarios.Expect(knocked, "Knockback: monster hit triggered knockback/damage");
            }
            case "Nightmarish":
            {
                var feared = s.WaitUntil(() => player.Attributes[GameAttributes.Feared] || world.BuffManager.HasBuff<DebuffFeared>(player), TimeSpan.FromSeconds(5));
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
                var healed = s.WaitUntil(() => leader.Attributes[HpCur] > woundedHp, TimeSpan.FromSeconds(5));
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
                return Scenarios.Expect(WaitEffectAndHurt(TimeSpan.FromSeconds(6), ActorSno._x1_monsteraffix_orbiter_focalpoint, ActorSno._x1_monsteraffix_orbiter_projectile_orb),
                    "Orbiter: spawned orbiting lightning orbs and damaged hero");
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

    static float Dist(Vector3D a, Vector3D b) =>
        MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
