using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    /// <summary>
    /// The Challenge Hub's obelisk: a click starts a run of the week's Challenge Rift (ChallengeRifts.StartRun), which
    /// opens the challenge portal beside it. Until then the hub's own (unlinked) challenge portal stays hidden.
    /// </summary>
    [HandledSNO(ActorSno._p2_weeklychallenge_obelisk /* x1_OpenWorld_LootRunObelisk_B.acr */)]
    public sealed class ChallengeObelisk : Gizmo
    {
        public ChallengeObelisk(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Attributes[GameAttributes.TeamID] = 2;
            Attributes[GameAttributes.MinimapActive] = true;
            Attributes.BroadcastChangedIfRevealed();
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            if (!World.Game.IsChallengeRift) return;
            PlayAnimation(5, (AnimationSno)AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening]);
            ChallengeRifts.StartRun(player, this);
        }

        protected override bool OnReveal(Player player)
        {
            if (!base.OnReveal(player))
                return false;
            if (!World.Game.ActiveNephalemPortal)
                foreach (var portal in World.GetActorsBySNO(ActorSno._x1_openworld_challenge_rifts_portal))
                {
                    portal.SetVisible(false);
                    portal.Unreveal(player);
                }
            return true;
        }
    }
}
