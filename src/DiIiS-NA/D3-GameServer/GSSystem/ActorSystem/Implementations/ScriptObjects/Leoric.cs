using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.ScriptObjects
{
	[HandledSNO(ActorSno._skeletonkinggizmo)]
	public class Leoric : Gizmo
	{
		public Leoric(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.MinimapActive] = true;
		}


		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;

			return true;
		}

		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			return true;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			base.OnTargeted(player, message);
			this.PlayAnimation(5, AnimationSno.skeletonking_spawn_from_throne, 1f);

			bool status = false;

			Attributes[GameAttributes.Team_Override] = (status ? -1 : 2);
			Attributes[GameAttributes.Untargetable] = !status;
			Attributes[GameAttributes.NPC_Is_Operatable] = status;
			Attributes[GameAttributes.Operatable] = status;
			Attributes[GameAttributes.Operatable_Story_Gizmo] = status;
			Attributes[GameAttributes.Disabled] = !status;
			Attributes[GameAttributes.Immunity] = !status;
			Attributes.BroadcastChangedIfRevealed();

			Attributes.BroadcastChangedIfRevealed();
			var ListenerKingSkeletons = Task.Delay(16000).ContinueWith(delegate {
				World.SpawnMonster(ActorSno._skeletonking, Position);
				Destroy();
			});
		}
	}
}
