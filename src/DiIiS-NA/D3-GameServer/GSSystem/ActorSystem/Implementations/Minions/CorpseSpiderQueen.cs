using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using System.Collections.Generic;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
	class CorpseSpiderQueen : Minion
	{

		public new int SummonLimit = 1;

		public CorpseSpiderQueen(World world, PowerContext context, int SpiderID)
			: base(world, ActorSno._witchdoctor_corpsespider_indigorune, context.User, null)
		{
			Scale = 0.7f;
			WalkSpeed *= 5;
			DamageCoefficient = context.ScriptFormula(16) * 2f;
			SetBrain(new MinionBrain(this));
			Attributes[GameAttributes.Summoned_By_SNO] = context.PowerSNO;
			(Brain as MinionBrain).AddPresetPower(30592);
			if (context.Rune_C > 0)
				(Brain as MinionBrain).AddPresetPower(107103);
			if (context.Rune_B > 0)

				Attributes[GameAttributes.Damage_Weapon_Min, 0] = context.ScriptFormula(16) * context.User.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0];
			Attributes[GameAttributes.Damage_Weapon_Delta, 0] = context.ScriptFormula(16) * context.User.Attributes[GameAttributes.Damage_Weapon_Delta_Total, 0];

			Attributes[GameAttributes.Pet_Type] = 0x8;

			if (Master != null)
			{
				if (Master is Player)
				{
					var rem = new List<uint>();
					foreach (var fol in (Master as Player).Followers)
						if (fol.Value == SNO && fol.Key != GlobalID)
							rem.Add(fol.Key);
					foreach (var rm in rem)
						(Master as Player).DestroyFollowerById(rm);
				}
			}

			LifeTime = TickTimer.WaitSeconds(world.Game, 15f);
		}
	}
}
