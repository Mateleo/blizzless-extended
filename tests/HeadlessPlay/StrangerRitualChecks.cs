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
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Map;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using static HeadlessPlay.Scenarios;

namespace HeadlessPlay;

internal static class StrangerRitualChecks
{
    const int RescueQuest = 72801, FindStep = 41, RitualStep = 39, TalkStep = 11, DoneStep = 13;
    const int ReturnQuest = 136656, OpeningStep = -1, TownTalkStep = 1;
    const int CellsLevelArea = 148551;
    const int RitualBeamRope = 102191;
    const int RitualChannelerGroup = -752066736;
    const int CommandSkeletonSkill = 453801;
    const int MeleePower = 30592;
    const int PortalOpenTicks = 50;

    static readonly TimeSpan Soon = TimeSpan.FromSeconds(15);

    public static bool Run(Options o) =>
        BeamsPortalAndPoses(o) &
        PartyLateJoinReturnAndTeleportOut(o) &
        ResumeAndAdventureMode(o);

    static bool IsChanneler(Actor actor) =>
        actor.Tags?.ContainsKey(MarkerKeys.Group1Hash) == true &&
        actor.Tags[MarkerKeys.Group1Hash] == RitualChannelerGroup;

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

    static Portal FindExitPortal(World world) =>
        world.GetActorsBySNO(ActorSno._g_portal_townportal).OfType<Portal>().FirstOrDefault();

    static void MoveNear(Session s, Bot bot, World world, Vector3D pos)
    {
        lock (s.Game.UpdateLock)
            bot.Player.ArriveAt(world, pos);
        if (bot.Player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
        s.WaitUntil(() => !bot.Player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));
        bot.MoveTo(pos + new Vector3D(1f, 0f, 0f));
    }

    static bool PortalNotRevealed(Bot bot, GameMessage mark, Portal portal, string label)
    {
        var entered = bot.Client.MessagesAfter(mark)
            .OfType<ACDEnterKnownMessage>()
            .Any(m => m.ActorSNOId == (int)ActorSno._g_portal_townportal);
        var hasDyn = portal.TryGetDynamicID(bot.Player, out _);
        return Expect(!portal.Visible && portal.Hidden && !portal.IsRevealedToPlayer(bot.Player) && !hasDyn && !entered,
            $"{label}: ExitToTristram stays hidden and unrevealed (visible={portal.Visible}, hidden={portal.Hidden}, revealed={portal.IsRevealedToPlayer(bot.Player)}, entered={entered})");
    }

    static bool BeamsPortalAndPoses(Options o)
    {
        var prevClass = o.ToonClass;
        o.ToonClass = "Necromancer";
        try
        {
            using var s = new Session(o, HostSetup.EnsureToons(o, 1, $"str{Guid.NewGuid():N}"),
                act: 0, quest: RescueQuest, step: FindStep, level: 26, difficulty: 1);
            s.JoinAll(TimeSpan.FromSeconds(90));

            var bot = s.Bot0;
            var player = bot.Player;
            var ok = true;

            lock (s.Game.UpdateLock)
            {
                player.Attributes[GameAttributes.Invulnerable] = true;
                player.Consume(player.InGameClient, new AssignSkillMessage { SNOSkill = CommandSkeletonSkill, RuneIndex = -1, SkillIndex = 2 });
            }
            ok &= Expect(s.WaitUntil(() => player.NecromancerSkeletons.Count > 0, TimeSpan.FromSeconds(10)),
                $"72801/39: Necromancer summoned skeletons ({player.NecromancerSkeletons.Count})");

            // Enter Cells of the Condemned from Butcher's Lair exit portal to exercise the live 72801/41 -> 39 transition.
            var lair = s.Game.GetWorld(WorldSno.trdun_butcherslair_02);
            var exitToCells = lair.Actors.Values.OfType<Portal>()
                .FirstOrDefault(p => p.Destination?.WorldSNO == (int)WorldSno.a1dun_labyrinth_01);
            ok &= Expect(exitToCells != null, "72801/41: Butcher's Lair exit portal to a1dun_labyrinth_01 exists");
            if (exitToCells == null) return false;

            MoveNear(s, bot, lair, exitToCells.Position);
            ok &= Expect(s.WaitUntil(() => exitToCells.IsRevealedToPlayer(player), TimeSpan.FromSeconds(5)),
                "72801/41: Butcher's Lair exit portal revealed");
            bot.Use(-1, exitToCells);

            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            ok &= Expect(s.WaitUntil(() => player.World == cells && !player.BetweenWorlds &&
                s.Game.CurrentQuest == RescueQuest && s.Game.CurrentStep == RitualStep, Soon),
                $"72801/41 -> 39: entering Cells of the Condemned advanced to step 39 (world={player.World?.SNO}, at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            if (!ok) return false;

            if (player.Attributes[GameAttributes.Loading]) bot.CompleteLoad();
            s.WaitUntil(() => !player.Attributes[GameAttributes.Loading], TimeSpan.FromSeconds(5));

            // Back-exit ladder to Butcher's Lair must be revealed at the stairs so the hero is never trapped.
            var backLadder = cells.GetActorsBySNO(ActorSno._g_portal_ladder_orange).OfType<Portal>().FirstOrDefault();
            ok &= Expect(backLadder != null && backLadder.Visible && !backLadder.Hidden,
                "72801/39: orange ladder back to Butcher's Lair remains available");

            var stranger = cells.GetActorBySNO(ActorSno._stranger_ritual) as InteractiveNPC;
            var portal = FindExitPortal(cells);
            ok &= Expect(stranger != null && portal != null,
                $"72801/39: Stranger_Ritual and ExitToTristram exist (stranger={stranger != null}, portal={portal != null})");
            if (stranger == null || portal == null) return false;

            // Walk down onto the ritual platform where Stranger, all 6 cultists, and the portal spot are within reveal range.
            var mark = bot.Client.MarkInbox();
            MoveNear(s, bot, cells, new Vector3D(stranger.Position.X, stranger.Position.Y - 12f, stranger.Position.Z));

            ok &= Expect(s.WaitUntil(() => stranger.IsRevealedToPlayer(player), TimeSpan.FromSeconds(5)),
                "72801/39: Stranger_Ritual revealed");

            // Check early portal visibility AND usability (REVIEW.md explicitly noted usability was untested).
            var portalHiddenAt39 = PortalNotRevealed(bot, mark, portal, "72801/39");
            if (!portalHiddenAt39 && portal.IsRevealedToPlayer(player))
            {
                bot.Use(-1, portal);
                var warpedEarly = s.WaitUntil(() => player.World?.SNO == WorldSno.trout_town, TimeSpan.FromSeconds(5));
                Log.Info($"   [early-usability probe] ExitToTristram clicked at 72801/39 -> warpedToTown={warpedEarly} (world={player.World?.SNO})");
                if (warpedEarly)
                    MoveNear(s, bot, cells, new Vector3D(stranger.Position.X, stranger.Position.Y - 12f, stranger.Position.Z));
            }
            ok &= portalHiddenAt39;

            var channelers = cells.GetActorsBySNO(ActorSno._triunevessel_event31)
                .OfType<Monster>()
                .Where(a => MovementHelpers.GetDistance(a.Position, stranger.Position) < 80f)
                .ToList();
            var outerCultists = cells.GetActorsBySNO(ActorSno._triunecultist_a, ActorSno._triunewizardvulnerable)
                .OfType<Monster>()
                .Where(a => MovementHelpers.GetDistance(a.Position, stranger.Position) < 80f)
                .ToList();

            ok &= Expect(channelers.Count == 6 && channelers.All(IsChanneler) && outerCultists.Count == 6,
                $"72801/39: 6 TriuneVessel_Event31 channelers (Group1Hash -752066736) + 6 outer AmbCultists (got {channelers.Count} + {outerCultists.Count})");
            if (channelers.Count != 6) return false;

            ok &= Expect(channelers.All(c => c.Brain != null && c.Brain.State == BrainState.Off),
                "72801/39: all 6 TriuneVessel_Event31 channelers keep brains deactivated while channeling");
            ok &= Expect(outerCultists.All(c => c.Brain != null && c.Brain.State != BrainState.Off),
                "72801/39: outer AmbCultists keep brains active to fight");

            // Client must receive exactly 6 RopeEffectMessageACDToACD (102191), each from a dedicated proxy -> Stranger HP_chest (1).
            ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot, mark).Count >= 6, TimeSpan.FromSeconds(5)),
                $"72801/39: client received 6 ritual ropes 102191 (got {RitualRopesAfter(bot, mark).Count})");
            var ropes = RitualRopesAfter(bot, mark);
            ok &= Expect(ropes.Count == 6,
                $"72801/39: exactly 6 ritual ropes sent (got {ropes.Count})");

            var strangerDynId = stranger.DynamicID(player);
            var channelerDynIds = channelers.Select(c => c.DynamicID(player)).ToHashSet();
            ok &= Expect(ropes.All(r => (uint)r.DestinationActorId == strangerDynId && r.Field4 == 1),
                $"72801/39: every ritual rope terminates on Stranger_Ritual ({strangerDynId}) HP_chest (1)");
            ok &= Expect(ropes.All(r => (uint)r.StartSourceActorId != strangerDynId && !channelerDynIds.Contains((uint)r.StartSourceActorId)),
                "72801/39: every ritual rope starts on a dedicated proxy actor (not Stranger or cultist corpse)");
            ok &= Expect(ropes.Select(r => r.StartSourceActorId).Distinct().Count() == 6,
                "72801/39: each of the 6 ropes has a distinct source proxy");

            var knownActors = RevealPositionsAfter(bot, mark, cells);
            var proxyByCultist = new Dictionary<uint, uint>();
            foreach (var rope in ropes)
            {
                var srcDyn = (uint)rope.StartSourceActorId;
                if (!knownActors.TryGetValue(srcDyn, out var proxyActor)) continue;
                var match = channelers.FirstOrDefault(c => PowerMath.Distance2D(c.Position, proxyActor.Position) < 1.5f);
                if (match != null) proxyByCultist[match.GlobalID] = srcDyn;
            }
            ok &= Expect(proxyByCultist.Count == 6,
                $"72801/39: all 6 beam proxies match the 6 channeler positions (matched {proxyByCultist.Count}/6)");
            if (proxyByCultist.Count != 6) return false;

            // Stranger must float in the ritual idle while held, and channelers must use TriuneVessel_idle_event31.
            var floatTags = stranger.AnimationSet?.Animations
                .Where(kv => kv.Value == AnimationSno.omninpc_stranger_floating_idle_01_ritual)
                .Select(kv => kv.Key)
                .ToHashSet() ?? new HashSet<int>();
            var strangerIdles = bot.Client.MessagesAfter(mark)
                .OfType<SetIdleAnimationMessage>()
                .Where(m => m.ActorID == strangerDynId)
                .Select(m => m.AnimationSNO)
                .ToList();
            ok &= Expect(strangerIdles.Any(t => floatTags.Contains(t)),
                $"72801/39: Stranger_Ritual set floating ritual idle (sent [{string.Join(",", strangerIdles)}], float tags [{string.Join(",", floatTags)}])");

            var cultistIdleTag = channelers[0].AnimationSet?.Animations
                .FirstOrDefault(kv => kv.Value == AnimationSno.triunevessel_idle_event31).Key ?? 0;
            var cultistIdlesSent = bot.Client.MessagesAfter(mark)
                .OfType<SetIdleAnimationMessage>()
                .Where(m => channelerDynIds.Contains(m.ActorID) && m.AnimationSNO == cultistIdleTag)
                .Select(m => m.ActorID)
                .Distinct()
                .Count();
            ok &= Expect(cultistIdleTag != 0 && cultistIdlesSent == 6,
                $"72801/39: all 6 channelers set TriuneVessel_idle_event31 ({cultistIdleTag}) (got {cultistIdlesSent}/6)");

            // 1) Kill channeler 0 via DoT/Poison -> only its proxy ends immediately.
            var mark1 = bot.Client.MarkInbox();
            ok &= Expect(KillWithHit(s, player, channelers[0], DamageType.Poison), "kill channeler 0 (Poison/DoT)");
            var destroyed1 = s.WaitUntil(() => bot.Client.MessagesAfter(mark1).OfType<ACDDestroyActorMessage>()
                .Any(m => m.ActorId == proxyByCultist[channelers[0].GlobalID]), TimeSpan.FromSeconds(2));
            var otherDestroyed1 = bot.Client.MessagesAfter(mark1).OfType<ACDDestroyActorMessage>()
                .Any(m => channelers.Skip(1).Any(c => proxyByCultist[c.GlobalID] == m.ActorId));
            ok &= Expect(destroyed1 && !otherDestroyed1,
                $"72801/39: killing channeler 0 (Poison) ended only its beam (destroyed={destroyed1}, others={otherDestroyed1})");

            // 2) Kill channeler 1 via Necromancer skeleton pet -> only its proxy ends immediately.
            var pet = player.NecromancerSkeletons.First();
            var mark2 = bot.Client.MarkInbox();
            ok &= Expect(KillWithHit(s, pet, channelers[1], DamageType.Physical), "kill channeler 1 (pet)");
            var destroyed2 = s.WaitUntil(() => bot.Client.MessagesAfter(mark2).OfType<ACDDestroyActorMessage>()
                .Any(m => m.ActorId == proxyByCultist[channelers[1].GlobalID]), TimeSpan.FromSeconds(2));
            var otherDestroyed2 = bot.Client.MessagesAfter(mark2).OfType<ACDDestroyActorMessage>()
                .Any(m => channelers.Skip(2).Any(c => proxyByCultist[c.GlobalID] == m.ActorId));
            ok &= Expect(destroyed2 && !otherDestroyed2,
                $"72801/39: killing channeler 1 (pet) ended only its beam (destroyed={destroyed2}, others={otherDestroyed2})");

            // 3) Kill channeler 2 via hireling -> only its proxy ends immediately.
            Scoundrel hireling;
            lock (s.Game.UpdateLock)
            {
                hireling = new Scoundrel(cells, ActorSno._hireling_scoundrel, new TagMap());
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
                $"72801/39: killing channeler 2 (hireling) ended only its beam (destroyed={destroyed3}, others={otherDestroyed3})");
            lock (s.Game.UpdateLock)
            {
                player.ActiveHireling = null;
                hireling.Destroy();
            }

            // 4) Kill remaining 3 channelers simultaneously (AoE) -> all 3 proxies end, Stranger falls to prone idle, step advances to 11.
            var mark4 = bot.Client.MarkInbox();
            ok &= Expect(KillAllInOneBlow(s, player, channelers.Skip(3).ToList()), "kill remaining 3 channelers in one AoE blow");
            var allThreeEnded = s.WaitUntil(() =>
            {
                var gone = bot.Client.MessagesAfter(mark4).OfType<ACDDestroyActorMessage>().Select(m => m.ActorId).ToHashSet();
                return channelers.Skip(3).All(c => gone.Contains(proxyByCultist[c.GlobalID]));
            }, TimeSpan.FromSeconds(2));
            ok &= Expect(allThreeEnded,
                "72801/39: killing last 3 channelers simultaneously ended all 3 remaining beams");

            var fellDown = s.WaitUntil(() =>
                bot.Client.MessagesAfter(mark4).OfType<PlayAnimationMessage>()
                    .Any(m => m.ActorID == strangerDynId && m.tAnim.Any(a => a.AnimationSNO == (int)AnimationSno.omninpc_stranger_floating_outro_01_ritual)),
                TimeSpan.FromSeconds(3));
            ok &= Expect(fellDown, "72801/39 -> 11: Stranger played omninpc_stranger_floating_outro_01_ritual");

            var proneTags = stranger.AnimationSet?.Animations
                .Where(kv => kv.Value == AnimationSno.omninpc_stranger_prone_idle_01_ritual)
                .Select(kv => kv.Key)
                .ToHashSet() ?? new HashSet<int>();
            var proneSet = s.WaitUntil(() =>
                bot.Client.MessagesAfter(mark4).OfType<SetIdleAnimationMessage>()
                    .Any(m => m.ActorID == strangerDynId && proneTags.Contains(m.AnimationSNO)),
                TimeSpan.FromSeconds(3));
            ok &= Expect(proneSet, "72801/11: Stranger transitioned to omninpc_stranger_prone_idle_01_ritual");

            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == RescueQuest && s.Game.CurrentStep == TalkStep, Soon),
                $"72801/39 -> 11: quest advanced to step 11 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");

            var beamProxiesRemaining = cells.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            ok &= Expect(beamProxiesRemaining == 0,
                $"72801/11: zero beam EffectActor proxies remain (remaining={beamProxiesRemaining})");

            // At 72801/11 BEFORE talking to Stranger, ExitToTristram must STILL be hidden.
            ok &= PortalNotRevealed(bot, mark, portal, "72801/11 before dialogue");

            // Talk to Stranger and skip through 119680 -> 97231 -> 120220 -> 136656/-1 (120253).
            bot.Use(-1, stranger);
            foreach (var conv in new[] { 119680, 97231, 120220 })
            {
                ok &= Expect(s.WaitUntil(() => player.Conversations.IsOpen(conv), Soon),
                    $"72801/11: conversation {conv} opened");
                ok &= PortalNotRevealed(bot, mark, portal, $"72801/11 during {conv}");
                lock (s.Game.UpdateLock) player.Conversations.Stop(conv);
            }

            // During 136656/-1 (conversation 120253 open), ExitToTristram must STILL be hidden!
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == ReturnQuest && s.Game.CurrentStep == OpeningStep &&
                player.Conversations.IsOpen(120253), Soon),
                $"136656/-1: conversation 120253 opened (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            ok &= PortalNotRevealed(bot, mark, portal, "136656/-1 during 120253");

            // Finish/skip 120253 -> advances to 136656/1 -> ExitToTristram reveals, plays open anim, and works!
            var beforeOpen = bot.Client.MarkInbox();
            lock (s.Game.UpdateLock) player.Conversations.Stop(120253);

            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == ReturnQuest && s.Game.CurrentStep == TownTalkStep, Soon),
                $"136656/-1 -> 1: ending 120253 advanced to step 1 (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            ok &= Expect(s.WaitUntil(() => portal.IsRevealedToPlayer(player), TimeSpan.FromSeconds(5)),
                "136656/1: ExitToTristram revealed to player");

            var portalDynId = portal.DynamicID(player);
            var gotEnter = bot.Client.MessagesAfter(beforeOpen).OfType<ACDEnterKnownMessage>()
                .Any(m => m.ActorID == portalDynId && m.ActorSNOId == (int)ActorSno._g_portal_townportal);
            var gotSpec = bot.Client.MessagesAfter(beforeOpen).OfType<PortalSpecifierMessage>()
                .Any(m => m.ActorID == portalDynId && m.Destination?.WorldSNO == (int)WorldSno.trout_town);
            var gotMarker = bot.Client.MessagesAfter(beforeOpen).OfType<MapMarkerInfoMessage>()
                .Any(m => m.snoKnownActorOverride == (int)ActorSno._g_portal_townportal && m.Active);
            var gotOpenAnim = bot.Client.MessagesAfter(beforeOpen).OfType<PlayAnimationMessage>()
                .Any(m => m.ActorID == portalDynId && m.tAnim.Any(a =>
                    a.AnimationSNO == (int)AnimationSno.townportal_neverleaveus_open && a.Duration == PortalOpenTicks));
            ok &= Expect(gotEnter && gotSpec && gotMarker && gotOpenAnim,
                $"136656/1: client received ExitToTristram reveal + specifier + minimap marker + open anim (enter={gotEnter}, spec={gotSpec}, marker={gotMarker}, openAnim={gotOpenAnim})");

            // Use ExitToTristram and verify arrival in New Tristram.
            MoveNear(s, bot, cells, portal.Position);
            bot.Use(-1, portal);
            ok &= Expect(s.WaitUntil(() => !player.BetweenWorlds && player.World?.SNO == WorldSno.trout_town, Soon),
                $"136656/1: clicking ExitToTristram returned hero to trout_town (now in {player.World?.SNO})");

            return ok;
        }
        finally
        {
            o.ToonClass = prevClass;
        }
    }

    static bool PartyLateJoinReturnAndTeleportOut(Options o)
    {
        using var s = new Session(o, HostSetup.EnsureToons(o, 2, $"strp{Guid.NewGuid():N}"),
            act: 0, quest: RescueQuest, step: RitualStep, level: 26, difficulty: 1);
        s.JoinAll(TimeSpan.FromSeconds(90));

        var bot0 = s.Bots[0];
        var bot1 = s.Bots[1];
        var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
        var town = s.Game.GetWorld(WorldSno.trout_town);
        var stranger = cells.GetActorBySNO(ActorSno._stranger_ritual);
        var portal = FindExitPortal(cells);
        var ok = Expect(stranger != null && portal != null, "party: Stranger_Ritual and ExitToTristram exist");
        if (stranger == null || portal == null) return false;

        lock (s.Game.UpdateLock)
        {
            bot0.Player.Attributes[GameAttributes.Invulnerable] = true;
            bot1.Player.Attributes[GameAttributes.Invulnerable] = true;
        }

        var spot = new Vector3D(stranger.Position.X, stranger.Position.Y - 12f, stranger.Position.Z);

        // Bot 0 enters first and receives 6 beams, portal stays hidden.
        var mark0 = bot0.Client.MarkInbox();
        MoveNear(s, bot0, cells, spot);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot0, mark0).Count == 6, TimeSpan.FromSeconds(5)),
            $"party: Bot 0 received 6 ritual ropes on entry (got {RitualRopesAfter(bot0, mark0).Count})");
        ok &= PortalNotRevealed(bot0, mark0, portal, "party Bot 0 at 72801/39");

        // Bot 0 kills 2 channelers before Bot 1 arrives.
        var channelers = cells.GetActorsBySNO(ActorSno._triunevessel_event31)
            .OfType<Monster>()
            .Where(a => MovementHelpers.GetDistance(a.Position, stranger.Position) < 80f && IsChanneler(a))
            .ToList();
        ok &= Expect(channelers.Count == 6, $"party: found 6 channelers (got {channelers.Count})");
        if (channelers.Count != 6) return false;

        ok &= Expect(KillAllInOneBlow(s, bot0.Player, channelers.Take(2).ToList()), "party: Bot 0 killed 2 channelers");

        // Bot 1 enters midway -> receives exactly 4 surviving ropes and portal still hidden.
        var mark1 = bot1.Client.MarkInbox();
        MoveNear(s, bot1, cells, spot);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot1, mark1).Count >= 4, TimeSpan.FromSeconds(5)),
            $"party: late-entering Bot 1 received 4 surviving ropes (got {RitualRopesAfter(bot1, mark1).Count})");
        Thread.Sleep(400);
        var bot1Ropes = RitualRopesAfter(bot1, mark1);
        ok &= Expect(bot1Ropes.Count == 4,
            $"party: late-entering Bot 1 received exactly 4 ropes, no dead beams (got {bot1Ropes.Count})");
        ok &= PortalNotRevealed(bot1, mark1, portal, "party Bot 1 midway");

        // Bot 0 leaves to town and returns -> receives exactly 4 surviving ropes and portal still hidden.
        lock (s.Game.UpdateLock)
            bot0.Player.ChangeWorld(town, town.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => bot0.Player.World == town, TimeSpan.FromSeconds(5)), "party: Bot 0 left to town");

        var returnMark0 = bot0.Client.MarkInbox();
        MoveNear(s, bot0, cells, spot);
        ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot0, returnMark0).Count >= 4, TimeSpan.FromSeconds(5)),
            $"party: returning Bot 0 received 4 surviving ropes (got {RitualRopesAfter(bot0, returnMark0).Count})");
        Thread.Sleep(400);
        var bot0ReturnRopes = RitualRopesAfter(bot0, returnMark0);
        ok &= Expect(bot0ReturnRopes.Count == 4,
            $"party: returning Bot 0 received exactly 4 ropes (got {bot0ReturnRopes.Count})");
        ok &= PortalNotRevealed(bot0, returnMark0, portal, "party Bot 0 on return");

        // Kill 3rd channeler -> both bots immediately receive ACDDestroyActorMessage for its proxy.
        var known0 = RevealPositionsAfter(bot0, returnMark0, cells);
        var known1 = RevealPositionsAfter(bot1, mark1, cells);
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
        ok &= Expect(gone0 && gone1, $"party: both bots ended the 3rd channeler's beam (bot0={gone0}, bot1={gone1})");

        // Advance to 136656/-1; Bot 0 teleports out during 120253 -> step still advances and Bot 1 sees & uses the portal.
        lock (s.Game.UpdateLock)
            s.Game.QuestManager.AdvanceTo(ReturnQuest, OpeningStep);
        ok &= Expect(s.WaitUntil(() => bot0.Player.Conversations.IsOpen(120253), Soon),
            "party: 120253 opened for Bot 0 on 136656/-1");
        var beforeLeave = bot1.Client.MarkInbox();
        lock (s.Game.UpdateLock)
            bot0.Player.ChangeWorld(town, town.StartingPoints.First().Position);
        ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == ReturnQuest && s.Game.CurrentStep == TownTalkStep &&
            portal.IsRevealedToPlayer(bot1.Player), Soon),
            "party: teleporting out during 120253 advanced to 136656/1 and revealed ExitToTristram to Bot 1");

        MoveNear(s, bot1, cells, portal.Position);
        bot1.Use(-1, portal);
        ok &= Expect(s.WaitUntil(() => !bot1.Player.BetweenWorlds && bot1.Player.World?.SNO == WorldSno.trout_town, Soon),
            $"party: Bot 1 used ExitToTristram to reach trout_town (now in {bot1.Player.World?.SNO})");

        return ok;
    }

    static bool ResumeAndAdventureMode(Options o)
    {
        var ok = true;

        // 1) Resume at 72801/39 -> 6 ropes, portal hidden.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sr39{Guid.NewGuid():N}"),
            act: 0, quest: RescueQuest, step: RitualStep, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            lock (s.Game.UpdateLock) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var stranger = cells.GetActorBySNO(ActorSno._stranger_ritual);
            var portal = FindExitPortal(cells);
            var mark = bot.Client.MarkInbox();
            MoveNear(s, bot, cells, new Vector3D(stranger.Position.X, stranger.Position.Y - 12f, stranger.Position.Z));
            ok &= Expect(s.WaitUntil(() => RitualRopesAfter(bot, mark).Count == 6, TimeSpan.FromSeconds(5)),
                $"resume 72801/39: received 6 ritual ropes (got {RitualRopesAfter(bot, mark).Count})");
            ok &= PortalNotRevealed(bot, mark, portal, "resume 72801/39");
        }

        // 2) Resume at 72801/11 -> 0 ropes, 0 beam proxies, Stranger prone, portal hidden.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sr11{Guid.NewGuid():N}"),
            act: 0, quest: RescueQuest, step: TalkStep, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            lock (s.Game.UpdateLock) bot.Player.Attributes[GameAttributes.Invulnerable] = true;
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var stranger = cells.GetActorBySNO(ActorSno._stranger_ritual);
            var portal = FindExitPortal(cells);
            var mark = bot.Client.MarkInbox();
            MoveNear(s, bot, cells, new Vector3D(stranger.Position.X, stranger.Position.Y - 12f, stranger.Position.Z));
            Thread.Sleep(400);
            var ropes = RitualRopesAfter(bot, mark);
            var proxies = cells.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            var proneTags = stranger.AnimationSet?.Animations
                .Where(kv => kv.Value == AnimationSno.omninpc_stranger_prone_idle_01_ritual)
                .Select(kv => kv.Key)
                .ToHashSet() ?? new HashSet<int>();
            var strangerDyn = stranger.DynamicID(bot.Player);
            var gotProne = bot.Client.MessagesAfter(mark).OfType<SetIdleAnimationMessage>()
                .Any(m => m.ActorID == strangerDyn && proneTags.Contains(m.AnimationSNO));
            ok &= Expect(ropes.Count == 0 && proxies == 0 && gotProne,
                $"resume 72801/11: 0 ropes, 0 beam proxies, Stranger prone (ropes={ropes.Count}, proxies={proxies}, prone={gotProne})");
            ok &= PortalNotRevealed(bot, mark, portal, "resume 72801/11");
        }

        // 3) Resume at 72801/13 -> opens at 136656/-1, portal hidden while 120253 plays, then revealed & usable.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sr13{Guid.NewGuid():N}"),
            act: 0, quest: RescueQuest, step: DoneStep, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            ok &= Expect(s.Game.CurrentQuest == ReturnQuest && s.Game.CurrentStep == OpeningStep &&
                s.WaitUntil(() => bot.Player.Conversations.IsOpen(120253), Soon),
                $"resume 72801/13: starts on 136656/-1 with 120253 open (at {s.Game.CurrentQuest}/{s.Game.CurrentStep})");
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var portal = FindExitPortal(cells);
            ok &= Expect(!portal.Visible && portal.Hidden, "resume 72801/13: ExitToTristram hidden during 120253");
            lock (s.Game.UpdateLock) bot.Player.Conversations.Stop(120253);
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentQuest == ReturnQuest && s.Game.CurrentStep == TownTalkStep &&
                portal.Visible && !portal.Hidden, Soon),
                "resume 72801/13: ExitToTristram revealed once 120253 ends");
        }

        // 4) Resume at 136656/-1 -> portal hidden while 120253 plays, revealed when skipped.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"srm1{Guid.NewGuid():N}"),
            act: 0, quest: ReturnQuest, step: OpeningStep, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            ok &= Expect(s.WaitUntil(() => bot.Player.Conversations.IsOpen(120253), Soon),
                "resume 136656/-1: 120253 opened");
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var portal = FindExitPortal(cells);
            ok &= Expect(!portal.Visible && portal.Hidden, "resume 136656/-1: ExitToTristram hidden during 120253");
            lock (s.Game.UpdateLock) bot.Player.Conversations.Stop(120253);
            ok &= Expect(s.WaitUntil(() => s.Game.CurrentStep == TownTalkStep && portal.Visible && !portal.Hidden, Soon),
                "resume 136656/-1: ExitToTristram revealed once 120253 ends");
        }

        // 5) Resume at 136656/1 -> 0 beams, ExitToTristram immediately revealed and usable.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"sr01{Guid.NewGuid():N}"),
            act: 0, quest: ReturnQuest, step: TownTalkStep, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var portal = FindExitPortal(cells);
            var mark = bot.Client.MarkInbox();
            MoveNear(s, bot, cells, portal.Position);
            ok &= Expect(s.WaitUntil(() => portal.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(5)),
                "resume 136656/1: ExitToTristram revealed");
            var ropes = RitualRopesAfter(bot, mark);
            ok &= Expect(ropes.Count == 0, $"resume 136656/1: 0 ritual ropes (got {ropes.Count})");
            bot.Use(-1, portal);
            ok &= Expect(s.WaitUntil(() => !bot.Player.BetweenWorlds && bot.Player.World?.SNO == WorldSno.trout_town, Soon),
                $"resume 136656/1: ExitToTristram usable to return to trout_town (now in {bot.Player.World?.SNO})");
        }

        // 6) Adventure Mode -> 0 beams, 0 beam proxies, ExitToTristram immediately visible and usable.
        using (var s = new Session(o, HostSetup.EnsureToons(o, 1, $"srad{Guid.NewGuid():N}"),
            act: 3000, quest: -1, step: -1, level: 26, difficulty: 1))
        {
            s.JoinAll(TimeSpan.FromSeconds(90));
            var bot = s.Bot0;
            var cells = s.Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            var portal = FindExitPortal(cells);
            ok &= Expect(portal != null, "adventure mode: ExitToTristram exists in a1dun_labyrinth_01");
            if (portal == null) return false;
            var mark = bot.Client.MarkInbox();
            MoveNear(s, bot, cells, portal.Position);
            ok &= Expect(s.WaitUntil(() => portal.IsRevealedToPlayer(bot.Player), TimeSpan.FromSeconds(5)),
                "adventure mode: ExitToTristram is revealed and not stuck hidden");
            Thread.Sleep(400);
            var ropes = RitualRopesAfter(bot, mark);
            var proxies = cells.Actors.Values.OfType<EffectActor>().Count(a => a.SNO == ActorSno._generic_proxy);
            ok &= Expect(ropes.Count == 0 && proxies == 0,
                $"adventure mode: 0 ritual ropes and 0 beam proxies (ropes={ropes.Count}, proxies={proxies})");
            bot.Use(-1, portal);
            ok &= Expect(s.WaitUntil(() => !bot.Player.BetweenWorlds && bot.Player.World != cells, Soon),
                $"adventure mode: ExitToTristram usable to leave a1dun_labyrinth_01 (now in {bot.Player.World?.SNO})");
        }

        return ok;
    }
}
