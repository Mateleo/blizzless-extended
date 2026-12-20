using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	public sealed class MantleOfChannelingBuff : Buff
	{
		public const int ItemPowerSNO = 446640;
		private readonly ChanneledSkill _channel;
		private MantleOfChannelingBuff(ChanneledSkill channel) => _channel = channel;

		public float DamageBonus => !Removed && _channel.IsChannelActive && _channel.User is Player player
			? player.GetLegendaryPowerValue(ItemPowerSNO) : 0f;
		public float DamageReduction => DamageBonus > 0f ? 0.25f : 0f;

		public static void Activate(ChanneledSkill channel)
		{
			if (channel.PowerSNO != Skills.Wizard.Offensive.ArcaneTorrent &&
				channel.PowerSNO != Skills.Wizard.Offensive.Disintegrate &&
				channel.PowerSNO != Skills.Wizard.Offensive.RayOfFrost) return;

			var buffs = channel.World.BuffManager;
			var existing = buffs.GetFirstBuff<MantleOfChannelingBuff>(channel.User);
			if (existing != null)
			{
				if (existing._channel == channel && existing.DamageBonus > 0f) return;
				buffs.RemoveBuff(channel.User, existing);
			}
			var buff = new MantleOfChannelingBuff(channel);
			if (buff.DamageBonus > 0f) buffs.AddBuff(channel.User, channel.User, buff);
		}

		public override bool Update() => DamageBonus <= 0f;
	}
}
