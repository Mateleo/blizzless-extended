using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._treasuregoblin_a,
		ActorSno._treasuregoblin_b,
		ActorSno._treasuregoblin_c
	)]
	public class Goblin : Monster
	{
		protected override float WeaponDamageMultiplier => 0f;

		public Goblin(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			// Keep GameBalance WalkSpeed (0.55) and Hitpoints_Max modifier (11.75x for A/B/C in PC 2.8.0)
			// instead of overriding WalkSpeed = 0 or multiplying HP again.
			Brain = new MonsterBrain(this);
			Attributes[GameAttributes.MinimapActive] = true;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
			(Brain as MonsterBrain).AddPresetPower(105371);
		}

		protected override bool OnReveal(Player player)
		{
			if (World.SNO == WorldSno.a1dun_spidercave_01 || World.SNO == WorldSno.trout_oldtistram_cellar_3)
			{
				Destroy();
				return false;
			}

			return base.OnReveal(player);
		}

		public override int Quality
		{
			get
			{
				// Return Normal so the client does not display a Unique/Boss healthbar for Treasure Goblins;
				// Goblin loot quality is preserved in DeathPayload.
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Normal;
			}
			set
			{
			}
		}
	}
}
