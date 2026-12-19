using System.Reflection;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.AchievementSystem;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Dungeon;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace HeadlessPlay;

/// <summary>
/// Set Dungeons (#185): every dungeon's map and monsters, a hero who masters one and fails others, the party's vote,
/// and each objective of all 28 followed with the skills it is about.
/// </summary>
internal static class SetDungeonChecks
{
    static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    static bool Expect(bool cond, string what) => Scenarios.Expect(cond, what);

    #region Maps

    /// <summary>All 28: the world builds, the monsters and elites its quests count stand on ground the hero can walk to.</summary>
    public static bool Maps(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 1), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var ok = Expect(SetDungeons.All.Length == 28 && SetDungeons.All.Select(d => d.ItemSet).Distinct().Count() == 28, "28 dungeons, each with its own item set");
        foreach (var dungeon in SetDungeons.All)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var world = s.Game.PrepareWorldAsync(dungeon.World).GetAwaiter().GetResult();
            if (!Expect(world != null, $"{dungeon.Key} builds")) { ok = false; continue; }
            var built = clock.ElapsedMilliseconds;
            var run = new SetDungeonRun(world, dungeon, s.Bot0.Player);
            var elites = run.Monsters.Count(m => m is Rare);
            var nearest = run.Monsters.Min(m => PowerMath.Distance2D(m.Position, run.Entrance));
            var strangers = world.Actors.Values.OfType<Monster>().Count(m => !run.Monsters.Contains(m));
            var goals = string.Join(", ", run.Goals.Select(g => $"{g.GetType().Name} x{g.Needed}"));
            ok &= Expect(run.Monsters.Count == dungeon.TotalKills && elites == dungeon.Elites && dungeon.BasicKills < dungeon.TotalKills && strangers == 0 && nearest > 45f &&
                    world.CheckLocationForFlag(run.Entrance, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk),
                $"{dungeon.Key}: {run.Monsters.Count}/{dungeon.TotalKills} monsters, {elites}/{dungeon.Elites} elites, basic {dungeon.BasicKills}, nearest {nearest:0}, {strangers} strangers; {goals} ({built}+{clock.ElapsedMilliseconds - built} ms)");
            s.Game.RemoveWorld(world);
        }
        // The game data places most totems, the server those whose level is not in it. These worlds always have theirs.
        var entrances = new[] { "Cru_Thorns", "Necro_Blood", "Necro_Bone", "Necro_Plague" };
        foreach (var (sno, from, keys) in new[]
                 {
                     (WorldSno.x1_tristram_adventure_mode_hub, new Vector3D(390, 341, 0), entrances),
                     (WorldSno.trout_town, new Vector3D(2970, 2861, 0), entrances.Concat(new[] { "Monk_Storms", "Wiz_Rasha" }).ToArray()),
                     (WorldSno.caout_town, null, new[] { "Cru_Roland", "DH_Ess", "WD_Spider", "Wiz_Firebird" })
                 })
        {
            var world = s.Game.PrepareWorldAsync(sno).GetAwaiter().GetResult();
            var totems = world.Actors.Values.Where(a => a is SetDungeon or SetDungeonTome).ToArray();
            var floor = from == null ? null : Walkable(world, from);
            ok &= Expect(keys.All(k => totems.Count(t => SetDungeons.ByTotem(t.SNO)?.Key == k) == 1) && (from == null || totems.Any(t => t is SetDungeonTome)) &&
                    totems.All(t => floor == null || floor.Contains(CellOf(t.Position))),
                $"a hero can walk to the totems of {string.Join(", ", keys)} in {sno} ({string.Join("; ", totems.Select(t => $"{t.SNO} {t.Position.X:0},{t.Position.Y:0}"))})");
        }
        ok &= Expect(s.Game.GetWorldIfLoaded(WorldSno.trout_town)?.GetActorBySNO(ActorSno._trout_oldtristram_exit_gate, true) is Door { isOpened: true },
            "the gate between the Old Ruins waypoint and its totems is open in Adventure Mode");
        ok &= Expect(SetDungeons.All.All(d => AchievementManager.GetAchievementById(d.Completed) != null && AchievementManager.GetAchievementById(d.Mastered) != null &&
                AchievementManager.SameDeedCriteria(d.Completed, CompleteAny).Count == 1 && AchievementManager.SameDeedCriteria(d.Mastered, MasterAny, Conquest).Count == 2),
            "every dungeon has its two achievements, a place in the season journey and in the conquest");
        return ok;
    }

    static (int, int) CellOf(Vector3D at) => ((int)(at.X / 2.5f), (int)(at.Y / 2.5f));

    /// <summary>The cells one can walk to from a place, up to 1500 away.</summary>
    static HashSet<(int X, int Y)> Walkable(DiIiS_NA.GameServer.GSSystem.MapSystem.World world, Vector3D from)
    {
        var seen = new HashSet<(int X, int Y)> { CellOf(from) };
        var next = new Queue<(int X, int Y)>(seen);
        while (next.TryDequeue(out var c))
            foreach (var n in new[] { (X: c.X + 1, c.Y), (X: c.X - 1, c.Y), (c.X, Y: c.Y + 1), (c.X, Y: c.Y - 1) })
            {
                var at = new Vector3D((n.X + 0.5f) * 2.5f, (n.Y + 0.5f) * 2.5f, 0);
                if (PowerMath.Distance2D(at, from) < 1500f && !float.IsNaN(world.GetZForLocation(at, float.NaN)) && seen.Add(n)) next.Enqueue(n);
            }
        return seen;
    }

    #endregion

    #region One hero

    const ulong CompleteAny = 74987254668370, MasterAny = 74987244311686, Conquest = 74987248527082;

    static readonly MethodInfo ValidRequest = typeof(Inventory).GetMethod("IsValidEquipmentRequest", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>Puts six pieces of the dungeon's set on, as a player does.</summary>
    static bool Wear(Session s, Bot bot, SetDungeonInfo dungeon)
    {
        var player = bot.Player;
        EndgameChecks.LevelTo(player, 70);
        foreach (var definition in ItemGenerator.Items.Values.Where(i => i.SNOSet == dungeon.ItemSet).OrderBy(i => i.Name))
        {
            if (SetDungeons.Wears(player, dungeon)) break;
            Item item;
            lock (Lock(s.Game))
            {
                item = new Item(player.World, definition, 9);
                player.Inventory.PickUp(item);
            }
            if (!s.WaitUntil(() => item.TryGetDynamicID(player, out _), Wait)) continue;
            item.TryGetDynamicID(player, out var id);
            foreach (var slot in Enum.GetValues<EquipmentSlotId>().Where(e => (int)e is >= 1 and <= 13))
            {
                if (!player.Inventory.CheckItemSlots(item, (int)slot) || !(bool)ValidRequest.Invoke(player.Inventory, new object[] { item, (int)slot })!) continue;
                bot.Client.Send(new InventoryRequestMoveMessage
                {
                    Id = (int)Opcodes.InventoryRequestMoveMessage,
                    ItemID = id,
                    Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = (int)slot, Column = 0, Row = 0 },
                });
                s.WaitUntil(() => player.Inventory.GetEquippedItems().Contains(item), TimeSpan.FromSeconds(3));
                break;
            }
        }
        return SetDungeons.Wears(player, dungeon);
    }

    static object Lock(Game game) => RiftPartyChecks.UpdateLock.GetValue(game)!;

    static Actor Beside(Player player, ActorSno sno)
    {
        lock (Lock(player.World.Game))
        {
            var actor = ActorFactory.Create(player.World, sno, new TagMap());
            actor.EnterWorld(player.Position);
            return actor;
        }
    }

    static Func<GameMessage, bool> Text(string label) => m => m is DisplayGameTextMessage t && t.Message == "MessagesSetDungeons:" + label;

    /// <summary>The portal a totem opens for a hero in its set who stands by it; the client can click that, not the totem.</summary>
    static Actor Open(Session s, Bot bot, Actor totem)
    {
        lock (Lock(s.Game)) totem.OnPlayerApproaching(bot.Player);
        // The totems of one check all stand where the hero does: its own portal is the one of its dungeon.
        var sno = SetDungeons.ByTotem(totem.SNO)?.Portal;
        var portal = totem.World.Actors.Values.OfType<SetDungeonPortal>().FirstOrDefault(p => p.SNO == sno && PowerMath.Distance2D(p.Position, totem.Position) < 1f);
        return portal != null && s.WaitUntil(() => portal.TryGetDynamicID(bot.Player, out _), TimeSpan.FromSeconds(2)) ? portal : null;
    }

    /// <summary>Through the totem and its window into the dungeon.</summary>
    static SetDungeonRun Enter(Session s, Bot bot, SetDungeonInfo dungeon, Actor totem)
    {
        s.WaitUntil(() => totem.TryGetDynamicID(bot.Player, out _), Wait);
        var portal = Open(s, bot, totem);
        if (portal == null) return null;
        var mark = bot.Client.MarkInbox();
        bot.Use(-1, portal);
        if (!s.WaitUntil(() => bot.Client.MessagesAfter(mark).Any(m => m.Id == (int)Opcodes.SetDungeonStartMessage), Wait)) return null;
        bot.Client.Send(new SimpleMessage(Opcodes.SetDungeonAcceptMessage));
        s.WaitUntil(() => bot.Player.World?.SNO == dungeon.World && bot.InWorld, TimeSpan.FromSeconds(20));
        bot.CompleteLoad();
        s.WaitUntil(() => !bot.Player.Attributes[GameAttributes.Disabled], Wait);
        return s.Game.SetDungeon.Run;
    }

    /// <summary>The hero strikes a monster dead with a power.</summary>
    static void Kill(Player player, Monster monster, int power)
    {
        lock (Lock(player.World.Game))
        {
            if (monster.Dead || monster.World == null) return;
            var payload = new AttackPayload(new PowerContext { World = player.World, User = player, PowerSNO = power }) { Targets = new TargetList { Actors = { monster } } };
            payload.AddDamage(1e15f, 0f, DamageType.Physical);
            monster.Attributes[GameAttributes.Hitpoints_Cur] = 1f;
            new HitPayload(payload, false, monster).Apply();
        }
    }

    public static bool Solo(Options o)
    {
        using var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, "Barbarian", $"sds{Guid.NewGuid():N}") }, act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (bot, player, game) = (s.Bot0, s.Bot0.Player, s.Game);
        var dungeon = SetDungeons.All.First(d => d.Key == "Barb_Kings");
        var (town, spot) = (player.World, new Vector3D(player.Position));
        var tome = Beside(player, ActorSno._p4_setdung_clue_pedestal);
        var totem = Beside(player, dungeon.Totem);
        s.WaitUntil(() => totem.TryGetDynamicID(player, out _) && tome.TryGetDynamicID(player, out _), Wait);
        GameMessage mark = null;
        void Mark() => mark = bot.Client.MarkInbox();
        bool Has(Func<GameMessage, bool> which) => bot.Client.MessagesAfter(mark).Any(which);
        bool Got(Func<GameMessage, bool> which) => s.WaitUntil(() => Has(which), Wait);

        // Without the set: the tome has nothing to say and the totem stays closed.
        Mark();
        bot.Use(-1, tome);
        var ok = Expect(Got(Text("Sets_Generic_NoSet")) && Open(s, bot, totem) == null, "without six pieces of the set, the tome turns the hero away and the totem opens no portal");
        bot.Client.Send(new SimpleMessage(Opcodes.SetDungeonAcceptMessage));
        Thread.Sleep(300);
        ok &= Expect(game.SetDungeon.Run == null && player.World == town, "Accept without an offer does nothing");

        if (!Expect(Wear(s, bot, dungeon), "the hero wears six pieces of Immortal King's Call")) return false;
        Mark();
        bot.Use(-1, tome);
        ok &= Expect(Got(Text("Sets_Barb_Kings_Clue_Delivered")), "the tome tells where the set's dungeon is");
        var gate = Open(s, bot, totem);
        if (!Expect(gate != null && Got(m => m is PortalSpecifierMessage p && p.Destination.WorldSNO == (int)dungeon.World), "the totem opens a portal to the dungeon for them")) return false;
        bot.Use(-1, gate);
        ok &= Expect(Got(m => m is SetDungeonJoinMessage { Id: (int)Opcodes.SetDungeonStartMessage } d && d.LabelTitle == dungeon.Label && d.LabelDescription == dungeon.Label && d.PlayerIndex == player.PlayerIndex),
            "the portal opens the dungeon's window (468)");
        ok &= Expect(player.World == town, "nothing starts before Accept");
        Mark();
        bot.Client.Send(new SimpleMessage(Opcodes.SetDungeonAcceptMessage));
        if (!Expect(s.WaitUntil(() => player.World.SNO == dungeon.World && bot.InWorld, TimeSpan.FromSeconds(20)), $"Accept (469) takes the hero in ({player.World.SNO})")) return false;
        bot.CompleteLoad();
        var run = game.SetDungeon.Run;
        ok &= Expect(Got(m => m.Id == (int)Opcodes.SetDungeonStartedMessage) && Got(Text("Sets_Barb_Kings_Discover")), "the window closes (311) and the dungeon introduces itself");
        ok &= Expect(new[] { dungeon.KillQuest, dungeon.MasteryQuest, dungeon.TimerQuest, dungeon.TrackQuest, dungeon.BonusQuest(1), dungeon.BonusQuest(2) }
            .All(q => Got(m => m is QuestUpdateMessage { StepID: 1 } u && u.snoQuest == q)), "its six quests start");
        ok &= Expect(Got(m => m is TimedEventStartedMessage t && t.Event.snoTimedEvent == 447630 && t.Event.ExpirationTime - t.Event.StartTime == SetDungeonRun.LimitSeconds * 60), "the clock runs");
        ok &= Expect(player.Attributes[GameAttributes.Participating_In_Set_Dungeon] && player.Attributes[GameAttributes.In_Set_Dungeon_World], "the hero is marked as in a Set Dungeon");
        ok &= Expect(PowerMath.Distance2D(player.Position, run.Entrance) < 5f, "the hero arrives at the entrance");

        // Mastery: Wrath of the Berserker and the Ancients up, every elite, then the rest.
        player.Attributes[GameAttributes.Invulnerable] = true;
        bot.Toon.IsSeasoned = true;
        var reports = HostSetup.Backend.Received.Count;
        Mark();
        lock (Lock(game))
        {
            player.World.PowerManager.RunPower(player, Skills.Barbarian.Situational.WrathOfTheBerserker);
            player.World.PowerManager.RunPower(player, Skills.Barbarian.Situational.CallOfTheAncients);
        }
        ok &= Expect(s.WaitUntil(() => run.Goals[0].Has(Skills.Barbarian.Situational.WrathOfTheBerserker) && player.Followers.Count >= 3, Wait), $"Wrath of the Berserker and the Ancients are up ({player.Followers.Count} followers)");
        foreach (var elite in run.Monsters.Where(m => m is Rare).ToArray()) Kill(player, elite, 79242);
        ok &= Expect(s.WaitUntil(() => run.Goals[0].Complete, Wait) && Got(Text("Sets_Generic_BnsObj1_Complete")), $"every elite dead under both: the first objective is met ({run.Goals[0].Done}/{run.Goals[0].Needed})");
        ok &= Expect(!run.Completed && run.Goals[1].Done == run.Kills, $"kills under Wrath of the Berserker count for the second ({run.Goals[1].Done}/{run.Goals[1].Needed})");
        foreach (var monster in run.Monsters.Where(m => !m.Dead).Take(dungeon.BasicKills - run.Kills).ToArray()) Kill(player, monster, 79242);
        ok &= Expect(run.Completed && !run.Over && run.Kills == dungeon.BasicKills, $"{run.Kills} kills and an objective complete the basic tier, and the hero plays on");
        ok &= Expect(Got(m => m is QuestCounterMessage c && c.snoQuest == dungeon.KillQuest && c.Counter == dungeon.BasicKills && c.Checked == 1) && Got(m => m is QuestUpdateMessage { StepID: 54 } u && u.snoQuest == dungeon.KillQuest),
            "the basic quest counts them and completes");
        foreach (var monster in run.Monsters.Where(m => !m.Dead).ToArray())
        {
            if (!run.Goals[1].Has(Skills.Barbarian.Situational.WrathOfTheBerserker))
                lock (Lock(game)) player.World.PowerManager.RunPower(player, Skills.Barbarian.Situational.WrathOfTheBerserker);
            Kill(player, monster, 79242);
        }
        ok &= Expect(s.WaitUntil(() => run.Over, Wait) && run.Mastered, $"every monster dead and both objectives met in time: mastered ({run.Kills}/{dungeon.TotalKills}, {run.Goals[1].Done}/{run.Goals[1].Needed})");
        ok &= Expect(Got(m => m is SetDungeonResultsMessage { QuestKillSuccess: true, QuestMasterySuccess: true, QuestBonus1Success: true, QuestBonus2Success: true, TargetTime: 300 } r &&
            r.SNOQuestKill == dungeon.KillQuest && r.SNOQuestMastery == dungeon.MasteryQuest && r.QuestKillMonsterCounter == dungeon.BasicKills), "the results show it (527)");
        ok &= Expect(Got(m => m is IntDataMessage { Id: (int)Opcodes.SetDungeonClosingMessage } c && c.Field0 == run.ClosingTick) && Got(Text("Sets_Generic_Player_Wins")), "the countdown to its closing runs (471)");
        // The game server reports what is earned; handled as BattleBackend does. One of the season journey's criteria earns
        // its objective, the conquest wants eight of its 28.
        var account = bot.Toon.GameAccount;
        string[] Reported(string kind) => HostSetup.Backend.Received.Skip(reports).Where(m => m.StartsWith($"{kind}|{account.PersistentID}/")).Select(m => m.Split('/')[1].Trim()).ToArray();
        ok &= Expect(s.WaitUntil(() => Reported("grachi").Contains($"{dungeon.Completed}") && Reported("grachi").Contains($"{dungeon.Mastered}") && Reported("gcrit").Length == 3, Wait),
            $"both achievements are earned, and a seasonal hero's journey and conquest go on ({string.Join(" ", Reported("grachi"))}; {string.Join(" ", Reported("gcrit"))})");
        bool Earned(ulong id) { lock (account.Achievements) return account.Achievements.Any(x => x.AchievementId == id && x.Completion > 0); }
        foreach (var criteria in Reported("gcrit")) AchievementManager.GrantCriteria(bot.Bnet, ulong.Parse(criteria));
        ok &= Expect(s.WaitUntil(() => Earned(CompleteAny) && Earned(MasterAny), Wait) && !Earned(Conquest), "any one dungeon does for the journey's two objectives");
        foreach (var other in SetDungeons.All.Where(d => d != dungeon).Take(7))
            foreach (var criteria in AchievementManager.SameDeedCriteria(other.Mastered, Conquest)) AchievementManager.GrantCriteria(bot.Bnet, criteria);
        ok &= Expect(s.WaitUntil(() => Earned(Conquest), Wait), "eight mastered dungeons complete the conquest");
        var loot = player.World.Actors.Values.OfType<Item>().Select(i => i.SNO).Distinct().ToArray();
        ok &= Expect(loot.Length == 0, $"its monsters leave no loot ({string.Join(" ", loot)})");

        // Only one at a time, and the portal leads back to the totem.
        game.SetDungeon.Offer(player, dungeon);
        ok &= Expect(Got(m => m.Id == (int)Opcodes.SetDungeonCannotStartMessage), "no other dungeon opens meanwhile (470)");
        ok &= Expect(game.Modes.Offer(player, OpenWorldModes.GameReset) != null, "nor can the game be reset");
        var portal = player.World.GetActorsBySNO(ActorSno._p4_setdung_portal_dynamicreturn).FirstOrDefault();
        if (!Expect(portal != null && s.WaitUntil(() => portal.TryGetDynamicID(player, out _), Wait), "a portal opens beside the hero")) return false;
        bot.Use(-1, portal);
        ok &= Expect(s.WaitUntil(() => player.World == town && bot.InWorld, Wait) && PowerMath.Distance2D(player.Position, spot) < 5f, "it takes the hero back to the totem");
        ok &= Expect(s.WaitUntil(() => game.SetDungeon.Run == null && !game.WorldExists(dungeon.World), Wait) && !player.Attributes[GameAttributes.In_Set_Dungeon_World], "the dungeon closes behind them");
        player.Attributes[GameAttributes.Invulnerable] = false;

        // Fatal damage ends it without a death, and the hero is sent back when it closes.
        var closing = SetDungeonRun.ClosingSeconds;
        SetDungeonRun.ClosingSeconds = 2;
        try
        {
            run = Enter(s, bot, dungeon, totem);
            if (!Expect(run != null && player.World == run.World && run.Monsters.All(m => !m.Dead) && run.Kills == 0, "it can be tried again, with all its monsters")) return false;
            Mark();
            bool died;
            lock (Lock(game)) died = new DeathPayload(null, DamageType.Physical, player, false).Successful;
            ok &= Expect(!died && !player.Dead && run.Over && !run.Completed && Got(Text("Sets_Generic_Player_Dies")) &&
                Got(m => m is SetDungeonResultsMessage { QuestKillSuccess: false, QuestMasterySuccess: false }), "fatal damage fails the dungeon instead of killing the hero");
            ok &= Expect(s.WaitUntil(() => player.World == town && bot.InWorld, Wait), "everyone is sent back when it closes");

            // Taking a piece of the set off ends it as well.
            run = Enter(s, bot, dungeon, totem);
            if (!Expect(run != null && player.World == run.World, "once more")) return false;
            Mark();
            var piece = player.Inventory.GetEquippedItems().First(i => i.ItemDefinition.SNOSet == dungeon.ItemSet);
            bot.Client.Send(new InventoryRequestMoveMessage
            {
                Id = (int)Opcodes.InventoryRequestMoveMessage,
                ItemID = piece.DynamicID(player),
                Location = new InvLoc { OwnerID = player.DynamicID(player), EquipmentSlot = 0, Column = 8, Row = 0 },
            });
            ok &= Expect(Got(Text("Sets_Generic_Armor_Breaks")) && s.WaitUntil(() => run.Over, Wait) && !run.Completed, "so does losing the six-piece bonus");
            ok &= Expect(s.WaitUntil(() => player.World == town && bot.InWorld, Wait), "and the hero is back again");
            if (!Expect(Wear(s, bot, dungeon), "the hero puts it back on")) return false;

            // Out of time: mastery is lost, the basic tier still stands.
            var limit = SetDungeonRun.LimitSeconds;
            SetDungeonRun.LimitSeconds = 2;
            try
            {
                run = Enter(s, bot, dungeon, totem);
                if (!Expect(run != null && player.World == run.World, "and once more")) return false;
                player.Attributes[GameAttributes.Invulnerable] = true;
                ok &= Expect(s.WaitUntil(() => run.TimedOut, Wait) && !run.Over, "past the time limit the dungeon goes on");
                lock (Lock(game)) player.World.PowerManager.RunPower(player, Skills.Barbarian.Situational.WrathOfTheBerserker);
                lock (Lock(game)) player.World.PowerManager.RunPower(player, Skills.Barbarian.Situational.CallOfTheAncients);
                s.WaitUntil(() => run.Goals[0].Has(Skills.Barbarian.Situational.WrathOfTheBerserker) && player.Followers.Count >= 3, Wait);
                foreach (var elite in run.Monsters.Where(m => m is Rare).ToArray()) Kill(player, elite, 79242);
                foreach (var monster in run.Monsters.Where(m => !m.Dead).Take(dungeon.BasicKills - run.Kills).ToArray()) Kill(player, monster, 79242);
                ok &= Expect(s.WaitUntil(() => run.Over, Wait) && run.Completed && !run.Mastered, $"but only for the basic tier ({run.Kills} kills, {run.Goals[0].Done}/{run.Goals[0].Needed})");
            }
            finally { SetDungeonRun.LimitSeconds = limit; }
        }
        finally { SetDungeonRun.ClosingSeconds = closing; }
        return ok;
    }

    #endregion

    #region A party

    public static bool Party(Options o)
    {
        var prefix = $"sdp{Guid.NewGuid():N}";
        using var s = new Session(o, new[] { "Barbarian", "Wizard", "Monk" }.Select((c, i) => HostSetup.EnsureToon(o, i, c, prefix)).ToList(), act: 3000);
        s.JoinAll(TimeSpan.FromSeconds(90));
        var (owner, yes, no, game) = (s.Bots[0], s.Bots[1], s.Bots[2], s.Game);
        var dungeon = SetDungeons.All.First(d => d.Key == "Barb_Might");
        var totem = Beside(owner.Player, dungeon.Totem);
        if (!Expect(Wear(s, owner, dungeon), "the owner wears the set")) return false;
        var ok = true;
        var marks = new Dictionary<Bot, GameMessage>();
        void Mark() { foreach (var bot in s.Bots) marks[bot] = bot.Client.MarkInbox(); }
        bool Got(Bot bot, Func<GameMessage, bool> which) => s.WaitUntil(() => bot.Client.MessagesAfter(marks[bot]).Any(which), Wait);
        bool GotId(Bot bot, Opcodes id) => Got(bot, m => m.Id == (int)id);
        bool Declined(Bot bot, int mask) => Got(bot, m => m is IntDataMessage { Id: (int)Opcodes.SetDungeonOneDeclinedMessage } i && i.Field0 == mask);
        int Bit(Bot bot) => 1 << bot.Player.PlayerIndex;
        void Send(Bot bot, Opcodes id) => bot.Client.Send(new SimpleMessage(id));
        bool Nobody() => game.SetDungeon.Run == null && s.Bots.All(b => b.Player.World.SNO != dungeon.World);
        s.WaitUntil(() => totem.TryGetDynamicID(owner.Player, out _), Wait);
        bool Ask()
        {
            Mark();
            owner.Use(-1, Open(s, owner, totem));
            if (!GotId(owner, Opcodes.SetDungeonStartMessage)) return false;
            Send(owner, Opcodes.SetDungeonAcceptMessage);
            return new[] { yes, no }.All(b => Got(b, m => m is SetDungeonJoinMessage { Id: (int)Opcodes.SetDungeonJoinMessage } j && j.PlayerIndex == owner.Player.PlayerIndex && j.LabelTitle == dungeon.Label));
        }

        ok &= Expect(Ask(), "the rest of the party is invited (310)");
        ok &= Expect(!owner.Client.MessagesAfter(marks[owner]).Any(m => m.Id == (int)Opcodes.SetDungeonJoinMessage) &&
            Got(owner, m => m is EncounterInviteStateMessage { Id: (int)Opcodes.SetDungegonEncounterInviteState } i && i.AcceptedPlayers == Bit(owner) && i.PendingPlayers == (Bit(yes) | Bit(no)) && i.DeclinedPlayers == 0),
            "the owner is not, and the portraits show who has accepted (307)");
        Send(yes, Opcodes.SetDungeonJoinAcceptedMessage);
        Send(no, Opcodes.SetDungeonJoinDeclinedMessage);
        ok &= Expect(Declined(owner, Bit(no)) && Declined(yes, Bit(no)) && Nobody(), "one declines (312): the others are asked to continue without them (309)");
        Send(no, Opcodes.SetDungeonVoteContinueMessage); // not theirs to answer
        Thread.Sleep(500);
        ok &= Expect(Nobody(), "the player who declined cannot answer that");
        Send(yes, Opcodes.SetDungeonVoteCancelMessage);
        ok &= Expect(s.Bots.All(b => GotId(b, Opcodes.SetDungeonCanceledMessage)) && Nobody(), "No (315) cancels it for everyone (308)");

        var (answer, carryOn) = (SetDungeonEntry.AnswerTime, SetDungeonEntry.ContinueTime);
        (SetDungeonEntry.AnswerTime, SetDungeonEntry.ContinueTime) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        ok &= Expect(Ask(), "a cancelled vote can be asked again");
        Send(yes, Opcodes.SetDungeonJoinAcceptedMessage);
        ok &= Expect(Declined(owner, Bit(no)) && GotId(owner, Opcodes.SetDungeonCanceledMessage) && Nobody(), "no answer is a decline, and no answer to \"continue?\" a no");
        ok &= Expect(GotId(owner, Opcodes.RiftCanceledMessage) && GotId(yes, Opcodes.RiftCanceledMessage), "and it closes the \"continue?\" window, which 308 leaves up (325)");
        (SetDungeonEntry.AnswerTime, SetDungeonEntry.ContinueTime) = (answer, carryOn);

        ok &= Expect(Ask(), "and again");
        Send(yes, Opcodes.SetDungeonJoinAcceptedMessage); // 313
        Send(no, Opcodes.SetDungeonJoinDeclinedMessage);
        ok &= Expect(Declined(owner, Bit(no)), "one declines");
        var home = (yes.Player.World, Position: new Vector3D(yes.Player.Position));
        Send(owner, Opcodes.SetDungeonVoteContinueMessage); // 314
        ok &= Expect(s.WaitUntil(() => new[] { owner, yes }.All(b => b.Player.World.SNO == dungeon.World && b.InWorld), TimeSpan.FromSeconds(20)) && no.Player.World.SNO != dungeon.World,
            "Yes (314) opens it for the two who accepted");
        ok &= Expect(s.Bots.All(b => GotId(b, Opcodes.SetDungeonStartedMessage)), "everyone's window closes (311)");
        if (game.SetDungeon.Run is not { } run) return false;
        no.Client.Send(new PlayerIndexMessage(Opcodes.TeleportToPlayerMessage) { PlayerIndex = owner.Player.PlayerIndex });
        Thread.Sleep(3500);
        ok &= Expect(no.Player.World.SNO != dungeon.World, "the third cannot teleport in");

        // Anyone's kill counts, the objectives are the owner's; anyone's fatal damage fails it for both.
        foreach (var bot in new[] { owner, yes }) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
        Kill(yes.Player, run.Monsters.First(m => m is not Rare), 30668);
        ok &= Expect(run.Kills == 1 && Got(owner, m => m is QuestCounterMessage { Counter: 1 } c && c.snoQuest == dungeon.KillQuest), "a member's kill counts for the owner too");
        Mark();
        lock (Lock(game)) _ = new DeathPayload(null, DamageType.Physical, yes.Player, false);
        ok &= Expect(run.Over && Got(yes, Text("Sets_Generic_Player_Dies")) && Got(owner, Text("Sets_Generic_Player_Dies_Buddy")) && Got(owner, m => m is SetDungeonResultsMessage), "a member's fatal damage ends it for both");
        lock (Lock(game)) run.SendHome(yes.Player);
        ok &= Expect(s.WaitUntil(() => yes.Player.World == home.World && yes.InWorld, Wait) && game.SetDungeon.Run == run, "they go back where they came from, the owner still inside");
        owner.Leave();
        ok &= Expect(s.WaitUntil(() => game.SetDungeon.Run == null && !game.WorldExists(dungeon.World), Wait), "the owner leaving the game closes it");
        return ok;
    }

    #endregion

    #region The objectives

    /// <summary>A hero in a dungeon, with what the checks below do there.</summary>
    sealed class Trial
    {
        public Session S;
        public Bot Bot;
        public SetDungeonRun Run;
        public Player Player => Bot.Player;
        public SetDungeonGoal Goal;
        object Gate => Lock(S.Game);
        public IEnumerable<Monster> Alive => Run.Monsters.Where(m => !m.Dead && m.World == Run.World);

        /// <summary>Into the middle of the thickest pack.</summary>
        public void Dive(bool elite = false)
        {
            lock (Gate)
            {
                var alive = Alive.ToArray();
                var at = (elite ? alive.Where(m => m is Rare) : alive).MaxBy(m => alive.Count(n => PowerMath.Distance2D(m.Position, n.Position) < 14f));
                if (at != null) Player.Snap(new Vector3D(at.Position));
            }
        }

        /// <summary>The nearest monsters have come after the hero and stand before them.</summary>
        public Monster Herd(int count)
        {
            lock (Gate)
            {
                Dive();
                var herd = Alive.OrderBy(m => PowerMath.Distance2D(m.Position, Player.Position)).Take(count).ToArray();
                for (var n = 0; n < herd.Length; n++)
                    herd[n].Teleport(new Vector3D(Player.Position.X + 5f + n / 5 * 1.5f, Player.Position.Y + (n % 5 - 2) * 1.5f, Player.Position.Z));
                return herd[2];
            }
        }

        public Monster Nearest(bool elite = false) => Alive.Where(m => m is Rare == elite).MinBy(m => PowerMath.Distance2D(m.Position, Player.Position));

        public void Cast(int power, Monster at = null, GameAttributeI rune = null)
        {
            lock (Gate)
            {
                foreach (var id in new[] { Player.PrimaryResourceID, Player.SecondaryResourceID }.Where(i => i >= 0))
                    Player.Attributes[GameAttributes.Resource_Cur, id] = Player.Attributes[GameAttributes.Resource_Max_Total, id];
                Player.Attributes[GameAttributes.Skill_Charges, power] = 3;
                if (rune != null) Player.Attributes[rune, power] = 1;
                at ??= Nearest();
                if (at != null) Player.World.PowerManager.RunPower(Player, power, at.GlobalID);
            }
        }

        public void Kill(int count, int power = 30592, bool elite = false)
        {
            foreach (var monster in Alive.Where(m => m is Rare == elite).OrderBy(m => PowerMath.Distance2D(m.Position, Player.Position)).Take(count).ToArray())
                SetDungeonChecks.Kill(Player, monster, power);
        }

        /// <summary>A monster strikes the hero, who lives.</summary>
        public void Hurt(Monster source, DamageType type, int power = 30592)
        {
            lock (Gate)
            {
                Player.Attributes[GameAttributes.Invulnerable] = false;
                Player.Attributes[GameAttributes.Hitpoints_Cur] = Player.Attributes[GameAttributes.Hitpoints_Max_Total];
                var payload = new AttackPayload(new PowerContext { World = Player.World, User = source, PowerSNO = power }) { Targets = new TargetList { Actors = { Player } } };
                payload.AddDamage(10f, 0f, type);
                for (var n = 0; n < 5; n++) new HitPayload(payload, false, Player).Apply(); // some may be dodged
                Player.Attributes[GameAttributes.Invulnerable] = true;
            }
        }

        public bool Until(Func<bool> done, Action again, float seconds = 12, int pause = 250)
        {
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds && !done();)
            {
                again();
                S.WaitUntil(done, TimeSpan.FromMilliseconds(pause));
            }
            return done();
        }
    }

    /// <summary>Something a skill of the hero's does brings the objective forward.</summary>
    static Func<Trial, bool> Gains(Action<Trial> act, int pause = 250) => t =>
    {
        t.Dive();
        return t.Until(() => t.Goal.Done > 0 || t.Goal.Complete, () => act(t), 15, pause);
    };
    static Func<Trial, bool> Casting(params int[] powers) => Gains(t => { t.Dive(); foreach (var power in powers) t.Cast(power); }, 1000);

    static Func<Trial, bool> CastingAt(int herd, int power) => Gains(t => t.Cast(power, t.Herd(herd)), 1000);

    /// <summary>Holds at first, and is lost once this happens.</summary>
    static Func<Trial, bool> Lost(Action<Trial> act) => t =>
    {
        Thread.Sleep(400);
        return Expect(t.Goal.Open, $"   {t.Run.Dungeon.Key}: objective {t.Goal.Number} stands at first") && t.Until(() => t.Goal.Failed, () => act(t));
    };
    static Func<Trial, bool> LostTo(DamageType type) => Lost(t => t.Hurt(t.Nearest(), type));
    static Func<Trial, bool> LostTo(ActorSno sno) => Lost(t => t.Hurt(t.Alive.First(m => m.SNO == sno), DamageType.Physical));

    static readonly Dictionary<string, (string Class, Func<Trial, bool> First, Func<Trial, bool> Second)> Trials = new()
    {
        ["Barb_Might"] = ("Barbarian", Gains(t =>
            {
                t.Dive(elite: true);
                var elite = t.Nearest(elite: true);
                t.Cast(Skills.Barbarian.FuryGenerators.LeapAttack, elite);
                t.Until(() => t.Run.LastReached(elite, Skills.Barbarian.FuryGenerators.LeapAttack) != null, () => { }, 2);
                t.Dive(elite: true);
                t.Cast(Skills.Barbarian.FuryGenerators.GroundStomp, elite);
                t.Until(() => t.Run.LastReached(elite, Skills.Barbarian.FuryGenerators.GroundStomp) != null, () => { }, 2);
                t.Cast(Skills.Barbarian.Situational.Earthquake, elite);
            }),
            t => t.Until(() => t.Goal.Complete, () =>
            {
                t.Nearest().Attributes[GameAttributes.Frozen] = true;
                t.Kill(1);
            })),
        ["Barb_Raekor"] = ("Barbarian", Casting(Skills.Barbarian.FuryGenerators.FuriousCharge),
            Gains(t => { t.Dive(); t.Cast(Skills.Barbarian.FuryGenerators.FuriousCharge); Thread.Sleep(600); t.Cast(Skills.Barbarian.FurySpenders.HammerOfTheAncients); })),
        ["Barb_Wastes"] = ("Barbarian", Casting(Skills.Barbarian.FurySpenders.Rend), LostTo(DamageType.Physical)),
        ["Cru_Akkhan"] = ("Crusader", Casting(Skills.Crusader.Situational.Condemn), Gains(t => { t.Cast(Skills.Crusader.FaithGenerators.AkaratChampion); Thread.Sleep(300); t.Kill(1); })),
        ["Cru_Roland"] = ("Crusader", CastingAt(16, Skills.Crusader.FaithSpenders.SweepAttack), Casting(Skills.Crusader.FaithSpenders.ShieldBash)),
        ["Cru_Seeker"] = ("Crusader", Casting(Skills.Crusader.FaithSpenders.FallingSword), Lost(t => t.Hurt(t.Nearest(elite: true), DamageType.Fire, 215757))),
        ["Cru_Thorns"] = ("Crusader", Gains(t => t.Hurt(t.Alive.First(m => m.SNO == ActorSno._goatman_ranged_a), DamageType.Physical)),
            Gains(t =>
            {
                t.Dive(elite: true);
                t.Cast(Skills.Crusader.Situational.Consecration);
                t.Cast(Skills.Crusader.Situational.IronSkin);
                if (t.Until(() => t.Goal.Has(Skills.Crusader.Situational.Consecration) && t.Goal.Has(Skills.Crusader.Situational.IronSkin), () => { }, 2)) t.Kill(1, elite: true);
            })),
        ["DH_Ess"] = ("DemonHunter", CastingAt(24, Skills.DemonHunter.HatredSpenders.Multishot),
            Lost(t => { lock (Lock(t.S.Game)) t.Player.Attributes[GameAttributes.Resource_Cur, t.Player.SecondaryResourceID] = 1; })),
        ["DH_Mar"] = ("DemonHunter", Gains(t => { t.Player.SkillSet.PassiveSkills[0] = Skills.DemonHunter.Passives.CustomEngineering; for (var n = 0; n < 4; n++) t.Cast(Skills.DemonHunter.Discipline.Sentry); Thread.Sleep(500); t.Kill(1); }), Lost(t => t.Dive())),
        ["DH_Nat"] = ("DemonHunter", Lost(t => { lock (Lock(t.S.Game)) t.Player.Attributes[GameAttributes.Resource_Cur, t.Player.PrimaryResourceID] = 0; }),
            Casting(Skills.DemonHunter.HatredGenerators.SpikeTrap)),
        ["DH_Shadow"] = ("DemonHunter", t =>
            {
                // A different enemy with each shot: the one hit dies.
                for (var n = 0; n < 40 && t.Goal.Done == 0; n++)
                {
                    t.Dive();
                    t.Cast(Skills.DemonHunter.HatredSpenders.Impale);
                    Monster[] struck = null;
                    t.S.WaitUntil(() => (struck = t.Alive.Where(m => t.Run.LastReached(m, Skills.DemonHunter.HatredSpenders.Impale) != null).ToArray()).Length > 0, TimeSpan.FromSeconds(1));
                    foreach (var monster in struck) SetDungeonChecks.Kill(t.Player, monster, 30592);
                }
                return t.Goal.Done > 0;
            }, Gains(t => { t.Dive(); t.Cast(Skills.DemonHunter.Discipline.ShadowPower, rune: GameAttributes.Rune_A); }, 500)),
        ["Monk_Innas"] = ("Monk", Casting(Skills.Monk.SpiritSpenders.MysticAlly), Lost(t => t.Player.Attributes[GameAttributes.Frozen] = true)),
        ["Monk_Storms"] = ("Monk", t =>
            {
                var chest = t.Run.World.Actors.Values.OfType<LootContainer>().Single();
                lock (Lock(t.S.Game)) t.Player.Snap(new Vector3D(chest.Position));
                t.S.WaitUntil(() => chest.TryGetDynamicID(t.Player, out _), Wait);
                t.Bot.Use(-1, chest);
                return t.S.WaitUntil(() => t.Goal.Complete, Wait);
            }, LostTo(ActorSno._succubus_a)),
        ["Monk_Sunwuko"] = ("Monk", Casting(Skills.Monk.SpiritSpenders.CycloneStrike, Skills.Monk.SpiritSpenders.WaveOfLight), t =>
            {
                t.Cast(Skills.Monk.SpiritGenerator.SweepingWind);
                return t.Until(() => t.Goal.Has(Skills.Monk.SpiritGenerator.SweepingWind), () => { }, 2);
            }),
        ["Monk_Uliana"] = ("Monk", Gains(t =>
            {
                t.Dive();
                foreach (var monster in t.Alive.OrderBy(m => PowerMath.Distance2D(m.Position, t.Player.Position)).Take(16).ToArray()) t.Cast(Skills.Monk.SpiritGenerator.ExplodingPalm, monster);
                Thread.Sleep(300);
                t.Kill(20);
            }), LostTo(DamageType.Fire)),
        ["WD_Tooth"] = ("WitchDoctor", Gains(t => { t.Dive(); t.Cast(Skills.WitchDoctor.PhysicalRealm.WallOfZombies); t.Kill(22, Skills.WitchDoctor.PhysicalRealm.WallOfZombies); }), LostTo(DamageType.Poison)),
        ["WD_Haunt"] = ("WitchDoctor", Casting(Skills.WitchDoctor.Support.GraspOfTheDead), Lost(t => t.Dive())),
        ["WD_Spider"] = ("WitchDoctor", Casting(Skills.WitchDoctor.PhysicalRealm.PlagueOfToads), Gains(t =>
            {
                t.Dive(elite: true);
                var elite = t.Nearest(elite: true);
                t.Cast(Skills.WitchDoctor.PhysicalRealm.CorpseSpiders, elite, GameAttributes.Rune_B); // the Spider Queen
                t.Cast(Skills.WitchDoctor.PhysicalRealm.Piranhas, elite);
                if (t.Until(() => new[] { Skills.WitchDoctor.PhysicalRealm.CorpseSpiders, Skills.WitchDoctor.PhysicalRealm.Piranhas }.All(p => t.Goal.Affected(elite, p, 8)), () => { }, 4))
                    SetDungeonChecks.Kill(t.Player, elite, 30592);
            })),
        ["WD_Jade"] = ("WitchDoctor", Casting(Skills.WitchDoctor.SpiritRealm.SoulHarvest), Gains(t =>
            {
                t.Dive();
                var monster = t.Nearest();
                t.Cast(Skills.WitchDoctor.PhysicalRealm.LocustSwarm, monster);
                t.Cast(Skills.WitchDoctor.SpiritRealm.Haunt, monster);
                if (t.Until(() => t.Goal.Afflicts(monster, Skills.WitchDoctor.PhysicalRealm.LocustSwarm) && t.Goal.Afflicts(monster, Skills.WitchDoctor.SpiritRealm.Haunt), () => { }, 2))
                    SetDungeonChecks.Kill(t.Player, monster, 30592);
            })),
        ["Wiz_Opus"] = ("Wizard", CastingAt(24, Skills.Wizard.Utility.SlowTime), Gains(t => t.Cast(Skills.Wizard.Utility.SlowTime))),
        ["Wiz_Rasha"] = ("Wizard", Gains(t =>
            {
                foreach (var type in new[] { DamageType.Arcane, DamageType.Cold, DamageType.Fire, DamageType.Lightning })
                    lock (Lock(t.S.Game))
                    {
                        var payload = new AttackPayload(new PowerContext { World = t.Player.World, User = t.Player, PowerSNO = 30592 }) { Targets = new TargetList { Actors = { t.Nearest() } } };
                        payload.AddDamage(1f, 0f, type);
                        new HitPayload(payload, false, t.Nearest()).Apply();
                    }
                t.Kill(1);
            }), LostTo(ActorSno._rockworm_a)),
        ["Wiz_Firebird"] = ("Wizard", Gains(t => { t.Dive(); foreach (var monster in t.Alive.OrderBy(m => PowerMath.Distance2D(m.Position, t.Player.Position)).Take(22).ToArray()) t.Cast(Skills.Wizard.Offensive.Meteor, monster); }),
            Gains(t =>
            {
                t.Dive();
                lock (Lock(t.S.Game)) _ = new DeathPayload(null, DamageType.Physical, t.Player, false);
            })),
        ["Wiz_Vyr"] = ("Wizard", Gains(t =>
            {
                t.Cast(Skills.Wizard.Utility.Archon);
                t.Dive();
                Thread.Sleep(300);
                for (var n = 0; n < 5; n++) t.Cast(Skills.Wizard.Offensive.WaveOfForce);
            }), Gains(t => { if (!t.Goal.Has(Skills.Wizard.Utility.Archon)) t.Cast(Skills.Wizard.Utility.Archon); Thread.Sleep(300); t.Kill(1); })),
        ["Necro_Blood"] = ("Necromancer", Gains(t => t.Player.AddPercentageHP(-5)), Gains(t =>
            {
                t.Player.Attributes[GameAttributes.Hitpoints_Cur] = t.Player.Attributes[GameAttributes.Hitpoints_Max_Total] / 2;
                t.Player.AddPercentageHP(5);
            })),
        ["Necro_Bone"] = ("Necromancer", Gains(t => { t.Player.SkillSet.ActiveSkills[0].snoSkill = Skills.Necromancer.ExtraSkills.CommandSkeleton; t.Dive(); }, 3000), Gains(t =>
            {
                t.Dive();
                t.Kill(5);
                Thread.Sleep(600);
                t.Cast(Skills.Necromancer.ExtraSkills.Revive);
            })),
        ["Necro_Plague"] = ("Necromancer", Gains(t => { t.Dive(); t.Cast(Skills.Necromancer.ExtraSkills.CorpseExlosion); t.Cast(Skills.Necromancer.SecondrySkills.BoneSpear); }),
            Lost(t =>
            {
                for (var n = 0; n < 410 && t.Goal.Open; n++)
                    lock (Lock(t.S.Game)) SetDungeonRun.OnHit(new HitPayload(new AttackPayload(new PowerContext { World = t.Player.World, User = t.Nearest() }) { Targets = new TargetList { Actors = { t.Player } } }, false, t.Player) { TotalDamage = 1000 });
            })),
        ["Necro_Saint"] = ("Necromancer", Casting(Skills.Necromancer.ExtraSkills.BoneArmor), Gains(t => { t.Dive(); t.Cast(Skills.Necromancer.ExtraSkills.BoneArmor); Thread.Sleep(300); t.Kill(1); })),
    };

    /// <summary>Each dungeon's two objectives follow the skills they are about, cast by a hero of its class.</summary>
    public static bool Goals(Options o)
    {
        var ok = Expect(SetDungeons.All.All(d => d.Key == "Barb_Kings" || Trials.ContainsKey(d.Key)), "every dungeon is tried");
        var only = System.Environment.GetEnvironmentVariable("SETDUNGEON");
        (SetDungeonRun.ClosingSeconds, FreezeChain.Length) = (0, 2);
        foreach (var group in Trials.Where(t => only == null || t.Key.Contains(only)).GroupBy(t => t.Value.Class))
        {
            using var s = new Session(o, new[] { HostSetup.EnsureToon(o, 0, group.Key, $"sdg{Guid.NewGuid():N}") }, act: 3000);
            s.JoinAll(TimeSpan.FromSeconds(90));
            foreach (var (key, trial) in group)
            {
                var dungeon = SetDungeons.All.First(d => d.Key == key);
                if (!Expect(Wear(s, s.Bot0, dungeon), $"{key}: the {group.Key} wears the set")) { ok = false; continue; }
                var town = s.Bot0.Player.World;
                var run = Enter(s, s.Bot0, dungeon, Beside(s.Bot0.Player, dungeon.Totem));
                if (!Expect(run != null && s.Bot0.Player.World == run.World, $"{key}: in")) { ok = false; continue; }
                s.Bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
                var acts = new[] { (run.Goals[0], trial.First), (run.Goals[1], trial.Second) };
                foreach (var (goal, act) in key is "DH_Mar" or "WD_Haunt" ? acts.Reverse() : acts) // before anything comes close
                {
                    var t = new Trial { S = s, Bot = s.Bot0, Run = run, Goal = goal };
                    var good = act(t);
                    ok &= Expect(good, $"{key} {goal.Number}, {goal.GetType().Name}: {goal.Done}/{goal.Needed}{(goal.Failed ? " failed" : "")}");
                }
                s.Bot0.Player.Attributes[GameAttributes.Frozen] = false;
                lock (Lock(s.Game)) run.SendHome(s.Bot0.Player);
                ok &= Expect(s.WaitUntil(() => s.Bot0.Player.World == town && s.Bot0.InWorld && s.Game.SetDungeon.Run == null, Wait), $"{key}: out");
                s.Bot0.CompleteLoad();
            }
        }
        return ok;
    }

    #endregion
}
