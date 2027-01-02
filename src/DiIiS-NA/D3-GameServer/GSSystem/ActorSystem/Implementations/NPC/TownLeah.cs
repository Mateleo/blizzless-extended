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
	[HandledSNO(ActorSno._leah)]
	class TownLeah : InteractiveNPC, IUpdateable
	{
		public TownLeah(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Brain = new AggressiveNPCBrain(this);
			(Brain as AggressiveNPCBrain).PresetPowers.Clear();
			(Brain as AggressiveNPCBrain).AddPresetPower(99902);
			(Brain as AggressiveNPCBrain).KeepDistance = 10f;
			var monsterLevels = (GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;
			var monsterData = (Monster.Target as MonsterFF);

			Attributes[GameAttributes.Level] = 1;
			Attributes[GameAttributes.Hitpoints_Max] = 100000;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
			// Retail (#437's clip): an arrow a second, and ten of them leave a Risen's life bar full. The hero has to kill them.
			Attributes[GameAttributes.Attacks_Per_Second] = 1f;
			Attributes[GameAttributes.Damage_Weapon_Min, 0] = 0.01f;
			Attributes[GameAttributes.Damage_Weapon_Delta, 0] = 0f; // any other delta counts as at least 1
			WalkSpeed = 0.3f * monsterData.AttributeModifiers[129];
		}

		protected override int UntaggedConversationList => World.Game.CurrentQuest == 87700 ? 151709 : -1;

		public void Update(int tickCounter)
		{
			if (Brain == null)
				return;

			Brain.Update(tickCounter);
		}
	}
}
