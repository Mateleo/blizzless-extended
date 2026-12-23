using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Interactions;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._priest_male_b_nolook,
		ActorSno._priest_caldeum,
		ActorSno._priest_bastionskeep_healer,
		ActorSno._x1_a5_westmhub_healer
	)]
	public sealed class Healer : InteractiveNPC
	{
		// What retail plays on the hero: the glow with its chime (g_actor_gainedHealth) and the well sound under it.
		private const int HealedEffectGroup = 108349;
		private const int HealSoundEffectGroup = 268129;
		// X1_WestmHub_Healer1 is in no conversation list: its marker's list (309909) is empty.
		private const int WestmarchBlessing = 309877;

		protected override bool? AlwaysInteractive => true;
		protected override int ClickConversation =>
			SNO == ActorSno._x1_a5_westmhub_healer ? WestmarchBlessing : ConversationEligibility.HealerBlessing;
		protected override int ConversationIconFor(Player player, int icon) => 0;

		public Healer(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.TeamID] = 0;
			Attributes[GameAttributes.MinimapActive] = true;
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			player.AddPercentageHP(100);
			player.PlayEffectGroup(HealedEffectGroup);
			player.PlayEffectGroup(HealSoundEffectGroup);
			base.OnTargeted(player, message);
		}
	}
}
