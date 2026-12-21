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
			WalkSpeed = 0;
			Brain = new MonsterBrain(this);
			Attributes[GameAttributes.MinimapActive] = true;
			Attributes[GameAttributes.Hitpoints_Max] *= 3f;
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
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Unique;
			}
			set
			{
			}
		}
	}
}
