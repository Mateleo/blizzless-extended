using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate.Mapping;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Mapper
{
	public class DBToonMapper : ClassMap<DBToon>
	{
		public DBToonMapper()
		{
			Table("toons");
			Id(e => e.Id).CustomType<PostgresUserTypeNullable>().GeneratedBy.Sequence("toons_seq").UnsavedValue(null);
			Map(e => e.Class);
			References(e => e.DBGameAccount);
			Map(e => e.Deleted);
			Map(e => e.isHardcore);
			Map(e => e.isSeasoned);
			Map(e => e.Dead);
			Map(e => e.TimeDeadHarcode);
			Map(e => e.StoneOfPortal);
			Map(e => e.CreatedSeason);
			Map(e => e.Experience);
			Map(e => e.ParagonBonuses).CustomType<UShortArrayUserType>().CustomSqlType("Bytea");
			Map(e => e.HighestSoloRift).Not.Nullable().Default("0");
			Map(e => e.SoloRiftTimeMs).Not.Nullable().Default("900000");
			Map(e => e.SoloRiftDate).Not.Nullable().Default("extract(epoch from now())::int");
			Map(e => e.HighestUnlockedRift).Not.Nullable().Default("0");
			Map(e => e.PvERating).Not.Nullable().Default("0");
			Map(e => e.ChestsOpened).Not.Nullable().Default("0");
			Map(e => e.EventsCompleted).Not.Nullable().Default("0");
			Map(e => e.Kills).Not.Nullable().Default("0");
			Map(e => e.Deaths).Not.Nullable().Default("0");
			Map(e => e.ElitesKilled).Not.Nullable().Default("0");
			Map(e => e.GoldGained).Not.Nullable().Default("0");
			Map(e => e.ActiveHireling);
			Map(e => e.CurrentAct);
			Map(e => e.CurrentQuestId);
			Map(e => e.CurrentQuestStepId);
			Map(e => e.CampaignResetCount).Not.Nullable().Default("0");
			Map(e => e.CurrentDifficulty);
			Map(e => e.Flags);
			Map(e => e.Level);
			Map(e => e.Stats).Not.Nullable().Default("'0;0;0;0;0;0'");
			Map(e => e.Name);
			Map(e => e.TimePlayed);
			Map(e => e.Lore).Nullable().Default("");
			Map(e => e.HeardTopics).CustomSqlType("Bytea").Nullable();
			Map(e => e.Settings).CustomSqlType("Bytea");
			Map(e => e.EquipmentManager).CustomSqlType("Bytea").Nullable();
			Map(e => e.Archieved).Not.Nullable().Default("false");
			Map(e => e.ChallengeHero).Not.Nullable().Default("false");
			Map(e => e.WingsActive).Not.Nullable().Default("-1");
			Map(e => e.Cosmetic1);
			Map(e => e.Cosmetic2);
			Map(e => e.Cosmetic3);
			Map(e => e.Cosmetic4);
		}
	}
}
