using D3.GameMessage;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.LoginServer.Toons;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

/// <summary>
/// Challenge Rifts (#186): the lobby's data (unlock, the week's hero, reward, time to beat), a mode 6 game started
/// in the Challenge Hub on the week's build while the real hero is left alone, the obelisk and the challenge
/// dialog's accept (467) opening the same seeded rift every attempt, the clock, the guardian's victory screen
/// against the time to beat, the cache mailed once a week, and opening it.
/// </summary>
internal static class ChallengeRiftChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public static bool Run(Options o)
    {
        var ok = Data() & Weeks();
        var toons = HostSetup.EnsureToons(o, 1, $"cr{Guid.NewGuid():N}");
        var hero = toons[0];
        var week = ChallengeRiftWeek.Current;
        var build = week.Build;
        ok &= Lobby(hero, week);

        var realLevel = hero.Level;
        var realClass = hero.Class;
        var realItems = Items(hero.PersistentID);
        var realName = hero.Name;
        var platinum = hero.GameAccount.Platinum;
        // The real client creates the mode's game with the hero's saved act: 3000 for a hero last in Adventure Mode.
        using (var s = new Session(o, toons, act: 3000, mode: Game.Mode.ChallengeRift))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var game = s.Game;
            var bot = s.Bot0;
            var p = bot.Player;
            var gate = RiftPartyChecks.UpdateLock.GetValue(game)!;
            ok &= Scenarios.Expect(game.IsChallengeRift && game.Challenge.Number == week.Number && p.World.SNO == WorldSno.weekly_challenge_hub &&
                                   game.CurrentAct != 3000,
                $"a mode 6 game created at act 3000 is Challenge Rift {game.Challenge?.Number} and starts in {p.World.SNO}, " +
                $"without Adventure Mode (act {game.CurrentAct})");
            ok &= Scenarios.Expect(p.Toon.PersistentID != hero.PersistentID && p.Toon.DbToon.ChallengeHero && p.ChallengeEnteredAs == hero.PersistentID &&
                                   p.Toon.Class == build.Class && p.Level == 70 && p.Toon.Name == build.HeroName,
                $"the player is the week's {build.Class} {p.Toon.Name}, level {p.Level}, entered as {realName}");
            var worn = p.Inventory.GetEquippedItems().Select(i => i.GBHandle.GBID).OrderBy(g => g).ToArray();
            var wanted = build.Items.Select(i => StringHashHelper.HashItemName(i.Item)).OrderBy(g => g).ToArray();
            ok &= Scenarios.Expect(worn.SequenceEqual(wanted), $"the build's {wanted.Length} items are worn ({worn.Length} worn)");
            ok &= Scenarios.Expect(build.Skills.All(sk => p.SkillSet.HasSkillWithRune(sk.Skill, sk.Rune)) &&
                                   build.Passives.All(p.SkillSet.HasPassive), "the build's skills, runes and passives are set");
            ok &= Scenarios.Expect(!ToonManager.GetToonsForGameAccount(hero.GameAccount).Any(t => t.DbToon.ChallengeHero),
                "the challenge hero is in no hero list");
            p.Attributes[GameAttributes.God] = true;

            var obelisk = p.World.GetActorsBySNO(ActorSno._p2_weeklychallenge_obelisk).FirstOrDefault();
            if (!Scenarios.Expect(obelisk != null, "the hub has the obelisk")) return false;
            if (!Scenarios.Expect(s.WaitUntil(() => obelisk.TryGetDynamicID(p, out _), Wait), "the obelisk is revealed")) return false;
            ok &= Scenarios.Expect(hero.GameAccount.Platinum == platinum && p.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] == -1,
                "the preset hero's gear and level earn no achievement");
            var xp = p.ExperienceNext;
            bot.Use(-1, obelisk);
            if (!Scenarios.Expect(s.WaitUntil(() => game.ActiveNephalemPortal && game.ChallengeRun != null &&
                    p.World.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal).Any(a => a.Visible), TimeSpan.FromSeconds(60)),
                    "the obelisk opens the challenge portal")) return false;
            // The portal stands on the obelisk and the client clicks the obelisk through it.
            ok &= Scenarios.Expect(obelisk.Attributes[GameAttributes.Untargetable], "the obelisk cannot be clicked while its portal is open");
            // A slow clear first: a victory screen, but no cache.
            if (!Attempt(s, bot, gate, 0, out _, out _, out var slowEnd, slow: true)) return false;
            ok &= Scenarios.Expect(slowEnd.ChallengeRiftRewardState == 0 && Mails(hero.PersistentID) == 0 &&
                                   hero.GameAccount.DBGameAccount.ChallengeRewardEarned != week.Number &&
                                   hero.GameAccount.DBGameAccount.ChallengeTried == week.Number,
                $"a clear slower than the time to beat earns nothing (state {slowEnd.ChallengeRiftRewardState})");
            if (!BackToHub(s, bot)) return false;
            var slowRun = game.ChallengeRun;
            bot.Use(-1, obelisk);
            if (!Scenarios.Expect(s.WaitUntil(() => game.ChallengeRun != slowRun && game.ActiveNephalemPortal &&
                    p.World.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal).Any(a => a.Visible), TimeSpan.FromSeconds(60)),
                    "the obelisk starts another run")) return false;
            var first = Attempt(s, bot, gate, 1, out var firstLayout, out var firstGuardian, out var firstEnd);
            ok &= first;
            if (!first) return false;
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(string.Join("\n", firstLayout) + firstGuardian)))[..16];
            Log.Info($"   challenge {week.Number} layout {hash} (the same in every process that week)");
            ok &= Scenarios.Expect(firstEnd.ChallengeRiftRewardState == 1, $"first clear under the time to beat earns the cache (state {firstEnd.ChallengeRiftRewardState})");
            var mails = Mails(hero.PersistentID);
            ok &= Scenarios.Expect(mails == 1 && hero.GameAccount.DBGameAccount.ChallengeRewardEarned == week.Number &&
                                   hero.GameAccount.DBGameAccount.ChallengeTried == week.Number,
                $"the cache is mailed to {realName} ({mails} mail) and the account records challenge {week.Number}");
            ok &= Scenarios.Expect(p.ExperienceNext == xp && p.Level == 70, "a Challenge Rift gives no experience");

            // Back to the hub and again, through the challenge dialog's accept (467) this time.
            if (!BackToHub(s, bot)) return false;
            var run = game.ChallengeRun;
            bot.Client.Send(new SNODataMessage(Opcodes.ChallengeAcceptMessage) { Field0 = -1 });
            if (!Scenarios.Expect(s.WaitUntil(() => game.ChallengeRun != run && game.ActiveNephalemPortal &&
                    p.World.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal).Any(a => a.Visible), TimeSpan.FromSeconds(60)),
                    "the challenge accept (467) starts another run in the hub")) return false;
            var second = Attempt(s, bot, gate, 2, out var secondLayout, out var secondGuardian, out var secondEnd);
            ok &= second;
            if (!second) return false;
            ok &= Scenarios.Expect(firstLayout.SequenceEqual(secondLayout),
                $"both attempts meet the same rift ({firstLayout.Length} scenes and monsters; first difference: " +
                $"{firstLayout.Zip(secondLayout).FirstOrDefault(z => z.First != z.Second)})");
            ok &= Scenarios.Expect(firstGuardian == secondGuardian, $"and the same guardian ({firstGuardian}, {secondGuardian})");
            ok &= Scenarios.Expect(secondEnd.ChallengeRiftRewardState == 2 && Mails(hero.PersistentID) == 1,
                $"a second clear the same week earns nothing more (state {secondEnd.ChallengeRiftRewardState}, {Mails(hero.PersistentID)} mail)");

            // The cache itself.
            var account = p.Toon.GameAccount;
            var cache = ItemGenerator.Cook(p, "ChallengeRiftRewardBag");
            if (!Scenarios.Expect(cache != null, "the cache is an item")) return false;
            lock (gate) p.Inventory.PickUp(cache);
            s.WaitUntil(() => cache.TryGetDynamicID(p, out _), Wait);
            cache.TryGetDynamicID(p, out var cacheId);
            var (gold, shards, breath) = (p.Inventory.GetGoldAmount(), account.BloodShards, account.CraftItem4);
            bot.Client.Send(new InventoryRequestUseMessage
            {
                Id = (int)Opcodes.InventoryRequestUseMessage, UsedItem = cacheId, Type = 0, UsedOnItem = 0,
                Location = new DiIiS_NA.GameServer.MessageSystem.Message.Fields.WorldPlace { Position = p.Position, WorldID = p.World.GlobalID },
            });
            ok &= Scenarios.Expect(s.WaitUntil(() => !p.Inventory.GetBackPackItems().Contains(cache), Wait) &&
                                   p.Inventory.GetGoldAmount() > gold && account.BloodShards > shards && account.CraftItem4 > breath,
                $"opening the cache gives gold ({gold} -> {p.Inventory.GetGoldAmount()}), blood shards and Death's Breath");
        }

        // The real hero was never touched.
        var after = ToonManager.GetToonByLowId(hero.PersistentID);
        ok &= Scenarios.Expect(after.Level == realLevel && after.Class == realClass && after.Name == realName &&
                               Items(hero.PersistentID).SequenceEqual(realItems),
            $"{realName} keeps level {after.Level}, class and items after the challenge");

        ok &= OtherWeeks(o, toons, week);

        // Anywhere else the accept has nothing to start.
        using (var s = new Session(o, toons, act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            // The real hero's next game hands it the mailed cache (the 2.8.0 client closes on a mail digest).
            var p = s.Bot0.Player;
            ok &= Scenarios.Expect(s.WaitUntil(() => p.Inventory.GetBackPackItems().Any(i => i.GBHandle.GBID == ChallengeRifts.RewardBagGbid), Wait) &&
                                   Mails(hero.PersistentID, claimed: false) == 0 && Mails(hero.PersistentID) == 1,
                $"{realName}'s next game puts the mailed cache in the backpack ({Mails(hero.PersistentID, claimed: false)} unclaimed of {Mails(hero.PersistentID)})");
            s.Bot0.Client.Send(new SNODataMessage(Opcodes.ChallengeAcceptMessage) { Field0 = -1 });
            Thread.Sleep(500);
            ok &= Scenarios.Expect(s.Bot0.Client.Connected && !s.Game.ActiveNephalemPortal && s.Game.ChallengeRun == null,
                "outside a Challenge Rift the accept (467) is ignored");
        }
        return ok;
    }

    /// <summary>Every other week's build can be played: the hero joins in its gear, and the obelisk opens its rift.</summary>
    static bool OtherWeeks(Options o, List<Toon> toons, ChallengeRiftWeek week)
    {
        var ok = true;
        try
        {
            for (var n = week.Number + 1; n <= week.Number + ChallengeRifts.Builds.Length; n++)
            {
                var other = ChallengeRiftWeek.ForNumber(n);
                ChallengeRiftWeek.UtcNow = () => other.StartUtc.AddHours(1);
                using var s = new Session(o, toons, mode: Game.Mode.ChallengeRift);
                s.JoinAll(TimeSpan.FromSeconds(90));
                var bot = s.Bot0;
                var p = bot.Player;
                var build = other.Build;
                var worn = p.Inventory.GetEquippedItems().Select(i => i.GBHandle.GBID).OrderBy(g => g).ToArray();
                var wanted = build.Items.Select(i => StringHashHelper.HashItemName(i.Item)).OrderBy(g => g).ToArray();
                ok &= Scenarios.Expect(p.Toon.Class == build.Class && worn.SequenceEqual(wanted) &&
                                       build.Skills.All(sk => p.SkillSet.HasSkillWithRune(sk.Skill, sk.Rune)) && build.Passives.All(p.SkillSet.HasPassive),
                    $"challenge {n}: {build.Class} {p.Toon.Name} joins with {worn.Length}/{wanted.Length} items, its skills and passives");
                // What the tiers are set against: skills scale with physical weapon damage, so an elemental roll is too weak.
                var weapon = p.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0];
                var life = p.Attributes[GameAttributes.Hitpoints_Max_Total];
                ok &= Scenarios.Expect(weapon > 1000 && life > 1000000 && p.ParagonLevel == ChallengeRifts.HeroParagon,
                    $"challenge {n}: the hero has {weapon:0} physical weapon damage, {life:0} life and Paragon {p.ParagonLevel}");
                var obelisk = p.World.GetActorsBySNO(ActorSno._p2_weeklychallenge_obelisk).First();
                s.WaitUntil(() => obelisk.TryGetDynamicID(p, out _), Wait);
                bot.Use(-1, obelisk);
                s.WaitUntil(() => s.Game.ActiveNephalemPortal && p.World.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal).Any(a => a.Visible),
                    TimeSpan.FromSeconds(60));
                ok &= RiftPartyChecks.Enter(s, bot, ActorSno._x1_openworld_challenge_rifts_portal, $"challenge {n}") &&
                      Scenarios.Expect(p.World.SNO == build.Floor && p.World.Monsters.Any(), $"challenge {n}: {p.World.SNO} has {p.World.Monsters.Count()} monsters");
            }
        }
        finally { ChallengeRiftWeek.UtcNow = () => DateTime.UtcNow; }
        return ok;
    }

    /// <summary>Every build names items, skills and floors the game data has, and the cache exists.</summary>
    static bool Data()
    {
        var ok = Scenarios.Expect(ItemGenerator.Items.ContainsKey(ChallengeRifts.RewardBagGbid) && ChallengeRifts.RewardBagGbid == 456652071,
            "the Challenge Rift cache (ChallengeRiftRewardBag, 456652071) is an item");
        foreach (var build in ChallengeRifts.Builds)
        {
            var missing = build.Items.Where(i => !ItemGenerator.Items.ContainsKey(StringHashHelper.HashItemName(i.Item))).Select(i => i.Item).ToArray();
            var powers = MPQStorage.Data.Assets[SNOGroup.Power];
            var badSkills = build.Skills.Select(sk => sk.Skill).Concat(build.Passives).Where(sno => !powers.ContainsKey(sno)).ToArray();
            ok &= Scenarios.Expect(missing.Length == 0 && badSkills.Length == 0 && build.Skills.Length == 6 && build.Passives.Length == 4 &&
                                   build.Items.Select(i => i.Slot).Distinct().Count() == build.Items.Length &&
                                   MPQStorage.Data.Assets[SNOGroup.Worlds].ContainsKey((int)build.Floor),
                $"{build.Class} {build.HeroName}: items, skills and floor {build.Floor} exist" +
                (missing.Length + badSkills.Length > 0 ? $" (missing {string.Join(", ", missing)} {string.Join(", ", badSkills)})" : ""));
        }
        return ok;
    }

    /// <summary>Challenges change every Tuesday 00:00 UTC and the builds rotate.</summary>
    static bool Weeks()
    {
        var e = ChallengeRiftWeek.Epoch;
        var a = ChallengeRiftWeek.At(e);
        var b = ChallengeRiftWeek.At(e.AddDays(7).AddSeconds(-1));
        var c = ChallengeRiftWeek.At(e.AddDays(7));
        return Scenarios.Expect(e.DayOfWeek == DayOfWeek.Tuesday && a.Number == 1 && b.Number == 1 && c.Number == 2 &&
                                a.Build != c.Build && a.EndUtc == c.StartUtc && a.Seed != c.Seed &&
                                ChallengeRiftWeek.ForNumber(1 + ChallengeRifts.Builds.Length).Build == a.Build,
            $"challenge weeks start on Tuesdays and rotate the builds ({a.Number}, {b.Number}, {c.Number})");
    }

    /// <summary>The lobby: the mode unlocks after a solo Greater Rift, and shows the week's hero, reward and time.</summary>
    static bool Lobby(Toon hero, ChallengeRiftWeek week)
    {
        var ok = true;
        var client = OfflineBattleClient.LogIn(hero);
        hero.DbToon.HighestSoloRift = 0;
        DBSessions.SessionUpdate(hero.DbToon);
        var locked = D3.Account.Digest.ParseFrom(BgsChecks.ResultBlob(BgsChecks.CallV2(client, 11).Response));
        hero.DbToon.HighestSoloRift = 1;
        DBSessions.SessionUpdate(hero.DbToon);
        var open = D3.Account.Digest.ParseFrom(BgsChecks.ResultBlob(BgsChecks.CallV2(client, 11).Response));
        ok &= Scenarios.Expect(!locked.CompletedSoloRift && open.CompletedSoloRift,
            $"Challenge Rifts unlock once a solo Greater Rift is cleared (before {locked.CompletedSoloRift}, after {open.CompletedSoloRift})");

        var build = week.Build;
        var data = ChallengeRiftFetchHeroDataResponse.ParseFrom(BgsChecks.ResultBlob(BgsChecks.CallV2(client, 32,
            ChallengeRiftFetchHeroData.CreateBuilder().SetChallengeNumber((uint)week.Number).Build()).Response));
        var digest = data.HeroDigest;
        var classGbid = new Toon(new DBToon { Class = build.Class, DBGameAccount = hero.GameAccount.DBGameAccount }).ClassId;
        ok &= Scenarios.Expect(digest.GbidClass == classGbid && digest.HeroName == build.HeroName && digest.Level == 70 &&
                               data.RewardGbid == ChallengeRifts.RewardBagGbid && data.TargetMillisecond == build.TargetMs &&
                               data.ChallengeEndTimeUnixSeconds == (ulong)new DateTimeOffset(week.EndUtc).ToUnixTimeSeconds(),
            $"the lobby shows challenge {week.Number}: {digest.HeroName}, {data.TargetMillisecond} ms to beat, ends {data.ChallengeEndTimeUnixSeconds}");
        var profile = data.HeroProfile;
        var gbids = profile.Equipment.ItemsList.Select(i => i.Generator.GbHandle.Gbid).OrderBy(g => g)
            .SequenceEqual(build.Items.Select(i => StringHashHelper.HashItemName(i.Item)).OrderBy(g => g));
        ok &= Scenarios.Expect(gbids && profile.SnoActiveSkills.RunesList.Select(r => r.Skill).SequenceEqual(build.Skills.Select(sk => sk.Skill)) &&
                               profile.SnoTraits.SnoTraitsList.SequenceEqual(build.Passives) &&
                               digest.VisualEquipment.VisualItemList.First().Gbid == build.ItemGbid(EquipmentSlotId.Helm),
            $"its profile lists the build's {profile.Equipment.ItemsCount} items, skills and passives");
        return ok;
    }

    /// <summary>
    /// One run from the portal: the clock starts on entry, the floor is cleared, the guardian dies and the victory
    /// screen carries the challenge's number, cache and time to beat.
    /// </summary>
    static bool Attempt(Session s, Bot bot, object gate, int n, out string[] layout, out ActorSno guardian, out RiftEndScreenInfo end,
        bool slow = false)
    {
        var label = slow ? "slow challenge attempt" : $"challenge attempt {n}";
        var game = s.Game;
        var week = game.Challenge;
        layout = Array.Empty<string>();
        guardian = ActorSno.__NONE;
        end = null;
        var p = bot.Player;
        var mark = bot.Client.MarkInbox();
        if (!RiftPartyChecks.Enter(s, bot, ActorSno._x1_openworld_challenge_rifts_portal, label)) return false;
        var rift = p.World;
        var ok = Scenarios.Expect(rift.SNO == week.Build.Floor, $"{label}: the floor is {rift.SNO}");
        layout = Layout(rift);
        var hub = game.GetWorldIfLoaded(WorldSno.weekly_challenge_hub);
        ok &= Scenarios.Expect(!hub.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal).Any() &&
                               hub.GetActorsBySNO(ActorSno._p2_weeklychallenge_obelisk).All(a => !a.Attributes[GameAttributes.Untargetable]),
            $"{label}: the portal closed behind the hero and the obelisk is free again");
        ok &= Scenarios.Expect(rift.ClientSNO == WorldSno.x1_lr_level_01 && p.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] == week.Build.Tier - 1,
            $"{label}: the client is told it is floor 1 ({rift.ClientSNO}) of a tier {p.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] + 1} rift");
        lock (gate)
        {
            var monsters = rift.Monsters.Where(m => !m.Dead && m.Attributes[GameAttributes.Hitpoints_Max] > 0).ToArray();
            var spawned = monsters.Select(m => m.Attributes[GameAttributes.Damage_Weapon_Min, 0]).ToArray();
            foreach (var m in monsters) m.UpdateStats();
            var off = monsters.Where((m, i) => Math.Abs(m.Attributes[GameAttributes.Damage_Weapon_Min, 0] - spawned[i]) > spawned[i] * 0.01f).ToArray();
            ok &= Scenarios.Expect(game.MonsterLevel == 70 && off.Length == 0,
                $"{label}: {monsters.Length} level {game.MonsterLevel} monsters spawned at the tier's strength ({off.Length} off)");
        }
        ok &= Scenarios.Expect(s.WaitUntil(() => game.ChallengeRun.StartTick != null &&
                bot.Client.MessagesAfter(mark).OfType<TimedEventStartedMessage>().Any(), Wait) && game.TiredRiftTimer == null,
            $"{label}: the clock starts on entry, with no 15-minute limit");
        game.ActiveNephalemProgress = 600;
        if (slow) game.ChallengeRun.StartTick -= week.Build.TargetMs * 60 / 1000; // the time to beat has passed
        RiftPartyChecks.KillUntil(s, rift, () => game.ActiveNephalemKilledMobs, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
        Monster boss = null;
        if (!Scenarios.Expect(s.WaitUntil(() => (boss = rift.Monsters.FirstOrDefault(m => !m.Dead && m.Attributes[GameAttributes.Is_Loot_Run_Boss])) != null, Wait),
                $"{label}: the guardian came")) return false;
        guardian = boss.SNO;
        var drops = p.GroundItems.Values.Count(i => i.ItemDefinition.ItemLevel > 1 && !i.ItemDefinition.Name.Contains("Orb", StringComparison.OrdinalIgnoreCase) &&
                                                    !i.ItemDefinition.Name.Contains("Globe", StringComparison.OrdinalIgnoreCase));
        ok &= Scenarios.Expect(drops == 0, $"{label}: the monsters dropped no loot ({drops} items)");
        lock (gate) boss.Kill(null, false);
        RiftEndScreenInfo info = null;
        ok &= Scenarios.Expect(s.WaitUntil(() => (info = bot.Client.MessagesAfter(mark).OfType<GenericBlobMessage>()
                .Where(m => m.Id == (int)Opcodes.RiftEndScreenInfoBlobMessage).Select(m => RiftEndScreenInfo.ParseFrom(m.Data)).LastOrDefault()) != null, Wait) &&
            info.ChallengeRiftNumber == week.Number && info.ChallengeRiftRewardGbid == ChallengeRifts.RewardBagGbid &&
            info.ChallengeRiftTimeToBeatMs == week.Build.TargetMs && info.Success != slow && info.CompletionTimeMs > 0 &&
            (info.CompletionTimeMs <= week.Build.TargetMs) != slow && game.ChallengeRun.Finished,
            $"{label}: the victory screen shows challenge {info?.ChallengeRiftNumber}, {info?.CompletionTimeMs} ms against {info?.ChallengeRiftTimeToBeatMs}");
        end = info ?? RiftEndScreenInfo.DefaultInstance;
        var banner = bot.Client.MessagesAfter(mark).OfType<DisplayGameTextMessage>().FirstOrDefault(m => m.Message == "Messages:TieredRift_Success");
        var leftMs = week.Build.TargetMs - end.CompletionTimeMs;
        ok &= Scenarios.Expect(slow ? banner == null : banner != null && banner.Param1 == leftMs / 60000 && banner.Param2 == leftMs / 1000 % 60,
            $"{label}: the banner gives the time left of the time to beat ({(banner == null ? "none" : $"{banner.Param1}m {banner.Param2}s")}, " +
            $"{(slow ? "none" : $"{leftMs / 60000}m {leftMs / 1000 % 60}s")} wanted)");
        Thread.Sleep(300);
        var bossDrops = p.GroundItems.Values.Count(i => i.ItemDefinition.ItemLevel == 70);
        ok &= Scenarios.Expect(bossDrops == 0, $"{label}: the guardian dropped no gear ({bossDrops})");
        return ok;
    }

    static bool BackToHub(Session s, Bot bot)
    {
        var p = bot.Player;
        var back = p.World.GetActorsBySNO(ActorSno._p6_weekly_challenge_return_portal).OfType<Portal>().FirstOrDefault();
        if (!Scenarios.Expect(back != null && s.WaitUntil(() => back.TryGetDynamicID(p, out _), Wait), "a way back to the hub opened")) return false;
        var mark = bot.Client.MarkInbox();
        bot.Use(-1, back);
        var ok = Scenarios.Expect(s.WaitUntil(() => bot.InWorld && p.World.SNO == WorldSno.weekly_challenge_hub, Wait) &&
                                  p.Attributes[GameAttributes.In_Tiered_Loot_Run_Level] == -1, "the way back leads to the hub, out of the rift's tier");
        Thread.Sleep(500);
        // The hub has no rift tracker: what was left on the HUD would show as the weekly quest's bonus with an empty 0% bar (#206).
        var back2 = bot.Client.MessagesAfter(mark);
        return ok & Scenarios.Expect(!back2.Any(m => m.Id is (int)Opcodes.DungeonFinderProgressMessage or (int)Opcodes.DungeonFinderSetTimedEvent or (int)Opcodes.DungeonFinderParticipatingPlayerCount ||
                                                    m is QuestUpdateMessage { snoQuest: ChallengeRifts.QuestSno }),
            "back in the hub the HUD is told no rift progress, timer or weekly quest step: no empty 0% bar");
    }

    /// <summary>The floor's scenes and monsters, in order, positions rounded.</summary>
    static string[] Layout(World w) =>
        w.Scenes.Values.Select(sc => $"scene {sc.SceneSNO.Id} {sc.Position.X:0} {sc.Position.Y:0}").OrderBy(x => x, StringComparer.Ordinal)
            .Concat(w.Monsters.Select(m => $"monster {m.SNO} {m.Position.X:0} {m.Position.Y:0}").OrderBy(x => x, StringComparer.Ordinal))
            .ToArray();

    static int Mails(ulong heroId, bool? claimed = null) =>
        DBSessions.SessionQueryWhere<DBMail>(m => m.DBToon.Id == heroId && m.ItemGBID == ChallengeRifts.RewardBagGbid)
            .Count(m => claimed == null || m.Claimed == claimed);

    static string[] Items(ulong heroId) =>
        DBSessions.SessionQueryWhere<DBInventory>(i => i.DBToon != null && i.DBToon.Id == heroId)
            .Select(i => $"{i.GbId}@{i.EquipmentSlot}").OrderBy(x => x, StringComparer.Ordinal).ToArray();
}
