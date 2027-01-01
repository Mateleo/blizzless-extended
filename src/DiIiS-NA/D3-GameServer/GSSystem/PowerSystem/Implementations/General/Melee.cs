using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(30592)]
	public class WeaponMeleeInstant : ActionTimedSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			WeaponDamage(User is Monster ? GetBestMeleeEnemy(EvalTag(PowerKeys.AttackRadius)) : GetBestMeleeEnemy(), 1.00f, DamageType.Physical);
			yield break;
		}

		public override float GetActionSpeed()
		{
			return base.GetActionSpeed() * 1.1f;
		}
	}

	[ImplementsPowerSNO(136189)]
	public class Diablo_ClawRip : ActionTimedSkill
	{
		public override IEnumerable<TickTimer> Main()
		{
			WeaponDamage(GetBestMeleeEnemy(13f), 1.00f, DamageType.Physical);
			yield break;
		}

		public override float GetActionSpeed()
		{
			return base.GetActionSpeed() * 1.2f;
		}
	}
}
