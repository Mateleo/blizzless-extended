using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate.Mapping;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Mapper
{
	public class DBWriteQueueMarkMapper : ClassMap<DBWriteQueueMark>
	{
		public DBWriteQueueMarkMapper()
		{
			Table("write_queue_marks");
			Id(e => e.Id).GeneratedBy.Assigned();
			Map(e => e.Batch).Not.Nullable().Default("0");
		}
	}
}
