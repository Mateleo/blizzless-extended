using System.Collections.Generic;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class ServerProp : Actor
	{
		private static readonly HashSet<ActorSno> hidden = new HashSet<ActorSno>
		{
			ActorSno._a1_sk_throne_gate,
			ActorSno._gluttony_fading_block_collision,
			ActorSno._caout_militarywallb,
			ActorSno._caout_militarywallb_invisible_teleportblocker,
			ActorSno._a3_battlefield_barricade_solid,
			ActorSno._temp_zknavblocker,
			ActorSno._adriacover,
			ActorSno._caout_militarywallb_invisible_cemeterygate,
			ActorSno._townattack_chapelloc,
			ActorSno._caoutstingingwinds_stingingwinds_mine_blocker,
			ActorSno._invisboxcollision_flippy,
			ActorSno.__x1_westm_urzael_fire_event_flash,
		};
		public override ActorType ActorType
		{
			get { return ActorType.ServerProp; }
		}

		public ServerProp(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Field2 = 0x9;
			Field7 = 0x00000001;
			CollFlags = 1;

		}

		private bool triggered = false;

		// Props the client is deliberately never told about.
		internal bool ServerOnly => hidden.Contains(SNO) ||
			(SNO == ActorSno._x1_westm_door_cloister_locked && World.Game.CurrentQuest != 251355) ||
			(SNO == ActorSno._cain_intro_bridge_invisi_wall && _questRange == null) ||
			// Without the story nobody takes the dome off the heart.
			(SNO == ActorSno._a3dun_crater_st_giantdemonheart_shield && World.Game.IsCurrentOpenWorld);

		protected override bool OnReveal(Player player)
		{
			if (ServerOnly) return false;

			if (!triggered)
			{
				triggered = true;
				if (SNO == ActorSno._invisboxcollision_leorlogs && FastRandom.Instance.Next(100) < 30)
				{
					World.SpawnMonster(ActorSno._trout_highlands_manor_firewood, Position);
				}
			}

			return base.OnReveal(player);
		}
	}
}
