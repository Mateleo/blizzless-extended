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

			// The exit portal stands behind the throne and catches clicks on it. The campaign's quest steps keep it
			// shut until Leoric dies; Adventure Mode has no such steps.
			if (World.Game.CurrentAct == 3000)
				SetExitUsable(false);
			return true;
		}

		void SetExitUsable(bool usable)
		{
			foreach (var portal in GetObjectsInRange<Portal>(10f))
				portal.SetUsable(usable);
		}

		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			return true;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (Attributes[GameAttributes.Disabled]) return; // already rising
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
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true; // lets the hero walk off the dais
			Attributes[GameAttributes.Gizmo_State] = 1;
			Attributes.BroadcastChangedIfRevealed();
			var ListenerKingSkeletons = Task.Delay(16000).ContinueWith(delegate {
				if (World == null) return;
				var world = World;
				var exits = GetObjectsInRange<Portal>(10f);
				if (world.SpawnMonster(ActorSno._skeletonking, Position) is Living king && world.Game.CurrentAct == 3000)
					king.OnKilled = () =>
					{
						foreach (var portal in exits) portal.SetUsable(true);
						foreach (var parts in world.GetAllDoors(ActorSno._trdun_crypt_skeleton_king_throne_parts)) parts.Open();
					};
				Destroy();
			});
		}
	}
}
