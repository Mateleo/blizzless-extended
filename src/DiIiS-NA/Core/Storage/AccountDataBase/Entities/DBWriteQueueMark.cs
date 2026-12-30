namespace DiIiS_NA.Core.Storage.AccountDataBase.Entities
{
	// One row for each run of the server: the number of the last batch DbWriteQueue committed.
	public class DBWriteQueueMark
	{
		public virtual string Id { get; set; }
		public virtual long Batch { get; set; }
	}
}
