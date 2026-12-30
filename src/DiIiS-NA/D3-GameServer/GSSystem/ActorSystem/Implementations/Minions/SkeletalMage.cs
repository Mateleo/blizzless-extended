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
			if (context.Rune_A > 0)
				Rune_Flesh = true;

			SetBrain(new MinionBrain(this));
			Attributes[GameAttributes.Summoned_By_SNO] = context.PowerSNO;
			Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;

			// Its share of the hero's weapon per bolt; the archer's own is higher, and Singularity adds to it for the Essence it took.
			DamageCoefficient = context.ScriptFormula(context.Rune_E > 0 ? 17 : 1);
			if (context.Rune_B > 0)
				DamageCoefficient *= 1f + context.ScriptFormula(10) * ((PowerSystem.Implementations.SummonSkeletalMage)context).Count;

			Attributes[GameAttributes.Pet_Type] = 0x8;
			if (context.Rune_C > 0)
				LifeTime = TickTimer.WaitSeconds(world.Game, 8f);
			else
				LifeTime = TickTimer.WaitSeconds(world.Game, 6f);
		}
	}
}
