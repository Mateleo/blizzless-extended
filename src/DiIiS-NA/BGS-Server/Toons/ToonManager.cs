using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.LoginServer.AccountsSystem;
using NHibernate;
using NHibernate.Criterion;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static DiIiS_NA.LoginServer.Toons.Toon;

namespace DiIiS_NA.LoginServer.Toons
{
	public static class ToonManager
	{
		private static readonly ConcurrentDictionary<ulong, Toon> LoadedToons = new();
		private static readonly Logger Logger = LogManager.CreateLogger("DataBaseSystem");

		private static readonly DBInventory NewbiePants = new DBInventory
		{
			EquipmentSlot = 9,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = -1512732138,
			Durability = 1183,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1623510521|1.1345012E+20;33,:1086324736|6;36,:1086324736|6;37,:1086324736|6;38,:1094713344|12;31,:1086324736|6;381,:1183|1.658E-42;380,:1183|1.658E-42;388,57:0|0"
		};

		private static readonly DBInventory NewbieArmor = new DBInventory
		{
			EquipmentSlot = 2,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = 1612257704,
			Durability = 1115,
			Affixes = "",
			Attributes = "383,:0|0;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1287202746|97074640;33,:1077936128|3;36,:1077936128|3;37,:1077936128|3;38,:1086324736|6;31,:1077936128|3;381,:1115|1.562E-42;380,:1115|1.562E-42;388,57:0|0"
		};

		private static readonly DBInventory NewbieKnife = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = -635269584,
			Durability = 800,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1391170218|5.0588896E+11;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:800|1.121E-42;380,:800|1.121E-42;100,30592:1|1E-45;102,30592:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieAxe = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = 1661412389,
			Durability = 1000,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1941814752|3.0065772E+31;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:1000|1.401E-42;380,:1000|1.401E-42;100,30592:1|1E-45;102,30592:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieBow = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = unchecked((int)-2091504072),
			Durability = 920,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1256226286|7356151;194,:1068708659|1.4;196,:1068708659|1.4;198,:1068708659|1.4;538,:1068708659|1.4;540,:1068708659|1.4;546,:1068708659|1.4;201,:1068708659|1.4;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1065353216|1;224,0:1090519040|8;232,0:1065353216|1;225,0:1090519040|8;226,:1090519040|8;233,:1065353216|1;236,:1083179008|4.5;235,0:1083179008|4.5;542,0:1065353216|1;547,0:1065353216|1;220,0:1065353216|1;216,0:1065353216|1;543,0:0|0;234,0:1083179008|4.5;222,0:1088421888|7;223,0:1088421888|7;227,0:1088421888|7;228,:1088421888|7;544,0:1088421888|7;548,0:1088421888|7;213,0:1088421888|7;545,0:0|0;381,:920|1.289E-42;380,:920|1.289E-42;100,30599:1|1E-45;102,30599:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieFlail = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = -912456881,
			Durability = 1000,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1569321797|1.2425456E+18;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:1000|1.401E-42;380,:1000|1.401E-42;100,30592:1|1E-45;102,30592:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieWand = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = 88665049,
			Durability = 800,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:415523826|5.076573E-24;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:800|1.121E-42;380,:800|1.121E-42;100,30601:1|1E-45;102,30601:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieFist = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = 1236604967,
			Durability = 800,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1941814752|3.0065772E+31;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:1000|1.401E-42;380,:1000|1.401E-42;100,30592:1|1E-45;102,30592:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieNecromancer = new DBInventory
		{
			EquipmentSlot = 4,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = unchecked((int)111732407),
			Durability = 1000,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1007483702|0.008604815;194,:1067030938|1.2;196,:1067030938|1.2;198,:1067030938|1.2;538,:1067030938|1.2;540,:1067030938|1.2;546,:1067030938|1.2;201,:1067030938|1.2;446,:0|0;447,:0|0;448,:0|0;449,:0|0;539,:0|0;541,:0|0;195,:0|0;197,:0|0;231,0:1073741824|2;224,0:1077936128|3;232,0:1073741824|2;225,0:1077936128|3;226,:1077936128|3;233,:1073741824|2;236,:1075838976|2.5;235,0:1075838976|2.5;542,0:1073741824|2;547,0:1073741824|2;220,0:1073741824|2;216,0:1073741824|2;543,0:0|0;234,0:1075838976|2.5;222,0:1065353216|1;223,0:1065353216|1;227,0:1065353216|1;228,:1065353216|1;544,0:1065353216|1;548,0:1065353216|1;213,0:1065353216|1;545,0:0|0;381,:1000|1.401E-42;380,:1000|1.401E-42;100,30592:1|1E-45;102,30592:1|1E-45;388,57:0|0"
		};

		private static readonly DBInventory NewbieShield = new DBInventory
		{
			EquipmentSlot = 3,
			LocationX = 0,
			LocationY = 0,
			Count = 1,
			FirstGem = -1,
			SecondGem = -1,
			ThirdGem = -1,
			TransmogGBID = -1,
			GbId = unchecked((int)1815806856 ),
			Durability = 1138,
			Affixes = "",
			Attributes = "383,:1|1E-45;103,:0|0;406,:0|0;409,:1|1E-45;401,:1|1E-45;405,:1477195667|6.166813E+14;33,:1090519040|8;36,:1090519040|8;37,:1090519040|8;38,:1098907648|16;31,:1090519040|8;381,:1138|1.595E-42;380,:1138|1.595E-42;264,:1041865114|0.15;272,:1088421888|7;273,:1084227584|5;275,:1084227584|5;276,:1084227584|5;388,57:0|0"
		};

		public static void PreLoadToons()
		{
			Logger.Info("Loading Diablo III - Toons...");
			foreach (var toon in DBSessions.SessionQuery<DBToon>())
				LoadedToons.TryAdd(toon.Id, new Toon(toon, null));
		}

		public static Toon GetToonByDBToon(DBToon dbToon, GameDBSession session = null)
		{
			if (dbToon == null) return null;
			// One object per hero: two would write over each other's row.
			return LoadedToons.GetOrAdd(dbToon.Id, _ => new Toon(dbToon, session));
		}

		public static Account GetOwnerAccountByToonLowId(ulong id)
		{
			return GetToonByLowId(id).GameAccount.Owner;
		}

		public static GameAccount GetOwnerGameAccountByToonLowId(ulong id)
		{
			return GetToonByLowId(id).GameAccount;
		}

		public static Toon GetToonByLowId(ulong id, GameDBSession session = null)
		{
			if (LoadedToons.ContainsKey(id))
				return LoadedToons[id];
			else
			{
				var dbToon = DBSessions.SessionGet<DBToon>(id);
				return GetToonByDBToon(dbToon, session);
			}
		}

		public static IEnumerable<Toon> LoadedToonsOf(ulong gameAccountId)
		{
			foreach (var pair in LoadedToons)
				if (pair.Value.GameAccountId == gameAccountId)
					yield return pair.Value;
		}

		public static Toon GetDeletedToon(GameAccount account)
		{
			var query = DBSessions.SessionQueryWhere<DBToon>(dbt => dbt.DBGameAccount.Id == account.PersistentID && dbt.Deleted && !dbt.Archieved);
			var latest = query.OrderByDescending(dbt => dbt.Id).FirstOrDefault();
			return latest != null ? GetToonByLowId(latest.Id) : null;
		}

		public static List<Toon> GetToonsForGameAccount(GameAccount account) =>
			DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id == account.PersistentID && !t.Deleted && !t.Archieved)
				.Select(dbt => GetToonByLowId(dbt.Id)).ToList();

		public static Dictionary<ulong, List<Toon>> GetToonsByGameAccount(ulong[] accountIds)
		{
			using var session = SessionProvider.SessionFactory.OpenStatelessSession();
			return session.QueryOver<DBToon>()
				.Where(t => t.DBGameAccount.Id.IsIn(accountIds) && !t.Deleted && !t.Archieved)
				.OrderBy(t => t.Id).Asc
				.Select(t => t.DBGameAccount.Id, t => t.Id)
				.List<object[]>()
				.GroupBy(ids => (ulong)ids[0], ids => GetToonByLowId((ulong)ids[1]))
				.ToDictionary(g => g.Key, g => g.ToList());
		}

		// One page of a Greater Rift leaderboard, best first, and how many accounts are on it in all. An account counts with its best hero.
		// The order is that of LeaderboardPlace.Score.
		public static (List<LeaderboardPlace> Page, int Total) GetRiftLeaderboard(bool season, bool hardcore, ToonClass heroClass,
			uint offset, uint limit, ulong[] onlyAccounts = null)
		{
			using var session = SessionProvider.SessionFactory.OpenStatelessSession();
			return Read(offset, limit);

			(List<LeaderboardPlace>, int) Read(uint skip, uint take)
			{
				var query = session.CreateSQLQuery($"""
					SELECT dbgameaccount_id, id, highestsolorift, solorifttimems, soloriftdate, count(*) OVER () AS total FROM (
						SELECT DISTINCT ON (dbgameaccount_id) dbgameaccount_id, id, highestsolorift, solorifttimems, soloriftdate FROM toons
						WHERE highestsolorift > 0 AND NOT deleted AND NOT archieved AND ishardcore = :hardcore AND class = :class
							{(season ? "AND isseasoned" : "")} {(onlyAccounts != null ? "AND dbgameaccount_id IN (:accounts)" : "")}
						ORDER BY dbgameaccount_id, highestsolorift DESC, solorifttimems, soloriftdate, id) best
					ORDER BY highestsolorift DESC, solorifttimems, soloriftdate, dbgameaccount_id LIMIT :take OFFSET :skip
					""")
					.AddScalar("dbgameaccount_id", NHibernateUtil.Int64).AddScalar("id", NHibernateUtil.Int64)
					.AddScalar("highestsolorift", NHibernateUtil.Int32).AddScalar("solorifttimems", NHibernateUtil.Int32)
					.AddScalar("soloriftdate", NHibernateUtil.Int32).AddScalar("total", NHibernateUtil.Int64)
					.SetBoolean("hardcore", hardcore).SetString("class", heroClass.ToString())
					.SetInt64("take", take).SetInt64("skip", skip);
				if (onlyAccounts != null) query.SetParameterList("accounts", onlyAccounts.Select(a => (long)a));
				var rows = query.List<object[]>();
				if (rows.Count == 0) return (new(), skip == 0 ? 0 : Read(0, 1).Item2);
				return (rows.Select(r => new LeaderboardPlace((ulong)(long)r[0], (ulong)(long)r[1], (int)r[2], (int)r[3], (int)r[4])).ToList(), (int)(long)rows[0][5]);
			}
		}

		public static List<Toon> GetFallenToonsForGameAccount(GameAccount account) =>
			DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id == account.PersistentID && t.isHardcore && t.Dead && t.Archieved && !t.Deleted)
				.Select(dbt => GetToonByLowId(dbt.Id)).ToList();

		public static int TotalToons => DBSessions.SessionQuery<DBToon>().Count;

		public static Toon CreateNewToon(string name, int classId, ToonFlags flags, byte level, bool IsHardcore, GameAccount gameAccount, int Season)
		{
			var dbGameAccount = DBSessions.SessionQuerySingle<DBGameAccount>(dba => dba.Id == gameAccount.PersistentID);
			var toonFlags = flags;

			var newDBToon = new DBToon
			{
				Class = @Toon.GetClassById(classId),
				Name = name,
				Flags = toonFlags,
				StoneOfPortal = false,
				isHardcore = IsHardcore,
				isSeasoned = Season == 0 ? false : true,
				CreatedSeason = Season,
				Level = level,
				ParagonBonuses = new ushort[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 },
				Experience = 280,
				CurrentQuestId = 87700,
				CurrentQuestStepId = -1,
				CurrentDifficulty = 0,
				Lore = Array.Empty<byte>(),
				HeardTopics = Array.Empty<byte>(),
				Stats = "0;0;0;0;0;0",
				DBGameAccount = dbGameAccount,
				Cosmetic1 = -1,
				Cosmetic2 = -1,
				Cosmetic3 = -1,
				Cosmetic4 = -1,
			};

			DBSessions.SessionSave(newDBToon);

			Toon createdToon = GetToonByLowId(newDBToon.Id);

			CreateSkillSet(newDBToon);

			CreateStartEquipment(createdToon, IsHardcore);

			CreateHirelingProfile(createdToon, 1);
			CreateHirelingProfile(createdToon, 2);
			CreateHirelingProfile(createdToon, 3);

			LoadedToons.TryAdd(newDBToon.Id, createdToon);
			return createdToon;
		}

		private static void CreateSkillSet(DBToon toon)
		{
			int[] ActiveSkillsList = Skills.GetAllActiveSkillsByClass(toon.Class).Take(1).ToArray();
			var ActiveSkills = new DBActiveSkills
			{
				DBToon = toon,
				Skill0 = ActiveSkillsList[0],
				Skill1 = -1,
				Skill2 = -1,
				Skill3 = -1,
				Skill4 = -1,
				Skill5 = -1,
				Rune0 = -1,
				Rune1 = -1,
				Rune2 = -1,
				Rune3 = -1,
				Rune4 = -1,
				Rune5 = -1,
				Passive0 = -1,
				Passive1 = -1,
				Passive2 = -1,
				Passive3 = -1,
				PotionGBID = -1
			};
			DBSessions.SessionSave(ActiveSkills);
		}

		private static DBInventory CloneNewbieItem(DBInventory template, Toon toon, bool isHardcore) => new()
		{
			EquipmentSlot = template.EquipmentSlot,
			LocationX = template.LocationX,
			LocationY = template.LocationY,
			Count = template.Count,
			FirstGem = template.FirstGem,
			SecondGem = template.SecondGem,
			ThirdGem = template.ThirdGem,
			TransmogGBID = template.TransmogGBID,
			GbId = template.GbId,
			Durability = template.Durability,
			Affixes = template.Affixes,
			Attributes = template.Attributes,
			DBToon = toon.DbToon,
			DBGameAccount = toon.GameAccount.DBGameAccount,
			isHardcore = isHardcore,
		};

		public static void CreateStartEquipment(Toon toon, bool isHardcore)
		{
			DBSessions.SessionSave(CloneNewbieItem(NewbiePants, toon, isHardcore));
			DBSessions.SessionSave(CloneNewbieItem(NewbieArmor, toon, isHardcore));

			DBInventory weaponTemplate = toon.DbToon.Class switch
			{
				ToonClass.Barbarian => NewbieAxe,
				ToonClass.Crusader => NewbieFlail,
				ToonClass.DemonHunter => NewbieBow,
				ToonClass.Monk => NewbieFist,
				ToonClass.WitchDoctor => NewbieKnife,
				ToonClass.Wizard => NewbieWand,
				ToonClass.Necromancer => NewbieNecromancer,
				_ => NewbieKnife,
			};
			DBSessions.SessionSave(CloneNewbieItem(weaponTemplate, toon, isHardcore));
			if (toon.DbToon.Class == ToonClass.Crusader)
				DBSessions.SessionSave(CloneNewbieItem(NewbieShield, toon, isHardcore));
		}

		public static void CreateHirelingProfile(Toon toon, int type)
		{
			DBSessions.SessionSave(new DBHireling
			{
				Class = type,
				DBToon = toon.DbToon,
				Skill1SNOId = -1,
				Skill2SNOId = -1,
				Skill3SNOId = -1,
				Skill4SNOId = -1
			});
		}

		public static void DeleteToon(Toon toon)
		{
			if (toon == null) return;

			toon.Deleted = true;
			if (toon.GameAccount.CurrentToon?.PersistentID == toon.PersistentID)
				toon.GameAccount.CurrentToon = toon.GameAccount.Toons.FirstOrDefault();
			Logger.Debug("Deleting toon {0}", toon.PersistentID);
		}

		public static DBToon CreateFakeDBToon(string name, DBGameAccount gaccount)
		{
			int class_seed = FastRandom.Instance.Next(100);
			int gender_seed = FastRandom.Instance.Next(100);
			ToonClass class_name = ToonClass.Barbarian;
			if (class_seed > 20)
				class_name = ToonClass.Monk;
			if (class_seed > 40)
				class_name = ToonClass.DemonHunter;
			if (class_seed > 60)
				class_name = ToonClass.WitchDoctor;
			if (class_seed > 80)
				class_name = ToonClass.Wizard;
			DBToon fakeToon = new DBToon
			{
				Name = name,
				Class = class_name,
				Flags = gender_seed > 50 ? ToonFlags.Male : ToonFlags.Female,
				Level = 60,
				Experience = 0,
				PvERating = 0,
				isHardcore = false,
				CurrentAct = 0,
				CurrentQuestId = -1,
				CurrentQuestStepId = -1,
				CurrentDifficulty = 0,
				DBGameAccount = gaccount,
				TimePlayed = 0,
				Stats = "",
				Lore = Array.Empty<byte>(),
				HeardTopics = Array.Empty<byte>(),
				Deleted = false,
				Archieved = false,
				Cosmetic1 = -1,
				Cosmetic2 = -1,
				Cosmetic3 = -1,
				Cosmetic4 = -1
			};
			return fakeToon;
		}
	}
}
