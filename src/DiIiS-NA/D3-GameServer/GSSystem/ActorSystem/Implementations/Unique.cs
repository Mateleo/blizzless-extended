using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using System;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	[HandledSNO(
		ActorSno._x1_armorscavenger_asteroidrain,
		ActorSno._x1_monstrosity_scorpionbug_a_gardenevent1,
		ActorSno._x1_bog_hillbilly_evil,
		ActorSno._x1_shield_skeleton_westmarch_fireambush_captain,
		ActorSno._sandshark_b_sewersharkevent,
		ActorSno._ghost_d_ghosthuntersevent,
		ActorSno._fastmummy_a_shadeofradament,
		ActorSno._rockworm_stationary_queenworm,
		ActorSno._sandmonster_a_portalroulette,
		ActorSno._fallenshaman_b_water_money,
		ActorSno._dunedervish_a_dyingmanmine,
		ActorSno._rockworm_stationary_kingworm,
		ActorSno._triunevesselactivated_b_corpseeaterevent,
		ActorSno._triunecultist_c_tortureleader,
		ActorSno._triunesummoner_b_rabbitholeevent,
		ActorSno._fleshpitflyer_a_unique_02,
		ActorSno._gravedigger_b,
		ActorSno._skeleton_a_cain_unique,
		ActorSno._zombiefemale_a_blacksmitha,
		ActorSno._ghost_a_unique_chancellor,
		ActorSno._triunesummoner_a_unique_swordofjustice,
		ActorSno._graverobber_c_nigel,
		ActorSno._townattack_summoner_unique,
		ActorSno._snakeman_caster_a_adriatorturer,
		ActorSno._x1_bigred_chronodemon_burned_ramguard,
		ActorSno._x1_westmarchbrute_batteringramboss
	)]
	public class Unique : Monster
	{
		public bool CanDropKey = false;

		public Unique(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{

			MonsterAffixGenerator.Generate(this, MonsterAffixGenerator.AffixCount(this));
		}

		internal override RareMonsterNamesMessage CreateRareNamesMessage(Player player)
		{
			var affixes = MonsterAffixGenerator.BuildRareMonsterAffixesArray(this);
			if (affixes[0] == -1) return null;
			return new RareMonsterNamesMessage()
			{
				ann = DynamicID(player),
				RareNames = new int[2] { -1, -1 },
				MonsterAffixes = affixes
			};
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
