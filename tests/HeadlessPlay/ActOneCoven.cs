using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;

namespace HeadlessPlay;

internal static class ActOneCoven
{
    const int Quest = 72546;
    const int WebGuyIntro = 191494;
    const int SpiderQueenEncounter = 181436;
    static readonly Vector3D ArenaSpot = new(149.439f, 121.452f, 13.794f);

    public static bool SpiderQueenScenario(Options o) =>
        SpiderQueenLive(o) & SpiderQueenResume31(o) & SpiderQueenResume19(o) & SpiderQueenCombat(o);

    static bool SpiderQueenLive(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sql{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 8, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = true;

        var townAttack = s.Game.GetWorld(WorldSno.trout_townattack);
        var cavePortal = townAttack.Actors.Values.OfType<Portal>()
            .FirstOrDefault(p => p.Destination?.DestLevelAreaSNO == 78572);
        if (!Scenarios.Expect(cavePortal != null, "Caverns of Araneae portal exists in trout_townattack"))
            return false;
        if (!EnterWorldAt(s, bot, townAttack, new Vector3D(cavePortal.Position.X + 2f, cavePortal.Position.Y, cavePortal.Position.Z)))
            return false;
        if (!Scenarios.Expect(s.WaitUntil(() => cavePortal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)),
                "Caverns of Araneae portal was revealed"))
            return false;

        var mark8 = bot.Client.MarkInbox();
        bot.Use(-1, cavePortal);
        var got17 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 17 &&
            player.World.SNO == WorldSno.a1dun_spidercave_01 &&
            bot.Client.MessagesAfter(mark8).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 17 && !m.Failed),
            TimeSpan.FromSeconds(15));
        ok &= Scenarios.Expect(got17, $"entering a1dun_spidercave_01 advanced 72546/8 -> 17 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got17) return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();

        var msgs8 = bot.Client.MessagesAfter(mark8).ToList();
        var idxCounter8 = msgs8.FindIndex(m => m is QuestCounterMessage c &&
            c.snoQuest == Quest && c.StepID == 8 && c.TaskIndex == 0 && c.Checked == 1);
        var idxStep17 = msgs8.FindIndex(m => m is QuestUpdateMessage u &&
            u.snoQuest == Quest && u.StepID == 17 && !u.Failed);
        ok &= Scenarios.Expect(idxCounter8 >= 0 && idxCounter8 < idxStep17,
            $"step 8 sent QuestCounterMessage(Checked=1) before step 17 (idxCounter8={idxCounter8}, idxStep17={idxStep17})");

        var mark17 = bot.Client.MarkInbox();
        lock (s.Game.UpdateLock)
        {
            player.Attributes[GameAttributes.Invulnerable] = true;
            s.Game.CurrentEncounter.Activated = true;
            s.Game.TeleportToBossEncounter(SpiderQueenEncounter);
        }
        var got31 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31 &&
            player.World.SNO == WorldSno.a1dun_spidercave_02 &&
            bot.Client.MessagesAfter(mark17).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 31 && !m.Failed),
            TimeSpan.FromSeconds(15));
        ok &= Scenarios.Expect(got31, $"entering a1dun_spidercave_02 advanced 72546/17 -> 31 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got31) return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));

        var chamber = player.World;
        ok &= ExpectQueenDormant(chamber, player, "on arrival at 72546/31");
        ok &= PlayWebWomanAndKillQueen(s, bot, chamber);
        return ok;
    }

    static bool SpiderQueenResume31(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sq31{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 31, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31,
            $"resumed save opens at 72546/31 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var chamber = s.Game.GetWorld(WorldSno.a1dun_spidercave_02);
        var start = chamber.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        if (!EnterWorldAt(s, bot, chamber, start)) return false;

        ok &= ExpectQueenDormant(chamber, player, "on resumed 72546/31");
        ok &= PlayWebWomanAndKillQueen(s, bot, chamber);
        return ok;
    }

    static bool SpiderQueenResume19(Options o)
    {
        var toons = HostSetup.EnsureToons(o, 1, $"sq19{Guid.NewGuid():N}");
        using var s = new Session(o, toons, act: 0, quest: Quest, step: 19, level: 22);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var bot = s.Bot0;
        var player = bot.Player;
        var ok = Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19,
            $"resumed save opens at 72546/19 (actual {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var chamber = s.Game.GetWorld(WorldSno.a1dun_spidercave_02);
        var start = chamber.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f);
        lock (s.Game.UpdateLock) player.Attributes[GameAttributes.Invulnerable] = true;
        if (!EnterWorldAt(s, bot, chamber, start)) return false;

        ok &= KillSingleAwakeQueen(s, bot, chamber, "resumed 72546/19");
        return ok;
    }

    static bool SpiderQueenCombat(Options o)
    {
        const int WebSpit = 151218, VomitCharge = 151219, Vomit = 151516, Plagued = 231115, BrokenCrawler = 30550;
        var traced = PilotTrace.Enabled;
        PilotTrace.Enabled = true;
        try
        {
            var toons = HostSetup.EnsureToons(o, 1, $"sqc{Guid.NewGuid():N}");
            using var s = new Session(o, toons, act: 0, quest: Quest, step: 19, level: 22);
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var player = bot.Player;
            var chamber = s.Game.GetWorld(WorldSno.a1dun_spidercave_02);
            var start = chamber.GetStartingPointById(30)?.Position ?? new Vector3D(196.86f, 126.8f, 12.61f);
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Hitpoints_Max] = 1e12f;
                player.Attributes[GameAttributes.Hitpoints_Cur] = player.Attributes[GameAttributes.Hitpoints_Max_Total];
            }
            if (!EnterWorldAt(s, bot, chamber, start)) return false;

            var ok = Scenarios.Expect(s.WaitUntil(() =>
                chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Any(m => !m.Dead && m.Visible && !m.Hidden),
                TimeSpan.FromSeconds(5)), "Queen Araneae woke up for controlled combat");
            var queen = chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().FirstOrDefault(m => !m.Dead);
            if (queen == null) return false;

            var brain = (MonsterBrain)queen.Brain;
            var loaded = brain.PresetPowers.Keys.OrderBy(k => k).ToArray();
            ok &= Scenarios.Expect(!brain.PresetPowers.ContainsKey(BrokenCrawler),
                $"Queen Araneae does not load Summon_Zombie_Crawler {BrokenCrawler} (loaded: {string.Join(", ", loaded)})");
            foreach (var p in new[] { WebSpit, VomitCharge, Vomit, Plagued })
                ok &= Scenarios.Expect(brain.PresetPowers.ContainsKey(p) && PowerLoader.HasImplementationForPowerSNO(p),
                    $"Queen Araneae loads implemented power {p} (loaded: {string.Join(", ", loaded)})");

            var (_, since, _) = PilotTrace.Query(long.MaxValue, player.Toon.Name, null, null, 0);
            lock (s.Game.UpdateLock)
            {
                var stand = new Vector3D(queen.Position.X - 14f, queen.Position.Y, queen.Position.Z);
                if (!MovementHelpers.IsWalkable(chamber, stand))
                    stand = new Vector3D(queen.Position.X + 14f, queen.Position.Y, queen.Position.Z);
                player.Teleport(MovementHelpers.OnGround(chamber, stand));
            }
            bot.MoveTo(new Vector3D(player.Position.X + 0.5f, player.Position.Y, player.Position.Z));

            bool sawVenomPool = false, sawWebPatch = false, sawSlow = false, sawSpiderling = false;
            var usedPowers = new HashSet<int>();
            var startPos = new Vector3D(queen.Position);
            float maxMove = 0f;
            s.WaitUntil(() =>
            {
                lock (s.Game.UpdateLock)
                {
                    if (chamber.GetActorsBySNO(ActorSno._monsteraffix_plagued_endcloud).Any()) sawVenomPool = true;
                    if (chamber.GetActorsBySNO(ActorSno._spider_web).Any()) sawWebPatch = true;
                    if (player.Attributes[GameAttributes.Slow]) sawSlow = true;
                    if (chamber.GetActorsBySNO(ActorSno._spiderling_a).OfType<Monster>().Any(m => !m.Dead)) sawSpiderling = true;
                    foreach (var p in new[] { WebSpit, VomitCharge, Vomit, Plagued })
                        if (brain.PresetPowers.TryGetValue(p, out var cd) && cd.CooldownTimer != null)
                            usedPowers.Add(p);
                    maxMove = MathF.Max(maxMove, PowerMath.Distance2D(startPos, queen.Position));
                }
                return sawVenomPool && sawWebPatch && sawSlow && sawSpiderling && usedPowers.Count == 4 && maxMove >= 4f;
            }, TimeSpan.FromSeconds(35));

            var hitPowers = PilotTrace.Query(since, player.Toon.Name, new HashSet<string> { "hit" }, null, 0, 100000)
                .Events.Where(e => (string)e.Data["dir"] == "in").Select(e => (int)e.Data["power"]).ToHashSet();

            ok &= Scenarios.Expect(sawVenomPool, $"Queen Araneae spawned green venom pool (used: {string.Join(", ", usedPowers)}, hits: {string.Join(", ", hitPowers)})");
            ok &= Scenarios.Expect(sawWebPatch && sawSlow, $"Queen Araneae spit white web patch and slowed hero (web={sawWebPatch}, slow={sawSlow})");
            ok &= Scenarios.Expect(usedPowers.Count == 4, $"Queen Araneae rotated all 4 signature powers in controlled fight (used: {string.Join(", ", usedPowers)})");
            ok &= Scenarios.Expect(hitPowers.Contains(Plagued) || hitPowers.Contains(Vomit) || hitPowers.Contains(VomitCharge),
                $"Queen Araneae signature powers damaged hero (hits: {string.Join(", ", hitPowers)})");
            ok &= Scenarios.Expect(sawSpiderling, $"Queen Araneae vomit spawned Spiderling_A adds (used: {string.Join(", ", usedPowers)})");
            ok &= Scenarios.Expect(maxMove >= 4f, $"Queen Araneae moved during combat (maxMove={maxMove:0.0})");

            // Drop her below 75% HP and verify retreat, Brood Daughter wave, and ceiling return.
            lock (s.Game.UpdateLock)
            {
                var hp = queen.Attributes[GameAttributes.Hitpoints_Max_Total];
                var dmg = new AttackPayload(new PowerContext { World = chamber, User = player, PowerSNO = 30592 })
                {
                    Targets = new TargetList { Actors = { queen } }
                };
                dmg.AddDamage(hp * 0.30f, 0f, DamageType.Physical);
                new HitPayload(dmg, false, queen).Apply();
            }

            bool retreated = false, bossBarHidden = false, sawBroodDaughters = false, broodWalkable = false;
            s.WaitUntil(() =>
            {
                lock (s.Game.UpdateLock)
                {
                    if (queen.Hidden || !queen.Visible) retreated = true;
                    if (!queen.Attributes[GameAttributes.using_Bossbar]) bossBarHidden = true;
                    var brood = chamber.GetActorsBySNO(ActorSno._spider_a_spiderqueen_minion).OfType<Monster>().Where(m => !m.Dead).ToList();
                    if (brood.Count > 0)
                    {
                        sawBroodDaughters = true;
                        broodWalkable = brood.All(b => MovementHelpers.IsWalkable(chamber, b.Position));
                    }
                }
                return retreated && sawBroodDaughters;
            }, TimeSpan.FromSeconds(15));

            ok &= Scenarios.Expect(retreated && bossBarHidden,
                $"Queen Araneae retreated and hid boss bar below 75% HP (retreated={retreated}, bossBarHidden={bossBarHidden})");
            ok &= Scenarios.Expect(sawBroodDaughters && broodWalkable,
                $"Queen Araneae retreat spawned Brood Daughters on walkable floor (spawned={sawBroodDaughters}, walkable={broodWalkable})");

            // Clear Brood Daughters and wait for ceiling re-drop.
            if (sawBroodDaughters)
            {
                lock (s.Game.UpdateLock)
                {
                    foreach (var brood in chamber.GetActorsBySNO(ActorSno._spider_a_spiderqueen_minion).OfType<Monster>().Where(m => !m.Dead).ToList())
                    {
                        var kill = new AttackPayload(new PowerContext { World = chamber, User = player, PowerSNO = 30592 })
                        {
                            Targets = new TargetList { Actors = { brood } }
                        };
                        kill.AddDamage(1e12f, 0f, DamageType.Physical);
                        new HitPayload(kill, false, brood).Apply();
                    }
                }
            }

            var returned = s.WaitUntil(() =>
                !queen.Dead && queen.Visible && !queen.Hidden &&
                queen.Attributes[GameAttributes.using_Bossbar] &&
                !queen.Attributes[GameAttributes.Invulnerable] &&
                MovementHelpers.GetDistance(queen.Position, ArenaSpot) < 55f,
                TimeSpan.FromSeconds(16));
            ok &= Scenarios.Expect(returned,
                $"Queen Araneae returned to the arena from the ceiling (vis={queen.Visible}, hidden={queen.Hidden}, bar={queen.Attributes[GameAttributes.using_Bossbar]}, invuln={queen.Attributes[GameAttributes.Invulnerable]}, pos={queen.Position})");

            // Kill Queen Araneae and verify all hazards/adds clean up.
            lock (s.Game.UpdateLock)
            {
                var kill = new AttackPayload(new PowerContext { World = chamber, User = player, PowerSNO = 30592 })
                {
                    Targets = new TargetList { Actors = { queen } }
                };
                kill.AddDamage(1e15f, 0f, DamageType.Physical);
                new HitPayload(kill, false, queen).Apply();
            }
            ok &= Scenarios.Expect(s.WaitUntil(() => queen.Dead, TimeSpan.FromSeconds(5)), "Queen Araneae died after returning");
            var clean = s.WaitUntil(() =>
                !chamber.GetActorsBySNO(ActorSno._monsteraffix_plagued_endcloud).Any() &&
                !chamber.GetActorsBySNO(ActorSno._spider_web).Any() &&
                !chamber.GetActorsBySNO(ActorSno._spiderling_a).OfType<Monster>().Any(m => !m.Dead) &&
                !chamber.GetActorsBySNO(ActorSno._spider_a_spiderqueen_minion).OfType<Monster>().Any(m => !m.Dead),
                TimeSpan.FromSeconds(6));
            ok &= Scenarios.Expect(clean, "all venom pools, webs, spiderlings, and Brood Daughters cleaned up on Queen Araneae death");
            ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 21, TimeSpan.FromSeconds(5)),
                $"killing Queen Araneae advanced 72546/19 -> 21 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            return ok;
        }
        finally
        {
            PilotTrace.Enabled = traced;
        }
    }

    static bool PlayWebWomanAndKillQueen(Session s, Bot bot, World chamber)
    {
        var player = bot.Player;
        var webDoor = chamber.GetActorBySNO(ActorSno._a2dun_spider_queen_web_door);
        if (!Scenarios.Expect(webDoor != null, "a2dun_Spider_Queen_Web_Door exists in a1dun_spidercave_02"))
            return false;
        var ok = true;

        var mark31 = bot.Client.MarkInbox();
        var nearWeb = new Vector3D(webDoor.Position.X + 12f, webDoor.Position.Y, webDoor.Position.Z);
        bot.MoveTo(nearWeb);
        if (!s.WaitUntil(() => bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == WebGuyIntro), TimeSpan.FromSeconds(5)))
        {
            lock (s.Game.UpdateLock) player.Teleport(nearWeb);
            bot.MoveTo(new Vector3D(nearWeb.X - 1f, nearWeb.Y, nearWeb.Z));
        }

        var gotLine = s.WaitUntil(() => bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
            .Any(m => m.PlayLineParams.SNOConversation == WebGuyIntro), TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(gotLine, $"approaching web door started conversation {WebGuyIntro}");
        if (!gotLine) return false;

        var line = bot.Client.MessagesAfter(mark31).OfType<PlayConvLineMessage>()
            .First(m => m.PlayLineParams.SNOConversation == WebGuyIntro);
        ok &= Scenarios.Expect(line.PlayLineParams.SNOSpeakerActor == (int)ActorSno._a2dun_spider_queen_web_door,
            $"conversation {WebGuyIntro} is spoken by _a2dun_spider_queen_web_door (got {line.PlayLineParams.SNOSpeakerActor})");
        ok &= Scenarios.Expect(s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 31,
            $"72546/31 stays active while {WebGuyIntro} plays (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        ok &= ExpectQueenDormant(chamber, player, "while WebGuyIntro is playing");

        var ended = AdvanceConversation(s, bot, WebGuyIntro, TimeSpan.FromSeconds(10));
        ok &= Scenarios.Expect(ended, $"conversation {WebGuyIntro} finished cleanly");

        var got19 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 19 &&
            bot.Client.MessagesAfter(mark31).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 19 && !m.Failed),
            TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got19, $"ending {WebGuyIntro} advanced 72546/31 -> 19 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
        if (!got19) return false;

        ok &= KillSingleAwakeQueen(s, bot, chamber, "72546/19");
        return ok;
    }

    static bool ExpectQueenDormant(World chamber, Player player, string when)
    {
        var queens = chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Where(m => !m.Dead).ToList();
        var ok = Scenarios.Expect(queens.Count <= 1, $"at most one _spiderqueen exists {when} (got {queens.Count})");
        foreach (var q in queens)
        {
            ok &= Scenarios.Expect(!q.Visible && q.Hidden, $"_spiderqueen is hidden {when} (visible={q.Visible}, hidden={q.Hidden})");
            ok &= Scenarios.Expect(!q.IsRevealedToPlayer(player), $"_spiderqueen is not revealed (no boss bar) {when}");
            ok &= Scenarios.Expect(q.Brain?.State == BrainState.Off, $"_spiderqueen brain is off {when} (state={q.Brain?.State})");
        }
        return ok;
    }

    static bool KillSingleAwakeQueen(Session s, Bot bot, World chamber, string label)
    {
        var player = bot.Player;
        var ok = Scenarios.Expect(s.WaitUntil(() =>
            chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Any(m => !m.Dead && m.Visible && !m.Hidden),
            TimeSpan.FromSeconds(5)), $"Queen Araneae woke up on {label}");
        var queens = chamber.GetActorsBySNO(ActorSno._spiderqueen).OfType<Monster>().Where(m => !m.Dead).ToList();
        ok &= Scenarios.Expect(queens.Count == 1, $"exactly one _spiderqueen exists on {label} (got {queens.Count})");
        if (queens.Count == 0) return false;

        var queen = queens[0];
        ok &= Scenarios.Expect(queen.Visible && !queen.Hidden, $"Queen Araneae is visible on {label}");
        ok &= Scenarios.Expect(queen.Brain?.State != BrainState.Off, $"Queen Araneae brain is active on {label}");
        ok &= Scenarios.Expect(MovementHelpers.GetDistance(queen.Position, ArenaSpot) < 25f,
            $"Queen Araneae is in the arena on {label} (at {queen.Position})");
        ok &= Scenarios.Expect(s.WaitUntil(() => queen.IsRevealedToPlayer(player), TimeSpan.FromSeconds(5)),
            $"Queen Araneae is revealed to the player on {label}");
        ok &= Scenarios.Expect(queen.Attributes[GameAttributes.using_Bossbar], $"Queen Araneae has boss bar on {label}");

        lock (s.Game.UpdateLock)
        {
            player.Teleport(new Vector3D(queen.Position.X + 4f, queen.Position.Y, queen.Position.Z));
            queen.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            queen.Attributes.BroadcastChangedIfRevealed();
        }
        var mark19 = bot.Client.MarkInbox();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!queen.Dead && DateTime.UtcNow < deadline)
        {
            if (MovementHelpers.GetDistance(player.Position, queen.Position) > 6f)
                bot.MoveTo(new Vector3D(queen.Position.X + 3f, queen.Position.Y, queen.Position.Z));
            if (queen.TryGetDynamicID(player, out _))
                bot.Use(player.SkillSet.HotBarSkills[0].SNOSkill, queen);
            Thread.Sleep(150);
        }
        ok &= Scenarios.Expect(queen.Dead, $"Queen Araneae died on {label}");

        var got21 = s.WaitUntil(() =>
            s.Game.CurrentQuest == Quest && s.Game.CurrentStep == 21 &&
            bot.Client.MessagesAfter(mark19).OfType<QuestUpdateMessage>()
                .Any(m => m.snoQuest == Quest && m.StepID == 21 && !m.Failed),
            TimeSpan.FromSeconds(5));
        ok &= Scenarios.Expect(got21, $"killing Queen Araneae advanced {label} -> 21 (server {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

        var venomPool = chamber.GetActorBySNO(ActorSno._a2dun_spider_venom_pool);
        ok &= Scenarios.Expect(venomPool != null && venomPool.Attributes[GameAttributes.Operatable],
            $"Pool of Venom became operable at 72546/21 on {label}");
        return ok;
    }

    static bool EnterWorldAt(Session s, Bot bot, World world, Vector3D pos)
    {
        var player = bot.Player;
        lock (s.Game.UpdateLock) player.ChangeWorld(world, new Vector3D(pos.X, pos.Y, pos.Z));
        if (!Scenarios.Expect(s.WaitUntil(() => player.World == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
                $"{bot.Name} entered {world.SNO}"))
            return false;
        if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        bot.MoveTo(new Vector3D(player.Position.X + 1f, player.Position.Y, player.Position.Z));
        return true;
    }

    static bool AdvanceConversation(Session s, Bot bot, int convSno, TimeSpan timeout)
    {
        var advanced = new HashSet<int>();
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (bot.Client.Inbox.OfType<EndConversationMessage>().Any(m => m.SNOConversation == convSno))
                return true;
            foreach (var line in bot.Client.Inbox.OfType<PlayConvLineMessage>()
                .Where(m => m.PlayLineParams.SNOConversation == convSno))
            {
                if (advanced.Add(line.PlayLineParams.LineID))
                    bot.Client.Send(new AdvanceConvMessage
                    {
                        Id = (int)Opcodes.AdvanceConvMessage,
                        SNOConversation = convSno,
                        PlayLineParamsId = line.PlayLineParams.LineID,
                    });
            }
            Thread.Sleep(50);
        }
        return false;
    }
}
