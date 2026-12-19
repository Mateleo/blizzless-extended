using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System.Collections.Generic;
using System.Linq;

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
    /// <summary>
    /// The totem outside a Set Dungeon (#185): a ghost from afar, a statue up close, and it opens for a hero in the set.
    /// The client gives it nothing to click; the portal inside it is what takes the hero in.
    /// </summary>
    public sealed class SetDungeon : Gizmo
    {
        private readonly HashSet<Player> _near = new();
        private SetDungeonPortal _portal;
        private bool _open;

        public SetDungeon(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Attributes[GameAttributes.TeamID] = 2;
            Attributes[GameAttributes.MinimapActive] = true;
            Attributes.BroadcastChangedIfRevealed();
        }

        protected override bool OnReveal(Player player)
        {
            if (!base.OnReveal(player))
                return false;

            this.PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_idle_shimmer);
            return true;
        }

        // Runs for every player who moves nearby. The animations are the ones its actor tags name for each occasion.
        public override void OnPlayerApproaching(Player player)
        {
            if (World == null || GameSystem.SetDungeons.ByTotem(SNO) is not { } dungeon) return;
            _near.RemoveWhere(p => p.World != World);
            var (wasNear, wasOpen) = (_near.Count > 0, _open);
            var near = player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale;
            if (near) _near.Add(player);
            else _near.Remove(player);

            if (near && GameSystem.SetDungeons.Wears(player, dungeon))
            {
                if (_portal?.World != World)
                {
                    _portal = new SetDungeonPortal(World, dungeon.Portal, new TagMap());
                    _portal.EnterWorld(Position);
                }
                _portal.Reveal(player);
            }
            else _portal?.Unreveal(player);

            _open = _near.Any(p => GameSystem.SetDungeons.Wears(p, dungeon));
            if (_open && !wasOpen) PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_portalopen);
            else if (_near.Count > 0 && (!wasNear || wasOpen && !_open)) PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_idle_shimmertoopaque);
            else if (_near.Count == 0 && wasNear) PlayAnimation(5, AnimationSno.p4_setdung_portal_neph_rc_fadein);
        }
    }

    /// <summary>The way into a Set Dungeon, open in its totem to those who wear the set (#185).</summary>
    [HandledSNO(
        ActorSno._p4_setdung_portal_barb_kings,
        ActorSno._p4_setdung_portal_barb_might,
        ActorSno._p4_setdung_portal_barb_raekor,
        ActorSno._p4_setdung_portal_barb_wastes,
        ActorSno._p4_setdung_portal_cru_akkhan,
        ActorSno._p4_setdung_portal_cru_roland,
        ActorSno._p4_setdung_portal_cru_seeker,
        ActorSno._p4_setdung_portal_cru_thorns,
        ActorSno._p4_setdung_portal_dh_ess,
        ActorSno._p4_setdung_portal_dh_mar,
        ActorSno._p4_setdung_portal_dh_nat,
        ActorSno._p4_setdung_portal_dh_shadow,
        ActorSno._p4_setdung_portal_monk_innas,
        ActorSno._p4_setdung_portal_monk_storms,
        ActorSno._p4_setdung_portal_monk_sunwuko,
        ActorSno._p4_setdung_portal_monk_uliana,
        ActorSno._p4_setdung_portal_wd_haunt,
        ActorSno._p4_setdung_portal_wd_jade,
        ActorSno._p4_setdung_portal_wd_spider,
        ActorSno._p4_setdung_portal_wd_tooth,
        ActorSno._p4_setdung_portal_wiz_firebird,
        ActorSno._p4_setdung_portal_wiz_opus,
        ActorSno._p4_setdung_portal_wiz_rasha,
        ActorSno._p4_setdung_portal_wiz_vyr,
        ActorSno._p6_setdung_portal_necro_blood,
        ActorSno._p6_setdung_portal_necro_bone,
        ActorSno._p6_setdung_portal_necro_plague,
        ActorSno._p6_setdung_portal_necro_saint
    )]
    public sealed class SetDungeonPortal : Gizmo
    {
        public SetDungeonPortal(World world, ActorSno sno, TagMap tags) : base(world, sno, tags) { }

        protected override bool OnReveal(Player player)
        {
            if (GameSystem.SetDungeons.ByPortal(SNO) is not { } dungeon || !GameSystem.SetDungeons.Wears(player, dungeon) || !base.OnReveal(player)) return false;
            // Without a destination the client takes it for a closed portal.
            player.InGameClient.SendMessage(new PortalSpecifierMessage
            {
                ActorID = DynamicID(player),
                Destination = new ResolvedPortalDestination { WorldSNO = (int)dungeon.World, DestLevelAreaSNO = dungeon.LevelArea, StartingPointActorTag = -1 }
            });
            return true;
        }

        public override void OnTargeted(Player player, TargetMessage message)
        {
            if (GameSystem.SetDungeons.ByPortal(SNO) is { } dungeon) World.Game.SetDungeon.Offer(player, dungeon);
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
