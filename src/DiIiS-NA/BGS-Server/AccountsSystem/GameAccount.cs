using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using bgs.protocol.presence.v1;
using D3.Account;
using D3.Achievements;
using D3.Client;
using D3.OnlineService;
using D3.PartyMessage;
using D3.Profile;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.LoginServer.Base;
using DiIiS_NA.LoginServer.Battle;
using DiIiS_NA.LoginServer.ChannelSystem;
using DiIiS_NA.LoginServer.GuildSystem;
using DiIiS_NA.LoginServer.Helpers;
using DiIiS_NA.LoginServer.Objects;
using DiIiS_NA.LoginServer.Toons;
using Google.ProtocolBuffers;
using NHibernate.Mapping;

namespace DiIiS_NA.LoginServer.AccountsSystem;

public class GameAccount : PersistentRPCObject
{
    internal readonly object DbLock = new();

    private readonly HashSet<object> _rowHolders = new(ReferenceEqualityComparer.Instance);
    private DBGameAccount _row;

    // From joining a game until leaving it, the account's row is kept here: the game thread reads it without a query and its
    // changes are queued. Outside a game every read fetches the row, as other programs may change it then.
    public void HoldRow(object holder)
    {
        lock (DbLock)
        {
            _row ??= DBSessions.SessionGet<DBGameAccount>(PersistentID);
            _rowHolders.Add(holder);
        }
    }

    public void ReleaseRow(object holder)
    {
        lock (DbLock)
            if (_rowHolders.Remove(holder) && _rowHolders.Count == 0)
                _row = null;
    }

    public bool IsRowHeld => Volatile.Read(ref _row) != null;

    // The only way to change the row: a copy written past it would undo, or be undone by, what is queued. Waits for the
    // database only outside a game. A change that cannot be stored throws and leaves the row as it was.
    public void Change(Action<DBGameAccount> edit)
    {
        DbWriteQueue.Write write;
        bool held;
        lock (DbLock)
        {
            held = _row != null;
            var row = DBGameAccount;
            var before = DbWriteQueue.Copy(row);
            try
            {
                edit(row);
                write = DbWriteQueue.Update(row);
            }
            catch
            {
                DbWriteQueue.Restore(row, before);
                throw;
            }
        }
        if (!held) write.Wait();
    }

    // Gold and blood shards picked up since the last save. The balance follows the account's selected hero, the total the hero played.
    public void BankCollected(int gold, int bloodShards, bool hardcoreHero)
    {
        var hardcore = CurrentToon.IsHardcore;
        Change(row =>
        {
            if (hardcore)
            {
                row.HardcoreGold += (ulong)gold;
                row.HardcoreBloodShards += bloodShards;
                row.HardTotalBloodShards += bloodShards;
            }
            else
            {
                row.Gold += (ulong)gold;
                row.BloodShards += bloodShards;
                row.TotalBloodShards += bloodShards;
            }
            if (hardcoreHero) row.HardTotalGold += (ulong)gold;
            else row.TotalGold += (ulong)gold;
        });
    }

    public void AddGold(int amount)
    {
        var hardcore = CurrentToon.IsHardcore;
        Change(row =>
        {
            if (hardcore) row.HardcoreGold += (ulong)amount;
            else row.Gold += (ulong)amount;
        });
    }

    TSource GetField<TSource>(Func<DBGameAccount, TSource> execute) => execute(DBGameAccount);

    void SetField(Action<DBGameAccount> execute, [CallerMemberName] string methodName = "")
    {
        Change(execute);
        #if DEBUG
        if (methodName.StartsWith("set_"))
            methodName = methodName.Substring(4);
        Logger.MethodTrace($"Updated SQL fields for {PersistentID}", methodName);
        #endif
    }

    private Account _owner;

    public Account Owner
    {
        get => _owner ??= AccountManager.GetAccountByPersistentID(AccountId);
        set
        {
            Change(row => row.DBAccount = value.DBAccount);
        }
    }

    public ulong AccountId = 0;

    // To read, or to refer to from another row. It is changed only by Change.
    public DBGameAccount DBGameAccount => Volatile.Read(ref _row) ?? DBSessions.SessionGet<DBGameAccount>(PersistentID);

    public EntityId D3GameAccountId =>
        EntityId.CreateBuilder().SetIdHigh(BnetEntityId.High).SetIdLow(PersistentID).Build();

    public ByteStringPresenceField<BannerConfiguration> BannerConfigurationField => new(FieldKeyHelper.Program.D3,
        FieldKeyHelper.OriginatingClass.GameAccount, 1, 0, BannerConfiguration);

    // The client reads D3 GameAccount field 2 as D3.OnlineService.HeroId { hero_id = 1 }. An EntityId puts
    // id_high (0 for heroes) in field 1, so party leaders saw hero 0 and never re-joined a member to their game (#123).
    public ByteStringPresenceField<D3.OnlineService.HeroId> LastPlayedHeroIdField =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.GameAccount, 2, 0)
        {
            Value = LastPlayedHeroIdMessage
        };

    public D3.OnlineService.HeroId LastPlayedHeroIdMessage =>
        D3.OnlineService.HeroId.CreateBuilder().SetHeroId_(LastPlayedHeroId.IdLow).Build();

    public IntPresenceField ActivityField => new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.GameAccount,
        3, 0, CurrentActivity);

    public ByteStringPresenceField<D3.Guild.GuildSummary> ClanIdField =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.GameAccount, 7, 0)
        {
            Value = Clan.Summary
        };

    public StringPresenceField GameVersionField =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.GameAccount, 11, 0,
            "2.7.4.84161");

    public EntityId LastPlayedHeroId =>
        CurrentToon == null
            ? Toons.Count > 0 ? Toons.First().D3EntityId : AccountHasNoToons
            : CurrentToon.D3EntityId;

    public ByteStringPresenceField<bgs.protocol.channel.v1.ChannelId> PartyIdField =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party, 1, 0)
        {
            Value = PartyChannelId
        };

    public bgs.protocol.channel.v1.ChannelId PartyChannelId
    {
        get =>
            LoggedInClient is { CurrentChannel: { } }
                ? bgs.protocol.channel.v1.ChannelId.CreateBuilder()
                    .SetType(0)
                    .SetId((uint)LoggedInClient.CurrentChannel.D3EntityId.IdLow)
                    .SetHost(bgs.protocol.ProcessId.CreateBuilder().SetLabel(1).SetEpoch(0))
                    .Build()
                : null;
        set
        {
            if (value != null)
                LoggedInClient.CurrentChannel = ChannelManager.GetChannelByChannelId(value);
        }
    }

    public EntityId PartyId
    {
        get => LoggedInClient is { CurrentChannel: { } } ? LoggedInClient.CurrentChannel.D3EntityId : null;
        set
        {
            if (value != null)
                LoggedInClient.CurrentChannel = ChannelManager.GetChannelByEntityId(value);
        }
    }

    public IntPresenceField JoinPermissionField
        = new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party, 2, 0);

    // D3 GameSession presence (group 5) describes the game this account is in. A party member outside the
    // leader's game reads the leader's fields 1-4 to decide whether Resume Game can rejoin it (#123):
    // 1 difficulty (handicap level), 2 act, 3 game type, 4 a non-zero game id. The client sets field 5 (private).
    private static IntPresenceField GameSessionField(uint field, long value) =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.GameSession, field, 0, value);

    private List<IntPresenceField> GameSessionFields()
    {
        var game = CurrentGameSession;
        var p = game?.GameCreateParams;
        return new List<IntPresenceField>
        {
            GameSessionField(1, p?.CampaignOrAdventureMode.HandicapLevel ?? -1),
            GameSessionField(2, p?.CampaignOrAdventureMode.Act ?? -1),
            GameSessionField(3, p?.GameType ?? -1),
            GameSessionField(4, game != null ? (long)game.DynamicId : 0)
        };
    }

    public GamesSystem.GameDescriptor CurrentGameSession { get; private set; }

    public void EnterGameSession(GamesSystem.GameDescriptor game)
    {
        CurrentGameSession = game;
        ScreenStatus = ScreenStatus.CreateBuilder().SetScreen(0).SetStatus(0).Build();
        UpdateGameSessionPresence();
    }

    public void LeaveGameSession(ulong gameId)
    {
        if (CurrentGameSession == null || CurrentGameSession.DynamicId != gameId) return;
        CurrentGameSession = null;
        ScreenStatus = ScreenStatus.CreateBuilder().SetScreen(1).SetStatus(0).Build();
        UpdateGameSessionPresence();
    }

    private void UpdateGameSessionPresence()
    {
        foreach (var field in GameSessionFields())
            ChangedFields.SetPresenceFieldValue(field);
        NotifyUpdate();
    }

    public FourCCPresenceField ProgramField
        = new(FieldKeyHelper.Program.BNet, FieldKeyHelper.OriginatingClass.GameAccount, 3, 0);

    public StringPresenceField CallToArmsField => new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party,
        3, 0, Owner.BattleTagName);

    public StringPresenceField BattleTagField => new(FieldKeyHelper.Program.BNet,
        FieldKeyHelper.OriginatingClass.GameAccount, 5, 0, Owner.BattleTagRaw);

    public StringPresenceField GameAccountNameField => new(FieldKeyHelper.Program.BNet,
        FieldKeyHelper.OriginatingClass.GameAccount, 6, 0, Owner.BnetEntityId.Low.ToString() + "#1");

    public EntityIdPresenceField OwnerIdField
    {
        get
        {
            var val = new EntityIdPresenceField(FieldKeyHelper.Program.BNet,
                FieldKeyHelper.OriginatingClass.GameAccount, 7, 0);
            val.Value = Owner.BnetEntityId;
            return val;
        }
    }

    public BoolPresenceField GameAccountStatusField =
        new(FieldKeyHelper.Program.BNet, FieldKeyHelper.OriginatingClass.GameAccount, 1, 0, false);

    public int _currentActivity = 0;

    public int CurrentActivity
    {
        get => _currentActivity;
        set
        {
            _currentActivity = value;
            ChangedFields.SetPresenceFieldValue(ActivityField);
        }
    }

    public IntPresenceField LastOnlineField => new(FieldKeyHelper.Program.BNet,
        FieldKeyHelper.OriginatingClass.GameAccount, 4, 0, (long)_lastOnline);

    private readonly ulong _lastOnline = 1;

    public FieldKeyHelper.Program Program;

    public BannerConfiguration BannerConfiguration
    {
        get
        {
            if (_bannerConfiguration != null)
                return _bannerConfiguration;
            return LoadOrCreateBanner(DBGameAccount.Banner);
        }
        set
        {
            _bannerConfiguration = value;
            lock (DbLock)
            {
                SetField(x=>x.Banner = value.ToByteArray());
            }

            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);
        }
    }

    private BannerConfiguration LoadOrCreateBanner(byte[] storedBanner)
    {
        if (storedBanner is { Length: > 0 })
        {
            _bannerConfiguration = BannerConfiguration.ParseFrom(storedBanner);
            return _bannerConfiguration;
        }

        var defaultBanner = BannerConfiguration.CreateBuilder()
            .SetBannerShape(189701627)
            .SetSigilMain(1494901005)
            .SetSigilAccent(3399297034)
            .SetPatternColor(1797588777)
            .SetBackgroundColor(1797588777)
            .SetSigilColor(2045456409)
            .SetSigilPlacement(1015980604)
            .SetPattern(4173846786)
            .SetUseSigilVariant(true)
            .Build();

        lock (DbLock)
        {
            SetField(x => x.Banner = defaultBanner.ToByteArray());
        }

        _bannerConfiguration = defaultBanner;
        return _bannerConfiguration;
    }

    private BannerConfiguration _bannerConfiguration;

    private ScreenStatus _screenStatus = ScreenStatus.CreateBuilder().SetScreen(1).SetStatus(0).Build();

    public ScreenStatus ScreenStatus
    {
        get => _screenStatus;
        set
        {
            _screenStatus = value;
            JoinPermissionField.Value = value.Screen;
            ChangedFields.SetPresenceFieldValue(JoinPermissionField);
        }
    }

    public string CurrentAHCurrency
    {
        get => CurrentToon.IsHardcore ? "D3_GOLD_HC" : "D3_GOLD";
        set { }
    }

    public Toon CurrentToon
    {
        get
        {
            if (_currentToonId == 0) return null;
            var toon = ToonManager.GetToonByLowId(_currentToonId);
            if (toon == null || toon.Deleted || toon.Archieved) return null;
            return toon;
        }
        set
        {
            if (value == null)
            {
                _currentToonId = 0;
                lock (DbLock)
                {
                    SetField(x => x.LastPlayedHero = null);
                }
                ChangedFields.SetPresenceFieldValue(LastPlayedHeroIdField);
                return;
            }
            if (value.GameAccount.PersistentID != PersistentID) return;
            _currentToonId = value.PersistentID;
            lock (DbLock)
            {
                SetField(x=>x.LastPlayedHero = value.DbToon);
            }

            ChangedFields.SetPresenceFieldValue(LastPlayedHeroIdField);
            ChangedFields.SetPresenceFieldValue(value.HeroClassField);
            ChangedFields.SetPresenceFieldValue(value.HeroLevelField);
            ChangedFields.SetPresenceFieldValue(value.HeroParagonLevelField);
            ChangedFields.SetPresenceFieldValue(value.HeroVisualEquipmentField);
            ChangedFields.SetPresenceFieldValue(value.HeroFlagsField);
            ChangedFields.SetPresenceFieldValue(value.HeroNameField);
            ChangedFields.SetPresenceFieldValue(value.HighestUnlockedAct);
            ChangedFields.SetPresenceFieldValue(value.HighestUnlockedDifficulty);
        }
    }

    private ulong _currentToonId = 0;

    public ulong Gold
    {
        get => CurrentToon.IsHardcore ? GetField(s => s.HardcoreGold) : GetField(s => s.Gold);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardcoreGold = value;
                    else
                        update.Gold = value;
                });
            }
        }
    }

    public int BloodShards
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardcoreBloodShards) : GetField(x=>x.BloodShards);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardcoreBloodShards = value;
                    else
                        update.BloodShards = value;
                });
            }
        }
    }

    public int TotalBloodShards
    {
        get
        {
            return CurrentToon.IsHardcore ? GetField(x=>x.HardTotalBloodShards) : GetField(x=>x.TotalBloodShards);
        }
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardTotalBloodShards = value;
                    else
                        update.TotalBloodShards = value;
                });
            }
        }
    }

    public int StashSize
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardcoreStashSize) : GetField(x=>x.StashSize);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardcoreStashSize = value;
                    else
                        update.StashSize = value;
                });
            }
        }
    }
    public int SeasonStashSize
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardSeasonStashSize) : GetField(x=>x.SeasonStashSize);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardSeasonStashSize = value;
                    else
                        update.SeasonStashSize = value;
                });
            }
        }
    }
    public ulong PvPTotalKilled
    {
        get => CurrentToon.IsHardcore ? DBGameAccount.HardPvPTotalKilled : DBGameAccount.PvPTotalKilled;
        set
        {
            lock (DbLock)
            {
                if (CurrentToon.IsHardcore)
                    DBGameAccount.HardPvPTotalKilled = value;
                else
                    DBGameAccount.PvPTotalKilled = value;
            }
        }
    }
    public ulong PvPTotalWins
    {
        get => CurrentToon.IsHardcore ? DBGameAccount.HardPvPTotalWins : DBGameAccount.PvPTotalWins;
        set
        {
            lock (DbLock)
            {
                if (CurrentToon.IsHardcore)
                    DBGameAccount.HardPvPTotalWins = value;
                else
                    DBGameAccount.PvPTotalWins = value;
            }
        }
    }
    public ulong PvPTotalGold
    {
        get
        {
            if (CurrentToon.IsHardcore) return DBGameAccount.HardPvPTotalGold;

            return DBGameAccount.PvPTotalGold;
        }
        set
        {
            lock (DbLock)
            {
                if (CurrentToon.IsHardcore)
                    DBGameAccount.HardPvPTotalGold = value;
                else
                    DBGameAccount.PvPTotalGold = value;
            }
        }
    }
    public int AltarNodes
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardAltarNodes) : GetField(x=>x.AltarNodes);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardAltarNodes = value;
                    else
                        update.AltarNodes = value;
                });
            }
        }
    }

    public int CraftItem1
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardCraftItem1) : GetField(x=>x.CraftItem1);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardCraftItem1 = value;
                    else
                        update.CraftItem1 = value;
                });
            }
        }
    }

    public int CraftItem2
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardCraftItem2) : GetField(x=>x.CraftItem2);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardCraftItem2 = value;
                    else
                        update.CraftItem2 = value;
                });
            }
        }
    }

    public int CraftItem3
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardCraftItem3) : GetField(x=>x.CraftItem3);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardCraftItem3 = value;
                    else
                        update.CraftItem3 = value;
                });
            }
        }
    }

    public int CraftItem4
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardCraftItem4) : GetField(x=>x.CraftItem4);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardCraftItem4 = value;
                    else
                        update.CraftItem4 = value;
                });
            }
        }
    }

    public int CraftItem5
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardCraftItem5) : GetField(x=>x.CraftItem5);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardCraftItem5 = value;
                    else
                        update.CraftItem5 = value;
                });
            }
        }
    }

    public int BigPortalKey
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardBigPortalKey) : GetField(x=>x.BigPortalKey);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardBigPortalKey = value;
                    else
                        update.BigPortalKey = value;
                });
            }
        }
    }

    public int PrimordialAshes
    {
        get => CurrentToon.IsHardcore ? GetField(x => x.HardPrimordialAshes) : GetField(x => x.PrimordialAshes);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardPrimordialAshes = value;
                    else
                        update.PrimordialAshes = value;
                });
            }
        }
    }

    public int LeorikKey
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardLeorikKey) : GetField(x=>x.LeorikKey);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardLeorikKey = value;
                    else
                        update.LeorikKey = value;
                });
            }
        }
    }

    public int VialofPutridness
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardVialofPutridness) : GetField(x=>x.VialofPutridness);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardVialofPutridness = value;
                    else
                        update.VialofPutridness = value;
                });
            }
        }
    }

    public int IdolofTerror
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardIdolofTerror) : GetField(x=>x.IdolofTerror);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardIdolofTerror = value;
                    else
                        update.IdolofTerror = value;
                });
            }
        }
    }

    public int HeartofFright
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHeartofFright) : GetField(x=>x.HeartofFright);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHeartofFright = value;
                    else
                        update.HeartofFright = value;
                });
            }
        }
    }

    public int HoradricA1Res
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHoradricA1) : GetField(x=>x.HoradricA1);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHoradricA1 = value;
                    else
                        update.HoradricA1 = value;
                });
            }
        }
    }

    public int HoradricA2Res
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHoradricA2) : GetField(x=>x.HoradricA2);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHoradricA2 = value;
                    else
                        update.HoradricA2 = value;
                });
            }
        }
    }

    public int HoradricA3Res
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHoradricA3) : GetField(x=>x.HoradricA3);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHoradricA3 = value;
                    else
                        update.HoradricA3 = value;
                });
            }
        }
    }

    public int HoradricA4Res
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHoradricA4) : GetField(x=>x.HoradricA4);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHoradricA4 = value;
                    else
                        update.HoradricA4 = value;
                });
            }
        }
    }

    public int HoradricA5Res
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardHoradricA5) : GetField(x=>x.HoradricA5);
        set
        {
            lock (DbLock)
            {
                SetField(update =>
                {
                    if (CurrentToon.IsHardcore)
                        update.HardHoradricA5 = value;
                    else
                        update.HoradricA5 = value;
                });
            }
        }
    }

    public Guild Clan => GuildManager.GetClans().FirstOrDefault(g => g.HasMember(this));

    public ImmutableArray<Guild> Communities => GuildManager.GetCommunities().Where(g => g.HasMember(this)).ToImmutableArray();

    public List<D3.Guild.InviteInfo> GuildInvites = new();

    public GameAccountSettings Settings
    {
        get
        {
            GameAccountSettings res = null;
            if (DBGameAccount.UISettings == null || DBGameAccount.UISettings.Length < 1)
            {
                res = GameAccountSettings.CreateBuilder()
                    .SetRmtPreferredCurrency("USD")
                    .SetRmtLastUsedCurrency("D3_GOLD")
                    .AddAutoJoinChannelsDeprecated("D3_GeneralChat")
                    .Build();

                lock (DbLock)
                {
                    SetField(x => x.UISettings = res.ToByteArray());
                }
            }
            else
            {
                res = GameAccountSettings.ParseFrom(DBGameAccount.UISettings);
            }

            return res;
        }
        set
        {
            lock (DbLock)
            {
                SetField(x => x.UISettings = value.ToByteArray());
            }

            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);
        }
    }

    public Preferences Preferences
    {
        get
        {
            Preferences res = null;
            if (DBGameAccount.UIPrefs == null || DBGameAccount.UIPrefs.Length < 1)
            {
                res = Preferences.CreateBuilder()
                    .SetVersion(43)
                    .Build();

                lock (DbLock)
                {
                    SetField(x => x.UIPrefs = res.ToByteArray());
                }
            }
            else
            {
                res = Preferences.ParseFrom(DBGameAccount.UIPrefs);
            }

            return res;
        }
        set
        {
            lock (DbLock)
            {
                SetField(x => x.UIPrefs = value.ToByteArray());
            }

            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);
        }
    }

    public AwayStatusFlag AwayStatus { get; private set; }

    private List<AchievementUpdateRecord> _achievements = null;
    private List<CriteriaUpdateRecord> _criteria = null;

    private readonly object _achievementsLoadLock = new();

    public List<AchievementUpdateRecord> Achievements
    {
        get
        {
            var achievements = _achievements;
            if (achievements != null) return achievements;
            lock (_achievementsLoadLock)
            {
                if (_achievements == null) SetField();
                return _achievements;
            }
        }
        set => _achievements = value;
    }

    public List<CriteriaUpdateRecord> AchievementCriteria
    {
        get
        {
            var criteria = _criteria;
            if (criteria != null) return criteria;
            lock (_achievementsLoadLock)
            {
                if (_criteria == null) SetField();
                return _criteria;
            }
        }
        set => _criteria = value;
    }

    // Records go into a new list: the profile snapshot and the game thread enumerate these lists without a lock while
    // achievement tasks record on other threads (#207).

    public void Record(params AchievementUpdateRecord[] records)
    {
        var ids = records.Select(r => r.AchievementId).ToHashSet();
        lock (_achievementsLoadLock)
            Achievements = Achievements.Where(a => !ids.Contains(a.AchievementId)).Concat(records).ToList();
    }

    public void Record(CriteriaUpdateRecord record)
    {
        lock (_achievementsLoadLock)
            AchievementCriteria = AchievementCriteria.Where(c => c.CriteriaId32AndFlags8 != record.CriteriaId32AndFlags8).Append(record).ToList();
    }

    public byte[] SeenTutorials
    {
        get => GetField(x => x.SeenTutorials) ?? System.Array.Empty<byte>();
        set
        {
            lock (DbLock)
            {
                SetField(x => x.SeenTutorials = value ?? System.Array.Empty<byte>());
            }
        }
    }

    private static ClassInfo GetClassInfo(IEnumerable<DBToon> toons, ToonClass className)
    {
        uint playtime = 0;
        uint highestLevel = 0;
        foreach (var toon in toons.Where(t => t.Class == className && !t.ChallengeHero))
        {
            playtime += (uint)toon.TimePlayed;
            if (highestLevel < toon.Level) highestLevel = toon.Level;
        }

        return ClassInfo.CreateBuilder()
            .SetPlaytime(playtime)
            .SetHighestLevel(highestLevel)
            .Build();
    }

    public bool InviteToGuild(Guild guild, GameAccount inviter)
    {
        if (guild.IsClan && Clan != null)
            return false;
        var invite = D3.Guild.InviteInfo.CreateBuilder()
            .SetGuildId(guild.PersistentId)
            .SetGuildName(guild.Name)
            .SetInviterId(inviter.PersistentID)
            .SetCategory(guild.Category)
            .SetInviteType(inviter.PersistentID == PersistentID ? 1U : 0U)
            .SetExpireTime(3600);
        if (guild.IsClan) invite.SetGuildTag(guild.Prefix);
        GuildInvites.Add(invite.Build());

        var update = D3.Notification.GuildInvitesListUpdate.CreateBuilder();
        update.SetIsRemoved(false).SetGuildId(guild.PersistentId).SetInvite(invite);

        var notification = bgs.protocol.notification.v1.Notification.CreateBuilder();
        notification.SetSenderId(bgs.protocol.EntityId.CreateBuilder().SetHigh(0UL).SetLow(0UL));
        notification.SetTargetAccountId(Owner.BnetEntityId);
        notification.SetTargetId(BnetEntityId);
        notification.SetType("D3.NotificationMessage");
        notification.AddAttribute(bgs.protocol.Attribute.CreateBuilder()
            .SetName("D3.NotificationMessage.MessageId").SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(0)));
        notification.AddAttribute(bgs.protocol.Attribute.CreateBuilder()
            .SetName("D3.NotificationMessage.Payload")
            .SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(update.Build().ToByteString())));

        if (LoggedInClient != null)
        {
            LoggedInClient.MakeRpc((lid) =>
                bgs.protocol.notification.v1.NotificationListener.CreateStub(LoggedInClient).OnNotificationReceived(
                    new HandlerController()
                    {
                        ListenerId = lid
                    }, notification.Build(), callback => { }));
        }
        return true;
    }

    public AccountProfile Profile
    {
        get
        {
            var dbGAcc = DBGameAccount;
            var toons = DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id == PersistentID);
            var hardcoreLevels = toons.Where(t => t.isHardcore).Select(t => (uint)t.Level);
            var fallenCount = (uint)toons.Count(t => t.isHardcore && t.Dead && t.Archieved && !t.Deleted);
            var heroes = toons.Where(t => !t.Deleted && !t.Archieved).Select(t => ToonManager.GetToonByLowId(t.Id)).ToList();
            Toon.LoadVisualEquipment(heroes);
            var profile = AccountProfile.CreateBuilder()
                .SetParagonLevel((uint)dbGAcc.ParagonLevel)
                .SetDeprecatedBestLadderParagonLevel((uint)dbGAcc.ParagonLevel)
                .SetParagonLevelHardcore((uint)dbGAcc.ParagonLevelHardcore)
                .SetBloodShardsCollected((uint)dbGAcc.TotalBloodShards)
                .SetSeasonId(1)
                .AddSeasons(1)
                .SetNumFallenHeroes(fallenCount)
                .SetBountiesCompleted((uint)dbGAcc.TotalBounties)
                .SetLootRunsCompleted((uint)dbGAcc.TotalRifts)
                .SetPvpWins(0)
                .SetPvpTakedowns(0)
                .SetPvpDamage(0)
                .SetMonstersKilled(dbGAcc.TotalKilled)
                .SetElitesKilled(dbGAcc.ElitesKilled)
                .SetGoldCollected(dbGAcc.TotalGold)
                .SetHardcoreMonstersKilled(dbGAcc.HardTotalKilled)
                .SetHighestHardcoreLevel(hardcoreLevels.DefaultIfEmpty().Max())
                .SetClassBarbarian(GetClassInfo(toons, ToonClass.Barbarian))
                .SetClassCrusader(GetClassInfo(toons, ToonClass.Crusader))
                .SetClassDemonhunter(GetClassInfo(toons, ToonClass.DemonHunter))
                .SetClassMonk(GetClassInfo(toons, ToonClass.Monk))
                .SetClassWitchdoctor(GetClassInfo(toons, ToonClass.WitchDoctor))
                .SetClassWizard(GetClassInfo(toons, ToonClass.Wizard))
                .SetClassNecromancer(GetClassInfo(toons, ToonClass.Necromancer));

            if (dbGAcc.BossProgress is { Length: >= 5 })
            {
                if (dbGAcc.BossProgress[0] != 0xff) profile.SetHighestBossDifficulty1(dbGAcc.BossProgress[0]);
                if (dbGAcc.BossProgress[1] != 0xff) profile.SetHighestBossDifficulty2(dbGAcc.BossProgress[1]);
                if (dbGAcc.BossProgress[2] != 0xff) profile.SetHighestBossDifficulty3(dbGAcc.BossProgress[2]);
                if (dbGAcc.BossProgress[3] != 0xff) profile.SetHighestBossDifficulty4(dbGAcc.BossProgress[3]);
                if (dbGAcc.BossProgress[4] != 0xff) profile.SetHighestBossDifficulty5(dbGAcc.BossProgress[4]);
            }
            foreach (var hero in heroes)
                profile.AddHeroes(HeroMiniProfile.CreateBuilder()
                    .SetHeroName(hero.Name)
                    .SetHeroGbidClass((int)hero.ClassId)
                    .SetHeroFlags((uint)hero.Flags)
                    .SetHeroId((uint)hero.D3EntityId.IdLow)
                    .SetHeroLevel(hero.Level)
                    .SetHeroVisualEquipment(hero.HeroVisualEquipmentField.Value)
                );

            return profile.Build();
        }
    }

    public static readonly EntityId AccountHasNoToons =
        EntityId.CreateBuilder().SetIdHigh(0).SetIdLow(0).Build();

    public int Platinum
    {
        get
        {
            if (CurrentToon != null && CurrentToon.IsHardcore) return GetField<int>(x => x.HardPlatinum);
            return GetField<int>(x => x.Platinum);
        }
        set
        {
            lock (DbLock)
            {
                if (CurrentToon != null && CurrentToon.IsHardcore)
                    SetField(x => x.HardPlatinum = value);
                else
                    SetField(x => x.Platinum = value);
            }
        }
    }

    public List<Toon> Toons => ToonManager.GetToonsForGameAccount(this);

    public GameAccount(DBGameAccount dbGameAccount,
        List<Core.Storage.AccountDataBase.Entities.DBAchievements> achs = null)
        : this(
            dbGameAccount.Id,
            dbGameAccount.DBAccount?.Id ?? 0,
            dbGameAccount.LastPlayedHero?.Id ?? 0,
            dbGameAccount.LastOnline,
            dbGameAccount.Banner)
    {
    }

    internal GameAccount(ulong id, ulong accountId, ulong currentToonId, ulong lastOnline, byte[] storedBanner)
        : base(id)
    {
        AccountId = accountId;
        _currentToonId = currentToonId;
        _lastOnline = lastOnline;
        LoadOrCreateBanner(storedBanner);

        const ulong gameAccountHigh =
            (ulong)EntityIdHelper.HighIdType.GameAccountId + 0x0100004433;

        BnetEntityId = bgs.protocol.EntityId.CreateBuilder().SetHigh(gameAccountHigh).SetLow(PersistentID).Build();
        ProgramField.Value = "D3";
    }

    private void SetField()
    {
        var achievements = new List<AchievementUpdateRecord>();
        var criteriaRecords = new List<CriteriaUpdateRecord>();

        var achs = DBSessions
            .SessionQueryWhere<Core.Storage.AccountDataBase.Entities.DBAchievements>(dbi =>
                dbi.DBGameAccount.Id == PersistentID).ToList();
        foreach (var ach in achs)
            if (ach.AchievementId == 1)
            {
                var countOfTravels = (uint)GameServer.AchievementSystem.AchievementManager.UnserializeBytes(ach.Criteria)
                    .Count(criteria => criteria == 3367569);
                var previous = criteriaRecords.FirstOrDefault(c => c.CriteriaId32AndFlags8 == 3367569);
                if (previous != null && previous.Quantity32 >= countOfTravels) continue;
                if (previous != null) criteriaRecords.Remove(previous);
                criteriaRecords.Add(CriteriaUpdateRecord.CreateBuilder()
                    .SetCriteriaId32AndFlags8(3367569)
                    .SetQuantity32(countOfTravels)
                    .Build()
                );
            }
            else
            {
                if (ach.CompleteTime != -1)
                    achievements.Add(AchievementUpdateRecord.CreateBuilder()
                        .SetAchievementId(ach.AchievementId)
                        .SetCompletion(ach.CompleteTime)
                        .Build()
                    );

                if (GameServer.AchievementSystem.AchievementManager.UnserializeBytes(ach.Criteria).Count > 0 &&
                    ach.CompleteTime == -1)
                    foreach (var criteria in GameServer.AchievementSystem.AchievementManager.UnserializeBytes(
                                 ach.Criteria))
                        criteriaRecords.Add(CriteriaUpdateRecord.CreateBuilder()
                            .SetCriteriaId32AndFlags8(criteria)
                            .SetQuantity32(1)
                            .Build()
                        );

                if (ach.Quantity > 0 && ach.CompleteTime == -1)
                    criteriaRecords.Add(CriteriaUpdateRecord.CreateBuilder()
                        .SetCriteriaId32AndFlags8(
                            (uint)GameServer.AchievementSystem.AchievementManager.GetMainCriteria(ach.AchievementId))
                        .SetQuantity32((uint)ach.Quantity)
                        .Build()
                    );
            }

        _criteria = criteriaRecords;
        _achievements = achievements;
    }

    public bool IsOnline
    {
        get => LoggedInClient != null;
        set { }
    }

    private BattleClient _loggedInClient;

    private readonly Dictionary<ulong, Field> _richPresence = new();

    public BattleClient LoggedInClient
    {
        get => _loggedInClient;
        set
        {
            _loggedInClient = value;
            if (value == null)
            {
                lock (_richPresence) _richPresence.Clear();
                lock (_clientSetFields) _clientSetFields.Clear();
            }

            GameAccountStatusField.Value = IsOnline;

            var current_time = (ulong)DateTime.Now.ToExtendedEpoch();

            var dbAcc = Owner.DBAccount;

            ChangedFields.SetPresenceFieldValue(GameAccountStatusField);
            ChangedFields.SetPresenceFieldValue(LastOnlineField);
            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);

            try
            {
                NotifyUpdate();
            }
            catch
            {
            }
        }
    }

    public GameAccountFlags Flags
    {
        get => (GameAccountFlags)DBGameAccount.Flags | GameAccountFlags.HardcoreAdventureModeUnlocked;
        set
        {
            lock (DbLock)
            {
                SetField(x => x.Flags = (int)value);
            }
        }
    }

    // The account digest's completed_solo_rift: the 2.8.0 client keeps Challenge Rifts locked ("locked until you
    // have completed a solo greater rift") until it is set. Any hero with a solo Greater Rift cleared sets it.
    public bool HasCompletedSoloRift =>
        DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id == PersistentID && t.HighestSoloRift > 0).Any();

    public Digest Digest => BuildDigest(DBGameAccount, LastPlayedHeroId, HasCompletedSoloRift);

    internal Digest BuildDigest(DBGameAccount row, EntityId lastPlayedHero, bool completedSoloRift)
    {
        var builder = Digest.CreateBuilder().SetVersion(116)
                .SetBannerConfiguration(BannerConfiguration)
                .SetFlags((uint)114)
                .SetLastPlayedHeroId(lastPlayedHero)
                .SetRebirthsUsed(0)
                .SetStashTabsRewardedFromSeasons(1)
                .SetSeasonId(1)
                .SetCompletedSoloRift(completedSoloRift)
                .SetChallengeRiftAccountData(D3.ChallengeRifts.AccountData.CreateBuilder()
                    .SetLastChallengeRewardEarned((uint)row.ChallengeRewardEarned)
                    .SetLastChallengeTried((uint)row.ChallengeTried)
                )
                .AddAltLevels((uint)row.ParagonLevel)
            ;
        var clan = Clan;
        if (clan != null)
            builder.SetGuildId(clan.PersistentId);

        return builder.Build();
    }

    public uint AchievementPoints
    {
        get { return (uint)Achievements.Count(a => a.Completion != -1) * 10U; }
    }

    public bool IsLoggedIn { get; set; }

    #region Notifications

    public override void NotifyUpdate()
    {
        var operations = ChangedFields.GetChangedFieldList();
        ChangedFields.ClearChanged();
        UpdateSubscribers(Subscribers, operations);
    }

    public override List<FieldOperation> GetSubscriptionNotifications()
    {
        GameAccountStatusField.Value = IsOnline;

        var operationList = new List<FieldOperation>();

        operationList.Add(BannerConfigurationField.GetFieldOperation());
        if (LastPlayedHeroId != AccountHasNoToons)
        {
            operationList.Add(LastPlayedHeroIdField.GetFieldOperation());
            if (CurrentToon != null)
                operationList.AddRange(CurrentToon.GetSubscriptionNotifications());
        }

        operationList.Add(GameAccountStatusField.GetFieldOperation());
        operationList.Add(ProgramField.GetFieldOperation());
        operationList.Add(LastOnlineField.GetFieldOperation());
        operationList.Add(BattleTagField.GetFieldOperation());
        operationList.Add(GameAccountNameField.GetFieldOperation());
        operationList.Add(OwnerIdField.GetFieldOperation());
        if (Clan != null)
            operationList.Add(ClanIdField.GetFieldOperation());
        lock (_clientSetFields)
        {
            // The values this client set itself (license flags, version, ...): a friend who subscribes after
            // the login must get them too, or their client treats this account as a Starter Edition (#119).
            if (!_clientSetFields.ContainsKey(GameVersionField.GetFieldOperation().Field.Key))
                operationList.Add(GameVersionField.GetFieldOperation());
            operationList.AddRange(_clientSetFields.Values.Select(field =>
                FieldOperation.CreateBuilder().SetOperation(FieldOperation.Types.OperationType.SET).SetField(field).Build()));
        }
        operationList.Add(PartyIdField.GetFieldOperation());
        operationList.Add(JoinPermissionField.GetFieldOperation());
        operationList.Add(CallToArmsField.GetFieldOperation());
        operationList.Add(ActivityField.GetFieldOperation());
        operationList.AddRange(GameSessionFields().Select(field => field.GetFieldOperation()));
        lock (_richPresence)
            operationList.AddRange(_richPresence.Values.Select(field =>
                FieldOperation.CreateBuilder().SetOperation(FieldOperation.Types.OperationType.SET).SetField(field).Build()));
        return operationList;
    }

    #endregion

    public void Update(IList<FieldOperation> operations)
    {
        var operationsToUpdate = new List<FieldOperation>();
        foreach (var operation in operations)
            switch (operation.Operation)
            {
                case FieldOperation.Types.OperationType.SET:
                    var op_build = DoSet(operation.Field);
                    if (op_build.HasValue)
                    {
                        var new_op = operation.ToBuilder();
                        new_op.SetField(op_build);
                        operationsToUpdate.Add(new_op.Build());
                    }

                    break;
                case FieldOperation.Types.OperationType.CLEAR:
                    DoClear(operation.Field);
                    break;
                default:
                    Logger.Warn("No operation type.");
                    break;
            }

        if (operationsToUpdate.Count > 0)
            UpdateSubscribers(Subscribers, operationsToUpdate);
    }

    public void TestUpdate()
    {
        var operations = GetSubscriptionNotifications();
    }

    private Field.Builder DoSet(Field field)
    {
        var operation = FieldOperation.CreateBuilder();

        var returnField = Field.CreateBuilder().SetKey(field.Key);
        if (LoggedInClient == null) return returnField;

        switch ((FieldKeyHelper.Program)field.Key.Program)
        {
            case FieldKeyHelper.Program.D3:
                if (field.Key.Group == 2 && field.Key.Field == 3)
                {
                    CurrentActivity = (int)field.Value.IntValue;
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set CurrentActivity to {1}", this, field.Value.IntValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 4)
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set CurrentActivity to {1}", this, field.Value.BoolValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 6)
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set Flags to {1}", this, field.Value.UintValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 8)
                {
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 11)
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set Version to {1}", this, field.Value.StringValue);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 1)
                {
                    if (field.Value.HasMessageValue)
                    {
                        var channel =
                            ChannelManager.GetChannelByChannelId(
                                bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue));

                        PartyChannelId = bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue);
                        LoggedInClient.CurrentChannel = channel;
                        var c = bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue);
                        returnField.SetValue(bgs.protocol.Variant.CreateBuilder()
                            .SetMessageValue(PartyChannelId.ToByteString()).Build());

                        Logger.Debug("{0} set channel to {1}", this, channel);
                    }
                    else
                    {
                        PartyId = null;
                        returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(ByteString.Empty)
                            .Build());
                        Logger.Debug("Empty-field: {0}, {1}, {2}", field.Key.Program, field.Key.Group, field.Key.Field);
                    }
                }
                else if (field.Key.Group == 4 && field.Key.Field == 2)
                {
                    if (ScreenStatus.Screen != field.Value.IntValue)
                    {
                        ScreenStatus = ScreenStatus.CreateBuilder().SetScreen((int)field.Value.IntValue).SetStatus(0)
                            .Build();
                        Logger.Debug("{0} set current screen to {1}.", this, field.Value.IntValue);
                    }

                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 3)
                {
                    Logger.Debug("CallToArmsMessage: {0}, {1}, {2}", field.Key.Group, field.Key.Field, field.Value);
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 4)
                {
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 5 && field.Key.Field == 5)
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set Game IsPrivate {1}.", this, field.Value.ToString());
                }
                else
                {
                    Logger.Warn("GameAccount: Unknown set-field: {0}, {1}, {2} := {3}", field.Key.Program,
                        field.Key.Group, field.Key.Field, field.Value);
                }

                break;
            case FieldKeyHelper.Program.BNet:
                if (field.Key.Group == 2 && field.Key.Field == 2)
                {
                    AwayStatus = (AwayStatusFlag)field.Value.IntValue;
                    returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue((long)AwayStatus).Build());
                    Logger.Debug("{0} set AwayStatus to {1}.", this, AwayStatus);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 8)
                {
                    returnField.SetValue(field.Value);
                    lock (_richPresence) _richPresence[field.Key.UniqueId] = field;
                    LogRichPresence(field);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 10)
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set AFK to {1}.", this, field.Value.BoolValue);
                }
                else
                {
                    Logger.Warn("GameAccount: Unknown set-field: {0}, {1}, {2} := {3}", field.Key.Program,
                        field.Key.Group, field.Key.Field, field.Value);
                }

                break;
        }

        // Remember the account fields the client owns (D3 group 2 except Activity, BNet away/AFK) so new
        // subscribers and queries see them as well (#119).
        if (returnField.HasValue && field.Key.Group == 2 &&
            ((FieldKeyHelper.Program)field.Key.Program == FieldKeyHelper.Program.D3 ? field.Key.Field != 3 : field.Key.Field is 2 or 10))
            lock (_clientSetFields) _clientSetFields[field.Key] = returnField.Clone().Build();

        return returnField;
    }

    private readonly Dictionary<FieldKey, Field> _clientSetFields = new();

    private void LogRichPresence(Field field)
    {
        if (!field.Value.HasMessageValue) return;
        var key = RichPresenceLocalizationKey.ParseFrom(field.Value.MessageValue);
        Logger.Debug("{0} set RichPresence 0x{1:X}: stream {2}, localization_id {3}", this, field.Key.UniqueId,
            FourCC(key.Stream), key.LocalizationId);
    }

    private static string FourCC(uint value) =>
        new(new[] { (char)(value >> 24), (char)(value >> 16 & 0xFF), (char)(value >> 8 & 0xFF), (char)(value & 0xFF) });

    private void DoClear(Field field)
    {
        switch ((FieldKeyHelper.Program)field.Key.Program)
        {
            case FieldKeyHelper.Program.D3:
                Logger.Warn("GameAccount: Unknown clear-field: {0}, {1}, {2}", field.Key.Program, field.Key.Group,
                    field.Key.Field);
                break;
            case FieldKeyHelper.Program.BNet:
                Logger.Warn("GameAccount: Unknown clear-field: {0}, {1}, {2}", field.Key.Program, field.Key.Group,
                    field.Key.Field);
                break;
        }
    }

    public Field QueryField(FieldKey queryKey)
    {
        var field = Field.CreateBuilder().SetKey(queryKey);
        lock (_clientSetFields)
            if (_clientSetFields.TryGetValue(queryKey, out var clientSet) && (FieldKeyHelper.Program)queryKey.Program == FieldKeyHelper.Program.D3)
                return clientSet;

        switch ((FieldKeyHelper.Program)queryKey.Program)
        {
            case FieldKeyHelper.Program.D3:
                if (queryKey.Group == 2 && queryKey.Field == 1)
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder()
                            .SetMessageValue(BannerConfigurationField.Value.ToByteString()).Build
                                ());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 2)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(LastPlayedHeroIdMessage.ToByteString())
                        .Build());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 4)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(true).Build());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 8)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(true).Build());
                }
                else if (queryKey.Group == 5 && queryKey.Field is >= 1 and <= 4)
                {
                    field.SetValue(GameSessionFields()[(int)queryKey.Field - 1].GetField().Value);
                }
                else if (queryKey.Group == 3 && queryKey.Field == 1)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.ClassId).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 2)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.Level).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 3)
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder().SetMessageValue(
                            CurrentToon.HeroVisualEquipmentField.Value.ToByteString()).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 4)
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder()
                            .SetIntValue( (uint)(CurrentToon.Flags | ToonFlags.AllUnknowns)).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 5)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetStringValue(CurrentToon.Name).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 6)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(400).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 7)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(9).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 8)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.ParagonLevel).Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 1)
                {
                    if (PartyId != null)
                        field.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(PartyId.ToByteString())
                            .Build());
                    else field.SetValue(bgs.protocol.Variant.CreateBuilder().Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 2)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(ScreenStatus.Screen).Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 4)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(false).Build());
                }
                else
                {
                    Logger.Warn("GameAccount Unknown query-key: {0}, {1}, {2}", queryKey.Program, queryKey.Group,
                        queryKey.Field);
                }

                break;
            case FieldKeyHelper.Program.BNet:
                if (queryKey.Group == 2 && queryKey.Field == 1)
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(GameAccountStatusField.Value)
                        .Build());
                else if (queryKey.Group == 2 && queryKey.Field == 2)
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue((long)AwayStatus).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 3)
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetFourccValue("D3").Build());
                else if (queryKey.Group == 2 && queryKey.Field == 5)
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetStringValue(Owner.BattleTagRaw).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 7)
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetEntityIdValue(Owner.BnetEntityId).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 10)
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder().SetBoolValue(AwayStatus != AwayStatusFlag.Available)
                            .Build());
                else
                    Logger.Warn("GameAccount Unknown query-key: {0}, {1}, {2}", queryKey.Program, queryKey.Group,
                        queryKey.Field);
                break;
        }

        return field.HasValue ? field.Build() : null;
    }

    public override string ToString()
    {
        return $"{{ GameAccount: {Owner.BattleTag} [lowId: {BnetEntityId.Low}] }}";
    }

    public enum AwayStatusFlag : uint
    {
        Available = 0x00,
        UnknownStatus1 = 0x01,
        Away = 0x02,
        UnknownStatus2 = 0x03,
        Busy = 0x04
    }

    [Flags]
    public enum GameAccountFlags : uint
    {
        None = 0x00,
        HardcoreUnlocked = 0x01,
        AdventureModeUnlocked = 0x04,
        Paragon100 = 0x08,
        MasterUnlocked = 0x10,
        TormentUnlocked = 0x20,
        AdventureModeTutorial = 0x40,
        HardcoreMasterUnlocked = 0x80,
        HardcoreTormentUnlocked = 0x100,
        HardcoreAdventureModeUnlocked = 0x200
    }
}
