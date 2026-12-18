using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate.Mapping;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Mapper
{
	public class DBRecentPlayerMapper : ClassMap<DBRecentPlayer>
	{
		public DBRecentPlayerMapper()
		{
			Table("recent_players");
			Id(e => e.Id).CustomType<PostgresUserTypeNullable>().GeneratedBy.Sequence("recent_players_seq").UnsavedValue(null);
			Map(e => e.OwnerId).Index("recent_players_owner_idx");
			Map(e => e.TargetId);
			Map(e => e.Position);
			Map(e => e.Data).Length(65535);
		}
	}
}
