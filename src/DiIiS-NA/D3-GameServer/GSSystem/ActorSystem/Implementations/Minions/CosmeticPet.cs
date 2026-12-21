using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
	public class CosmeticPet : Minion
	{
		public CosmeticPet(World world, Player master, ActorSno sno)
			: base(world, sno, master, null)
		{
			SummonLimit = 1;
			Scale = ActorData.TagMap.ContainsKey(ActorKeys.Scale) ? ActorData.TagMap[ActorKeys.Scale] : 1f;
			CollFlags = 0;
			DamageCoefficient = 0;
			WalkSpeed *= 5;
			Attributes[GameAttributes.Invulnerable] = true;
			Attributes[GameAttributes.Untargetable] = true;
			Attributes[GameAttributes.No_Damage] = true;
			Attributes[GameAttributes.Is_Helper] = true;
			Attributes[GameAttributes.Pet_Creator] = master.PlayerIndex + 1;
			Attributes[GameAttributes.Pet_Owner] = master.PlayerIndex + 1;
			SetBrain(new LooterBrain(this, false));
		}

		protected override bool ListedAsPet => false;

		protected override bool OnReveal(Player player)
		{
			if (World.IsPvP)
				return false;
			return base.OnReveal(player);
		}
	}
}
