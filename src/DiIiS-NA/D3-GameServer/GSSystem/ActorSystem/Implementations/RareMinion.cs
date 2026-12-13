using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	public class RareMinion : Monster
	{
		protected override float WeaponDamageMultiplier => 1.5f;

		public RareMinion(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			Attributes[GameAttributes.Hitpoints_Max] *= 3.0f;
			Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max];

			//MonsterAffixGenerator.Generate(this, this.World.Game.Difficulty + 1);
		}

		internal override RareMonsterNamesMessage CreateRareNamesMessage(Player player) => new RareMonsterNamesMessage()
		{
			ann = DynamicID(player),
			RareNames = new int[2] { -1, -1 },
			MonsterAffixes = MonsterAffixGenerator.BuildRareMonsterAffixesArray(this)
		};

		public override int Quality
		{
			get
			{
				return (int)DiIiS_NA.Core.MPQ.FileFormats.SpawnType.Minion;
			}
			set
			{
				// TODO MonsterQuality setter not implemented. Throwing a NotImplementedError is catched as message not beeing implemented and nothing works anymore...
			}
		}
	}
}
