using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int SkeletonKing = 72061;
        const int TemplarRitualStep = 37;
        const int TemplarRitualBeamRope = 182614;
        // MarkerSet 103258 (trDun_Cath_EW_02 Templar): the 6 channeling cultists carry Group2Hash -56761124;
        // the 7th (TemplarIntro_FirstBadGuy) omits it and fights the hero.
        const int TemplarRitualChannelerGroup = -56761124;
        const float TemplarBeamOriginHeight = 3.5f;

        // Scene markers: TemplarIntro_TyraelHoleVantage and TemplarIntro_CrossroadLoc, TemplarIntro_ApproachingEndFight.
        const int StashHall = 91612, JondarsHall = 32993;
        static readonly Vector3D AboveThePit = new(105.65f, 162.41f, 0f), Crossroad = new(168.2f, 98.35f, 0f), BeforeTheWall = new(140.63f, 105.42f, 0f);

        readonly RitualBeamGroup _templarRitual = new();
        bool _jondarFell;

        static bool IsTemplarRitualChanneler(Actor actor) =>
            actor.Tags?.ContainsKey(MarkerKeys.Group2Hash) == true &&
            actor.Tags[MarkerKeys.Group2Hash] == TemplarRitualChannelerGroup;

        void CultistsHoldTheWarrior(World level)
        {
            EndTemplarRitual();
            if (level?.GetActorBySNO(ActorSno._templarnpc_imprisoned) is not { } warrior) return;

            var nearby = warrior.GetActorsInRange(80)
                .OfType<Monster>()
                .Where(a => a.SNO == ActorSno._triunecultist_a_templar && !a.Dead)
                .Distinct()
                .ToList();
            Prisoners.Clear();
            Prisoners.AddRange(nearby);

            _templarRitual.Start(
                level,
                warrior,
                nearby.Where(IsTemplarRitualChanneler),
                TemplarRitualBeamRope,
                TemplarBeamOriginHeight,
                AnimationSno.triunecultist_emote_outraisedhands,
                AnimationSno.templar_hth_kneel_idle_01,
                () => Game.CurrentQuest == SkeletonKing && Game.CurrentStep == TemplarRitualStep,
                () =>
                {
                    if (warrior.World != null)
                    {
                        warrior.PlayActionAnimation(AnimationSno.templar_hth_kneel_to_idle);
                        warrior.ResetIdleAnimation();
                    }
                });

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

        void EndTemplarRitual()
        {
            _templarRitual.End(resetPrisonerIdle: true);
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
