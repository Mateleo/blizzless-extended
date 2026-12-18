using System.Reflection;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;

namespace HeadlessPlay;

/// <summary>
/// A rift finished by a party: the guardian spawns beside the party members in the rift (also when the party
/// leader waits in town), and a two-player Greater Rift ends with one Urshi and one way out, without errors.
/// </summary>
internal static class RiftPartyChecks
{
    internal static readonly FieldInfo UpdateLock = typeof(Game).GetField("_updateLock", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>Kill monsters of the world under the game's update lock, as the game loop would see a kill.</summary>
    internal static void KillUntil(Session s, World world, Func<bool> done, Func<Monster, bool> which)
    {
        for (var round = 0; round < 3000 && !done(); round++)
        {
            Monster next;
            lock (UpdateLock.GetValue(s.Game)!)
            {
                next = world.Actors.Values.OfType<Monster>().FirstOrDefault(m => !m.Dead && m.Visible && which(m));
                if (next == null) return;
                next.Kill(null, false);
            }
            Thread.Sleep(20);
        }
    }

    internal static bool Enter(Session s, Bot bot, ActorSno portalSno, string what)
    {
        var player = bot.Player;
        Portal portal = null;
        if (!Scenarios.Expect(s.WaitUntil(() => (portal = player.World.GetActorsBySNO(portalSno).OfType<Portal>()
                .FirstOrDefault(p => p.Visible)) != null, TimeSpan.FromSeconds(10)), $"{what}: the rift portal opened")) return false;
        if (!Scenarios.Expect(CampaignNavigation.ApproachWithRecovery(s, bot, portal.Position, 6f, out var walk),
                $"{what}: bot{bot.Index} walked to the portal ({walk ?? "ok"})")) return false;
        s.WaitUntil(() => portal.TryGetDynamicID(player, out _), TimeSpan.FromSeconds(5));
        bot.Use(-1, portal);
        var world = s.Game.WorldOfPortalNephalem;
        return Scenarios.Expect(s.WaitUntil(() => player.World?.SNO == world && !player.BetweenWorlds, TimeSpan.FromSeconds(15)),
            $"{what}: bot{bot.Index} entered {world} (in {player.World?.SNO})");
    }

    public static bool Run(Options o)
    {
        var ok = true;

        // Normal rift: only the second party member goes in; the leader (player index 0) stays in town.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 2, $"rp{Guid.NewGuid():N}"), act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var leader = s.Bots[0];
            var member = s.Bots[1];
            foreach (var b in s.Bots) EndgameChecks.LevelTo(b.Player, 70);
            leader.Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1, Field1 = false });
            if (!Enter(s, member, ActorSno._x1_openworld_lootrunportal, "normal rift"))
                return false;
            var rift = member.Player.World;
            var errors = BotLogTarget.ErrorCount;
            // Kills on the second floor count too (its scenes are another level area of the rift)
            var second = s.Game.GetWorld(s.Game.WorldOfPortalNephalemSec);
            void MoveTo(World w)
            {
                lock (UpdateLock.GetValue(s.Game)!)
                    member.Player.ChangeWorld(w, w.GetStartingPointById(DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player.RiftEntryPoint(w)));
                s.WaitUntil(() => member.Player.World == w && !member.Player.BetweenWorlds, TimeSpan.FromSeconds(10));
                Thread.Sleep(1500);
            }
            MoveTo(second);
            var before = s.Game.ActiveNephalemProgress;
            var killed = 0;
            KillUntil(s, second, () => ++killed > 10, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
            ok &= Scenarios.Expect(s.Game.ActiveNephalemProgress > before,
                $"normal rift: kills on the second floor ({second.SNO}) count ({before} -> {s.Game.ActiveNephalemProgress})");
            MoveTo(rift);
            KillUntil(s, rift, () => s.Game.ActiveNephalemKilledMobs, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
            if (!s.Game.ActiveNephalemKilledMobs)
            {
                // the first floor wasn't enough: on to the second, as a player would
                Log.Info($"   floor 1 cleared at progress {s.Game.ActiveNephalemProgress}; on to floor 2");
                var floor2 = second;
                MoveTo(floor2);
                rift = floor2;
                Log.Info($"   floor 2 is {floor2.SNO}, level areas {string.Join(",", floor2.Scenes.Values.SelectMany(sc => sc.Specification?.SNOLevelAreas ?? Array.Empty<int>()).Where(a => a > 0).Distinct())}");
                KillUntil(s, rift, () => s.Game.ActiveNephalemKilledMobs, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
            }
            ok &= Scenarios.Expect(s.Game.ActiveNephalemKilledMobs, $"normal rift: killing its monsters filled the progress ({s.Game.ActiveNephalemProgress})");
            Monster boss = null;
            ok &= Scenarios.Expect(s.WaitUntil(() => (boss = rift.Actors.Values.OfType<Monster>().FirstOrDefault(m =>
                    m.Attributes[GameAttributes.Is_Loot_Run_Boss] && !m.Dead)) != null, TimeSpan.FromSeconds(5)),
                "normal rift: the guardian spawned in the rift");
            if (boss != null)
            {
                var d = MovementHelpers.GetDistance(boss.Position, member.Player.Position);
                ok &= Scenarios.Expect(d < 60f, $"normal rift: the guardian spawned beside the member in the rift ({d:0} away; the leader is in town)");
                lock (UpdateLock.GetValue(s.Game)!) boss.Kill(null, false);
                ok &= Scenarios.Expect(s.WaitUntil(() => s.Game.ActiveNephalemKilledBoss, TimeSpan.FromSeconds(5)), "normal rift: the guardian died");

                ok &= Scenarios.Expect(s.WaitUntil(() => s.Bots.All(b => b.Toon.GameAccount.BigPortalKey == 1), TimeSpan.FromSeconds(4)),
                    "the normal guardian grants each level 70 hero a keystone");
                // Orek's closing words reward every party member with the gold and experience the rift screen shows.
                var wallets = s.Bots.Select(b => (b.Player.Inventory.GetGoldAmount(), b.Player.Level, b.Player.ExperienceNext)).ToArray();
                lock (UpdateLock.GetValue(s.Game)!) leader.Player.Conversations.StartConversation(340878);
                ok &= Scenarios.Expect(s.WaitUntil(() => !s.Game.ActiveNephalemPortal && !s.Game.ActiveNephalemTimer, TimeSpan.FromSeconds(60)),
                    "normal rift: speaking to Orek closes the rift");
                for (var i = 0; i < s.Bots.Count; i++)
                {
                    var p = s.Bots[i].Player;
                    var gold = p.Inventory.GetGoldAmount() - wallets[i].Item1;
                    var xp = p.Level > wallets[i].Level || p.ExperienceNext < wallets[i].ExperienceNext;
                    ok &= Scenarios.Expect(gold == 1000 * wallets[i].Level && xp,
                        $"normal rift: bot{i} got its reward (gold +{gold}, experience {(xp ? "granted" : "missing")})");
                }
            }
            var normalErrors = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).ToArray(); // slow ticks are not errors
            ok &= Scenarios.Expect(normalErrors.Length == 0, $"normal rift: no errors ({string.Join(" | ", normalErrors.Take(3))})");
        }

        // Greater Rift, both party members inside.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 2, $"gr{Guid.NewGuid():N}"), act: 3000))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            foreach (var b in s.Bots)
            {
                EndgameChecks.LevelTo(b.Player, 70);
                b.Toon.GameAccount.BigPortalKey = 1;
            }
            s.Bots[0].Client.Send(new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = 1, Field1 = false });
            ok &= PartyVoteChecks.AcceptInvitations(s);
            foreach (var bot in s.Bots)
                if (!Enter(s, bot, ActorSno._x1_openworld_tiered_rifts_portal, "greater rift"))
                    return false;
            var rift = s.Bots[0].Player.World;
            var errors = BotLogTarget.ErrorCount;
            var warnings = BotLogTarget.WarningCount;
            KillUntil(s, rift, () => s.Game.ActiveNephalemKilledMobs, m => !m.Attributes[GameAttributes.Is_Loot_Run_Boss]);
            ok &= Scenarios.Expect(s.Game.ActiveNephalemKilledMobs, $"greater rift: killing its monsters filled the progress ({s.Game.ActiveNephalemProgress})");
            Monster boss = null;
            ok &= Scenarios.Expect(s.WaitUntil(() => (boss = rift.Actors.Values.OfType<Monster>().FirstOrDefault(m =>
                    m.Attributes[GameAttributes.Is_Loot_Run_Boss] && !m.Dead)) != null, TimeSpan.FromSeconds(5)),
                "greater rift: the guardian spawned");
            if (boss != null)
            {
                lock (UpdateLock.GetValue(s.Game)!) boss.Kill(null, false);
                Thread.Sleep(500);
                var urshis = rift.GetActorsBySNO(ActorSno._p1_lr_tieredrift_nephalem).Count;
                var exits = rift.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal).Count;
                ok &= Scenarios.Expect(urshis == 1, $"greater rift: one Urshi after the guardian ({urshis})");
                ok &= Scenarios.Expect(exits == 1, $"greater rift: one portal back to town ({exits})");
            }
            var problems = BotLogTarget.ErrorsSince(errors).Where(e => !e.Contains("more than Game.UpdateFrequency")).Concat(BotLogTarget.WarningsSince(warnings).Where(w => w.Contains("Exception"))).ToArray();
            ok &= Scenarios.Expect(problems.Length == 0, $"greater rift: no errors or exceptions ({string.Join(" | ", problems.Take(3))})");
        }
        return ok;
    }
}
