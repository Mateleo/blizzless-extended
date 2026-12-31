using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents
{
	class BatteringRamImpact : QuestEvent
	{
		public BatteringRamImpact()
			: base(0)
		{
		}

		public override void Execute(MapSystem.World world)
		{
			world.GetActorBySNO(ActorSno._x1_pand_batteringram_background).PlayActionAnimation(AnimationSno.x1_pand_batteringram_background_move_in_and_out_hit_03);
			TickTimer Timeout = new SecondsTickTimer(world.Game, 5.5f);
			var Boom = System.Threading.Tasks.Task<bool>.Factory.StartNew(() => WaitToSpawn(Timeout));
			Boom.ContinueWith(delegate
			{
				lock (world.Game.UpdateLock)
				{
					if (world.Game.CurrentAct != 400 || world.Game.CurrentQuest != 269552 || world.Game.CurrentStep != 29) return;
					world.Game.QuestManager.NotifyQuest(1, true);
					world.Game.QuestManager.Advance();
				}
			});
			
		}

		private bool WaitToSpawn(TickTimer timer)
		{
			while (!timer.TimedOut) System.Threading.Thread.Sleep(5);
			return true;
		}
	}
}
