
namespace DiIiS_NA.Core.Storage.AccountDataBase.Entities
{
	public class DBHireling
	{
		public virtual ulong Id { get; protected set; }
		public virtual DBToon DBToon { get; set; }
		public virtual int Class { get; set; }
		public virtual int Skill1SNOId { get; set; }
		public virtual int Skill2SNOId { get; set; }
		public virtual int Skill3SNOId { get; set; }
		public virtual int Skill4SNOId { get; set; }
		// The follower has had the weapon they join with.
		public virtual bool StarterGear { get; set; }
	}
}
