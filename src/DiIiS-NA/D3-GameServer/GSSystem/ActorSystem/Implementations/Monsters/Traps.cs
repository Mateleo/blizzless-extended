using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Monsters
{
	[HandledSNO(ActorSno._a1dun_leor_firewall1, ActorSno._a1dun_leor_firewall2)]
	public class A1dun_firewall : Monster
	{
		public A1dun_firewall(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Field2 = 0x8;
			CollFlags = 0;
			WalkSpeed = 0;

			Attributes[GameAttributes.Movement_Scalar] = 0f;
			Attributes[GameAttributes.Run_Speed_Granted] = 0f;
			Spawner = true;
			Attributes[GameAttributes.Invulnerable] = true;

			CollFlags = 0;
			WalkSpeed = 0;
			Attributes[GameAttributes.Invulnerable] = true;
			(Brain as MonsterBrain).RemovePresetPower(30592);
			(Brain as MonsterBrain).AddPresetPower(223284);
			WalkSpeed = 0.0f;
		}

		public override int Quality
		{
			get
			{
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Boss;
			}
			set
			{

			}
		}

	}

}
