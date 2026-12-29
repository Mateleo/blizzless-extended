using System.Collections.Concurrent;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    public partial class ActI
    {
        const int RescueTyrael = 72801;
        const int StrangerRitualStep = 39;
        // Rope 102191 (Stranger_event31_positiveFlowBeam, flag 0x08 looping).
        const int StrangerRitualBeamRope = 102191;
        // MarkerSet 135529 (a1dun_Leor_Tyrael_jail_01 Encounters): all 6 TriuneVessel_Event31 channelers carry Group1Hash -752066736;
        // the 6 outer AmbCultist1..6 (TriuneCultist_A / TriuneWizardVulnerable) omit it and fight.
        const int StrangerRitualChannelerGroup = -752066736;
        const float StrangerBeamOriginHeight = 5.5f;

        readonly RitualBeamGroup _strangerRitual = new();

        static bool IsStrangerRitualChanneler(Actor actor) =>
            actor.Tags?.ContainsKey(MarkerKeys.Group1Hash) == true &&
            actor.Tags[MarkerKeys.Group1Hash] == StrangerRitualChannelerGroup;

        void CultistsHoldTheStranger(World level)
        {
            EndStrangerRitual(setProneIdle: false);
            if (level?.GetActorBySNO(ActorSno._stranger_ritual) is not { } stranger)
            {
                ListenKill(ActorSno._triunevessel_event31, 6, new Advance(), WorldSno.a1dun_labyrinth_01);
                return;
            }

            var channelers = stranger.GetActorsInRange(80)
                .OfType<Monster>()
                .Where(a => a.SNO == ActorSno._triunevessel_event31 && !a.Dead && IsStrangerRitualChanneler(a))
                .Distinct()
                .ToList();

            _strangerRitual.Start(
                level,
                stranger,
                channelers,
                StrangerRitualBeamRope,
                StrangerBeamOriginHeight,
                AnimationSno.triunevessel_idle_event31,
                AnimationSno.omninpc_stranger_floating_idle_01_ritual,
                () => Game.CurrentQuest == RescueTyrael && Game.CurrentStep == StrangerRitualStep,
                () =>
                {
                    if (stranger.World != null)
                    {
                        stranger.PlayActionAnimation(AnimationSno.omninpc_stranger_floating_outro_01_ritual);
                        stranger.SetIdleAnimation(AnimationSno.omninpc_stranger_prone_idle_01_ritual);
                    }
                });

            var captors = channelers.Count > 0
                ? new ConcurrentDictionary<uint, byte>(channelers.ToDictionary(c => c.GlobalID, _ => (byte)0))
                : null;
            ListenKill(ActorSno._triunevessel_event31, captors?.Count ?? 6, new Advance(), WorldSno.a1dun_labyrinth_01, targetIds: captors);
        }

        void EndStrangerRitual(bool setProneIdle)
        {
            var alreadyFreed = _strangerRitual.Freed;
            _strangerRitual.End(resetPrisonerIdle: false);
            if (setProneIdle && !alreadyFreed &&
                Game.GetWorld(WorldSno.a1dun_labyrinth_01)?.GetActorBySNO(ActorSno._stranger_ritual) is { } stranger)
            {
                stranger.SetIdleAnimation(AnimationSno.omninpc_stranger_prone_idle_01_ritual);
            }
        }

        void RevealStrangerReturnPortal()
        {
            var world = Game.GetWorld(WorldSno.a1dun_labyrinth_01);
            RevealStartsHidden(world, ActorSno._g_portal_townportal);
            if (Game.Empty || !world.HasPlayersIn) return;

            var openTicks = Actor.AnimationTicks(AnimationSno.townportal_neverleaveus_open);
            foreach (var portal in world.GetActorsBySNO(ActorSno._g_portal_townportal)
                .Where(a => StartsHiddenActors.IsTagged(a.Tags)))
            {
                portal.PlayAnimation(5, AnimationSno.townportal_neverleaveus_open, 1f, openTicks);
            }
        }
    }
}
