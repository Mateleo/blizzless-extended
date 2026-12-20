using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using System;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents.Implementations
{
	class LeahTransformation_Ritual : QuestEvent
	{
		public bool raised = false;

		public LeahTransformation_Ritual()
			: base(0)
		{
		}

		public override void Execute(MapSystem.World world)
		{

			var RitualCircle = world.GetActorBySNO(ActorSno._event47_groundrune);
			var Leah = world.GetActorBySNO(ActorSno._leah_event47);
			var NStone = world.GetActorBySNO(ActorSno._a2dun_zolt_black_soulstone);
			RitualCircle.PlayActionAnimation(AnimationSno.emitter_event47_groundrune_stage01);
			Task.Delay(1500).ContinueWith(delegate
			{
				RitualCircle.PlayActionAnimation(AnimationSno.emitter_event47_groundrune_stage02);
				Leah.PlayActionAnimation(AnimationSno.leah_bss_event_bound_shake);
				Task.Delay(1500).ContinueWith(delegate
				{
					RitualCircle.PlayActionAnimation(AnimationSno.emitter_event47_groundrune_stage03);

					Task.Delay(1500).ContinueWith(delegate
					{
						RitualCircle.PlayActionAnimation(AnimationSno.emitter_event47_groundrune_stage04);

						Task.Delay(1500).ContinueWith(delegate
						{
							RitualCircle.PlayEffectGroup(199076);
							NStone.Destroy();
							StartConversation(world, 195749);
							Leah.PlayActionAnimation(AnimationSno.leah_bss_event_kneel_to_getup);
						});
					});
				});
			});
		}

		private bool StartConversation(MapSystem.World world, Int32 conversationId)
		{
			foreach (var player in world.Players)
			{
				player.Value.Conversations.StartConversation(conversationId);
			}
			return true;
		}

	}
}
