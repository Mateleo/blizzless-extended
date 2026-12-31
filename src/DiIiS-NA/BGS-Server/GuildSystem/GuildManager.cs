using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.AccountsSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.LoginServer.GuildSystem
{
	public static class GuildManager
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public readonly static Dictionary<ulong, Guild> Guilds =
			new Dictionary<ulong, Guild>();

		public static void PreLoadGuilds()
		{
			List<DBGuild> all_guilds = DBSessions.SessionQuery<DBGuild>();
			if (all_guilds.Count == 0)
				return;

			var clanIds = new HashSet<ulong>();
			foreach (var dbGuild in all_guilds)
				if (!string.IsNullOrEmpty(dbGuild.Tag))
					clanIds.Add(dbGuild.Id);

			var membersByGuild = new Dictionary<ulong, List<DBGuildMember>>();
			var hasClanMembers = false;
			foreach (var dbGuildMember in DBSessions.SessionQuery<DBGuildMember>())
			{
				if (dbGuildMember.DBGuild == null || dbGuildMember.DBGuild.Id == 0 ||
					dbGuildMember.DBGameAccount == null || dbGuildMember.DBGameAccount.Id == 0)
					continue;
				var guildId = dbGuildMember.DBGuild.Id;
				if (!membersByGuild.TryGetValue(guildId, out var list))
					membersByGuild[guildId] = list = new List<DBGuildMember>();
				list.Add(dbGuildMember);
				if (clanIds.Contains(guildId))
					hasClanMembers = true;
			}

			var newsMaxByGuild = new Dictionary<ulong, ulong>();
			Dictionary<ulong, int> paragonByGameAccount = null;
			using (var session = Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession())
			{
				var newsRows = session.QueryOver<DBGuildNews>()
					.Where(n => n.DBGuild != null)
					.SelectList(list => list
						.SelectGroup(n => n.DBGuild.Id)
						.SelectMax(n => n.Time))
					.List<object[]>();
				foreach (var row in newsRows)
				{
					if (row[0] is ulong gid && row[1] != null)
						newsMaxByGuild[gid] = Convert.ToUInt64(row[1]);
				}

				if (hasClanMembers)
				{
					paragonByGameAccount = new Dictionary<ulong, int>();
					var paragonRows = session.QueryOver<DBGameAccount>()
						.Select(g => g.Id, g => g.ParagonLevel)
						.List<object[]>();
					foreach (var row in paragonRows)
						paragonByGameAccount[(ulong)row[0]] = (int)row[1];
				}
			}

			foreach (var dbGuild in all_guilds)
			{
				var guild = new Guild(dbGuild);
				Guilds[guild.PersistentId] = guild;
				if (membersByGuild.TryGetValue(guild.PersistentId, out var members))
				{
					foreach (var dbGuildMember in members)
					{
						var gaccId = dbGuildMember.DBGameAccount.Id;
						var gacc = GameAccountManager.GetAccountByPersistentID(gaccId);
						if (gacc == null || guild.Members.ContainsKey(gacc))
							continue;
						if (guild.IsClan)
						{
							var paragon = paragonByGameAccount != null && paragonByGameAccount.TryGetValue(gaccId, out var level)
								? level
								: gacc.DBGameAccount.ParagonLevel;
							guild.ParagonRatings.Add(gacc, paragon);
						}
						guild.Members.Add(gacc, dbGuildMember);
					}
				}
				if (newsMaxByGuild.TryGetValue(guild.PersistentId, out var maxTime) && maxTime > guild.NewsTime)
					guild.NewsTime = maxTime;
			}
		}

		public static Guild CreateNewGuild(GameAccount owner, string name, string tag, bool isClan, uint category, bool isLFM, uint language)
		{
			if (DBSessions.SessionQueryWhere<DBGuild>(g => !g.Disbanded && (g.Name == name || (g.Tag != "" && g.Tag == tag))).Count > 0) return null;
			var newDBGuild = new DBGuild
			{
				Name = name,
				Tag = tag,
				Description = "",
				MOTD = "",
				Category = (int)category,
				Language = (int)language,
				IsLFM = isLFM,
				IsInviteRequired = isClan,
				Rating = 0,
				Creator = owner.DBGameAccount,
				Ranks = D3.Guild.RankList.CreateBuilder()
					.AddRanks(D3.Guild.Rank.CreateBuilder().SetRankId(1).SetRankOrder(1).SetName("Leader").SetPermissions(4294967295))
					.AddRanks(D3.Guild.Rank.CreateBuilder().SetRankId(2).SetRankOrder(2).SetName("Officer").SetPermissions(212943))
					.AddRanks(D3.Guild.Rank.CreateBuilder().SetRankId(4).SetRankOrder(4).SetName("Member").SetPermissions(4163))
					.Build().ToByteString().ToByteArray(),
				Disbanded = false
			};
			DBSessions.SessionSave(newDBGuild);

			var guild = new Guild(newDBGuild);
			Guilds.Add(guild.PersistentId, guild);
			guild.AddMember(owner);
			return guild;
		}

		public static Guild GetGuildById(ulong id)
		{
			return Guilds.ContainsKey(id) ? Guilds[id] : null;
		}

		public static Guild GetGuildByName(string name)
		{
			return Guilds.Values.Where(g => g.Name == name).FirstOrDefault();
		}

		public static List<Guild> GetClans()
		{
			return Guilds.Values.Where(g => g.IsClan).ToList();
		}

		public static List<Guild> GetCommunities()
		{
			return Guilds.Values.Where(g => !g.IsClan).ToList();
		}

		public static void ReplicateGuilds(GameAccount account)
		{
			if (account.Clan != null)
			{
				account.Clan.NotifyChannels(account);
			}

			foreach (var guild in account.Communities)
				guild.NotifyChannels(account);
		}
	}
}
