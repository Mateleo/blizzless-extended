using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Attribute;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using Monster = DiIiS_NA.GameServer.GSSystem.ActorSystem.Monster;

namespace HeadlessPlay;

internal static class GreaterRiftChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    public static bool Run(Options o) => Clear(o, 1, 13, true) & Clear(o, 2, 12, false) & Clear(o, 1, 1, false, expired: true);

    static bool Clear(Options o, int size, int tier, bool empower, bool expired = false)
    {
        var label = $"GR{tier} x{size}";
        using var s = new Session(o, HostSetup.EnsureToons(o, size, $"tier{Guid.NewGuid():N}"), act: 3000, difficulty: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var game = s.Game;
        var gate = game.UpdateLock;
        var leader = s.Bot0;
        var hub = leader.Player.World;
        var ok = true;
        void Open(int field, bool empowered = false) =>
            leader.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = field, Field1 = empowered });
        bool Refused(GameMessage mark, string reason) => s.WaitUntil(() =>
        {
            var after = leader.Client.MessagesAfter(mark).ToArray();
            return after.OfType<BroadcastTextMessage>().Any(m => m.Field0.Contains(reason)) &&
                after.Any(m => m.Id == (int)Opcodes.RiftCanceledMessage);
        }, Wait);

        foreach (var bot in s.Bots)
        {
            if (expired) EndgameChecks.LevelTo(bot.Player, 70);
            else AutoplayGear.Equip(s, bot, 70);
            bot.Player.Attributes[GameAttributes.God] = true;
        }
        Item townGem;
        lock (gate)
        {
            townGem = ItemGenerator.Cook(leader.Player, "Unique_Gem_002_x1");
            leader.Player.Inventory.PickUp(townGem);
        }
        var riftsBefore = s.Bots.Select(b => b.Toon.GameAccount.DBGameAccount.TotalRifts).ToArray();
        leader.Toon.GameAccount.BigPortalKey = size == 1 ? 0 : 1;
        var mark = leader.Client.MarkInbox();
        Open(tier - 1);
        ok &= Scenarios.Expect(!s.WaitUntil(() => game.ActiveNephalemPortal, TimeSpan.FromMilliseconds(400)) &&
            leader.Toon.GameAccount.BigPortalKey == size - 1, $"{label} rejects a missing key without charging anyone");
        ok &= Scenarios.Expect(Refused(mark, "Keystone"), $"{label} the leader is told a keystone is missing and the rift is canceled");
        foreach (var bot in s.Bots) bot.Toon.GameAccount.BigPortalKey = 1;
        if (size > 1)
        {
            var low = s.Bots[1].Player;
            var level = typeof(Player).GetProperty(nameof(Player.Level))!;
            level.SetValue(low, 69);
            mark = leader.Client.MarkInbox();
            Open(tier - 1);
            ok &= Scenarios.Expect(Refused(mark, "level 70") && !game.ActiveNephalemPortal &&
                s.Bots.All(b => b.Toon.GameAccount.BigPortalKey == 1), $"{label} a party member under 70 is reported in chat");
            level.SetValue(low, 70);
        }
        var rows = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][380479].Data).TieredLootRunLevelTables;
        var row = rows[tier - 1];
        if (empower)
        {
            ok &= Scenarios.Expect(rows.Count == 150 && rows.Take(11).All(r => r.AncientChance == 0) &&
                rows.Skip(11).All(r => r.AncientChance == .1f) && new[] { 75, 85, 90, 100, 150 }.All(t =>
                {
                    var drops = LootManager.GreaterRiftLoot(t, rows[t - 1]).ToList();
                    return drops.Count == Math.Min(12, 3 + t / 10) && drops.Count(q => q >= 9) >= drops.Count - 2;
                }), "guardian gear caps at 12 and ancient eligibility follows the tier table");
            mark = leader.Client.MarkInbox();
            Open(13);
            ok &= Scenarios.Expect(!s.WaitUntil(() => game.ActiveNephalemPortal, TimeSpan.FromMilliseconds(400)) &&
                leader.Toon.GameAccount.BigPortalKey == 1, "locked GR14 refused without spending a key");
            ok &= Scenarios.Expect(Refused(mark, "not unlocked"), "locked GR14: the leader is told why");
            if (leader.Player.Inventory.GetGoldAmount() < (int)row.EmpowerCost)
            {
                mark = leader.Client.MarkInbox();
                Open(tier - 1, true);
                ok &= Scenarios.Expect(Refused(mark, "Not enough gold") && !game.ActiveNephalemPortal, "an Empowered rift without the gold is refused in chat");
            }
            leader.Player.Inventory.AddGoldAmount((int)row.EmpowerCost);
        }
        var gold = leader.Player.Inventory.GetGoldAmount();
        Open(tier - 1, empower);
        ok &= PartyVoteChecks.AcceptInvitations(s);
        foreach (var bot in s.Bots)
            if (!RiftPartyChecks.Enter(s, bot, ActorSno._x1_openworld_tiered_rifts_portal, label)) return false;
        var rift = leader.Player.World;
        // Any other world reads "GREATER RIFT FLOOR -1" on the client (#158)
        foreach (var bot in s.Bots)
            ok &= RiftFloorChecks.FloorTold(s, bot, null, WorldSno.x1_lr_level_01, $"{label} bot{bot.Index}");
        ok &= Scenarios.Expect(s.Bots.All(b => b.Toon.GameAccount.BigPortalKey == 0) &&
            gold - leader.Player.Inventory.GetGoldAmount() == (empower ? row.EmpowerCost : 0),
            $"{label} one key per hero, empowerment cost {gold - leader.Player.Inventory.GetGoldAmount()}");
        ok &= Scenarios.Expect(s.WaitUntil(() => game.TiredRiftTimer?.Running == true && s.Bots.All(b =>
            b.Client.Inbox.OfType<GameSyncedDataMessage>().Any(m => m.SyncedData.LootRunOpen == tier - 1) &&
            b.Client.Inbox.OfType<TimedEventStartedMessage>().Any(m => m.Event.ExpirationTime == game.TiredRiftTimer.TimeoutTick &&
                Math.Abs((m.Event.ExpirationTime - m.Event.StartTime) * game.UpdateFrequency / (1000f * game.TickRate) - 900) < 1)), Wait),
            $"{label} participants received the selected tier and one 15-minute clock");
        ok &= Scenarios.Expect(s.Bots.All(b => b.Client.Inbox.SelectMany(m => m switch
            {
                AttributeSetValueMessage one => new[] { one.Attribute },
                AttributesSetValuesMessage many => many.atKeyVals,
                _ => Array.Empty<NetAttributeKeyValue>(),
            }).Any(kv => kv.Attribute == GameAttributes.In_Tiered_Loot_Run_Level && kv.Attribute.IsInteger && kv.Int == tier - 1)),
            $"{label} participants received In_Tiered_Loot_Run_Level as the int {tier - 1}");

        var stats = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data).MonsterLevel[70];
        var sample = new Monster(rift, ActorSno._zombie_a, new TagMap());
        var roll = sample.Attributes[GameAttributes.Hitpoints_Max] / (row.HPMod * sample.HpMultiplier);
        var adjustment = sample.Attributes[GameAttributes.Damage_Weapon_Min, 0] / (row.DmgMod * sample.DmgMultiplier * stats.Dmg);
        ok &= Scenarios.Expect(rift.Monsters.Any(m => m.Visible && m.Attributes[GameAttributes.Level] == 70) &&
            roll >= stats.HPMin * .9999f && roll <= (stats.HPMin + stats.HPDelta) * 1.0001f && Math.Abs(adjustment - 1) < .001,
            $"{label} populated at 70, HP x{row.HPMod} roll {roll}, damage x{row.DmgMod} adjustment {adjustment}");

        if (expired) ok &= ReviveAtCorpseRepeatedly(s, leader, gate, label);
        if (expired) game.TiredRiftTimer.TimeoutTick = game.TickCounter - 60;
        if (size > 1) s.Bots[1].Player.Attributes[GameAttributes.Tiered_Loot_Run_Death_Count] = 1;
        if (size > 1 || expired) game.ActiveNephalemProgress = 648;
        RiftPartyChecks.KillUntil(s, rift, () => game.ActiveNephalemKilledMobs, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
        var boss = rift.Monsters.SingleOrDefault(m => !m.Dead && m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
        if (!Scenarios.Expect(boss != null && game.ActiveNephalemProgress > 650, $"{label} guardian at progress {game.ActiveNephalemProgress}")) return false;
        lock (gate) boss.Kill(null, false);
        var urshi = rift.GetActorsBySNO(ActorSno._p1_lr_tieredrift_nephalem).SingleOrDefault();
        ok &= Scenarios.Expect(game.TiredRiftTimer == null && (urshi != null) == !expired, $"{label} clock stopped, Urshi present = {urshi != null}");
        var way = rift.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).SingleOrDefault();
        var apart = urshi == null || way == null ? 0f : (float)Math.Sqrt(Math.Pow(urshi.Position.X - way.Position.X, 2) + Math.Pow(urshi.Position.Y - way.Position.Y, 2));
        ok &= Scenarios.Expect(way != null && (urshi == null || apart >= 6f) &&
            rift.CheckLocationForFlag(way.Position, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk),
            $"{label} way out on walkable ground, {apart:0.0} from Urshi");
        foreach (var bot in s.Bots)
        {
            var p = bot.Player;
            var attempts = p.Attributes[GameAttributes.Jewel_Upgrades_Max] + p.Attributes[GameAttributes.Jewel_Upgrades_Bonus];
            var gem = p.GroundItems.Values.FirstOrDefault(i => i.Attributes.Contains(GameAttributes.Jewel_Rank));
            var gear = p.GroundItems.Values.Where(i => i.ItemDefinition.ItemLevel == 70 &&
                i.Attributes[GameAttributes.Item_Quality_Level] >= 5 && !i.Attributes.Contains(GameAttributes.Jewel_Rank)).ToList();
            ok &= Scenarios.Expect(gear.Count == 3 + tier / 10 && gear.Count(i => i.Attributes[GameAttributes.Item_Quality_Level] >= 9) >= tier / 10,
                $"{label} bot{bot.Index} guardian dropped {gear.Count} level 70 equipment items");
            var shards = p.GroundItems.Values.FirstOrDefault(i => i.ItemDefinition.Name == "HoradricRelic");
            ok &= Scenarios.Expect(shards?.Attributes[GameAttributes.ItemStackQuantityLo] == (int)Math.Round(20 * (1 + row.ShardMod)),
                $"{label} bot{bot.Index} blood shards {shards?.Attributes[GameAttributes.ItemStackQuantityLo]}");
            ok &= Scenarios.Expect(gem?.ItemDefinition.Name == "Unique_Gem_001_x1" && bot.Toon.GameAccount.BigPortalKey == 0 &&
                attempts == (expired ? 0 : 3 + (bot.Index == 0 ? 1 : 0) + (empower ? 1 : 0)),
                $"{label} bot{bot.Index} gem {gem?.ItemDefinition.Name}, {attempts} attempts, no key refund");
            if (expired || gem == null || urshi == null) continue;
            if (!s.WaitUntil(() => urshi.TryGetDynamicID(p, out _), Wait)) return Scenarios.Expect(false, "Urshi revealed");
            bot.Use(-1, urshi);
            if (!Scenarios.Expect(s.WaitUntil(() => p.SelectedNPC == urshi, Wait), "Urshi selected")) return false;
            bot.Client.Send(new CraftInteractionMessage());
            ok &= Scenarios.Expect(s.WaitUntil(() => bot.Client.Inbox.OfType<ANNDataMessage>().Any(m =>
                m.Id == (int)Opcodes.OpenArtisanWindowMessage && m.ActorID == urshi.DynamicID(p)), Wait), "Urshi window opened");
            lock (gate) p.Inventory.PickUp(gem);
            ok &= UrshiChecks.Upgrade(s, bot, gem, true);
            if (bot.Index == 0) ok &= UrshiChecks.Upgrade(s, bot, townGem, true);
        }
        foreach (var bot in s.Bots)
        {
            var exit = rift.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).OfType<Portal>().Single();
            if (!s.WaitUntil(() => exit.TryGetDynamicID(bot.Player, out _), Wait)) return Scenarios.Expect(false, "exit revealed");
            bot.Use(-1, exit);
            if (!Scenarios.Expect(s.WaitUntil(() => bot.InWorld && bot.Player.World == hub, Wait), $"{label} bot{bot.Index} portal to town")) return false;
        }
        var wallets = s.Bots.Select(b => (b.Player.Inventory.GetGoldAmount(), b.Player.ExperienceNext)).ToArray();
        lock (gate) leader.Player.Conversations.StartConversation(340878);
        if (!Scenarios.Expect(s.WaitUntil(() => !game.ActiveNephalemPortal && !game.NephalemGreater, TimeSpan.FromSeconds(45)), $"{label} Orek closed the rift")) return false;
        foreach (var bot in s.Bots)
        {
            var p = bot.Player;
            var (initialGold, xp) = wallets[bot.Index];
            GenericBlobMessage blob = null;
            s.WaitUntil(() => (blob = bot.Client.Inbox.OfType<GenericBlobMessage>()
                .LastOrDefault(m => m.Id == (int)Opcodes.RiftEndScreenInfoBlobMessage)) != null, Wait);
            var info = blob == null ? null : D3.GameMessage.RiftEndScreenInfo.ParseFrom(blob.Data);
            var saved = DBSessions.SessionGet<DBToon>(p.Toon.PersistentID);
            var earned = xp - p.ExperienceNext + Player.ParagonLevelBorders.Skip(1).Take(p.ParagonLevel).Sum();
            ok &= Scenarios.Expect(info?.RiftTier == tier && info.Success == !expired && info.ParticipantGameAccountsCount == size &&
                p.Inventory.GetGoldAmount() - initialGold == info.GoldReward && earned == info.XpReward &&
                info.GoldReward == (int)(17720 * row.GoldMod) && info.XpReward == (long)(29000000 * row.XPMod) &&
                info.NewPersonalBest == (!expired && size == 1) &&
                saved?.HighestSoloRift == (!expired && size == 1 ? tier : 0) &&
                saved.SoloRiftTimeMs == (!expired && size == 1 ? info.CompletionTimeMs : 900000) &&
                saved.HighestUnlockedRift == (expired ? 0 : tier + 3) &&
                p.Attributes[GameAttributes.Highest_Unlocked_Rift_Level] == (expired ? 13 : tier + 3) &&
                p.Attributes[GameAttributes.Jewel_Upgrades_Max] == 0,
                $"{label} bot{bot.Index} screen success={info?.Success}, paid {p.Inventory.GetGoldAmount() - initialGold} gold, {earned} XP");
            if (!expired && size == 1) ok &= OnlyFasterClearsCount(bot, gate, tier, label);
            var rifts = DBSessions.SessionGet<DBGameAccount>(bot.Toon.GameAccount.PersistentID)?.TotalRifts;
            var profile = bot.Toon.GameAccount.Profile.LootRunsCompleted;
            ok &= Scenarios.Expect(rifts == riftsBefore[bot.Index] + 1 && profile == (uint)rifts,
                $"{label} bot{bot.Index} rifts completed {riftsBefore[bot.Index]} -> {rifts}, profile shows {profile}");
        }
        if (expired)
        {
            Player.NextRiftFirstFloor = rift.SNO;
            Open(-1);
            if (!RiftPartyChecks.Enter(s, leader, ActorSno._x1_openworld_lootrunportal, "repeat floor")) return false;
            var fresh = leader.Player.World;
            ok &= Scenarios.Expect(fresh != rift && fresh.SNO == rift.SNO && fresh.Monsters.Any(m => m.Visible && !m.Dead)
                && fresh.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).Count == 0,
                "same tileset regenerated with live enemies and no stale guardian exit");
        }
        return ok;
    }

    // The leaderboard ranks clears of the same tier by their time.
    static bool OnlyFasterClearsCount(Bot bot, object gate, int tier, string label)
    {
        lock (gate)
        {
            var game = bot.Player.World.Game;
            var hero = bot.Toon.DbToon;
            var before = (game.GreaterRiftTimed, game.NephalemGreaterLevel, game.LastTieredRiftTimeout, game.RiftHeroes);
            var time = hero.SoloRiftTimeMs;
            (int Tier, int Time) Clear(int cleared, int secondsLeft)
            {
                (game.GreaterRiftTimed, game.NephalemGreaterLevel, game.LastTieredRiftTimeout) = (true, cleared - 1, secondsLeft);
                game.RiftHeroes = new[] { (long)bot.Toon.PersistentID };
                bot.Player.RecordGreaterRift();
                var saved = DBSessions.SessionGet<DBToon>(bot.Toon.PersistentID);
                return (saved.HighestSoloRift, saved.SoloRiftTimeMs);
            }
            var left = 900 - time / 1000;
            var results = new[] { Clear(tier, left - 1), Clear(tier - 1, left + 5), Clear(tier, left + 1) };
            (game.GreaterRiftTimed, game.NephalemGreaterLevel, game.LastTieredRiftTimeout, game.RiftHeroes) = before;
            return Scenarios.Expect(results.SequenceEqual(new[] { (tier, time), (tier, time), (tier, time - 1000) }),
                $"{label} slower, lower and faster clears after tier {tier} in {time} ms leave {string.Join(", ", results)}");
        }
    }

    // Real client (#157): in a Greater Rift every death-screen button is enabled only while Corpse_Resurrection_Charges
    // > 0 (0x14073e9a0; town is off there and checkpoint follows corpse), so spent charges greyed all three for good.
    static bool ReviveAtCorpseRepeatedly(Session s, Bot bot, object gate, string label)
    {
        var p = bot.Player;
        var rift = p.World;
        var deaths = Math.Max(GameModsConfig.Instance.Health.ResurrectionCharges, 0) + 2;
        for (var i = 1; i <= deaths; i++)
        {
            lock (gate)
            {
                var death = new DeathPayload(null, DamageType.Physical, p, false);
                if (death.Successful) p.Dead = true;
                death.Apply();
            }
            var charges = p.Attributes[GameAttributes.Corpse_Resurrection_Charges];
            if (!Scenarios.Expect(p.Dead && charges > 0 && !p.Attributes[GameAttributes.Corpse_Resurrection_Disabled] &&
                p.Attributes[GameAttributes.Corpse_Resurrection_Allowed_Game_Time] <= 0,
                $"{label} death {i}/{deaths}: revive buttons enabled ({charges} corpse charges)")) return false;
            var corpse = p.Position;
            bot.Client.Send(new RessurectionPlayerMessage(Opcodes.RessurectionPlayerMessage) { Choice = 2 });
            if (!Scenarios.Expect(s.WaitUntil(() => !p.Dead && p.World == rift, Wait) &&
                Math.Abs(p.Position.X - corpse.X) < 1 && Math.Abs(p.Position.Y - corpse.Y) < 1,
                $"{label} death {i}/{deaths}: revived at the corpse")) return false;
        }
        return Scenarios.Expect(p.Attributes[GameAttributes.Corpse_Resurrection_Charges] > 0,
            $"{label} {deaths} corpse revives left {p.Attributes[GameAttributes.Corpse_Resurrection_Charges]} charges");
    }
}
