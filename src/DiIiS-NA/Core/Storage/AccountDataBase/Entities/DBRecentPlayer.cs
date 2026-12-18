using FluentNHibernate.Data;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Entities
{
	/// <summary>A recent player of an account, as a serialized bgs RecentPlayer. Higher Position is more recent.</summary>
	public class DBRecentPlayer : Entity
	{
		public new virtual ulong Id { get; protected set; }
		public virtual long OwnerId { get; set; }
		public virtual long TargetId { get; set; }
		public virtual long Position { get; set; }
		public virtual byte[] Data { get; set; }
	}
}
