﻿using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.Objects;
using NHibernate.Linq;

namespace DiIiS_NA.LoginServer.Toons
{
	public class Toon : PersistentRPCObject
	{
		#region Cosmetics

		public int Cosmetic1
		{
			get => DbToon.Cosmetic1;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Cosmetic1 = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int Cosmetic2
		{
			get => DbToon.Cosmetic2;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Cosmetic2 = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int Cosmetic3
		{
			get => DbToon.Cosmetic3;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Cosmetic3 = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int Cosmetic4
		{
			get => DbToon.Cosmetic4;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Cosmetic4 = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		#endregion

		public DBToon DbToon
		{
			get;
			/*
		{
			if (LoginServer.Config.Instance.Enabled)
			{
				if (this.GameAccount.IsOnline)
					this.CachedDBToon = DBSessions.SessionGet<DBToon>(this.PersistentID);
				return this.CachedDBToon;
			}
			else
				return DBSessions.SessionGet<DBToon>(this.PersistentID);
		}
		//*/
			set;
		}

		private DBToon CachedDbToon { get; set; }

		public bool IsHardcore { get; set; }

		public DBActiveSkills DbActiveSkills
		{
			get { return DBSessions.SessionQuerySingle<DBActiveSkills>(s => s.DBToon.Id == PersistentID); }
			set { }
		}

		public IntPresenceField HeroClassField
		{
			get
			{
				var val = new IntPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Hero, 1, 0,
					ClassId);
				return val;
			}
		}

		public IntPresenceField HeroLevelField
		{
			get
			{
				var val = new IntPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Hero, 2, 0,
					Level);
				return val;
			}
		}

		public IntPresenceField HeroFlagsField
		{
			get
			{
				var tFlags = Flags;
				if (IsHardcore) tFlags |= ToonFlags.Hardcore;
				var val = new IntPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Hero, 4, 0,
					(int)tFlags);
				return val;
			}
		}

		public IntPresenceField HighestUnlockedAct =>
			new IntPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Hero, 6, 0,
				DbToon.CampaignResetCount == 0 ? 3000 : HighestCampaignAct(ReadCampaignHistory()));

		public IntPresenceField HeroParagonLevelField
		{
			get
			{
				var val = new IntPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Hero, 8, 0,
					ParagonLevel);
				return val;
			}
		}

		public StringPresenceField HeroNameField => new StringPresenceField(FieldKeyHelper.Program.D3,
			FieldKeyHelper.OriginatingClass.Hero, 5, 0, _heroName);

		private D3.Hero.VisualEquipment _visualEquipment = null;
		public bool VisualEquipmentChanged = true;

		public ByteStringPresenceField<D3.Hero.VisualEquipment> HeroVisualEquipmentField
		{
			get
			{
				if (VisualEquipmentChanged)
				{
					var visualItems = new[]
					{
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Head
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Chest
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Feet
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Hands
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Weapon (1)
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Weapon (2)
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Shoulders
						D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(), // Legs
					};
					var cosmeticItems = new[]
					{
						D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic1).Build(), // Wings
						D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic2).Build(), // Flag
						D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic3).Build(), // Pet
						D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic4).Build(), // Frame
					};
					var visibleEquipment = DBSessions.SessionQueryWhere<DBInventory>(inv =>
						inv.DBToon.Id == PersistentID && inv.EquipmentSlot > 0 && inv.EquipmentSlot < 15 &&
						inv.ForSale == false);

					foreach (var inv in visibleEquipment)
					{
						var slot = inv.EquipmentSlot;
						if (!_visualToSlotMapping.ContainsKey(slot))
							continue;
						// decode vislual slot from equipment slot
						slot = _visualToSlotMapping[slot];
						visualItems[slot] = D3.Hero.VisualItem.CreateBuilder()
							.SetGbid(inv.TransmogGBID == -1 ? inv.GbId : inv.TransmogGBID)
							.SetDyeType(inv.DyeType)
							.SetEffectLevel(0)
							.Build();
					}

					_visualEquipment = D3.Hero.VisualEquipment.CreateBuilder().AddRangeVisualItem(visualItems)
						.AddRangeCosmeticItem(cosmeticItems).Build();
					VisualEquipmentChanged = false;
				}

				return new ByteStringPresenceField<D3.Hero.VisualEquipment>(FieldKeyHelper.Program.D3,
					FieldKeyHelper.OriginatingClass.Hero, 3, 0, _visualEquipment);
			}
		}

		public IntPresenceField HighestUnlockedDifficulty => new IntPresenceField(FieldKeyHelper.Program.D3,
			FieldKeyHelper.OriginatingClass.Hero, 7, 0, Level >= 70 ? 19 : 9);

		/// <summary>
		/// D3 EntityID encoded id.
		/// </summary>
		public D3.OnlineService.EntityId D3EntityId { get; private set; }

		/// <summary>
		/// True if toon has been recently deleted;
		/// </summary>
		public bool Deleted
		{
			get => DbToon.Deleted;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Deleted = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public bool IsSeasoned { get; set; }

		public int SeasonCreated
		{
			get => DbToon.CreatedSeason;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.CreatedSeason = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public bool StoneOfPortal
		{
			get => DbToon.StoneOfPortal;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.StoneOfPortal = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public bool Dead
		{
			get => DbToon.Dead;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Dead = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// True if toon has been recently archieved to Hall of Fallen;
		/// </summary>
		public bool Archieved
		{
			get => DbToon.Archieved;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Archieved = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public bool LevelingBoosted
		{
			get
			{
				return DBSessions
					.SessionQueryWhere<DBBonusSets>(dbi => dbi.SetId == 6 && dbi.ClaimedToon.Id == PersistentID).Any();
			}

			set { }
		}

		/// <summary>
		/// Toon handle struct.
		/// </summary>
		public ToonHandleHelper ToonHandle { get; private set; }

		/// <summary>
		/// Toon's name.
		/// </summary>
		public string Name
		{
			get =>
				//return this.IsHardcore ? string.Format("{{c_green}}{0}{{/c}}", this._heroName) : this._heroName;
				_heroName; //this.IsHardcore ? this.isSeassoned ? string.Format("{{c_yellow}}{0}{{/c}}", this._heroName) : string.Format("{{c_red}}{0}{{/c}}", this._heroName) : this.isSeassoned ? string.Format("{{c_green}}{0}{{/c}}", this._heroName) : this._heroName;
			set
			{
				_heroName = value;
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Name = value;
					DBSessions.SessionUpdate(dbToon);
				}

				HeroNameField.Value = value;
			}
		}

		private string _heroName = "";

		/*
		/// <summary>
		/// Toon's hash-code.
		/// </summary>
		public int HashCode { get; set; }
		*/

		public ulong GameAccountId = 0;

		/// <summary>
		/// Toon's owner account.
		/// </summary>
		public GameAccount GameAccount
		{
			get => GameAccountManager.GetAccountByPersistentID(GameAccountId);
			set
			{
				GameAccountId = value.PersistentID;
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.DBGameAccount = value.DBGameAccount;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// Toon's class.
		/// </summary>
		private ToonClass _toonClass = ToonClass.Unknown;

		public ToonClass Class
		{
			get => _toonClass;
			private set
			{
				/*var dbToon = this.DBToon;
				dbToon.Class = value;
				DBSessions.SessionUpdate(dbToon);*/ //not needed

				_toonClass = value;

				switch (_toonClass)
				{
					case ToonClass.Barbarian:
						HeroClassField.Value = 0x4FB91EE2;
						break;
					case ToonClass.Crusader:
						HeroClassField.Value = unchecked((int)0xBE27DC19);
						break;
					case ToonClass.DemonHunter:
						HeroClassField.Value = unchecked((int)0xC88B9649);
						break;
					case ToonClass.Monk:
						HeroClassField.Value = 0x3DAC15;
						break;
					case ToonClass.WitchDoctor:
						HeroClassField.Value = 0x343C22A;
						break;
					case ToonClass.Wizard:
						HeroClassField.Value = 0x1D4681B1;
						break;
					case ToonClass.Necromancer:
						HeroClassField.Value = 0x8D4D94ED; //unchecked((int)0x8D4D94ED);
						break;
					default:
						HeroClassField.Value = 0x0;
						break;
				}
			}
		}

		/// <summary>
		/// Toon's flags.
		/// </summary>
		public ToonFlags Flags
		{
			get => _flags; // | ToonFlags.AllUnknowns;
			set
			{
				_flags = value;
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Flags = value;
					DBSessions.SessionUpdate(dbToon);
				}
				// | ToonFlags.AllUnknowns;
				//this.HeroFlagsField.Value = (int)(value | ToonFlags.AllUnknowns);
			}
		}

		private ToonFlags _flags;


		private byte _cachedLevel = 0;
		private bool _levelChanged = true;

		/// <summary>
		/// Toon's level.
		/// </summary>
		public byte Level
		{
			get
			{
				if (_levelChanged || !LoginServerConfig.Instance.Enabled)
				{
					_cachedLevel = DbToon.Level;
					_levelChanged = false;
				}

				return _cachedLevel;
			}
			private set
			{
				lock (DbToon)
				{
					_cachedLevel = value;
					var dbToon = DbToon;
					dbToon.Level = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		private int _cachedParagonLevel = 0;
		public bool ParagonLevelChanged = true;

		/// <summary>
		/// Toon's Paragon level.
		/// </summary>
		public int ParagonLevel
		{
			get
			{
				if (!ParagonLevelChanged && LoginServerConfig.Instance.Enabled) return _cachedParagonLevel;
				_cachedParagonLevel = IsHardcore ? GameAccount.DBGameAccount.ParagonLevelHardcore : GameAccount.DBGameAccount.ParagonLevel;
				ParagonLevelChanged = false;

				return _cachedParagonLevel;
			}
			private set
			{
				lock (GameAccount.DBGameAccount)
				{
					_cachedParagonLevel = value;
					var dbGAcc = GameAccount.DBGameAccount;
					if (IsHardcore)
						dbGAcc.ParagonLevelHardcore = value;
					else
						dbGAcc.ParagonLevel = value;
					DBSessions.SessionUpdate(dbGAcc);
					foreach (var sibling in GameAccount.Toons)
						if (sibling != this && sibling.IsHardcore == IsHardcore)
							sibling.ParagonLevelChanged = true;
				}
			}
		}

		/// <summary>
		/// Experience to next level
		/// </summary>
		public long ExperienceNext
		{
			get => (Level >= 70 ? ParagonExperienceNext : DbToon.Experience);
			set
			{
				if (Level >= 70)
					ParagonExperienceNext = value;
				else
				{
					lock (DbToon)
					{
						var dbToon = DbToon;
						dbToon.Experience = value;
						DBSessions.SessionUpdate(dbToon);
					}
				}
			}
		}

		public long ParagonExperienceNext
		{
			get => (IsHardcore ? GameAccount.DBGameAccount.ExperienceHardcore : GameAccount.DBGameAccount.Experience);
			set
			{
				lock (GameAccount.DBGameAccount)
				{
					var dbGAcc = GameAccount.DBGameAccount;
					if (IsHardcore)
						dbGAcc.ExperienceHardcore = value;
					else
						dbGAcc.Experience = value;
					DBSessions.SessionUpdate(dbGAcc);
				}
			}
		}

		public int CurrentAct
		{
			get => DbToon.CurrentAct;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.CurrentAct = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int CurrentQuestId
		{
			get => DbToon.CurrentQuestId;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.CurrentQuestId = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int PvERating
		{
			get => DbToon.PvERating;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.PvERating = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int CurrentQuestStepId
		{
			get => DbToon.CurrentQuestStepId;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.CurrentQuestStepId = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public int CurrentDifficulty
		{
			get => DbToon.CurrentDifficulty;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.CurrentDifficulty = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// Killed monsters(total for account)
		/// </summary>
		public ulong TotalKilled
		{
			get => GameAccount.DBGameAccount.TotalKilled;
			set
			{
				var dbGa = GameAccount.DBGameAccount;
				lock (dbGa)
				{
					dbGa.TotalKilled = value;
					DBSessions.SessionUpdate(dbGa);
				}
			}
		}

		/// <summary>
		/// Killed elites(total for account)
		/// </summary>
		public ulong ElitesKilled
		{
			get => GameAccount.DBGameAccount.ElitesKilled;
			set
			{
				var dbGa = GameAccount.DBGameAccount;
				lock (dbGa)
				{
					dbGa.ElitesKilled = value;
					DBSessions.SessionUpdate(dbGa);
				}
			}
		}

		/// <summary>
		/// Bounties completed(total for account)
		/// </summary>
		public int TotalBounties
		{
			get
			{
				if (IsHardcore)
				{
					return GameAccount.DBGameAccount.TotalBountiesHardcore;
				}
				else
				{
					return GameAccount.DBGameAccount.TotalBounties;
				}
			}
			set
			{
				var dbGa = GameAccount.DBGameAccount;
				lock (dbGa)
				{
					if (IsHardcore)
					{
						dbGa.TotalBountiesHardcore = value;
					}
					else
					{
						dbGa.TotalBounties = value;
					}

					DBSessions.SessionUpdate(dbGa);
				}
			}
		}

		/// <summary>
		/// Nephalem and Greater Rifts completed (total for account)
		/// </summary>
		public int TotalRifts
		{
			get => IsHardcore ? GameAccount.DBGameAccount.TotalRiftsHardcore : GameAccount.DBGameAccount.TotalRifts;
			set
			{
				var dbGa = GameAccount.DBGameAccount;
				lock (dbGa)
				{
					if (IsHardcore)
						dbGa.TotalRiftsHardcore = value;
					else
						dbGa.TotalRifts = value;
					DBSessions.SessionUpdate(dbGa);
				}
			}
		}

		/// <summary>
		/// KDR kills(seasonal)
		/// </summary>
		public int SeasonalKills
		{
			get => DbToon.Kills;
			set
			{
				var dbToon = DbToon;
				lock (dbToon)
				{
					dbToon.Kills = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// Total collected Gold(total for account)
		/// </summary>
		public ulong CollectedGold
		{
			get => IsHardcore ? GameAccount.DBGameAccount.HardTotalGold : GameAccount.DBGameAccount.TotalGold;
			set
			{
				var dbGAcc = GameAccount.DBGameAccount;
				lock (dbGAcc)
				{
					if (IsHardcore)
					{
						dbGAcc.HardTotalGold = value;
					}
					else
					{
						dbGAcc.TotalGold = value;
					}

					DBSessions.SessionUpdate(dbGAcc);
				}
			}
		}

		/// <summary>
		/// Total collected Gold(season)
		/// </summary>
		public int CollectedGoldSeasonal
		{
			get => DbToon.GoldGained;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.GoldGained = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// Total time played for toon.
		/// </summary>
		public int TimePlayed
		{
			get => DbToon.TimePlayed;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.TimePlayed = value;
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		/// <summary>
		/// Last login time for toon.
		/// </summary>
		public uint LoginTime { get; set; }

		/// <summary>
		/// Database handler for this toon
		/// </summary>
		public GameDBSession DbSession { get; set; }

		/// <summary>
		/// Records the mode (0 campaign, 1 adventure) of the game the hero is in, in its settings; returns whether it
		/// changed. The client's Resume Game starts the hero in that mode, but the client never saves the mode itself:
		/// a hero with none resumed in the campaign, at Act V's first quest (its HighestUnlockedAct is 3000).
		/// </summary>
		public bool SetLastPlayedMode(uint mode)
		{
			lock (DbToon)
			{
				var settings = Settings;
				if (settings.HasLastPlayedMode && settings.LastPlayedMode == mode) return false;
				DbToon.Settings = settings.ToBuilder().SetLastPlayedMode(mode).Build().ToByteArray();
				return true;
			}
		}

		/// <summary>
		/// The client's settings for this hero, such as the game mode it was last played in.
		/// </summary>
		public D3.Client.ToonSettings Settings
		{
			get => DbToon.Settings is { Length: > 0 }
				? D3.Client.ToonSettings.ParseFrom(DbToon.Settings)
				: D3.Client.ToonSettings.DefaultInstance;
			set
			{
				lock (DbToon)
				{
					var dbToon = DbToon;
					dbToon.Settings = value.ToByteArray();
					DBSessions.SessionUpdate(dbToon);
				}
			}
		}

		public void ResetCampaignProgress()
		{
			var dbToon = DbToon;
			lock (dbToon)
			{
				using var session = Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				using var transaction = session.BeginTransaction();
				var persisted = session.Get<DBToon>(PersistentID, NHibernate.LockMode.Upgrade);
				var campaignHistory = session.QueryOver<DBQuestHistory>()
					.Where(h => h.DBToon.Id == PersistentID)
					.WhereRestrictionOn(h => h.QuestId).IsIn(_allQuests)
					.List();
				foreach (var quest in campaignHistory)
					session.Delete(quest);

				persisted.CurrentAct = 0;
				persisted.CurrentQuestId = 87700;
				persisted.CurrentQuestStepId = -1;
				persisted.CampaignResetCount++;
				persisted.Settings = Settings.ToBuilder().SetLastPlayedMode(0).Build().ToByteArray();
				session.Update(persisted);
				transaction.Commit();

				dbToon.CurrentAct = persisted.CurrentAct;
				dbToon.CurrentQuestId = persisted.CurrentQuestId;
				dbToon.CurrentQuestStepId = persisted.CurrentQuestStepId;
				dbToon.CampaignResetCount = persisted.CampaignResetCount;
				dbToon.Settings = persisted.Settings;
			}
		}

		/// <summary>
		/// The campaign quest the client shows in Game Settings and resumes a campaign game at. A hero saved by an
		/// adventure game before that stopped carries the open-world quest (312429), which is no campaign quest: the
		/// client then printed "!!Missing!! - 312430". Such a save starts the campaign at The Fallen Star.
		/// </summary>
		public int CampaignQuest => _allQuests.Contains(DbToon.CurrentQuestId) ? DbToon.CurrentQuestId : 87700;
		public int CampaignQuestStep => _allQuests.Contains(DbToon.CurrentQuestId) ? DbToon.CurrentQuestStepId : -1;

		private IEnumerable<DBQuestHistory> ReadCampaignHistory() =>
			DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == PersistentID)
				.Where(h => _allQuests.Contains(h.QuestId));

		private static int HighestCampaignAct(IEnumerable<DBQuestHistory> history)
		{
			var completedQuests = history.Where(h => h.isCompleted).Select(h => h.QuestId).ToHashSet();
			if (completedQuests.Contains(114901)) return 400;
			if (completedQuests.Contains(101758)) return 300;
			if (completedQuests.Contains(57339)) return 200;
			if (completedQuests.Contains(136656)) return 100;
			return 0;
		}

		/// <summary>
		/// Toon digest.
		/// </summary>

		public void Rename(string newName)
		{
			_heroName = newName;
			_flags &= ~ToonFlags.NeedRename;
			lock (DbToon)
			{
				var dbToon = DbToon;
				dbToon.Name = newName;
				dbToon.Flags &= ~ToonFlags.NeedRename;
				DBSessions.SessionUpdate(dbToon);
			}
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroNameField);
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroFlagsField);
			GameAccount.NotifyUpdate();
		}

		public void RebirthToSeason(int season)
		{
			IsSeasoned = true;
			lock (DbToon)
			{
				var dbToon = DbToon;
				dbToon.isSeasoned = true;
				dbToon.CreatedSeason = season;
				dbToon.Level = 1;
				dbToon.Experience = 280;
				dbToon.CurrentAct = 0;
				dbToon.CurrentQuestId = 87700;
				dbToon.CurrentQuestStepId = -1;
				dbToon.CurrentDifficulty = 0;
				DBSessions.SessionUpdate(dbToon);
			}
			ResetGearForRebirth();
			StateChanged();
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroLevelField);
			GameAccount.NotifyUpdate();
		}

		/// <summary>
		/// A reborn hero starts the season like a new one: everything it carried (equipment, backpack, hireling
		/// gear) is dropped and the class starter gear is given back. The shared stash belongs to the account
		/// (no toon) and stays.
		/// </summary>
		private void ResetGearForRebirth()
		{
			foreach (var item in DBSessions.SessionQueryWhere<DBInventory>(inv => inv.DBToon.Id == PersistentID).ToList())
				DBSessions.SessionDelete(item);
			ToonManager.CreateStartEquipment(this, IsHardcore);
		}

		public D3.Hero.Digest Digest
		{
			get
			{
				var dbToon = DbToon;
				if (IsHardcore) dbToon.Flags |= ToonFlags.Hardcore;
				//var isSeason = Convert.ToUInt16(isSeassoned);

				var digest = D3.Hero.Digest.CreateBuilder().SetVersion(905)
					.SetHeroId(D3EntityId)
					.SetHeroName(Name)
					.SetGbidClass((int)ClassId)
					.SetLevel(Level)
					//deprecated //.SetAltLevel(dbToon.ParagonLevel)
					.SetPlayerFlags((uint)dbToon.Flags) // + isSeason)
					.SetSeasonCreated((uint)SeasonCreated)

					.SetVisualEquipment(HeroVisualEquipmentField.Value)
					.SetLastPlayedAct(dbToon.CurrentAct)
					.SetHighestUnlockedAct(3000)
					//deprecated //.SetLastPlayedDifficulty(dbToon.CurrentDifficulty)

					//deprecated //.SetHighestCompletedDifficulty(0)
					.SetHighestSoloRiftCompleted((uint)dbToon.HighestSoloRift)
					.SetLastPlayedQuest(CampaignQuest)
					.SetLastPlayedQuestStep(CampaignQuestStep)
					.SetTimePlayed((uint)dbToon.TimePlayed);

				if (dbToon.CampaignResetCount > 0)
				{
					var history = ReadCampaignHistory().ToList();
					digest.SetHighestUnlockedAct(HighestCampaignAct(history));
					foreach (var entry in history)
					{
						var quest = D3.Hero.QuestHistoryEntry.CreateBuilder().SetSnoQuest(entry.QuestId);
						if (!entry.isCompleted)
							quest.SetHighestPlayedQuestStep(entry.QuestStep);
						digest.AddQuestHistory(quest);
					}
				}
				else if (!IsHardcore)
				{
					// Every campaign quest is listed as completed so any act can be picked, except the hero's
					// current quest: the client derives its resume point (Resume Game, ResumeFromSave) from this
					// history, and with all of it completed a fresh hero resumes at Act V's first quest.
					foreach (var quest in _allQuests)
					{
						if (quest == CampaignQuest) continue;
						digest.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetSnoQuest(quest));
					}
					digest.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetSnoQuest(CampaignQuest)
						.SetHighestPlayedQuestStep(CampaignQuestStep));
				}
				else
				{
					var dbQuests = DBSessions.SessionQueryWhere<DBQuestHistory>(dbi => dbi.DBToon.Id == PersistentID);
#if DEBUG
					digest
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(87700))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72095))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72221))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72061))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(117779))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72738))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72738))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(73236))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72546))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(72801))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(136656))
						//2 act
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(80322))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(93396))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(74128))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(57331))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(78264))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(78266))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(57335))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(57337))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(121792))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(57339))
						//3 act
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(93595))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(93684))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(93697))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(203595))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(101756))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(101750))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(101758))
						//4 act
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(112498))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(113910))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(114795))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(114901))
						//5 act
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(251355))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(284683))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(285098))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(257120))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(263851))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(273790))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(269552))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
							.SetSnoQuest(273408))
						;
#else
										foreach (var inv in dbQuests)
										{
											// load quests
											var quest = D3.Hero.QuestHistoryEntry.CreateBuilder()
													.SetSnoQuest(inv.QuestId);
													//deprecated //.SetDifficulty(inv.Difficulty);
												if (inv.isCompleted != true)
													quest.SetHighestPlayedQuestStep(inv.QuestStep);
											digest.AddQuestHistory(quest);
										}
					digest
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0).SetSnoQuest(80322))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0).SetSnoQuest(93595))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0).SetSnoQuest(112498))
						.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0).SetSnoQuest(251355));
#endif
				}

				return digest.Build();
			}
		}

		//*/
		/// <summary>
		/// Hero Profile.
		/// </summary>
		public D3.Profile.HeroProfile Profile
		{
			get
			{
				var itemList = D3.Items.ItemList.CreateBuilder();
				var heroInventoryItems =
					DBSessions.SessionQueryWhere<DBInventory>(dbi => dbi.DBToon.Id == PersistentID).ToImmutableArray();
				//*
				foreach (var invItem in heroInventoryItems)
				{
					if (invItem.EquipmentSlot is 0 or 15) continue;
					var item = D3.Items.SavedItem.CreateBuilder()
						.SetId(D3.OnlineService.ItemId.CreateBuilder().SetIdLow(0)
							.SetIdHigh(0x3C000002517A293 + invItem.Id))
						.SetHirelingClass(0)
						.SetItemSlot(272 + invItem.EquipmentSlot * 16)
						.SetOwnerEntityId(D3EntityId)
						.SetSquareIndex(0)
						.SetUsedSocketCount(0);

					var generator = D3.Items.Generator.CreateBuilder()
						.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(invItem.GbId).SetGameBalanceType(2))
						.SetStackSize(0)
						.SetDyeType((uint)invItem.DyeType)
						.SetFlags((uint)((invItem.Version == 1 ||
						                  GameServer.GSSystem.ItemsSystem.ItemGenerator.IsCrafted(invItem.Attributes))
							? 2147483647
							: 10633))
						.SetSeed((uint)GameServer.GSSystem.ItemsSystem.ItemGenerator.GetSeed(invItem.Attributes))
						.SetTransmogGbid(invItem.TransmogGBID)
						.SetDurability(509);
					if (invItem.RareItemName != null)
						generator.SetRareItemName(D3.Items.RareItemName.ParseFrom(invItem.RareItemName));
					List<string> affixes = invItem.Affixes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
						.ToList();
					//if (affixes.Count() > 3 ) generator.SetFlags(10633);
					generator.SetItemQualityLevel(invItem.Quality);
					foreach (string affix in affixes)
					{
						Int32.TryParse(affix, out var result);
						generator.AddBaseAffixes(result);
					}

					#region gems

					if (invItem.FirstGem != -1)
						generator.AddContents(D3.Items.EmbeddedGenerator.CreateBuilder()
							.SetId(D3.OnlineService.ItemId.CreateBuilder().SetIdLow(0)
								.SetIdHigh(0x3C000002517A293 + (ulong)invItem.Id))
							.SetGenerator(D3.Items.Generator.CreateBuilder()
								.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(invItem.FirstGem)
									.SetGameBalanceType(2))
								.SetFlags(2147483647)
								.SetSeed(0)
								.SetDurability(509)
								.SetStackSize(0)
							)
						);

					if (invItem.SecondGem != -1)
						generator.AddContents(D3.Items.EmbeddedGenerator.CreateBuilder()
							.SetId(D3.OnlineService.ItemId.CreateBuilder().SetIdLow(0)
								.SetIdHigh(0x3C000002517A293 + (ulong)invItem.Id))
							.SetGenerator(D3.Items.Generator.CreateBuilder()
								.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(invItem.SecondGem)
									.SetGameBalanceType(2))
								.SetFlags(2147483647)
								.SetSeed(0)
								.SetDurability(509)
								.SetStackSize(0)
							)
						);

					if (invItem.ThirdGem != -1)
						generator.AddContents(D3.Items.EmbeddedGenerator.CreateBuilder()
							.SetId(D3.OnlineService.ItemId.CreateBuilder().SetIdLow(0)
								.SetIdHigh(0x3C000002517A293 + (ulong)invItem.Id))
							.SetGenerator(D3.Items.Generator.CreateBuilder()
								.SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(invItem.ThirdGem)
									.SetGameBalanceType(2))
								.SetFlags(2147483647)
								.SetSeed(0)
								.SetDurability(509)
								.SetStackSize(0)
							)
						);

					#endregion

					item.SetGenerator(generator);
					itemList.AddItems(item.Build());
				}

				//*/
				var dbToon = DbToon;
				// "str;dex;int;vit;armor;damage[;toughness;recovery]", written by Player.SaveStats; older rows lack the last two.
				string[] stats = (dbToon.Stats ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
				float Stat(int i) => i < stats.Length && float.TryParse(stats[i], System.Globalization.NumberStyles.Float,
					System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f;
				var profile = D3.Profile.HeroProfile.CreateBuilder()
					.SetHardcore(IsHardcore)
					//deprecated //.SetLife(0)
					.SetHeroId(D3EntityId)
					//deprecated //.SetHighestDifficulty(0)
					.SetHighestLevel(dbToon.Level)
					//.SetMonstersKilled(111)
					//.SetGoldCollected(999)
					.SetToughness(MathF.Round(Stat(6))) // the profile truncates, the sheet rounds
					.SetMonstersKilled((ulong)Math.Max(0, dbToon.Kills))
					.SetElitesKilled((ulong)Math.Max(0, dbToon.ElitesKilled))
					.SetHealing(MathF.Round(Stat(7)))
					.SetCreateTime(0)
					.SetStrength((uint)Stat(0))
					.SetDexterity((uint)Stat(1))
					.SetIntelligence((uint)Stat(2))
					.SetVitality((uint)Stat(3))
					//deprecated //.SetArmor((uint)Stat(4))
					.SetDps(Stat(5))
					//.SetResistArcane(106)
					//.SetResistFire(107)
					//.SetResistLightning(108)
					//.SetResistPoison(109)
					//.SetResistCold(110)
					//.SetResistPoison(111)
					.SetEquipment(itemList);
				if (Dead)
				{
					profile.SetDeathTime(dbToon.TimeDeadHarcode > 0 ? (uint)dbToon.TimeDeadHarcode : 1476016727U)
						.SetSnoKillLocation(71150)
						.SetKillerInfo(D3.Profile.KillerInfo.CreateBuilder().SetSnoKiller(6031).SetRarity(4));
				}
				if (DbActiveSkills != null)
				{
					var dbActiveSkills = DbActiveSkills;
					var skills = new[]
					{
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill0)
							.SetRuneType(dbActiveSkills.Rune0).Build(),
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill1)
							.SetRuneType(dbActiveSkills.Rune1).Build(),
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill2)
							.SetRuneType(dbActiveSkills.Rune2).Build(),
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill3)
							.SetRuneType(dbActiveSkills.Rune3).Build(),
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill4)
							.SetRuneType(dbActiveSkills.Rune4).Build(),
						D3.Profile.SkillWithRune.CreateBuilder()
							.SetSkill(dbActiveSkills.Skill5)
							.SetRuneType(dbActiveSkills.Rune5).Build()
					};
					var passives = new[]
					{
						dbActiveSkills.Passive0, dbActiveSkills.Passive1, dbActiveSkills.Passive2,
						dbActiveSkills.Passive3
					};
					profile.SetSnoActiveSkills(D3.Profile.SkillsWithRunes.CreateBuilder().AddRangeRunes(skills));
					profile.SetSnoTraits(D3.Profile.PassiveSkills.CreateBuilder().AddRangeSnoTraits(passives));

				}

				profile.SetLegendaryPowers(D3.Profile.LegendaryPowers.CreateBuilder()
						.AddGbidLegendaryPowers(-1)
						.AddGbidLegendaryPowers(-1)
						.AddGbidLegendaryPowers(-1)
					)
					.SetPvpDamage(0)
					.SetPvpWins(0)
					.SetPvpGlory(0)
					.SetPvpTakedowns(0)
					;
				return profile.Build();
			}
		}

		public bool IsSelected
		{
			get
			{
				if (!GameAccount.IsOnline) return false;
				if (GameAccount.CurrentToon != null)
					return GameAccount.CurrentToon == this;
				return false;
			}
		}

		public int ClassId =>
			Class switch
			{
				ToonClass.Barbarian => 0x4FB91EE2,
				ToonClass.Crusader => unchecked((int)0xBE27DC19),
				ToonClass.DemonHunter => unchecked((int)0xC88B9649),
				ToonClass.Monk => 0x3DAC15,
				ToonClass.WitchDoctor => 0x343C22A,
				ToonClass.Wizard => 0x1D4681B1,
				ToonClass.Necromancer => unchecked((int)0x8D4D94ED),
				_ => 0x0
			};

		// Used for Conversations
		public int VoiceClassId =>
			Class switch
			{
				ToonClass.DemonHunter => 0,
				ToonClass.Barbarian => 1,
				ToonClass.Wizard => 2,
				ToonClass.WitchDoctor => 3,
				ToonClass.Monk => 4,
				ToonClass.Crusader => 5,
				ToonClass.Necromancer => 6,
				_ => 0
			};

		public int Gender => (int)(Flags & ToonFlags.Female);

		#region c-tor and setfields

		public readonly Core.MPQ.FileFormats.GameBalance.HeroTable HeroTable;

		private readonly Dictionary<int, int> _visualToSlotMapping = new() { { 1, 0 }, { 2, 1 }, { 7, 2 }, { 5, 3 }, { 4, 4 }, { 3, 5 }, { 8, 6 }, { 9, 7 } };

		public static readonly Core.MPQ.FileFormats.GameBalance HeroData =
			(Core.MPQ.FileFormats.GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19740].Data;

		public Toon(DBToon dbToon, GameDBSession dbSession = null)
			: base(dbToon.Id)
		{
			D3EntityId = D3.OnlineService.EntityId.CreateBuilder().SetIdHigh((ulong)EntityIdHelper.HighIdType.ToonId)
				.SetIdLow(PersistentID).Build();
			_heroName = dbToon.Name;
			_flags = dbToon.Flags;
			GameAccountId = dbToon.DBGameAccount.Id;
			_toonClass = dbToon.Class;

			DbToon = dbToon;
			this.DbSession = dbSession;
			IsHardcore = dbToon.isHardcore;
			IsSeasoned = dbToon.isSeasoned;
			HeroTable = HeroData.Heros.Find(item => item.Name == Class.ToString());
		}

		#endregion

		public void LevelUp()
		{
			Level++;
			GameAccount.ChangedFields.SetIntPresenceFieldValue(HeroLevelField);
			if (Level == 70) GameAccount.ChangedFields.SetIntPresenceFieldValue(HighestUnlockedDifficulty);
		}

		public void ParagonLevelUp()
		{
			ParagonLevel++;
			GameAccount.ChangedFields.SetIntPresenceFieldValue(HeroParagonLevelField);
			GameAccount.NotifyUpdate();
		}

		private readonly List<int> _allQuests = new()
		{
			87700, 72095, 72221, 72061, 117779, 72738, 73236, 72546, 72801, 136656, 80322, 93396, 74128, 57331, 78264,
			78266, 57335, 57337, 121792, 57339, 93595, 93684, 93697, 203595, 101756, 101750, 101758, 112498, 113910,
			114795, 114901, 251355, 284683, 285098, 257120, 263851, 273790, 269552, 273408
		};

		public void UnlockAllQuests()
		{
			var questList = DBSessions.SessionQueryWhere<DBQuestHistory>(qh => qh.DBToon.Id == PersistentID);

			foreach (var quest in _allQuests)
			{
				if (questList.All(qh => qh.QuestId != quest))
				{
					var questHistory = new DBQuestHistory
					{
						DBToon = DbToon,
						QuestId = quest,
						QuestStep = -1,
						isCompleted = true
					};
					DBSessions.SessionSave(questHistory);
				}
				else
				{
					var questHistory = questList.First(qh => qh.QuestId == quest);
					questHistory.isCompleted = true;
					DBSessions.SessionUpdate(questHistory);
				}
			}
		}

		public void StateChanged()
		{
			_levelChanged = true;
			ParagonLevelChanged = true;
			VisualEquipmentChanged = true;
		}

		#region Notifications

		//hero class generated
		//D3,Hero,1,0 -> D3.Hero.GbidClass: Hero Class
		//D3,Hero,2,0 -> D3.Hero.Level: Hero's current level
		//D3,Hero,3,0 -> D3.Hero.VisualEquipment: VisualEquipment
		//D3,Hero,4,0 -> D3.Hero.PlayerFlags: Hero's flags
		//D3,Hero,5,0 -> ?D3.Hero.NameText: Hero's Name
		//D3,Hero,6,0 -> Int64 - HighestUnlockedAct
		//D3,Hero,7,0 -> Int64 - HighestUnlockedDifficulty
		//D3,Hero,8,0 -> Int64 - ParagonLevel

		public override List<bgs.protocol.presence.v1.FieldOperation> GetSubscriptionNotifications()
		{
			return new List<bgs.protocol.presence.v1.FieldOperation>
			{
				HeroClassField.GetFieldOperation(),
				HeroLevelField.GetFieldOperation(),
				HeroParagonLevelField.GetFieldOperation(),
				HeroVisualEquipmentField.GetFieldOperation(),
				HeroFlagsField.GetFieldOperation(),
				HeroNameField.GetFieldOperation(),
				HighestUnlockedAct.GetFieldOperation(),
				HighestUnlockedDifficulty.GetFieldOperation()
			};
		}

		#endregion

		public static ToonClass GetClassById(int classId) =>
			classId switch
			{
				0x4FB91EE2 => ToonClass.Barbarian,
				unchecked((int)0xBE27DC19) => ToonClass.Crusader,
				unchecked((int)0xC88B9649) => ToonClass.DemonHunter,
				0x003DAC15 => ToonClass.Monk,
				0x0343C22A => ToonClass.WitchDoctor,
				0x1D4681B1 => ToonClass.Wizard,
				unchecked((int)0x8D4D94ED) => ToonClass.Necromancer,
				_ => ToonClass.Barbarian
			};

		public override string ToString()
		{
			return $"{{ Toon: {Name} [lowId: {D3EntityId.IdLow}] }}";
		}

	}

	#region Definitions and Enums

	//Order is important as actor voices and saved data is based on enum index
	public enum ToonClass // : uint
	{
		Barbarian, // = 0x4FB91EE2,
		Monk, //= 0x3DAC15,
		DemonHunter, // = 0xC88B9649,
		WitchDoctor, // = 0x343C22A,
		Wizard, // = 0x1D4681B1
		Crusader, // = 0xBE27DC19
		Necromancer,
		Unknown
	}

	[Flags]
	public enum ToonFlags : uint
	{
		Male = 0x00,
		Hardcore = 0x01,
		Female = 0x02,
		Fallen = 0x08,
		NeedRename = 0x20000000,

		// TODO: These two need to be figured out still.. /plash
		//Unknown1 = 0x20,
		Unknown2 = 0x40,
		Unknown3 = 0x80000,
		Unknown4 = 0x2000000,
		AllUnknowns = Unknown2 | Unknown3 | Unknown4
	}

	#endregion
}