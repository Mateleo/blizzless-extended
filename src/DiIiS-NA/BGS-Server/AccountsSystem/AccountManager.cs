using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.Crypthography;
using DiIiS_NA.LoginServer.Toons;
using NHibernate.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Spectre.Console;
using System.Text.RegularExpressions;

namespace DiIiS_NA.LoginServer.AccountsSystem
{
	public static class AccountManager
	{
		private static readonly Logger Logger = LogManager.CreateLogger("DataBaseSystem");

		public static int TotalAccounts => DBSessions.SessionQuery<DBAccount>().Count();

		public static readonly ConcurrentDictionary<ulong, Account> LoadedAccounts = new();

		public static void PreLoadAccounts()
		{
			Logger.Info("Loading accounts...");
			List<DBAccount> all_accounts = DBSessions.SessionQuery<DBAccount>();
			if (all_accounts.Count == 0)
				return;

			var friendsByOwner = new Dictionary<ulong, HashSet<ulong>>();
			var ignoresByOwner = new Dictionary<ulong, HashSet<ulong>>();
			using (var session = Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession())
			{
				// Project foreign-key columns directly (no join to accounts) so rows referencing deleted targets match per-account loading without allocating proxies.
				var relations = session.QueryOver<DBAccountLists>()
					.Where(r => r.ListOwner != null && r.ListTarget != null)
					.Select(r => r.ListOwner.Id, r => r.ListTarget.Id, r => r.Type)
					.List<object[]>();
				foreach (var row in relations)
				{
					var ownerId = (ulong)row[0];
					var targetId = (ulong)row[1];
					var type = (string)row[2];
					if (type == "FRIEND")
					{
						if (!friendsByOwner.TryGetValue(ownerId, out var set))
							friendsByOwner[ownerId] = set = new HashSet<ulong>();
						set.Add(targetId);
					}
					else if (type == "IGNORE")
					{
						if (!ignoresByOwner.TryGetValue(ownerId, out var set))
							ignoresByOwner[ownerId] = set = new HashSet<ulong>();
						set.Add(targetId);
					}
				}
			}

			foreach (var account in all_accounts)
			{
				var friends = friendsByOwner.TryGetValue(account.Id, out var friendSet) ? friendSet.ToList() : new List<ulong>();
				var ignores = ignoresByOwner.TryGetValue(account.Id, out var ignoreSet) ? ignoreSet.ToList() : new List<ulong>();
				LoadedAccounts.TryAdd(account.Id, new Account(account, friends, ignores));
			}
		}

		#region AccountGetter
		public static Account CreateAccount(string email, string password, string battleTag, Account.UserLevels userLevel = Account.UserLevels.User)
		{
			email = email.ToLower();
			if (password.Length > 16) password = password.Substring(0, 16);
			var hashCode = GetRandomHashCodeForBattleTag();
			var salt = SRP6a.GetRandomBytes(32);
			var passwordVerifier = SRP6a.CalculatePasswordVerifierForAccount(email, password, salt);
			var saltedticket = password + " asa " + email;

			var newDBAccount = new DBAccount
			{
				Email = email,
				Banned = false,
				Salt = salt,
				PasswordVerifier = passwordVerifier,
				SaltedTicket = saltedticket,
				BattleTagName = battleTag,
				UserLevel = userLevel,
				HashCode = hashCode
			};

			DBSessions.SessionSave(newDBAccount);

			Logger.Warn("Created account {0}", email);
			return GetAccountByEmail(email);
		}

		public static bool BindDiscordAccount(string email, ulong discordId, string discordTag)
		{
			try
			{
				if (DBSessions.SessionQueryWhere<DBAccount>(dba => dba.DiscordId == discordId).Any())
					return false;

				var account = GetAccountByEmail(email);
				if (account == null) return false;
				account.DBAccount.DiscordTag = discordTag;
				account.DBAccount.DiscordId = discordId;
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch (Exception e)
			{
				Logger.DebugException(e, "BindDiscordAccount() exception: ");
				return false;
			}
		}
		public static Account GetAccountByDiscordId(ulong discordId)
		{
			List<DBAccount> dbAcc = DBSessions.SessionQueryWhere<DBAccount>(dba => dba.DiscordId == discordId).ToList();
			if (!dbAcc.Any())
			{
				Logger.Warn("GetAccountByDiscordId {0}: DBAccount is null!", discordId);
				return null;
			}
			return GetDatabaseAccountByPersistentID(dbAcc.First());
		}

		public static bool GenerateReferralCode(string email)
		{
			try
			{
				var account = GetAccountByEmail(email);
				account.DBAccount.ReferralCode = ((int)(account.DBAccount.Id * 17) + Core.Helpers.Math.FastRandom.Instance.Next(16));
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static bool SetInvitee(string email, int invitee_code)
		{
			try
			{
				var invitee_account = DBSessions.SessionQuerySingle<DBAccount>(dba => dba.ReferralCode == invitee_code);
				var account = GetAccountByEmail(email);
				account.DBAccount.InviteeAccount = invitee_account;
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static Account GetAccountByEmail(string email)
		{
			if (string.IsNullOrWhiteSpace(email))
				return null;

			Account cached = null;
			foreach (var pair in LoadedAccounts)
			{
				if (!string.Equals(pair.Value?.Email, email, StringComparison.OrdinalIgnoreCase))
					continue;
				if (cached == null)
					cached = pair.Value;
				else
				{
					Logger.Warn("Multiple loaded accounts match email {0}; using id {1}.", email, cached.PersistentID);
					break;
				}
			}
			if (cached != null)
				return cached;

			{
				var lowerEmail = email.ToLower();
				using var session = DiIiS_NA.Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				List<DBAccount> dbAcc = session.Query<DBAccount>().Where(dba => dba.Email.ToLower() == lowerEmail).ToList();
				if (dbAcc.Count == 0 || dbAcc[0] == null)
				{
					Logger.Warn($"DBAccount is null from email {email}!");
					return null;
				}
				if (dbAcc.Count > 1)
					Logger.Warn("Multiple DBAccounts ({0}) match email {1}; using id {2}.", dbAcc.Count, email, dbAcc[0].Id);

				Logger.MethodTrace($"id - {dbAcc[0].Id}");
				return GetDatabaseAccountByPersistentID(dbAcc[0]);
			}
		}

		public static string StripBattleTagMarkup(string battleTag)
		{
			if (string.IsNullOrWhiteSpace(battleTag)) return string.Empty;
			return Regex.Replace(battleTag, @"\s*?{[^}]+}\s*?", string.Empty).Trim();
		}

		public static Account GetAccountByBattletag(string battletag)
		{
			if (string.IsNullOrWhiteSpace(battletag))
				return null;
			// Accept the plain Name#1234 identifier and defensively strip any display markup the
			// client echoed back from the Add Friend dialog (#113).
			string[] tagparts = StripBattleTagMarkup(battletag).Split(new[] { '#' }, StringSplitOptions.RemoveEmptyEntries);
			if (tagparts.Length != 2 || !int.TryParse(tagparts[1], out int taghash))
			{
				Logger.Warn($"$[olive]$GetAccountByBattleTag(\"{battletag})$[/]$ is not a valid BattleTag!");
				return null;
			}
			tagparts[0] = tagparts[0].Trim();

			List<DBAccount> dbAcc = DBSessions.SessionQueryWhere<DBAccount>(dba => dba.BattleTagName == tagparts[0] && dba.HashCode == taghash);
			if (dbAcc.Count == 0)
			{
				Logger.Warn($"$[olive]$GetAccountByBattleTag(\"{battletag})$[/]$ DBAccount is null!");
				return null;
			}
			return GetDatabaseAccountByPersistentID(dbAcc[0]);
		}

		public static Account GetAccountByName(string btname)
		{
			if (string.IsNullOrWhiteSpace(btname))
				return null;
			List<DBAccount> dbAcc = DBSessions.SessionQueryWhere<DBAccount>(dba => dba.BattleTagName == btname);
			if (dbAcc.Count == 0)
			{
				Logger.Warn("$[olive]$GetAccountByName(\"{0}\")$[/]$: DBAccount is null!", btname);
				return null;
			}
			return GetDatabaseAccountByPersistentID(dbAcc[0]);
		}

		public static Account GetAccountByPersistentID(ulong persistentId)
		{
			if (LoadedAccounts.TryGetValue(persistentId, out var account))
				return account;
			return GetDatabaseAccountByPersistentID(DBSessions.SessionGet<DBAccount>(persistentId));
		}

		public static Account GetDatabaseAccountByPersistentID(DBAccount dbAccount)
		{
			if (dbAccount == null)
				return null;
			var account = LoadedAccounts.GetOrAdd(dbAccount.Id, _ => new Account(dbAccount));
			account.DBAccount = dbAccount;
			return account;
		}
		#endregion

		#region Managing Functions, also extending Account

		public static bool UpdatePassword(this Account account, string newPassword)
		{
			try
			{
				var dbAccount = account.DBAccount;
				lock (dbAccount)
				{
					var oldVerifier = dbAccount.PasswordVerifier;
					var oldTicket = dbAccount.SaltedTicket;
					dbAccount.PasswordVerifier = SRP6a.CalculatePasswordVerifierForAccount(dbAccount.Email, newPassword, dbAccount.Salt);
					dbAccount.SaltedTicket = newPassword + " asa " + dbAccount.Email.ToLower();
					try
					{
						DBSessions.SessionUpdate(dbAccount);
					}
					catch
					{
						dbAccount.PasswordVerifier = oldVerifier;
						dbAccount.SaltedTicket = oldTicket;
						throw;
					}
				}

				return true;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UpdatePassword()");
				return false;
			}
		}

		public static bool UpdateBattleTag(this Account account, string newName)
		{
			Logger.Info("Renaming account \"{0}\"", account.Email);
			try
			{
				if (account.DBAccount.HasRename == false) return false;
				int newHash = GetRandomHashCodeForBattleTag();
				Logger.RenameAccount("{0}#{1} -> {2}#{3}", account.DBAccount.BattleTagName, account.DBAccount.HashCode, newName, newHash);
				account.DBAccount.BattleTagName = newName;
				account.DBAccount.HashCode = newHash;
				account.DBAccount.HasRename = false;
				account.DBAccount.RenameCooldown = DateTime.Now.ToExtendedEpoch() + 2592000000000;
				DBSessions.SessionUpdate(account.DBAccount);

				return true;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UpdatePassword()");
				return false;
			}
		}

		public static bool UnlockRename(this Account account)
		{
			Logger.Info("Rename unlock for account \"{0}\"", account.Email);
			try
			{
				account.DBAccount.HasRename = true;
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UnlockRename()");
				return false;
			}
		}

		public static Account GetAccountBySaltTicket(string ticket)
		{
			if (string.IsNullOrEmpty(ticket))
				return null;

			var separator = ticket.IndexOf(" asa ", StringComparison.Ordinal);
			if (separator < 0)
				return null;
			var password = ticket[..separator];
			var lowerTicket = ticket.ToLowerInvariant();
			List<DBAccount> matches;
			using (var session = DiIiS_NA.Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession())
				matches = session.Query<DBAccount>().Where(dba => dba.SaltedTicket.ToLower() == lowerTicket).ToList()
					.Where(dba => dba.SaltedTicket.StartsWith(password + " asa ", StringComparison.Ordinal)).ToList();
			if (matches.Count != 1)
			{
				if (matches.Count > 1)
					Logger.Warn("{0} accounts share the login of {1}; refusing it.", matches.Count, ticket[(separator + 5)..]);
				return null;
			}

			var dbAccount = matches[0];
			if (LoadedAccounts.TryGetValue(dbAccount.Id, out var account) && account.SaltedTicket == ticket)
				return account;

			return GetDatabaseAccountByPersistentID(dbAccount);
		}

		public static bool AddMoney(this Account account, int money)
		{
			try
			{
				if (money <= 0) return false;
				account.DBAccount.Money += (ulong)money;
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "AddMoney()");
				return false;
			}
		}

		public static bool SubMoney(this Account account, int money)
		{
			try
			{
				if (money <= 0) return false;
				if (account.DBAccount.Money < (ulong)money) return false;
				account.DBAccount.Money -= (ulong)money;
				DBSessions.SessionUpdate(account.DBAccount);
				return true;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "SubMoney()");
				return false;
			}
		}

		public static void UpdateUserLevel(this Account account, Account.UserLevels userLevel)
		{
			try
			{
				account.UserLevel = userLevel;
			}
			catch (Exception e)
			{
				Logger.ErrorException(e, "UpdateUserLevel()");
			}
		}
		#endregion

		private static int GetRandomHashCodeForBattleTag()
		{
			var rnd = new Random();
			return rnd.Next(1, 10000);
		}
	}
}
