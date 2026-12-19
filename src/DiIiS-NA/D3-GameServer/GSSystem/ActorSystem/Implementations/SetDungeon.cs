using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    [HandledSNO(
        ActorSno._p4_setdung_totem_dh_ess,
        ActorSno._p4_setdung_totem_barb_kings,
        ActorSno._p4_setdung_totem_barb_might,
        ActorSno._p4_setdung_totem_barb_raekor,
        ActorSno._p4_setdung_totem_barb_wastes,
        ActorSno._p4_setdung_totem_cru_akkhan,
        ActorSno._p4_setdung_totem_cru_roland,
        ActorSno._p4_setdung_totem_cru_seeker,
        ActorSno._p4_setdung_totem_cru_thorns,
        ActorSno._p4_setdung_totem_dh_mar,
        ActorSno._p4_setdung_totem_dh_nat,
        ActorSno._p4_setdung_totem_dh_shadow,
        ActorSno._p4_setdung_totem_monk_innas,
        ActorSno._p4_setdung_totem_monk_storms,
        ActorSno._p4_setdung_totem_monk_sunwuko,
        ActorSno._p4_setdung_totem_monk_uliana,
        ActorSno._p4_setdung_totem_wd_haunt,
        ActorSno._p4_setdung_totem_wd_jade,
        ActorSno._p4_setdung_totem_wd_spider,
        ActorSno._p4_setdung_totem_wd_tooth,
        ActorSno._p4_setdung_totem_wiz_firebird,
        ActorSno._p4_setdung_totem_wiz_opus,
        ActorSno._p4_setdung_totem_wiz_rasha,
        ActorSno._p4_setdung_totem_wiz_vyr,
        ActorSno._p6_setdung_totem_necro_blood,
        ActorSno._p6_setdung_totem_necro_bone,
        ActorSno._p6_setdung_totem_necro_plague,
        ActorSno._p6_setdung_totem_necro_saint
    )]
    /// <summary>The totem outside a Set Dungeon (#185).</summary>
    public sealed class SetDungeon : Gizmo
    {
        public bool PlrNear = false;
        public SetDungeon(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Attributes[GameAttributes.TeamID] = 2;
            Attributes[GameAttributes.MinimapActive] = true;
            Attributes.BroadcastChangedIfRevealed();
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            if (GameSystem.SetDungeons.ByTotem(SNO) is not { } dungeon) return;
            this.PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_portalopen);
            World.Game.SetDungeon.Offer(player, dungeon);
        }

        protected override bool OnReveal(Player player)
        {
            if (!base.OnReveal(player))
                return false;
            
            this.PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_idle_shimmer);
            return true;
        }
		/*
					+		[0]	{EmoteIdle = 449254}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - Idle
					+		[1]	{426720 = 449255}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - Near Player
					+		[2]	{71200 = 447875}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - 
					+		[3]	{411664 = 447873}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - - USE
					+		[4]	{IdleDefault = 447876}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - Idle Near Player
					+		[5]	{86016 = 447868}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - Away Player
					+		[6]	{411669 = 449674}	DiIiS_NA.GameServer.Core.Types.TagMap.TagMapEntry - Use

				 */
		public override void OnPlayerApproaching(Player player)
		{
			try
			{
                if (player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale)// * this.Scale)
                {
                    if (!PlrNear)
                    {
                        PlrNear = true;
                        this.PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_idle_shimmertoopaque);
                    }
                }
                else
                {
                    if (PlrNear)
                    {
                        PlrNear = false;
                        this.PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_fadein);
                    }
                }
			}
			catch { }
		}
	}

    /// <summary>The Tome of Set Dungeons in the Royal Quarters: says where the dungeon of the reader's set is (#185).</summary>
    [HandledSNO(ActorSno._p4_setdung_clue_pedestal)]
    public sealed class SetDungeonTome : Gizmo
    {
        public SetDungeonTome(World world, ActorSno sno, TagMap tags) : base(world, sno, tags) { }

        public override void OnTargeted(Player player, TargetMessage message) =>
            GameSystem.SetDungeonEntry.Tell(player, GameSystem.SetDungeons.WornBy(player) is { } dungeon ? $"Sets_{dungeon.Key}_Clue_Delivered" : "Sets_Generic_NoSet");
    }

    /// <summary>The way out of a Set Dungeon that is over, back to where each player came from (#185).</summary>
    [HandledSNO(ActorSno._p4_setdung_portal_dynamicreturn)]
    public sealed class SetDungeonReturnPortal : Gizmo
    {
        public SetDungeonReturnPortal(World world, ActorSno sno, TagMap tags) : base(world, sno, tags)
        {
            Attributes[GameAttributes.MinimapActive] = true;
        }

        protected override bool OnReveal(Player player)
        {
            if (!base.OnReveal(player)) return false;
            if (GameSystem.SetDungeonRun.In(World)?.HomeOf(player) is { } home)
                player.InGameClient.SendMessage(new PortalSpecifierMessage
                {
                    ActorID = DynamicID(player),
                    Destination = new ResolvedPortalDestination
                    {
                        WorldSNO = (int)home.World,
                        DestLevelAreaSNO = World.Game.GetWorldIfLoaded(home.World)?.NavSceneAt(home.Position)?.Specification.SNOLevelAreas[0] ?? -1,
                        StartingPointActorTag = -1
                    }
                });
            return true;
        }

        public override void OnTargeted(Player player, TargetMessage message) => GameSystem.SetDungeonRun.In(World)?.SendHome(player);
    }
}
