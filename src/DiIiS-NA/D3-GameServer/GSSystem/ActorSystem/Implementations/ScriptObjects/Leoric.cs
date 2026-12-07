using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using System.Threading;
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


		/// <summary>The quest range of the Adventure Mode throne; see <see cref="OnReveal"/>.</summary>
		private const int AdventureModeQuestRange = 312431;

		protected override bool OnReveal(Player player)
		{
			// The crypt holds two thrones on the same spot: the campaign's (quest range 176864) and Adventure Mode's
			// (312431). Adventure Mode reveals every gizmo whatever its quest range, so both showed: each raised its own
			// Skeleton King, and the one left targetable caught every click around the dais.
			if (World.Game.CurrentAct == 3000 && _questRange != null && _questRange.Header.SNOId != AdventureModeQuestRange)
				return false;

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

		private int _rising;

		public override void OnTargeted(Player player, TargetMessage message)
		{
			// Each use of the throne queued its own rise: a second click queued a second one, which threw once the
			// first had removed the throne.
			if (Interlocked.Exchange(ref _rising, 1) != 0) return;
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
			// Mark the throne used, as every other operated gizmo does: without it the hero stood stuck at the throne
			// until it was removed 16 seconds later, as Leoric rose.
			Attributes[GameAttributes.Gizmo_Has_Been_Operated] = true;
			Attributes[GameAttributes.Gizmo_State] = 1;
			Attributes.BroadcastChangedIfRevealed();
			var ListenerKingSkeletons = Task.Delay(16000).ContinueWith(delegate {
				var world = World;
				if (world == null) return; // the game ended while Leoric was rising
				world.SpawnMonster(ActorSno._skeletonking, Position);
				Destroy();
			});
		}
	}
}
