using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions
{
	/// <summary>
	/// The pet worn from Appearance / the Collection (its item's Cosmetic_Pet_Actor names the actor): follows the hero,
	/// picks up its gold and blood shards, and can't be hit or hurt.
	/// </summary>
	public class CosmeticPet : Minion
	{
		public CosmeticPet(World world, Player master, ActorSno sno)
			: base(world, sno, master, null)
		{
			SummonLimit = 1;
			// No marker tags here, so nothing set the size: a scale of 0 made the pet invisible on the client.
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
