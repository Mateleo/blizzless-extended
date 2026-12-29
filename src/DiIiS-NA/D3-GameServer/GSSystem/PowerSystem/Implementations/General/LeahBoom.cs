using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(190230)]
	public class LeahBoom : ActionTimedSkill
	{
		private const float FurnitureBlastRadius = 16f;

		public override IEnumerable<TickTimer> Main()
		{
			foreach (var summoner in World.GetActorsBySNO(ActorSno._triunesummoner_a_cainevent).OfType<Monster>().ToList())
			{
				if (summoner.World != null && !summoner.Dead)
					summoner.Kill(this, lootAndExp: false);
			}

			foreach (var prop in World.Actors.Values.OfType<DesctructibleLootContainer>()
				.Where(p => p.World != null && PowerMath.Distance2D(User.Position, p.Position) <= FurnitureBlastRadius).ToList())
			{
				prop.Die(User);
			}

			User.PlayAnimation(5, AnimationSno.leah_hulkout_spellcast, ticksToPlay: 60);
			User.SetIdleAnimation(AnimationSno.leah_hulkout_post);
			yield break;
		}

		public override float GetActionSpeed()
		{
			return base.GetActionSpeed() * 1.2f;
		}
	}
}
