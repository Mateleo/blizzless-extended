using System.Diagnostics;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;

namespace HeadlessPlay;

internal static class ActOne
{
    const int FallenStar = 87700;
    const int GateIntro = 151087;
    static readonly TimeSpan JoinTimeout = TimeSpan.FromSeconds(90);

    public static bool SupportsCheckpoint(int quest, int step) => quest switch
    {
        FallenStar => step is -1 or 66 or 42 or 75 or 46 or 50 or 60 or 27 or 55,
        ActOneRescue.Quest => step is 7 or 28 or 32,
        ActOneCrown.Quest => step is 41 or 43 or 35 or 25 or 37 or 54,
        ActOneKing.Quest => step == 30,
        _ => false,
    };

    public static bool Run(Options options)
    {
        var rows = new List<string> { "| Quest / step | Bots | Result | Time (s) | Detail |", "| --- | ---: | --- | ---: | --- |" };
        var passed = true;
        foreach (var count in Enumerable.Range(1, Math.Clamp(options.Bots, 1, 2)))
        {
            var prefix = options.ActOneFreshHeroes ? $"act1{Guid.NewGuid():N}" : "bot";
            using var s = new Session(options, HostSetup.EnsureToons(options, count, prefix), act: 0,
                quest: options.ActOneQuest, step: options.ActOneStep, level: 1);
            s.JoinAll(JoinTimeout);
            Log.Info($"Act I start {options.ActOneQuest}/{options.ActOneStep}: " +
                $"initial monster level {s.Game.InitialMonsterLevel}, game monster level {s.Game.MonsterLevel}; " +
                string.Join(", ", s.Bots.Select(b => $"{b.Name} level {b.Player.Level}")));
            if (options.ActOneQuest == ActOneCrown.Quest)
            {
                RunCrown(s, count);
                continue;
            }
            if (options.ActOneQuest == ActOneKing.Quest)
            {
                RunKing(s, count);
                continue;
            }
            if (options.ActOneQuest == ActOneRescue.Quest)
            {
                if (options.ActOneStep == 32) FinishRescue(s, count);
                else RunRescue(s, count);
                continue;
            }
            if (options.ActOneStep == -1 && !Check("87700/-1 → 66", count, () => TalkToRumford(s),
                    "Rumford replied and the gate-defense step started")) continue;
            if (options.ActOneStep is -1 or 66 && !Check("87700/66 → 42", count, () => DefendGate(s),
                    "The bots cleared the gate-defense waves")) continue;
            if (options.ActOneStep is -1 or 66 or 42 && !Check("87700/42 → 75", count, () => ActOneInn.ReachLeah(s),
                    "The party entered the inn and Leah advanced the quest")) continue;
            if (options.ActOneStep is -1 or 66 or 42 or 75 && !Check("87700/75 → 46", count, () => ActOneInn.ClearZombies(s),
                    "Cleared the inn and heard the barkeep's response")) continue;
            if (options.ActOneStep is -1 or 66 or 42 or 75 or 46 && !Check("87700/46 → 50", count, () => ActOneFallen.ReassureLeah(s),
                    "Leah's follow-up conversation advanced the quest")) continue;
            if (options.ActOneStep is -1 or 66 or 42 or 75 or 46 or 50 && !Check("87700/50 → 60", count,
                    () => ActOneFallen.ReportToRumford(s), "Returned to town and received Rumford's wretched mother objective")) continue;
            if (options.ActOneStep is not (27 or 55) && !Check("87700/60 → 27", count, () => ActOneFallen.KillWretchedMother(s),
                    "Killed the first Wretched Mother")) continue;
            if (options.ActOneStep != 55 && !Check("87700/27 → 55", count, () => ActOneFallen.KillWretchedQueen(s),
                    "Killed the Wretched Queen")) continue;
            if (Check("87700/55 → 72095/7", count, () => ActOneFallen.Finish(s), "Reported to Rumford, and Leah assigned Rescue Cain"))
                RunRescue(s, count);
        }
        rows.Add("| Act II handoff | — | NOT RUN | — | Later checkpoints are not enabled for this route |");
        foreach (var row in rows) Log.Info(row);
        WriteReport();
        return passed;

        void RunRescue(Session s, int count)
        {
            if (s.Options.ActOneStep != 28 && !Check("72095/7 → 28", count, () => ActOneRescue.ReachRuins(s),
                    "Entered the Old Tristram ruins on foot")) return;
            if (!Check("72095/28 → 49", count, () => ActOneRescue.OpenGate(s), "Reached Old Tristram's exit gate")) return;
            if (!Check("72095/49 → 39", count, () => ActOneRescue.FindCellar(s), "Walked to Adria's house")) return;
            if (!Check("72095/39 → 41", count, () => ActOneRescue.InspectHouse(s), "Approaching the house exposed the cellar objective")) return;
            if (!Check("72095/41 → 51", count, () => ActOneRescue.EnterCellar(s), "The party entered Adria's cellar")) return;
            if (!Check("72095/51 → 43", count, () => ActOneRescue.InspectCauldron(s), "Inspected the cauldron")) return;
            if (!Check("72095/43 → 45", count, () => Fight(s, 45, null, ActorSno._unique_captaindaltyn, ActorSno._zombieskinny_a), "Defeated Captain Daltyn and the Risen")) return;
            if (!Check("72095/45 → 47", count, () => ActOneRescue.TalkToLeah(s), "Leah advanced the quest after Daltyn")) return;
            if (!Check("72095/47 → 23", count, () => ActOneRescue.ReachCathedral(s), "Exited the cellar and reached the Cathedral exterior")) return;
            if (!Check("72095/23 → 11", count, () => ActOneRescue.EnterCathedral(s), "Entered the first Cathedral level")) return;
            if (!Check("72095/11 encounter", count, () => ActOneCain.EnterEncounter(s), "Accepted Cain's encounter and entered his world, still looking for Cain")) return;
            if (!Check("72095/11 → 15", count, () => ActOneCainRescue.WatchIntro(s), "Watched Cain's escape, the collapse and Leoric's ghost to the end")) return;
            if (!Check("72095/15 → 17", count, () => ActOneCainRescue.DefeatSkeleton(s), "Defeated the skeleton threatening Cain")) return;
            if (!Check("72095/17 → 19", count, () => ActOneCainRescue.TalkToCain(s), "Spoke with Cain after the fight")) return;
            if (!Check("72095/19 → 32", count, () => ActOneCainRescue.FollowCain(s), "Followed Cain through the bookshelf to the Cathedral garden, and took the waypoint to New Tristram")) return;
            FinishRescue(s, count);
        }

        void FinishRescue(Session s, int count) =>
            Check("72095/32 → 72221/41", count, () => ActOneCainRescue.Finish(s), "Reported to Leah, and Cain assigned A Shattered Crown");

        void RunCrown(Session s, int count)
        {
            if (options.ActOneStep == 54)
            {
                Check("72221/54 → 72061/30", count, () => ActOneCrown.TurnInCrown(s), "Haedrig completed A Shattered Crown, and Cain assigned Reign of the Black King");
                return;
            }
            if (options.ActOneStep == 37)
            {
                RunCrypt(s, count, fromCemetery: false);
                return;
            }
            if (options.ActOneStep == 41 && !Check("72221/41 → 43", count, () => ActOneCrown.TalkToHaedrig(s),
                    "Haedrig asked the party to clear his cellar")) return;
            if (options.ActOneStep is 41 or 43)
            {
                if (!Check("72221/43 cellar entry", count, () => ActOneCrown.EnterCellar(s), "Every bot decoded entry to Haedrig's cellar")) return;
                if (!Check("72221/43 → 51", count, () => ActOneCrown.ClearCellar(s), "Cleared the cellar zombies")) return;
                if (!Check("72221/51 → 45", count, () => ActOneCrown.DefeatMira(s), "Heard Mira's conversation and defeated her")) return;
                if (!Check("72221/45 → 35", count, () => ActOneCrown.ReassureHaedrig(s), "Haedrig gave the north-gate objective")) return;
            }
            if (options.ActOneStep != 25 && !Check("72221/35 → 25", count, () => ActOneCrown.OpenNorthGate(s),
                    "Opened the New Tristram north gate")) return;
            if (Check("72221/25 → 37", count, () => ActOneCrown.ReachCemetery(s), "Walked to the Cemetery of the Forsaken") &&
                options.ActOneStep is 41 or 43)
                RunCrypt(s, count, fromCemetery: true);
        }

        void RunCrypt(Session s, int count, bool fromCemetery)
        {
            if (!Check("72221/37 crypt entry", count, () => ActOneCrown.EnterCrypt(s, fromCemetery), "Every bot decoded entry to the Defiled Crypt")) return;
            if (!Check("72221/37 → 59", count, () => ActOneCrown.FindCrownHolder(s), "Inspected Leoric's crown holder")) return;
            if (!Check("72221/59 → 61", count, () => ActOneCrown.DefeatChancellor(s), "Defeated Chancellor Eamon")) return;
            if (!Check("72221/61 → 54", count, () => ActOneCrown.TakeCrown(s), "Recovered Leoric's crown")) return;
            if (!Check("72221/54 return to town", count, () => ActOneCrown.ReturnToTown(s), "Every bot decoded New Tristram entry from its town portal")) return;
            if (Check("72221/54 → 72061/30", count, () => ActOneCrown.TurnInCrown(s), "Haedrig completed A Shattered Crown, and Cain assigned Reign of the Black King"))
                RunKing(s, count);
        }

        void RunKing(Session s, int count)
        {
            if (!Check("72061/30 → 28", count, () => ActOneKing.ReachGarden(s), "Every bot used the town waypoint to reach the Cathedral Garden")) return;
            if (!Check("72061/28 → 3", count, () => ActOneKing.EnterHall(s), "Walked into the Hall of Leoric from the Cathedral Garden")) return;
            if (!Check("72061/3 → 6", count, () => ActOneKing.Descend(s, 19783, 6), "Opened the way down to the second Cathedral level")) return;
            if (!Check("72061/6 → 37", count, () => ActOneKing.Descend(s, 87907, 37), "Opened the way down to the third Cathedral level")) return;
            if (!Check("72061/37 → 40", count, () => ActOneKing.FreeTemplar(s), "Defeated the cultists holding the templar")) return;
            if (!Check("72061/40 → 42", count, () => ActOneKing.OpenStash(s), "Opened the templar's stash")) return;
            if (!Check("72061/42 → 56", count, () => ActOneKing.KillJondar(s), "Defeated Jondar")) return;
            Check("72061/56 → 44", count, () => ActOneKing.JoinTemplar(s), "Heard the templar's conversation and broke the bone wall");
        }

        bool Check(string step, int bots, Func<string> run, string success)
        {
            var clock = Stopwatch.StartNew();
            var mark = BotLogTarget.WarningCount;
            string failure;
            try { failure = run(); }
            catch (Exception ex) { failure = $"{ex.GetType().Name}: {ex.Message}"; }
            passed &= failure == null;
            var result = (failure ?? success).Replace('|', '/').Replace('\n', ' ');
            rows.Add($"| {step} | {bots} | {(failure == null ? "PASS" : "FAIL")} | {clock.Elapsed.TotalSeconds:0.0} | {result}; {BotLogTarget.WarningCount - mark} new warnings/errors |");
            WriteReport();
            return failure == null;
        }

        void WriteReport()
        {
            if (options.ActOneReport != null) File.WriteAllLines(options.ActOneReport, rows);
        }
    }

    static string TalkToRumford(Session s)
    {
        var bot = s.Bot0;
        var player = bot.Player;
        if (s.Game.CurrentQuest != FallenStar || s.Game.CurrentStep != -1)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var rumford = player.World.GetActorBySNO(ActorSno._captainrumfoord) as InteractiveNPC;
        if (rumford == null) return "Captain Rumford is missing";

        // The guards are already fighting; Rumford has no icon and can't be talked to until the last Risen is dead.
        bot.MoveTo(new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(player.Position.X + 3f, player.Position.Y, player.Position.Z));
        if (!s.WaitUntil(() => player.World.EncounterLocks.IsLocked((int)rumford.SNO) && !Offers(rumford), TimeSpan.FromSeconds(5)))
            return $"Captain Rumford can be talked to during the fight (locked: {player.World.EncounterLocks.IsLocked((int)rumford.SNO)}, interactive: {Offers(rumford)})";
        // The game locks Rumford just before it spawns the Risen.
        var risen = Array.Empty<Monster>();
        s.WaitUntil(() => (risen = player.World.GetActorsBySNO(ActorSno._zombieskinny_a).OfType<Monster>()
            .Where(m => !m.Dead && MovementHelpers.GetDistance(m.Position, rumford.Position) < 40f).ToArray()).Length == 2, TimeSpan.FromSeconds(5));
        if (risen.Length != 2) return $"{risen.Length} Risen attack the gate when the hero arrives, not 2";
        var fight = Stopwatch.StartNew();
        while (!s.Game.QuestProgress.QuestTriggers.ContainsKey(GateIntro))
        {
            if (fight.Elapsed > TimeSpan.FromSeconds(60)) return $"The Risen at the gate outlive the guards ({risen.Count(m => !m.Dead)} left)";
            if (risen.FirstOrDefault(m => !m.Dead) is { } next)
            {
                CampaignNavigation.Approach(s, bot, next.Position, 5f);
                if (next.TryGetDynamicID(player, out _)) bot.Use(player.Toon.Class == DiIiS_NA.LoginServer.Toons.ToonClass.Monk ? 95940 : 30592, next);
            }
            Thread.Sleep(200);
        }
        if (risen.Any(m => !m.Dead)) return "Captain Rumford has time to talk while a Risen is still at the gate";
        if (!s.WaitUntil(() => Offers(rumford) && rumford.Attributes[GameAttributes.Conversation_Icon, player.PlayerIndex] == 2, TimeSpan.FromSeconds(5)))
            return "Captain Rumford has no quest icon after the fight";
        if (!CampaignNavigation.Approach(s, bot, rumford.Position, 8f)) return "No walkable route to Captain Rumford";
        if (!s.WaitUntil(() => rumford.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5)))
            return "Captain Rumford is not revealed";

        var seen = bot.Client.MarkInbox();
        bot.Use(-1, rumford);
        var answered = false;
        var limit = Stopwatch.StartNew();
        while (limit.Elapsed < TimeSpan.FromSeconds(25) && bot.Client.Connected)
        {
            foreach (var message in bot.Client.MessagesAfter(seen))
            {
                seen = message;
                if (message is not PlayConvLineMessage line || line.PlayLineParams.SNOConversation != GateIntro) continue;
                answered = true;
                bot.Client.Send(new AdvanceConvMessage
                {
                    Id = (int)Opcodes.AdvanceConvMessage,
                    SNOConversation = GateIntro,
                    PlayLineParamsId = line.PlayLineParams.LineID,
                });
            }
            if (answered && s.Game.CurrentQuest == FallenStar && s.Game.CurrentStep == 66) return null;
            Thread.Sleep(50);
        }
        return answered ? "Rumford replied, but the quest did not advance" : "Captain Rumford did not start the gate conversation";
    }

    static bool Offers(InteractiveNPC npc) => npc.Attributes[GameAttributes.NPC_Has_Interact_Options, 0];

    static string DefendGate(Session s)
    {
        if (s.Game.CurrentQuest != FallenStar || s.Game.CurrentStep != 66)
            return $"Unexpected start: {s.Game.CurrentQuest}/{s.Game.CurrentStep}";
        var leader = s.Bot0.Player;
        var world = leader.World;
        if (s.Options.ActOneStep == 66)
        {
            var rumford = world.GetActorBySNO(ActorSno._captainrumfoord);
            if (rumford == null || !CampaignNavigation.Approach(s, s.Bot0, rumford.Position, 8f))
                return "Could not walk to the New Tristram gate from the checkpoint";
        }
        // The waves rise by the gate; the same zombies also roam farther off.
        var gate = world.GetActorBySNO(ActorSno._captainrumfoord).Position;
        var failure = Fight(s, 42, null, false, TimeSpan.FromSeconds(75), false,
            monster => MovementHelpers.GetDistance(monster.Position, gate) < 60f, [ActorSno._zombieskinny_a, ActorSno._zombiecrawler_a]);
        if (failure != null) return failure;

        var captain = (InteractiveNPC)world.GetActorBySNO(ActorSno._captainrumfoord);
        if (Offers(captain)) return "Captain Rumford can be talked to right after the gate order";
        var post = captain.CurrentScene.Position + new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(20.85f, 173.82f, 23.95f);
        if (!s.WaitUntil(() => MovementHelpers.GetDistance(captain.Position, post) < 1.5f, TimeSpan.FromSeconds(15)))
            return $"Captain Rumford did not return to his post ({captain.Position}, wanted {post})";
        return s.WaitUntil(() => Math.Abs(captain.FacingAngle - MovementHelpers.GetFacingAngle(post, captain.CurrentScene.Position +
                new DiIiS_NA.GameServer.Core.Types.Math.Vector3D(26.1f, 196.33f, 24.49f))) < 0.1f, TimeSpan.FromSeconds(3))
            ? null : $"Captain Rumford does not face the forest ({captain.FacingAngle})";
    }

    internal static string Fight(Session s, int nextStep, Action update, params ActorSno[] targets) =>
        Fight(s, nextStep, update, true, TimeSpan.FromSeconds(40), false, targets);

    internal static string Fight(Session s, int nextStep, Action update, bool requireQuestMarker, TimeSpan timeout,
        bool recover, params ActorSno[] targets) =>
        Fight(s, nextStep, update, requireQuestMarker, timeout, recover, _ => true, targets);

    internal static string Fight(Session s, int step, Func<bool> won, TimeSpan timeout, params ActorSno[] targets) =>
        Fight(s, step, null, false, timeout, true, _ => true, targets, won);

    static string Fight(Session s, int nextStep, Action update, bool requireQuestMarker, TimeSpan timeout,
        bool recover, Func<Monster, bool> wanted, ActorSno[] targets, Func<bool> won = null)
    {
        var bots = s.Bots;
        var world = s.Bot0.Player.World;
        var quest = s.Game.CurrentQuest;
        var seen = new HashSet<uint>();
        var clock = Stopwatch.StartNew();
        var reviveAttempted = new bool[bots.Count];
        var swings = 0;
        string blocked = null;
        while (clock.Elapsed < timeout)
        {
            update?.Invoke();
            if (s.Game.CurrentQuest == quest && s.Game.CurrentStep == nextStep && won?.Invoke() != false) return null;
            var mobs = world.GetActorsBySNO(targets)
                .OfType<Monster>().Where(m => !m.Dead && (!requireQuestMarker || m.Attributes[GameAttributes.Quest_Monster]) &&
                    !m.Attributes[GameAttributes.God] && wanted(m)).ToArray();
            foreach (var monster in mobs) seen.Add(monster.GlobalID);
            for (var i = 0; i < bots.Count; i++)
            {
                var bot = bots[i];
                var player = bot.Player;
                if (player == null || player.World != world) continue;
                if (player.Dead && recover && !reviveAttempted[i])
                {
                    reviveAttempted[i] = true;
                    CampaignNavigation.TryReviveAtCorpse(s, bot);
                }
                if (player.Dead) continue;
                var monster = mobs.OrderBy(m => MovementHelpers.GetDistance(m.Position, player.Position)).FirstOrDefault();
                if (monster == null) continue;
                bot.DrinkPotionIfLow();
                if (!CampaignNavigation.Approach(s, bot, monster.Position, 5f, out var pathFailure))
                {
                    blocked = $"{bot.Name} could not walk from {player.Position} to {monster.SNO} at {monster.Position}: {pathFailure}";
                    continue;
                }
                if (!monster.TryGetDynamicID(player, out _))
                {
                    blocked = $"{monster.SNO} at {monster.Position} was not revealed to {bot.Name} (visible={monster.Visible}, hidden={monster.Hidden})";
                    continue;
                }
                var slots = player.SkillSet.HotBarSkills;
                var power = slots.Length > 1 && swings % 3 == 2 && slots[1].SNOSkill > 0 ? slots[1].SNOSkill : slots[0].SNOSkill;
                bot.Use(power, monster);
                swings++;
            }
            Thread.Sleep(200);
        }
        var status = bots.Select(bot => bot.Player is { } p
            ? $"{bot.Name}: level={p.Level}, dead={p.Dead}, HP={p.Attributes[GameAttributes.Hitpoints_Cur]:0.0}, world={p.World?.SNO}"
            : $"{bot.Name}: absent");
        var survivors = world.GetActorsBySNO(targets).OfType<Monster>().Where(m => !m.Dead && seen.Contains(m.GlobalID))
            .Select(m => $"{m.SNO} {m.GlobalID}: HP={m.Attributes[GameAttributes.Hitpoints_Cur]:0.0}/{m.Attributes[GameAttributes.Hitpoints_Max_Total]:0.0}");
        return $"Still at {s.Game.CurrentQuest}/{s.Game.CurrentStep}: saw {seen.Count} vulnerable targets and sent {swings} attacks; {string.Join("; ", status)}" +
            $"; game monster level={s.Game.MonsterLevel}; surviving targets [{string.Join("; ", survivors)}]" +
            (blocked == null ? "" : $"; {blocked}");
    }
}
