using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
	class SkeletalMage : Minion
	{
		public bool Rune_Flesh = false;
		public SkeletalMage(World world, PowerContext context, int FetishID, ActorSno SNO)
			: base(world, SNO, context.User, null)
		{
			Scale = 1.2f;
			WalkSpeed *= 5;
			float UsedEssense = 0f;
			if (context.Rune_A > 0)
				Rune_Flesh = true;

			SetBrain(new MinionBrain(this));
			Attributes[GameAttributes.Summoned_By_SNO] = context.PowerSNO;
			Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

			DamageCoefficient = context.ScriptFormula(14) * 2f;
			Attributes[GameAttributes.Damage_Weapon_Min, 0] = (context.ScriptFormula(14) * context.User.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0]);
			if (context.Rune_B > 0)
			{
				UsedEssense = (context as PowerSystem.Implementations.SummonSkeletalMage).Count;
				Attributes[GameAttributes.Damage_Weapon_Min, 0] += (Attributes[GameAttributes.Damage_Weapon_Min, 0] / 100 * 3) * UsedEssense;
			}
			Attributes[GameAttributes.Damage_Weapon_Delta, 0] = context.ScriptFormula(14) * context.User.Attributes[GameAttributes.Damage_Weapon_Delta_Total, 0];

			Attributes[GameAttributes.Pet_Type] = 0x8;
			if (context.Rune_C > 0)
				LifeTime = TickTimer.WaitSeconds(world.Game, 8f);
			else
				LifeTime = TickTimer.WaitSeconds(world.Game, 6f);
		}
	}
}
