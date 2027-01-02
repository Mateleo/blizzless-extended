﻿using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.Objects;
using NHibernate.Criterion;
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
				Change(row => row.Cosmetic1 = value);
			}
		}

		public int Cosmetic2
		{
			get => DbToon.Cosmetic2;
			set
			{
				Change(row => row.Cosmetic2 = value);
			}
		}

		public int Cosmetic3
		{
			get => DbToon.Cosmetic3;
			set
			{
				Change(row => row.Cosmetic3 = value);
			}
		}

		public int Cosmetic4
		{
			get => DbToon.Cosmetic4;
			set
			{
				Change(row => row.Cosmetic4 = value);
			}
		}

		#endregion

		public DBToon DbToon
		{
			get;
			set;
		}

		private DBToon CachedDbToon { get; set; }

		// Queues the row. Waits for the database only when the account is not in a game.
		private void Change(Action<DBToon> edit)
		{
			DbWriteQueue.Write write;
			lock (DbToon)
			{
				edit(DbToon);
				write = DbWriteQueue.Update(DbToon);
			}
			if (!GameAccount.IsRowHeld) write.Wait();
		}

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
		private int _equipmentVersion = 1;
		private int _loadedEquipmentVersion;

		// Loading records the version it started from, so a change made while the query runs is still a change afterwards.
		public bool VisualEquipmentChanged
		{
			get => Volatile.Read(ref _loadedEquipmentVersion) != Volatile.Read(ref _equipmentVersion);
			set
			{
				if (value) Interlocked.Increment(ref _equipmentVersion);
				else Volatile.Write(ref _loadedEquipmentVersion, Volatile.Read(ref _equipmentVersion));
			}
		}

		// One query, however many heroes there are.
		public static void LoadVisualEquipment(IEnumerable<Toon> toons)
		{
			var changed = toons.Where(t => t.VisualEquipmentChanged)
				.Select(t => (Toon: t, Version: Volatile.Read(ref t._equipmentVersion))).ToList();
			if (changed.Count == 0) return;
			var ids = changed.Select(c => c.Toon.PersistentID).ToArray();
			var worn = DBSessions.SessionQueryWhere<DBInventory>(inv =>
					inv.DBToon.Id.IsIn(ids) && inv.EquipmentSlot > 0 && inv.EquipmentSlot < 15 && inv.ForSale == false)
				.OrderBy(inv => inv.Id).ToLookup(inv => inv.DBToon.Id);
			foreach (var (toon, version) in changed)
			{
				toon._visualEquipment = toon.BuildVisualEquipment(worn[toon.PersistentID]);
				Volatile.Write(ref toon._loadedEquipmentVersion, version);
			}
		}

		public ByteStringPresenceField<D3.Hero.VisualEquipment> HeroVisualEquipmentField
		{
			get
			{
				if (VisualEquipmentChanged) LoadVisualEquipment(new[] { this });
				return new ByteStringPresenceField<D3.Hero.VisualEquipment>(FieldKeyHelper.Program.D3,
					FieldKeyHelper.OriginatingClass.Hero, 3, 0, _visualEquipment);
			}
		}

		private D3.Hero.VisualEquipment BuildVisualEquipment(IEnumerable<DBInventory> visibleEquipment)
		{
			var visualItems = new[]
			{
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
				D3.Hero.VisualItem.CreateBuilder().SetEffectLevel(0).Build(),
			};
			var cosmeticItems = new[]
			{
				D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic1).Build(),
				D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic2).Build(),
				D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic3).Build(),
				D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(Cosmetic4).Build(),
			};
			foreach (var inv in visibleEquipment)
			{
				var slot = inv.EquipmentSlot;
				if (!_visualToSlotMapping.ContainsKey(slot))
					continue;
				slot = _visualToSlotMapping[slot];
				visualItems[slot] = D3.Hero.VisualItem.CreateBuilder()
					.SetGbid(inv.TransmogGBID == -1 ? inv.GbId : inv.TransmogGBID)
					.SetDyeType(inv.DyeType)
					.SetEffectLevel(0)
					.Build();
			}

			return D3.Hero.VisualEquipment.CreateBuilder().AddRangeVisualItem(visualItems)
				.AddRangeCosmeticItem(cosmeticItems).Build();
		}

		public IntPresenceField HighestUnlockedDifficulty => new IntPresenceField(FieldKeyHelper.Program.D3,
			FieldKeyHelper.OriginatingClass.Hero, 7, 0, Level >= 70 ? 19 : 9);

		public D3.OnlineService.EntityId D3EntityId { get; private set; }

		public bool Deleted
		{
			get => DbToon.Deleted;
			set
			{
				Change(row => row.Deleted = value);
			}
		}

		public bool IsSeasoned { get; set; }

		public int SeasonCreated
		{
			get => DbToon.CreatedSeason;
			set
			{
				Change(row => row.CreatedSeason = value);
			}
		}

		public bool StoneOfPortal
		{
			get => DbToon.StoneOfPortal;
			set
			{
				Change(row => row.StoneOfPortal = value);
			}
		}

		// The menu topics (TalkMenuGossip) the hero has heard, as little-endian SNOs. Rows from before it was stored are null.
		public byte[] HeardTopics
		{
			get => DbToon.HeardTopics ?? Array.Empty<byte>();
			set => Change(row => row.HeardTopics = value);
		}

		public bool Dead
		{
			get => DbToon.Dead;
			set
			{
				Change(row => row.Dead = value);
			}
		}

		public bool Archieved
		{
			get => DbToon.Archieved;
			set
			{
				Change(row => row.Archieved = value);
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

		public ToonHandleHelper ToonHandle { get; private set; }

		public string Name
		{
			get =>
				_heroName;
			set
			{
				_heroName = value;
				Change(row => row.Name = value);

				HeroNameField.Value = value;
			}
		}

		private string _heroName = "";

		public ulong GameAccountId = 0;

		public GameAccount GameAccount
		{
			get => GameAccountManager.GetAccountByPersistentID(GameAccountId);
			set
			{
				GameAccountId = value.PersistentID;
				Change(row => row.DBGameAccount = value.DBGameAccount);
			}
		}

		private ToonClass _toonClass = ToonClass.Unknown;

		public ToonClass Class
		{
			get => _toonClass;
			private set
			{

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
						HeroClassField.Value = 0x8D4D94ED;
						break;
					default:
						HeroClassField.Value = 0x0;
						break;
				}
			}
		}

		public ToonFlags Flags
		{
			get => _flags;
			set
			{
				_flags = value;
				Change(row => row.Flags = value);
			}
		}

		private ToonFlags _flags;

		private byte _cachedLevel = 0;
		private bool _levelChanged = true;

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
				_cachedLevel = value;
				Change(row => row.Level = value);
			}
		}

		private int _cachedParagonLevel = 0;
		public bool ParagonLevelChanged = true;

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
				_cachedParagonLevel = value;
				GameAccount.Change(row =>
				{
					if (IsHardcore)
						row.ParagonLevelHardcore = value;
					else
						row.ParagonLevel = value;
				});
				// A hero that is not loaded yet reads the level when it is.
				foreach (var sibling in ToonManager.LoadedToonsOf(GameAccountId))
					if (sibling != this && sibling.IsHardcore == IsHardcore)
						sibling.ParagonLevelChanged = true;
			}
		}

		public long ExperienceNext
		{
			get => (Level >= 70 ? ParagonExperienceNext : DbToon.Experience);
			set
			{
				if (Level >= 70)
					ParagonExperienceNext = value;
				else
				{
					Change(row => row.Experience = value);
				}
			}
		}

		public long ParagonExperienceNext
		{
			get => (IsHardcore ? GameAccount.DBGameAccount.ExperienceHardcore : GameAccount.DBGameAccount.Experience);
			set
			{
				GameAccount.Change(row =>
				{
					if (IsHardcore)
						row.ExperienceHardcore = value;
					else
						row.Experience = value;
				});
			}
		}

		public int CurrentAct
		{
			get => DbToon.CurrentAct;
			set
			{
				Change(row => row.CurrentAct = value);
			}
		}

		public int CurrentQuestId
		{
			get => DbToon.CurrentQuestId;
			set
			{
				Change(row => row.CurrentQuestId = value);
			}
		}

		public int PvERating
		{
			get => DbToon.PvERating;
			set
			{
				Change(row => row.PvERating = value);
			}
		}

		public int CurrentQuestStepId
		{
			get => DbToon.CurrentQuestStepId;
			set
			{
				Change(row => row.CurrentQuestStepId = value);
			}
		}

		public int CurrentDifficulty
		{
			get => DbToon.CurrentDifficulty;
			set
			{
				Change(row => row.CurrentDifficulty = value);
			}
		}

		public ulong TotalKilled
		{
			get => GameAccount.DBGameAccount.TotalKilled;
			set
			{
				GameAccount.Change(row => row.TotalKilled = value);
			}
		}

		public ulong ElitesKilled
		{
			get => GameAccount.DBGameAccount.ElitesKilled;
			set
			{
				GameAccount.Change(row => row.ElitesKilled = value);
			}
		}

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
				GameAccount.Change(row =>
				{
					if (IsHardcore)
						row.TotalBountiesHardcore = value;
					else
						row.TotalBounties = value;
				});
			}
		}

		public int TotalRifts
		{
			get => IsHardcore ? GameAccount.DBGameAccount.TotalRiftsHardcore : GameAccount.DBGameAccount.TotalRifts;
			set
			{
				GameAccount.Change(row =>
				{
					if (IsHardcore)
						row.TotalRiftsHardcore = value;
					else
						row.TotalRifts = value;
				});
			}
		}

		public int SeasonalKills
		{
			get => DbToon.Kills;
			set
			{
				Change(row => row.Kills = value);
			}
		}

		public ulong CollectedGold
		{
			get => IsHardcore ? GameAccount.DBGameAccount.HardTotalGold : GameAccount.DBGameAccount.TotalGold;
			set
			{
				GameAccount.Change(row =>
				{
					if (IsHardcore)
						row.HardTotalGold = value;
					else
						row.TotalGold = value;
				});
			}
		}

		public int CollectedGoldSeasonal
		{
			get => DbToon.GoldGained;
			set
			{
				Change(row => row.GoldGained = value);
			}
		}

		public int TimePlayed
		{
			get => DbToon.TimePlayed;
			set
			{
				Change(row => row.TimePlayed = value);
			}
		}

		public uint LoginTime { get; set; }

		public GameDBSession DbSession { get; set; }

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

		public D3.Client.ToonSettings Settings
		{
			get => DbToon.Settings is { Length: > 0 }
				? D3.Client.ToonSettings.ParseFrom(DbToon.Settings)
				: D3.Client.ToonSettings.DefaultInstance;
			set
			{
				Change(row => row.Settings = value.ToByteArray());
			}
		}

		private const int AdventureMode = 312429;

		public void ResetCampaignProgress()
		{
			var dbToon = DbToon;
			lock (dbToon)
			{
				DbWriteQueue.Flush();
				using var session = Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
				using var transaction = session.BeginTransaction();
				var persisted = session.Get<DBToon>(PersistentID, NHibernate.LockMode.Upgrade);
				// The client warns that "all quest rewards and first time boss kill rewards will be reset" (string list 333334,
				// ResetQuestWarningTitleDescription), so what events already paid goes too: a hero earns the first rewards again.
				var history = session.QueryOver<DBQuestHistory>()
					.Where(h => h.DBToon.Id == PersistentID && h.QuestId != AdventureMode)
					.List();
				foreach (var quest in history)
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

		// Adventure Mode is act 3000. With it off, the menus show a hero who was last there where their campaign stands.
		private static bool AdventureModeOn => D3_GameServer.GameModsConfig.Instance.AdventureMode.Enabled;
		public int LastPlayedAct => DbToon.CurrentAct != 3000 || AdventureModeOn ? DbToon.CurrentAct : _allQuests.IndexOf(CampaignQuest) switch
		{
			< 10 => 0,
			< 20 => 100,
			< 27 => 200,
			< 31 => 300,
			_ => 400
		};

		// With Adventure Mode off, a request for it resumes the campaign instead. The client itself locks the mode only
		// for accounts without the expansion.
		public D3.OnlineService.GameCreateParams AllowedGame(D3.OnlineService.GameCreateParams request)
		{
			const int campaignOrAdventure = 1;
			if (AdventureModeOn || request.GameType != campaignOrAdventure || !request.HasCampaignOrAdventureMode) return request;
			lock (DbToon)
			{
				if (DbToon.CurrentAct == 3000)
				{
					DbToon.CurrentAct = LastPlayedAct;
					if (!_allQuests.Contains(DbToon.CurrentQuestId))
					{
						DbToon.CurrentQuestId = CampaignQuest;
						DbToon.CurrentQuestStepId = -1;
					}
				}
				if (request.CampaignOrAdventureMode.Act != 3000) return request;
				return request.ToBuilder().SetCampaignOrAdventureMode(request.CampaignOrAdventureMode.ToBuilder()
					.SetAct(DbToon.CurrentAct)
					.SetSnoQuest(DbToon.CurrentQuestId)
					.SetQuestStepId(DbToon.CurrentQuestStepId)
					.SetResumeFromSaveHeroId(D3EntityId)).Build();
			}
		}

		public int CampaignQuest => _allQuests.Contains(DbToon.CurrentQuestId) ? DbToon.CurrentQuestId : 87700;
		public int CampaignQuestStep => _allQuests.Contains(DbToon.CurrentQuestId) ? MenuStep(DbToon.CurrentQuestId, DbToon.CurrentQuestStepId) : -1;

		// The quest menu has a title only for checkpoints: any other step shows "!!Missing!! - 72222:Step43BNetTitle"
		// (#244). Resuming a game still starts at the exact saved step. The data lists the steps in the order they are played.
		private static int MenuStep(int quest, int step)
		{
			if (!MPQStorage.Data.Assets[SNOGroup.Quest].TryGetValue(quest, out var asset)) return -1;
			var steps = ((Core.MPQ.FileFormats.Quest)asset.Data).QuestSteps;
			var at = steps.FindIndex(s => s.ID == step);
			return steps.Take(at + 1).LastOrDefault(s => s.IsCheckpoint)?.ID ?? -1;
		}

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

		public void Rename(string newName)
		{
			_heroName = newName;
			_flags &= ~ToonFlags.NeedRename;
			Change(row =>
			{
				row.Name = newName;
				row.Flags &= ~ToonFlags.NeedRename;
			});
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroNameField);
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroFlagsField);
			GameAccount.NotifyUpdate();
		}

		public void RebirthToSeason(int season)
		{
			IsSeasoned = true;
			Change(row =>
			{
				row.isSeasoned = true;
				row.CreatedSeason = season;
				row.Level = 1;
				row.Experience = 280;
				row.CurrentAct = 0;
				row.CurrentQuestId = 87700;
				row.CurrentQuestStepId = -1;
				row.CurrentDifficulty = 0;
			});
			ResetGearForRebirth();
			StateChanged();
			GameAccount.ChangedFields.SetPresenceFieldValue(HeroLevelField);
			GameAccount.NotifyUpdate();
		}

		private void ResetGearForRebirth()
		{
			foreach (var item in DBSessions.SessionQueryWhere<DBInventory>(inv => inv.DBToon.Id == PersistentID).ToList())
				DBSessions.SessionDelete(item);
			ToonManager.CreateStartEquipment(this, IsHardcore);
		}

		public D3.Hero.Digest Digest => BuildDigest(null);

		// Reads what the digests of these heroes need, in two queries at most, and returns what builds each one.
		public static Func<Toon, D3.Hero.Digest> LoadDigests(IReadOnlyCollection<Toon> toons)
		{
			LoadVisualEquipment(toons);
			var ids = toons.Where(t => t.IsHardcore || t.DbToon.CampaignResetCount > 0).Select(t => t.PersistentID).ToArray();
			if (ids.Length == 0) return t => t.Digest;
			var history = DBSessions.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id.IsIn(ids))
				.OrderBy(h => h.Id).ToLookup(h => h.DBToon.Id);
			var loaded = ids.ToHashSet();
			return t => t.BuildDigest(loaded.Contains(t.PersistentID)
				? history[t.PersistentID].Where(h => t._allQuests.Contains(h.QuestId)).ToList()
				: null);
		}

		private D3.Hero.Digest BuildDigest(IReadOnlyList<DBQuestHistory> campaignHistory)
		{
			var dbToon = DbToon;
			if (IsHardcore) dbToon.Flags |= ToonFlags.Hardcore;

			var digest = D3.Hero.Digest.CreateBuilder().SetVersion(905)
				.SetHeroId(D3EntityId)
				.SetHeroName(Name)
				.SetGbidClass((int)ClassId)
				.SetLevel(Level)
				.SetPlayerFlags((uint)dbToon.Flags)
				.SetSeasonCreated((uint)SeasonCreated)

				.SetVisualEquipment(HeroVisualEquipmentField.Value)
				.SetLastPlayedAct(LastPlayedAct)
				.SetHighestUnlockedAct(3000)

				.SetHighestSoloRiftCompleted((uint)dbToon.HighestSoloRift)
				.SetLastPlayedQuest(CampaignQuest)
				.SetLastPlayedQuestStep(CampaignQuestStep)
				.SetTimePlayed((uint)dbToon.TimePlayed);

			if (dbToon.CampaignResetCount > 0)
			{
				var history = campaignHistory ?? ReadCampaignHistory().ToList();
				digest.SetHighestUnlockedAct(HighestCampaignAct(history));
				foreach (var entry in history)
				{
					var quest = D3.Hero.QuestHistoryEntry.CreateBuilder().SetSnoQuest(entry.QuestId);
					if (!entry.isCompleted)
						quest.SetHighestPlayedQuestStep(MenuStep(entry.QuestId, entry.QuestStep));
					digest.AddQuestHistory(quest);
				}
			}
			else if (!IsHardcore)
			{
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
				var dbQuests = campaignHistory ?? ReadCampaignHistory();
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
					.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
						.SetSnoQuest(112498))
					.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
						.SetSnoQuest(113910))
					.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
						.SetSnoQuest(114795))
					.AddQuestHistory(D3.Hero.QuestHistoryEntry.CreateBuilder().SetDifficultyDeprecated(0)
						.SetSnoQuest(114901))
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
										var quest = D3.Hero.QuestHistoryEntry.CreateBuilder()
												.SetSnoQuest(inv.QuestId);
											if (inv.isCompleted != true)
												quest.SetHighestPlayedQuestStep(MenuStep(inv.QuestId, inv.QuestStep));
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

		public D3.Profile.HeroProfile Profile
		{
			get
			{
				var itemList = D3.Items.ItemList.CreateBuilder();
				var heroInventoryItems =
					DBSessions.SessionQueryWhere<DBInventory>(dbi => dbi.DBToon.Id == PersistentID).ToImmutableArray();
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

				var dbToon = DbToon;
				string[] stats = (dbToon.Stats ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
				float Stat(int i) => i < stats.Length && float.TryParse(stats[i], System.Globalization.NumberStyles.Float,
					System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f;
				var profile = D3.Profile.HeroProfile.CreateBuilder()
					.SetHardcore(IsHardcore)
					.SetHeroId(D3EntityId)
					.SetHighestLevel(dbToon.Level)
					.SetToughness(MathF.Round(Stat(6)))
					.SetMonstersKilled((ulong)Math.Max(0, dbToon.Kills))
					.SetElitesKilled((ulong)Math.Max(0, dbToon.ElitesKilled))
					.SetHealing(MathF.Round(Stat(7)))
					.SetCreateTime(0)
					.SetStrength((uint)Stat(0))
					.SetDexterity((uint)Stat(1))
					.SetIntelligence((uint)Stat(2))
					.SetVitality((uint)Stat(3))
					.SetDps(Stat(5))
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

		public static Core.MPQ.FileFormats.GameBalance HeroData =>
			(Core.MPQ.FileFormats.GameBalance)(MPQStorage.Data ?? throw new Exception("MPQ archives not found...")).Assets[SNOGroup.GameBalance][19740].Data;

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

	public enum ToonClass
	{
		Barbarian,
		Monk,
		DemonHunter,
		WitchDoctor,
		Wizard,
		Crusader,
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

		Unknown2 = 0x40,
		Unknown3 = 0x80000,
		Unknown4 = 0x2000000,
		AllUnknowns = Unknown2 | Unknown3 | Unknown4
	}

	#endregion
}
