using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	public class Champion : Monster
	{

		private int NamePrefix = -1;
		private int NameSuffix = -1;

		protected override float WeaponDamageMultiplier => 2.5f;

		public Champion(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.Hitpoints_Max] *= 4.0f;
			Attributes[GameAttributes.Immune_To_Charm] = true;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
			//MonsterAffixGenerator.Generate(this, this.World.Game.Difficulty + 1);
			Attributes[GameAttributes.Movement_Scalar] = Attributes[GameAttributes.Movement_Scalar] * 0.5f;
			Attributes[GameAttributes.Run_Speed_Granted] = Attributes[GameAttributes.Run_Speed_Granted] * 0.5f;
			Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 20f;
			WalkSpeed = 0.3f;
			NamePrefix = MonsterAffixGenerator.GeneratePrefixName();
			NameSuffix = MonsterAffixGenerator.GenerateSuffixName();

		}

		internal override RareMonsterNamesMessage CreateRareNamesMessage(Player player) => new RareMonsterNamesMessage()
		{
			ann = DynamicID(player),
			RareNames = new int[2] { NamePrefix, NameSuffix },
			MonsterAffixes = MonsterAffixGenerator.BuildRareMonsterAffixesArray(this)
		};

		public override int Quality
		{
			get
			{
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Champion;
			}
			set
			{
				// TODO MonsterQuality setter not implemented. Throwing a NotImplementedError is catched as message not beeing implemented and nothing works anymore...
			}
		}
	}
}
