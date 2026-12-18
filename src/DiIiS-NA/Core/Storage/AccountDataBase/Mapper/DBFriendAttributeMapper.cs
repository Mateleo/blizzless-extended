using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate.Mapping;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Mapper
{
	public class DBFriendAttributeMapper : ClassMap<DBFriendAttribute>
	{
		public DBFriendAttributeMapper()
		{
			Table("friend_attributes");
			Id(e => e.Id).CustomType<PostgresUserTypeNullable>().GeneratedBy.Sequence("friend_attributes_seq").UnsavedValue(null);
			Map(e => e.OwnerId).Index("friend_attributes_owner_idx");
			Map(e => e.TargetId);
			Map(e => e.Name);
			Map(e => e.Data).Length(65535);
		}
	}
}
