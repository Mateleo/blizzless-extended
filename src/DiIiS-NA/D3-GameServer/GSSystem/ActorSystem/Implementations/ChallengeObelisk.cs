using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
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

        private int _solid;

        /// <summary>
        /// The challenge portal opens on the obelisk itself. While it is open the obelisk can be neither clicked (the
        /// client picks it through the portal, which would start the run again) nor bumped into (it stands between the
        /// hero and the portal).
        /// </summary>
        public void SetUsable(bool usable)
        {
            if (usable == !Attributes[GameAttributes.Untargetable]) return;
            Attributes[GameAttributes.Untargetable] = !usable;
            Attributes[GameAttributes.Operatable] = usable;
            Attributes[GameAttributes.Gizmo_Has_Been_Operated] = !usable;
            Attributes.BroadcastChangedIfRevealed();
            if (!usable) _solid = CollFlags;
            CollFlags = usable ? _solid : 0;
            World.BroadcastIfRevealed(plr => new ACDCollFlagsMessage { ActorID = DynamicID(plr), CollFlags = CollFlags }, this);
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            if (!World.Game.IsChallengeRift || Attributes[GameAttributes.Untargetable]) return;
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
