using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	public class Rare : Monster
	{
		protected override float WeaponDamageMultiplier => 3.5f;

		public Rare(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.Hitpoints_Max] *= 5f;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total]; 
			Attributes[GameAttributes.Immune_To_Charm] = true;
			Attributes[GameAttributes.Movement_Scalar] = Attributes[GameAttributes.Movement_Scalar] * 0.5f;
			Attributes[GameAttributes.Run_Speed_Granted] = Attributes[GameAttributes.Run_Speed_Granted] * 0.5f;
			Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 20f;
			
			NamePrefix = MonsterAffixGenerator.GeneratePrefixName();
			NameSuffix = MonsterAffixGenerator.GenerateSuffixName();
		}

		private int NamePrefix = -1;
		private int NameSuffix = -1;

		/// <summary>The two name GBIDs ("Dominus" + "Denier of Prophecy") the client builds the rare's name from.</summary>
		internal int[] RareNameGbids => new[] { NamePrefix, NameSuffix };

		internal override RareMonsterNamesMessage CreateRareNamesMessage(Player player) => new RareMonsterNamesMessage()
		{
			ann = DynamicID(player),
			RareNames = RareNameGbids,
			MonsterAffixes = MonsterAffixGenerator.BuildRareMonsterAffixesArray(this)
		};

		public override int Quality
		{
			get
			{
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Rare;
			}
			set
			{
				// TODO MonsterQuality setter not implemented. Throwing a NotImplementedError is catched as message not beeing implemented and nothing works anymore...
			}
		}
	}
}
