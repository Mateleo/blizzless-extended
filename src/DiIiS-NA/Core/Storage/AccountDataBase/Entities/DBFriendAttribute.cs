using FluentNHibernate.Data;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Entities
{
	public class DBFriendAttribute : Entity
	{
		public new virtual ulong Id { get; protected set; }
		public virtual long OwnerId { get; set; }
		public virtual long TargetId { get; set; }
		public virtual string Name { get; set; }
		public virtual byte[] Data { get; set; }
	}
}
