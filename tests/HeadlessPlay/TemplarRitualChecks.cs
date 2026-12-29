using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.AISystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Conversation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

internal static class TemplarRitualChecks
{
    const int Quest = 72061, DescendStep = 6, RitualStep = 37, StashStep = 40;
    const int RitualBeamRope = 182614;
    const int RitualChannelerGroup = -56761124;
    const int CommandSkeletonSkill = 453801;
    const int MeleePower = 30592;

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        BeamsStartAndEndPerCultist(o) &
        PartyLateJoinAndReturn(o) &
        ResumeAndAdventureMode(o);

    static bool IsChanneler(Actor actor) =>
        actor.Tags?.ContainsKey(MarkerKeys.Group2Hash) == true &&
        actor.Tags[MarkerKeys.Group2Hash] == RitualChannelerGroup;

    static List<RopeEffectMessageACDToACD> RitualRopesAfter(Bot bot, GameMessage mark) =>
        bot.Client.MessagesAfter(mark)
            .OfType<RopeEffectMessageACDToACD>()
            .Where(m => m.RopeSNO == RitualBeamRope)
            .ToList();

    static Dictionary<uint, Actor> RevealPositionsAfter(Bot bot, GameMessage mark, World world)
    {
        var byDynId = new Dictionary<uint, Actor>();
        foreach (var known in bot.Client.MessagesAfter(mark).OfType<ACDEnterKnownMessage>())
        {
            foreach (var actor in world.Actors.Values)
            {
                if (actor.TryGetDynamicID(bot.Player, out var dyn) && dyn == known.ActorID)
                {
                    byDynId[dyn] = actor;
                    break;
                }
            }
        }
        return byDynId;
    }

    static bool KillWithHit(Session s, Actor attacker, Monster target, DamageType damageType, int powerSno = MeleePower)
    {
        lock (s.Game.UpdateLock)
        {
            var ctx = new PowerContext { World = target.World, User = attacker, PowerSNO = powerSno };
            var attack = new AttackPayload(ctx) { Targets = new TargetList { Actors = { target } } };
            attack.AddDamage(1e9f, 0f, damageType);
            new HitPayload(attack, false, target) { TotalDamage = 1e9f, DominantDamageType = damageType }.Apply();
        }
        return s.WaitUntil(() => target.Dead, TimeSpan.FromSeconds(5));
    }

    static bool KillAllInOneBlow(Session s, Actor attacker, IReadOnlyList<Monster> targets)
    {
        lock (s.Game.UpdateLock)
        {
            var world = targets[0].World;
            var ctx = new PowerContext { World = world, User = attacker, PowerSNO = MeleePower };
            var list = new TargetList();
            foreach (var t in targets) list.Actors.Add(t);
            var attack = new AttackPayload(ctx) { Targets = list };
            attack.AddDamage(1e9f, 0f, DamageType.Physical);
            foreach (var t in targets)
                new HitPayload(attack, false, t) { TotalDamage = 1e9f, DominantDamageType = DamageType.Physical }.Apply();
        }
        return s.WaitUntil(() => targets.All(t => t.Dead), TimeSpan.FromSeconds(5));
    }

    static bool BeamsStartAndEndPerCultist(Options o)
    {
        var prevClass = o.ToonClass;
        o.ToonClass = "Necromancer";
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tmp{Guid.NewGuid():N}"),
                act: 0, quest: Quest, step: DescendStep, level: 15, difficulty: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));

            var bot = s.Bot0;
            var player = bot.Player;
            var ok = true;

            // Summon Necromancer skeletons so we can kill a channeler via a pet.
            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Consume(player.InGameClient, new AssignSkillMessage { SNOSkill = CommandSkeletonSkill, RuneIndex = -1, SkillIndex = 2 });
            }
            ok &= Expect(s.WaitUntil(() => player.NecromancerSkeletons.Count > 0, TimeSpan.FromSeconds(10)),
                $"72061/37: Necromancer summoned skeletons ({player.NecromancerSkeletons.Count})");

            var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
            var warrior = level.GetActorBySNO(ActorSno._templarnpc_imprisoned) as InteractiveNPC;
            ok &= Expect(warrior != null, "72061/37: TemplarNPC_Imprisoned exists in a1trdun_level05_templar");
            if (warrior == null) return false;

            // Enter Cathedral Level 3 from step 6 and take a step so EnterLevelArea (87907) runs the live step 6 -> 37 path.
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock)
                player.ChangeWorld(level, level.StartingPoints.First().Position);
            bot.MoveTo(level.StartingPoints.First().Position + new Vector3D(5f, 0f, 0f));

            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == Quest && s.Game.CurrentStep == RitualStep, Soon),
                $"72061/6 -> 37: entering Cathedral Level 3 advanced to step 37 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            if (!ok) return false;

            // Walk toward the ritual platform (also triggers OnLoadWorldActions on unfixed code).
            var approach = new Vector3D(warrior.Position.X + 35f, warrior.Position.Y, warrior.Position.Z);
            bot.MoveTo(approach);

            var captors = level.GetActorsBySNO(ActorSno._triunecultist_a_templar)
                .OfType<Monster>()
                .Where(a => MovementHelpers.GetDistance(a.Position, warrior.Position) < 80f)
                .ToList();
            var channelers = captors.Where(IsChanneler).ToList();
            var firstBadGuys = captors.Where(c => !IsChanneler(c)).ToList();

            ok &= Expect(captors.Count == 7 && channelers.Count == 6 && firstBadGuys.Count == 1,
                $"72061/37: 7 captors = 6 channelers (Group2Hash -56761124) + 1 FirstBadGuy (got {captors.Count} = {channelers.Count} + {firstBadGuys.Count})");
            if (channelers.Count != 6 || firstBadGuys.Count != 1) return false;

            var firstBadGuy = firstBadGuys[0];
            ok &= Expect(channelers.All(c => c.Brain != null && c.Brain.State == BrainState.Off),
                "72061/37: the 6 channeling cultists keep their brains deactivated while channeling");
            ok &= Expect(firstBadGuy.Brain != null && firstBadGuy.Brain.State != BrainState.Off,
                "72061/37: TemplarIntro_FirstBadGuy keeps its brain active to fight");

            // Client must receive exactly 6 RopeEffectMessageACDToACD (182614), each from a dedicated proxy at a channeler -> warrior.
            ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot, mark).Count >= 6, TimeSpan.FromSeconds(5)),
                $"72061/37: client received 6 ritual ropes (got {RitualRopesAfter(bot, mark).Count})");
            var ropes = RitualRopesAfter(bot, mark);
            ok &= Expect(ropes.Count == 6,
                $"72061/37: exactly 6 ritual ropes sent, not 7 (got {ropes.Count})");

            var warriorDynId = warrior.DynamicID(player);
            var captorDynIds = captors.Select(c => c.DynamicID(player)).ToHashSet();
            ok &= Expect(ropes.All(r => (uint)r.DestinationActorId == warriorDynId && r.Field4 == 1),
                $"72061/37: every ritual rope terminates on TemplarNPC_Imprisoned ({warriorDynId}) HP_chest (1)");
            ok &= Expect(ropes.All(r => (uint)r.StartSourceActorId != warriorDynId && !captorDynIds.Contains((uint)r.StartSourceActorId)),
                "72061/37: every ritual rope starts on a dedicated proxy actor (not Kormak or the cultist corpse)");
            ok &= Expect(ropes.Select(r => r.StartSourceActorId).Distinct().Count() == 6,
                "72061/37: each of the 6 ropes has a distinct source proxy");

            // Map each channeler to its proxy dynamic ID via position.
            var knownActors = RevealPositionsAfter(bot, mark, level);
            var proxyByCultist = new Dictionary<uint, uint>();
            foreach (var rope in ropes)
            {
                var srcDyn = (uint)rope.StartSourceActorId;
                if (!knownActors.TryGetValue(srcDyn, out var proxyActor)) continue;
                var match = channelers.FirstOrDefault(c => PowerMath.Distance2D(c.Position, proxyActor.Position) < 1.5f);
                if (match != null) proxyByCultist[match.GlobalID] = srcDyn;
            }
            ok &= Expect(proxyByCultist.Count == 6,
                $"72061/37: all 6 beam proxies match the 6 channeler positions (matched {proxyByCultist.Count}/6)");
            if (proxyByCultist.Count != 6) return false;

            // Templar must be kneeling while held by the ritual.
            var kneelTags = warrior.AnimationSet?.Animations
                .Where(kv => kv.Value == AnimationSno.templar_hth_kneel_idle_01)
                .Select(kv => kv.Key)
                .ToHashSet() ?? new HashSet<int>();
            var warriorIdles = bot.Client.MessagesAfter(mark)
                .OfType<SetIdleAnimationMessage>()
                .Where(m => m.ActorID == warriorDynId)
                .Select(m => m.AnimationSNO)
                .ToList();
            ok &= Expect(warriorIdles.Any(t => kneelTags.Contains(t)),
                $"72061/37: TemplarNPC_Imprisoned set kneeling idle (sent [{string.Join(",", warriorIdles)}], kneel tags [{string.Join(",", kneelTags)}])");

            // 1) Kill channeler 0 with Poison DoT-style hit -> only its proxy is immediately destroyed.
            var mark1 = bot.Client.MarkInbox();
            ok &= Expect(KillWithHit(s, player, channelers[0], DamageType.Poison), "kill channeler 0 (DoT/Poison)");
            var destroyed1 = s.WaitUntil(() => bot.Client.MessagesAfter(mark1).OfType<ACDDestroyActorMessage>()
                .Any(m => m.ActorId == proxyByCultist[channelers[0].GlobalID]), TimeSpan.FromSeconds(2));
            var otherDestroyed1 = bot.Client.MessagesAfter(mark1).OfType<ACDDestroyActorMessage>()
                .Any(m => channelers.Skip(1).Any(c => proxyByCultist[c.GlobalID] == m.ActorId));
            ok &= Expect(destroyed1 && !otherDestroyed1,
                $"72061/37: killing channeler 0 (Poison) immediately ended only its beam (destroyed={destroyed1}, others={otherDestroyed1})");

            // 2) Kill channeler 1 with a Necromancer pet -> only its proxy is immediately destroyed.
            var pet = player.NecromancerSkeletons.First();
            var mark2 = bot.Client.MarkInbox();
            ok &= Expect(KillWithHit(s, pet, channelers[1], DamageType.Physical), "kill channeler 1 (pet)");
            var destroyed2 = s.WaitUntil(() => bot.Client.MessagesAfter(mark2).OfType<ACDDestroyActorMessage>()
                .Any(m => m.ActorId == proxyByCultist[channelers[1].GlobalID]), TimeSpan.FromSeconds(2));
            var otherDestroyed2 = bot.Client.MessagesAfter(mark2).OfType<ACDDestroyActorMessage>()
                .Any(m => channelers.Skip(2).Any(c => proxyByCultist[c.GlobalID] == m.ActorId));
            ok &= Expect(destroyed2 && !otherDestroyed2,
                $"72061/37: killing channeler 1 (pet) immediately ended only its beam (destroyed={destroyed2}, others={otherDestroyed2})");

            // 3) Kill channeler 2 with a hireling -> only its proxy is immediately destroyed.
            Scoundrel hireling;
            lock (s.Game.UpdateLock)
            {
                hireling = new Scoundrel(level, ActorSno._hireling_scoundrel, new TagMap());
                hireling.SetUpAttributes(player);
                hireling.GBHandle.Type = 4;
                hireling.GBHandle.GBID = StringHashHelper.HashItemName("Scoundrel");
                hireling.Attributes[GameAttributes.Pet_Creator] = player.PlayerIndex + 1;
                hireling.Attributes[GameAttributes.Pet_Type] = 1;
                hireling.Attributes[GameAttributes.Pet_Owner] = player.PlayerIndex + 1;
                hireling.EnterWorld(player.Position);
                hireling.Brain = new HirelingBrain(hireling, player);
                hireling.Brain.DeActivate();
                player.ActiveHireling = hireling;
            }
            var mark3 = bot.Client.MarkInbox();
            ok &= Expect(KillWithHit(s, hireling, channelers[2], DamageType.Physical), "kill channeler 2 (hireling)");
            var destroyed3 = s.WaitUntil(() => bot.Client.MessagesAfter(mark3).OfType<ACDDestroyActorMessage>()
                .Any(m => m.ActorId == proxyByCultist[channelers[2].GlobalID]), TimeSpan.FromSeconds(2));
            var otherDestroyed3 = bot.Client.MessagesAfter(mark3).OfType<ACDDestroyActorMessage>()
                .Any(m => channelers.Skip(3).Any(c => proxyByCultist[c.GlobalID] == m.ActorId));
            ok &= Expect(destroyed3 && !otherDestroyed3,
                $"72061/37: killing channeler 2 (hireling) immediately ended only its beam (destroyed={destroyed3}, others={otherDestroyed3})");
            lock (s.Game.UpdateLock)
            {
                player.ActiveHireling = null;
                hireling.Destroy();
            }

            // 4) Kill the remaining 3 channelers simultaneously in one blow -> all 3 proxies end immediately, Templar stands up.
            var mark4 = bot.Client.MarkInbox();
            ok &= Expect(KillAllInOneBlow(s, player, channelers.Skip(3).ToList()), "kill remaining 3 channelers in one blow");
            var allThreeEnded = s.WaitUntil(() =>
            {
                var gone = bot.Client.MessagesAfter(mark4).OfType<ACDDestroyActorMessage>().Select(m => m.ActorId).ToHashSet();
                return channelers.Skip(3).All(c => gone.Contains(proxyByCultist[c.GlobalID]));
            }, TimeSpan.FromSeconds(2));
            ok &= Expect(allThreeEnded,
                "72061/37: killing the last 3 channelers in one blow immediately ended all 3 remaining beams");

            var stoodUp = s.WaitUntil(() =>
                bot.Client.MessagesAfter(mark4).OfType<PlayAnimationMessage>()
                    .Any(m => m.ActorID == warriorDynId && m.tAnim.Any(a => a.AnimationSNO == (int)AnimationSno.templar_hth_kneel_to_idle)),
                TimeSpan.FromSeconds(3));
            ok &= Expect(stoodUp, "72061/37: Templar played templar_hth_kneel_to_idle once all 6 channelers died");

            var proxiesRemaining = level.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            ok &= Expect(proxiesRemaining == 0,
                $"72061/37: zero beam proxies remain while still on step 37 (remaining={proxiesRemaining})");

            // 5) Kill FirstBadGuy (if not already dead from skeletons) -> quest offers 104408, stays step 37 until talked to.
            if (!firstBadGuy.Dead)
                ok &= Expect(KillWithHit(s, player, firstBadGuy, DamageType.Physical), "kill TemplarIntro_FirstBadGuy");
            ok &= Expect(s.WaitUntil(() => warrior.OffersConversation(104408), Soon),
                "72061/37: Templar offers 104408 after all 7 captors die");
            ok &= Expect(s.Game.CurrentStep == RitualStep,
                $"72061/37: step stays 37 until talking to Templar (at {s.Game.CurrentStep})");
            ok &= Expect(s.WaitUntil(() => bot.Client.MessagesAfter(mark).OfType<PlayConvLineMessage>()
                .Any(m => m.PlayLineParams.SNOConversation == 103964), Soon),
                "72061/37: Templar said 'I am free!' (103964)");

            return ok;
        }
        finally
        {
            o.ToonClass = prevClass;
        }
    }

    static bool PartyLateJoinAndReturn(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"tmpp{Guid.NewGuid():N}"),
            act: 0, quest: Quest, step: RitualStep, level: 15, difficulty: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));

        var bot0 = s.Bots[0];
        var bot1 = s.Bots[1];
        var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var warrior = level.GetActorBySNO(ActorSno._templarnpc_imprisoned);
        var ok = Expect(warrior != null, "party: TemplarNPC_Imprisoned exists");
        if (warrior == null) return false;

        // Bot 0 enters first and receives all 6 beams.
        var mark0 = bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock)
            bot0.Player.ChangeWorld(level, level.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot0, mark0).Count == 6, TimeSpan.FromSeconds(5)),
            $"party: Bot 0 received 6 ritual ropes on entry (got {RitualRopesAfter(bot0, mark0).Count})");

        // Bot 0 kills 2 channelers before Bot 1 arrives.
        var channelers = level.GetActorsBySNO(ActorSno._triunecultist_a_templar)
            .OfType<Monster>()
            .Where(a => MovementHelpers.GetDistance(a.Position, warrior.Position) < 80f && IsChanneler(a))
            .ToList();
        ok &= Expect(channelers.Count == 6, $"party: found 6 channelers (got {channelers.Count})");
        if (channelers.Count != 6) return false;

        ok &= Expect(KillAllInOneBlow(s, bot0.Player, channelers.Take(2).ToList()), "party: Bot 0 killed 2 channelers");

        // Bot 1 enters AFTER 2 channelers died -> must receive exactly 4 ropes (only the surviving 4).
        var mark1 = bot1.Client.MarkInbox();
        lock (s.Game.UpdateLock)
            bot1.Player.ChangeWorld(level, level.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot1, mark1).Count >= 4, TimeSpan.FromSeconds(5)),
            $"party: late-entering Bot 1 received 4 surviving ropes (got {RitualRopesAfter(bot1, mark1).Count})");
        Thread.Sleep(400);
        var bot1Ropes = RitualRopesAfter(bot1, mark1);
        ok &= Expect(bot1Ropes.Count == 4,
            $"party: late-entering Bot 1 received exactly 4 ropes, no dead beams (got {bot1Ropes.Count})");

        // Bot 0 leaves to town and returns -> must receive exactly 4 ropes on return.
        lock (s.Game.UpdateLock)
            bot0.Player.ChangeWorld(town, town.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => bot0.Player.World == town, TimeSpan.FromSeconds(5)), "party: Bot 0 left to town");

        var returnMark0 = bot0.Client.MarkInbox();
        lock (s.Game.UpdateLock)
            bot0.Player.ChangeWorld(level, level.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot0, returnMark0).Count >= 4, TimeSpan.FromSeconds(5)),
            $"party: returning Bot 0 received 4 surviving ropes (got {RitualRopesAfter(bot0, returnMark0).Count})");
        Thread.Sleep(400);
        var bot0ReturnRopes = RitualRopesAfter(bot0, returnMark0);
        ok &= Expect(bot0ReturnRopes.Count == 4,
            $"party: returning Bot 0 received exactly 4 ropes (got {bot0ReturnRopes.Count})");

        // Kill 1 more channeler -> BOTH bots immediately receive ACDDestroyActorMessage for its proxy.
        var known0 = RevealPositionsAfter(bot0, returnMark0, level);
        var known1 = RevealPositionsAfter(bot1, mark1, level);
        var nextVictim = channelers[2];
        var dyn0 = bot0ReturnRopes.Select(r => (uint)r.StartSourceActorId)
            .FirstOrDefault(id => known0.TryGetValue(id, out var a) && PowerMath.Distance2D(a.Position, nextVictim.Position) < 1.5f);
        var dyn1 = bot1Ropes.Select(r => (uint)r.StartSourceActorId)
            .FirstOrDefault(id => known1.TryGetValue(id, out var a) && PowerMath.Distance2D(a.Position, nextVictim.Position) < 1.5f);
        ok &= Expect(dyn0 != 0 && dyn1 != 0, $"party: located surviving proxy for both bots (dyn0={dyn0}, dyn1={dyn1})");
        if (dyn0 == 0 || dyn1 == 0) return false;

        var killMark0 = bot0.Client.MarkInbox();
        var killMark1 = bot1.Client.MarkInbox();
        ok &= Expect(KillWithHit(s, bot0.Player, nextVictim, DamageType.Physical), "party: kill 3rd channeler");
        var gone0 = s.WaitUntil(() => bot0.Client.MessagesAfter(killMark0).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == dyn0), TimeSpan.FromSeconds(2));
        var gone1 = s.WaitUntil(() => bot1.Client.MessagesAfter(killMark1).OfType<ACDDestroyActorMessage>().Any(m => m.ActorId == dyn1), TimeSpan.FromSeconds(2));
        ok &= Expect(gone0 && gone1, $"party: both bots immediately ended the 3rd channeler's beam (bot0={gone0}, bot1={gone1})");

        return ok;
    }

    static bool ResumeAndAdventureMode(Options o)
    {
        var ok = true;

        // 1) Resumed directly at step 37 -> entering Cathedral Level 3 sends 6 ropes.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tmr37{Guid.NewGuid():N}"),
            act: 0, quest: Quest, step: RitualStep, level: 15, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock)
                bot.Player.ChangeWorld(level, level.StartingPoints.First().Position);
            ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot, mark).Count == 6, TimeSpan.FromSeconds(5)),
                $"resume 72061/37: entering Cathedral Level 3 sent 6 ritual ropes (got {RitualRopesAfter(bot, mark).Count})");
        }

        // 2) Resumed directly at step 40 -> entering Cathedral Level 3 sends 0 ropes and spawns 0 beam proxies.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tmr40{Guid.NewGuid():N}"),
            act: 0, quest: Quest, step: StashStep, level: 15, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock)
                bot.Player.ChangeWorld(level, level.StartingPoints.First().Position);
            bot.MoveTo(level.StartingPoints.First().Position + new Vector3D(5f, 0f, 0f));
            Thread.Sleep(500);
            var ropes = RitualRopesAfter(bot, mark);
            var proxies = level.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            ok &= Expect(ropes.Count == 0 && proxies == 0,
                $"resume 72061/40: zero ritual ropes and zero proxies (ropes={ropes.Count}, proxies={proxies})");
        }

        // 3) Adventure Mode -> Act I ritual script does not run; zero ritual ropes or proxies.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"tmadv{Guid.NewGuid():N}"),
            act: 3000, quest: -1, step: -1, level: 15, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var level = s.Game.GetWorld(WorldSno.a1trdun_level05_templar);
            var mark = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock)
                bot.Player.ChangeWorld(level, level.StartingPoints.First().Position);
            bot.MoveTo(level.StartingPoints.First().Position + new Vector3D(5f, 0f, 0f));
            Thread.Sleep(500);
            var ropes = RitualRopesAfter(bot, mark);
            var proxies = level.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            ok &= Expect(ropes.Count == 0 && proxies == 0,
                $"adventure mode: zero Templar ritual ropes and zero proxies (ropes={ropes.Count}, proxies={proxies})");
        }

        return ok;
    }
}
