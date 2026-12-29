using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int SkeletonKing = 72061;
        const int TemplarRitualStep = 37;
        const int TemplarRitualBeamRope = 182614;
        // Client hardpoint table (FUN_140733c20): 1 = HP_chest (tracks Kormak's kneeling torso, whereas 5 = HP_ManaGather floats overhead).
        const int HardpointChest = 1;
        // MarkerSet 103258 (trDun_Cath_EW_02 Templar): the 6 channeling cultists carry Group2Hash -56761124;
        // the 7th (TemplarIntro_FirstBadGuy) omits it and fights the hero.
        const int TemplarRitualChannelerGroup = -56761124;
        const float TemplarBeamOriginHeight = 3.5f;

        // Scene markers: TemplarIntro_TyraelHoleVantage and TemplarIntro_CrossroadLoc, TemplarIntro_ApproachingEndFight.
        const int StashHall = 91612, JondarsHall = 32993;
        static readonly Vector3D AboveThePit = new(105.65f, 162.41f, 0f), Crossroad = new(168.2f, 98.35f, 0f), BeforeTheWall = new(140.63f, 105.42f, 0f);

        readonly ConcurrentDictionary<uint, EffectActor> _templarBeamProxies = new();
        readonly List<Monster> _templarChannelers = new();
        Actor _imprisonedWarrior;
        Action<Player> _onImprisonedWarriorRevealed;
        bool _warriorFreed;
        bool _jondarFell;

        static bool IsTemplarRitualChanneler(Actor actor) =>
            actor.Tags?.ContainsKey(MarkerKeys.Group2Hash) == true &&
            actor.Tags[MarkerKeys.Group2Hash] == TemplarRitualChannelerGroup;

        void CultistsHoldTheWarrior(World level)
        {
            EndTemplarRitual();
            if (level?.GetActorBySNO(ActorSno._templarnpc_imprisoned) is not { } warrior) return;

            _imprisonedWarrior = warrior;
            _warriorFreed = false;

            var nearby = warrior.GetActorsInRange(80)
                .OfType<Monster>()
                .Where(a => a.SNO == ActorSno._triunecultist_a_templar && !a.Dead)
                .Distinct()
                .ToList();
            Prisoners.Clear();
            Prisoners.AddRange(nearby);

            var ctx = new PowerContext { World = level, User = warrior };
            foreach (var cultist in nearby)
            {
                if (!IsTemplarRitualChanneler(cultist)) continue;
                _templarChannelers.Add(cultist);
                cultist.Brain?.DeActivate();
                cultist.SetFacingRotation(MovementHelpers.GetFacingAngle(cultist, warrior));
                cultist.SetIdleAnimation(AnimationSno.triunecultist_emote_outraisedhands);

                // Looping ropes only end on the 2.8.0 client when an endpoint actor is removed (FUN_1404da850).
                // Attach each beam to a dedicated proxy so killing a cultist cuts its beam immediately while its
                // corpse stays on the floor to fade out.
                var origin = new Vector3D(cultist.Position.X, cultist.Position.Y, cultist.Position.Z + TemplarBeamOriginHeight);
                var proxy = new EffectActor(ctx, ActorSno._generic_proxy, origin);
                proxy.Spawn(cultist.RotationW);
                _templarBeamProxies[cultist.GlobalID] = proxy;

                var cultistId = cultist.GlobalID;
                cultist.OnKilled += () => EndTemplarChannelerBeam(cultistId, warrior);
            }

            if (!_templarBeamProxies.IsEmpty)
                warrior.SetIdleAnimation(AnimationSno.templar_hth_kneel_idle_01);

            _onImprisonedWarriorRevealed = player => ShowTemplarRitualBeams(player, warrior);
            warrior.Revealed += _onImprisonedWarriorRevealed;
            foreach (var player in level.Players.Values)
                if (warrior.IsRevealedToPlayer(player))
                    ShowTemplarRitualBeams(player, warrior);

            var captors = new ConcurrentDictionary<uint, byte>(nearby.ToDictionary(c => c.GlobalID, _ => (byte)0));
            var killed = 0;
            foreach (var cultist in nearby)
                // "Your magic is weakening..."
                cultist.OnKilled += () => { if (Interlocked.Increment(ref killed) == captors.Count / 2) StartConversation(level, 104782); };

            WhenHeroNears(level, warrior.Position, 45f, () => StartConversation(level, 104695));
            ListenKill(ActorSno._triunecultist_a_templar, captors.Count, new RunScript(() =>
            {
                ListenConversation(103964, new LaunchConversation(104033));
                StartConversation(level, 103964);
                OfferQuestTalk(ActorSno._templarnpc_imprisoned, new Advance(), 104408);
                RefreshTalk(level);
            }), WorldSno.a1trdun_level05_templar, targetIds: captors);
        }

        void ShowTemplarRitualBeams(Player player, Actor warrior)
        {
            if (Game.CurrentQuest != SkeletonKing || Game.CurrentStep != TemplarRitualStep) return;
            if (player?.World == null || warrior?.World == null || player.World != warrior.World) return;
            if (!warrior.IsRevealedToPlayer(player)) return;

            foreach (var proxy in _templarBeamProxies.Values)
            {
                if (proxy.World != warrior.World) continue;
                if (!proxy.IsRevealedToPlayer(player)) proxy.Reveal(player);
                proxy.SendRopeEffect(player, TemplarRitualBeamRope, warrior, targetHardpoint: HardpointChest);
            }
        }

        void EndTemplarChannelerBeam(uint cultistId, Actor warrior)
        {
            if (!_templarBeamProxies.TryRemove(cultistId, out var proxy)) return;
            if (proxy.World != null) proxy.Destroy();

            if (_templarBeamProxies.IsEmpty && !_warriorFreed)
            {
                _warriorFreed = true;
                if (warrior?.World != null)
                {
                    warrior.PlayActionAnimation(AnimationSno.templar_hth_kneel_to_idle);
                    warrior.ResetIdleAnimation();
                }
            }
        }

        void EndTemplarRitual()
        {
            if (_imprisonedWarrior != null && _onImprisonedWarriorRevealed != null)
                _imprisonedWarrior.Revealed -= _onImprisonedWarriorRevealed;
            _onImprisonedWarriorRevealed = null;

            foreach (var key in _templarBeamProxies.Keys.ToArray())
                if (_templarBeamProxies.TryRemove(key, out var proxy) && proxy.World != null)
                    proxy.Destroy();

            if (_imprisonedWarrior?.World != null)
                _imprisonedWarrior.ResetIdleAnimation();
            _imprisonedWarrior = null;
            _warriorFreed = false;

            foreach (var cultist in _templarChannelers)
                if (cultist.World != null && !cultist.Dead)
                    cultist.Brain?.Activate();
            _templarChannelers.Clear();
            Prisoners.Clear();
        }

        void WarriorLeadsToHisGear(World level)
        {
            AddUniqueFollower(level, ActorSno._templarnpc_imprisoned);
            StartConversation(level, 144816);
            WhenHeroNears(level, PlaceIn(level, StashHall, AboveThePit), 30f, () => StartConversation(level, 104474));
            WhenHeroNears(level, PlaceIn(level, StashHall, Crossroad), 25f, () => StartConversation(level, 104627));
        }

        void TemplarHuntsJondar(World level)
        {
            FollowerBecomes(level, ActorSno._templarnpc_imprisoned, ActorSno._templarnpc);
            StartConversation(level, 168278);
            ListenConversation(104877, new LaunchConversation(105561));
            // "But the will of a templar is stronger."
            ListenConversation(105561, new RunScript(() =>
            {
                foreach (var wall in level.GetActorsBySNO(ActorSno._trdun_cath_bonewall_a_door).Where(wall => wall.Position.Z > -23f)) BreakBoneWall(wall);
            }));
            WhenHeroNears(level, PlaceIn(level, JondarsHall, BeforeTheWall), 25f, () => StartConversation(level, 104877));
            if (level.GetActorBySNO(ActorSno._adventurer_d_templarintrounique) is { } jondar)
                WhenHeroNears(level, jondar.Position, 50f, () => StartConversation(level, 168282));
        }

        static void BreakBoneWall(Actor wall)
        {
            wall.PlayAnimation(11, AnimationSno.trdun_cath_bonewall_a_death);
            wall.Attributes[GameAttributes.Deleted_On_Server] = true;
            wall.Attributes[GameAttributes.Could_Have_Ragdolled] = true;
            wall.Attributes.BroadcastChangedIfRevealed();
            wall.Destroy();
        }
    }
}
