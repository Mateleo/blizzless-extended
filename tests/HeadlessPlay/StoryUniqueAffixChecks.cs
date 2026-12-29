using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

internal static class StoryUniqueAffixChecks
{
    private readonly record struct FixedUniqueCase(string Label, ActorSno Sno, int Level, string[] ExpectedAffixes);

    private static readonly FixedUniqueCase[] ReportedActOneUniques =
    {
        new("Headcleaver (72095/15)", ActorSno._skeleton_a_cain_unique, 4, new[] { "Extra Health" }),
        new("Mira Eamon (72221/51)", ActorSno._zombiefemale_a_blacksmitha, 6, new[] { "Fast", "Knockback" }),
        new("Urzel Mordreg (73236/11)", ActorSno._townattack_summoner_unique, 20, new[] { "Molten" }),
        new("The Warden (72801/19)", ActorSno._gravedigger_warden, 25, new[] { "Jailer", "Molten", "Fast" }),
    };

    private static readonly FixedUniqueCase[] OtherScriptedUniques =
    {
        new("Wretched Queen (87700)", ActorSno._zombiefemale_unique_wretchedqueen, 2, Array.Empty<string>()),
        new("Chancellor Eamon (72221)", ActorSno._ghost_a_unique_chancellor, 12, new[] { "Teleporter", "Knockback" }),
        new("Nigel Cutthroat (72738)", ActorSno._graverobber_c_nigel, 15, new[] { "Extra Health", "Fast" }),
        new("Adria Torturer (Act II)", ActorSno._snakeman_caster_a_adriatorturer, 30, new[] { "Teleporter", "Desecrator" }),
        new("Shade of Radament (Act II)", ActorSno._fastmummy_a_shadeofradament, 30, Array.Empty<string>()),
        new("Azmodan Mouth proxy (Act III)", ActorSno._azmodan_mouth, 45, Array.Empty<string>()),
        new("Burned Ram Guard (Act V)", ActorSno._x1_bigred_chronodemon_burned_ramguard, 65, new[] { "Teleporter", "ReflectsDamage", "Waller" }),
        new("Battering Ram Boss (Act V)", ActorSno._x1_westmarchbrute_batteringramboss, 65, Array.Empty<string>()),
        new("World Unique FleshPitFlyer_A_Unique_02", ActorSno._fleshpitflyer_a_unique_02, 15, new[] { "Molten", "Mortar", "Desecrator" }),
        new("World Unique SandShark_Unique_Mother", ActorSno._sandshark_unique_mother, 30, new[] { "Electrified" }),
    };

    public static bool Run(Options o)
    {
        var errorsBefore = BotLogTarget.ErrorCount;
        var ok = true;

        using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"suaf{Guid.NewGuid():N}"), act: 0, level: 4);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var player = s.Bot0.Player;
        var world = player.World;

        var savedDifficulty = s.Game.Difficulty;
        var savedLevel = s.Game.MonsterLevel;
        try
        {
            foreach (var diff in new[] { 0, 1 })
            {
                var diffName = diff == 0 ? "Normal" : "Hard";
                foreach (var c in ReportedActOneUniques)
                    ok &= CheckFixedUnique(s, world, player, c, diff, diffName, rolls: 50);
            }

            ok &= CheckReportedUniquePowers(s, world);

            foreach (var c in OtherScriptedUniques)
                ok &= CheckFixedUnique(s, world, player, c, difficulty: 1, diffName: "Hard", rolls: 20);

            ok &= CheckRandomUnique(s, world, "Ezek (SwordOfJustice, fixed+1 rand)",
                ActorSno._triunesummoner_a_unique_swordofjustice, level: 18,
                fixedAffixes: new[] { "Electrified" }, randomCount: 1,
                allowedRandomPool: new[] { "ArcaneEnchanted", "Desecrator", "Jailer", "Nightmarish" }, rolls: 40);

            ok &= CheckRandomUnique(s, world, "Tormented Behemoth (LeoricBoss, 1 rand)",
                ActorSno._unburied_a_unique_leoricboss, level: 24,
                fixedAffixes: Array.Empty<string>(), randomCount: 1,
                allowedRandomPool: new[] { "ArcaneEnchanted", "Desecrator", "Jailer", "Nightmarish" }, rolls: 40);

            ok &= CheckRandomUnique(s, world, "World/Bounty Unburied_C_Unique_01 (3 rand)",
                ActorSno._unburied_c_unique_01, level: 70,
                fixedAffixes: Array.Empty<string>(), randomCount: 3,
                allowedRandomPool: null, rolls: 30);

            ok &= CheckEliteLevelGating(s, world, level: 4, expectedCount: 1,
                allowedPool: new[] { "Knockback", "Plagued", "Teleporter", "Vortex", "Waller" }, rollsPerKind: 50);

            ok &= CheckEliteLevelGating(s, world, level: 15, expectedCount: 1,
                allowedPool: new[] { "Electrified", "Frozen", "Illusionist", "Molten", "Mortar" }, rollsPerKind: 40);

            ok &= CheckEliteLevelGating(s, world, level: 20, expectedCount: 1,
                allowedPool: new[] { "ArcaneEnchanted", "Desecrator", "FrozenPulse", "Jailer", "Nightmarish" }, rollsPerKind: 40);

            ok &= CheckDisallowedAffixes(s, world, ActorSno._rockworm_a, "Rockworm", new[] { "Teleporter" }, rolls: 60);
            ok &= CheckDisallowedAffixes(s, world, ActorSno._corpulent_a, "Corpulent", new[] { "Frozen", "Illusionist" }, rolls: 60);
        }
        finally
        {
            lock (s.Game.UpdateLock)
            {
                s.Game.Difficulty = savedDifficulty;
                s.Game.UpdateLevel(savedLevel);
            }
        }

        var errors = BotLogTarget.ErrorsSince(errorsBefore)
            .Where(e => !(e.StartsWith("Game: took [", StringComparison.Ordinal) && e.Contains("ms] more than Game.UpdateFrequency [")))
            .ToArray();
        ok &= Scenarios.Expect(errors.Length == 0,
            $"storyuniqueaffixes: zero non-timing server errors ({string.Join(" | ", errors)})");
        return ok;
    }

    static List<string> NonMarkerNames(Actor actor) =>
        actor.AffixList
            .Where(x => !MonsterAffixGenerator.IsMarkerAffix(x.AffixGbid))
            .Select(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name ?? $"0x{x.AffixGbid:X8}")
            .ToList();

    static bool HasMarker(Actor actor, string name) =>
        actor.AffixList.Any(x => MonsterAffixGenerator.FindAffix(x.AffixGbid)?.Name == name);

    static bool CheckFixedUnique(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player player, FixedUniqueCase c, int difficulty, string diffName, int rolls)
    {
        var spread = new Dictionary<string, int>(StringComparer.Ordinal);
        int matches = 0, markerOk = 0, msgOk = 0;
        var expectedKey = string.Join("+", c.ExpectedAffixes);

        lock (s.Game.UpdateLock)
        {
            s.Game.Difficulty = difficulty;
            s.Game.UpdateLevel(c.Level);
        }

        for (int i = 0; i < rolls; i++)
        {
            lock (s.Game.UpdateLock)
            {
                var actor = ActorFactory.Create(world, c.Sno, new TagMap()) as Unique;
                if (actor != null)
                {
                    var names = NonMarkerNames(actor);
                    var key = string.Join("+", names);
                    spread[key] = spread.GetValueOrDefault(key) + 1;
                    if (names.SequenceEqual(c.ExpectedAffixes)) matches++;
                    if (HasMarker(actor, "Unique")) markerOk++;
                    var rareMsg = actor.CreateRareNamesMessage(player);
                    if (c.ExpectedAffixes.Length == 0 ? rareMsg == null : rareMsg != null && rareMsg.MonsterAffixes[0] != -1)
                        msgOk++;
                    actor.Destroy();
                }
            }
        }

        var topSpread = string.Join(", ", spread.OrderByDescending(kv => kv.Value).Take(8)
            .Select(kv => $"[{(kv.Key.Length == 0 ? "none" : kv.Key)}]:{kv.Value}"));
        Log.Info($"SPREAD {c.Label} lvl={c.Level} {diffName} ({rolls} rolls): {topSpread}");

        return Scenarios.Expect(matches == rolls && markerOk == rolls && msgOk == rolls,
            $"{c.Label} lvl {c.Level} {diffName}: {matches}/{rolls} exact fixed affixes [{(expectedKey.Length == 0 ? "none" : expectedKey)}], " +
            $"Unique marker {markerOk}/{rolls}, RareNamesMsg {msgOk}/{rolls} (spread: {topSpread})");
    }

    static bool CheckReportedUniquePowers(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world)
    {
        var ok = true;
        lock (s.Game.UpdateLock)
        {
            s.Game.Difficulty = 1;

            s.Game.UpdateLevel(4);
            var headcleaver = ActorFactory.Create(world, ActorSno._skeleton_a_cain_unique, new TagMap()) as Unique;
            ok &= Scenarios.Expect(headcleaver != null && world.BuffManager.HasBuff<MonsterAffixExtraHealth.ExtraHealthBuff>(headcleaver),
                "Headcleaver activates ExtraHealthBuff from fixed GBIdAffixes");
            headcleaver?.Destroy();

            s.Game.UpdateLevel(6);
            var mira = ActorFactory.Create(world, ActorSno._zombiefemale_a_blacksmitha, new TagMap()) as Unique;
            ok &= Scenarios.Expect(mira != null &&
                                   world.BuffManager.HasBuff<MonsterAffixFast.FastBuff>(mira) &&
                                   world.BuffManager.HasBuff<MonsterAffixKnockback.KnockbackTriggerBuff>(mira) &&
                                   !world.BuffManager.HasBuff<MonsterAffixMolten.MoltenBuff>(mira),
                "Mira Eamon activates FastBuff and KnockbackTriggerBuff, not MoltenBuff");
            mira?.Destroy();

            s.Game.UpdateLevel(20);
            var urzel = ActorFactory.Create(world, ActorSno._townattack_summoner_unique, new TagMap()) as Unique;
            ok &= Scenarios.Expect(urzel != null && world.BuffManager.HasBuff<MonsterAffixMolten.MoltenBuff>(urzel),
                "Urzel Mordreg activates MoltenBuff from fixed GBIdAffixes");
            urzel?.Destroy();

            s.Game.UpdateLevel(25);
            var warden = ActorFactory.Create(world, ActorSno._gravedigger_warden, new TagMap()) as Unique;
            var wardenBrain = warden?.Brain as MonsterBrain;
            ok &= Scenarios.Expect(warden != null &&
                                   wardenBrain != null &&
                                   wardenBrain.PresetPowers.ContainsKey(222744) &&
                                   world.BuffManager.HasBuff<MonsterAffixMolten.MoltenBuff>(warden) &&
                                   world.BuffManager.HasBuff<MonsterAffixFast.FastBuff>(warden) &&
                                   !wardenBrain.PresetPowers.ContainsKey(226294) &&
                                   !wardenBrain.PresetPowers.ContainsKey(231118),
                "The Warden activates Jailer (222744), MoltenBuff, and FastBuff, not Waller");
            warden?.Destroy();
        }
        return ok;
    }

    static bool CheckRandomUnique(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        string label, ActorSno sno, int level, string[] fixedAffixes, int randomCount, string[] allowedRandomPool, int rolls)
    {
        var spread = new Dictionary<string, int>(StringComparer.Ordinal);
        var seenRandom = new HashSet<string>(StringComparer.Ordinal);
        int valid = 0;
        var allowed = allowedRandomPool != null ? new HashSet<string>(allowedRandomPool, StringComparer.Ordinal) : null;
        var fixedSet = new HashSet<string>(fixedAffixes, StringComparer.Ordinal);

        lock (s.Game.UpdateLock)
        {
            s.Game.Difficulty = 1;
            s.Game.UpdateLevel(level);
        }

        for (int i = 0; i < rolls; i++)
        {
            lock (s.Game.UpdateLock)
            {
                var actor = ActorFactory.Create(world, sno, new TagMap()) as Unique;
                if (actor != null)
                {
                    var names = NonMarkerNames(actor);
                    var key = string.Join("+", names);
                    spread[key] = spread.GetValueOrDefault(key) + 1;

                    var extras = names.Where(n => !fixedSet.Contains(n)).ToList();
                    foreach (var e in extras) seenRandom.Add(e);

                    bool hasAllFixed = fixedAffixes.All(names.Contains);
                    bool rightCount = names.Count == fixedAffixes.Length + randomCount && names.Distinct().Count() == names.Count;
                    bool poolOk = allowed == null || extras.All(allowed.Contains);
                    if (hasAllFixed && rightCount && poolOk && HasMarker(actor, "Unique"))
                        valid++;
                    actor.Destroy();
                }
            }
        }

        var topSpread = string.Join(", ", spread.OrderByDescending(kv => kv.Value).Take(8)
            .Select(kv => $"[{kv.Key}]:{kv.Value}"));
        Log.Info($"SPREAD {label} lvl={level} ({rolls} rolls): {topSpread}");

        return Scenarios.Expect(valid == rolls && seenRandom.Count >= 2,
            $"{label} lvl {level}: {valid}/{rolls} valid ({fixedAffixes.Length} fixed + {randomCount} allowed random, {seenRandom.Count} distinct random affixes seen; spread: {topSpread})");
    }

    static bool CheckEliteLevelGating(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        int level, int expectedCount, string[] allowedPool, int rollsPerKind)
    {
        var allowed = new HashSet<string>(allowedPool, StringComparer.Ordinal);
        var spread = new Dictionary<string, int>(StringComparer.Ordinal);
        var bad = new List<string>();

        lock (s.Game.UpdateLock)
            s.Game.UpdateLevel(level);

        for (int i = 0; i < rollsPerKind; i++)
        {
            lock (s.Game.UpdateLock)
            {
                foreach (var m in new Monster[] { new Champion(world, ActorSno._zombie_a, new TagMap()), new Rare(world, ActorSno._zombie_a, new TagMap()) })
                {
                    MonsterAffixGenerator.Generate(m, MonsterAffixGenerator.AffixCount(m));
                    var names = NonMarkerNames(m);
                    foreach (var n in names) spread[n] = spread.GetValueOrDefault(n) + 1;
                    if (names.Count != expectedCount || names.Any(n => !allowed.Contains(n)))
                        bad.Add($"{m.GetType().Name}[{string.Join(",", names)}]");
                    m.Destroy();
                }
            }
        }

        var summary = string.Join(", ", spread.OrderByDescending(kv => kv.Value).Take(10).Select(kv => $"{kv.Key}:{kv.Value}"));
        Log.Info($"SPREAD Elites lvl={level} ({rollsPerKind * 2} rolls): {summary}");

        return Scenarios.Expect(bad.Count == 0 && spread.Count >= 3,
            $"level {level} Champions/Rares roll {expectedCount} affix from level pool [{string.Join(", ", allowedPool)}] " +
            $"(bad={bad.Count} [{string.Join(" ", bad.Take(5))}], seen={summary})");
    }

    static bool CheckDisallowedAffixes(Session s, DiIiS_NA.GameServer.GSSystem.MapSystem.World world,
        ActorSno sno, string label, string[] disallowed, int rolls)
    {
        var forbidden = new HashSet<string>(disallowed, StringComparer.Ordinal);
        var violations = new List<string>();

        lock (s.Game.UpdateLock)
            s.Game.UpdateLevel(70);

        for (int i = 0; i < rolls; i++)
        {
            lock (s.Game.UpdateLock)
            {
                var m = new Rare(world, sno, new TagMap());
                MonsterAffixGenerator.Generate(m, MonsterAffixGenerator.AffixCount(m));
                var names = NonMarkerNames(m);
                var hit = names.Where(forbidden.Contains).ToList();
                if (hit.Count > 0) violations.Add(string.Join(",", hit));
                m.Destroy();
            }
        }

        return Scenarios.Expect(violations.Count == 0,
            $"{label} ({rolls} level-70 Rares): never rolls disallowed [{string.Join(", ", disallowed)}] (violations={violations.Count})");
    }
}
