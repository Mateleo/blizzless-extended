using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using FluentNHibernate.Mapping;

namespace DiIiS_NA.Core.Storage.AccountDataBase.Mapper
{
	public class DBAccountMapper : ClassMap<DBAccount>
	{
		public DBAccountMapper()
		{
			Table("accounts");
			Id(e => e.Id).CustomType<PostgresUserTypeNullable>().GeneratedBy.Sequence("accounts_seq").UnsavedValue(null);
			Map(e => e.Email);
			Map(e => e.DiscordTag);
			Map(e => e.DiscordId).CustomType<PostgresUserType>().Default("0");
			Map(e => e.Banned).Not.Nullable().Default("false");
			Map(e => e.Salt).Length(32);
			Map(e => e.PasswordVerifier).Length(128);
			Map(e => e.SaltedTicket);
			Map(e => e.BattleTagName);
			Map(e => e.HashCode);
			Map(e => e.ReferralCode);
			References(e => e.InviteeAccount).Nullable();
			Map(e => e.Money).CustomType<PostgresUserType>().Default("0");
			Map(e => e.UserLevel);
			Map(e => e.LastOnline).CustomType<PostgresUserType>();
			Map(e => e.HasRename).Not.Nullable().Default("false");
			Map(e => e.RenameCooldown).CustomType<PostgresUserType>().Default("0");
		}
	}
}
