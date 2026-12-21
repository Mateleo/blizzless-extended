using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.MessageSystem;
using MonsterFF = DiIiS_NA.Core.MPQ.FileFormats.Monster;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(ActorSno._x1_npc_lorathnahr)]
	class LorathNahr_NPC : InteractiveNPC, IUpdateable
	{
		public LorathNahr_NPC(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Brain = new AggressiveNPCBrain(this);

			var monsterLevels = (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;
			var monsterData = (Monster.Target as MonsterFF);

			Attributes[GameAttributes.Level] = 1;
			Attributes[GameAttributes.Hitpoints_Max] = 100000;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
			Attributes[GameAttributes.Invulnerable] = true;
			Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;
			if (world.SNO == WorldSno.x1_westmarch_overlook_d)
			{
				Attributes[GameAttributes.Damage_Weapon_Min, 0] = 0f;
				Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 0f;
			}
			else
			{
				Attributes[GameAttributes.Damage_Weapon_Min, 0] = 5f;
				Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 5f;
			}
			WalkSpeed = 0.3f * monsterData.AttributeModifiers[129];
		}

		public void Update(int tickCounter)
		{
			if (Brain == null)
				return;

			Brain.Update(tickCounter);
		}
	}
}
