using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    [HandledSNO(ActorSno._barbarian_kkg_follower_npc)]
	public class Barbarian_KKG_Follower_NPC : NPC
	{
		private bool _collapsed = false;
		public Barbarian_KKG_Follower_NPC(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{

		}

		public override void OnPlayerApproaching(Player player)
		{
			try
			{
				if (player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale * Scale && !_collapsed)
				{
					if (!player.KanaiUnlocked)
					{
						_collapsed = true;
						this.PlayActionAnimation(AnimationSno.barbarian_male_hth_kkgevent_point_01);

						var Cube = World.GetActorBySNO(ActorSno._p4_ruins_frost_kanaicube_altar);
						Cube.PlayActionAnimation(AnimationSno.p4_ruins_frost_kanaicube_altar_active);
						foreach (var plr in player.InGameClient.Game.Players.Values)
						{
							plr.GrantCriteria(74987252674266);
							plr.KanaiUnlocked = true;
						}
					}
				}
			}
			catch { }
		}
	}
}
