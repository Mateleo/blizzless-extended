using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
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
    TSource GetField<TSource>(Func<DBGameAccount, TSource> execute) => DBSessions.GetField(PersistentID, execute);

    void SetField(Action<DBGameAccount> execute, [CallerMemberName] string methodName = "")
    {
        DBSessions.SetField(PersistentID, execute);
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
            lock (DBGameAccount)
            {
                var dbGAcc = DBGameAccount;
                dbGAcc.DBAccount = value.DBAccount;
                DBSessions.SessionUpdate(dbGAcc);
            }
        }
    }

    public ulong AccountId = 0;

    public DBGameAccount DBGameAccount => DBSessions.SessionGet<DBGameAccount>(PersistentID);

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
            "2.7.4.84161"); // 2.7.1.22044


    public EntityId LastPlayedHeroId =>
        CurrentToon == null
            ? Toons.Count > 0 ? Toons.First().D3EntityId : AccountHasNoToons
            : CurrentToon.D3EntityId;

    public ByteStringPresenceField<bgs.protocol.channel.v1.ChannelId> PartyIdField =>
        new(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party, 1, 0)
        {
            Value = PartyChannelId
        };
    /*
    public ByteStringPresenceField<EntityId> PartyIdField
    {
        get
        {
            var val = new ByteStringPresenceField<EntityId>(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party, 1, 0)
            {
                Value = PartyId
            };
            return val;
        }
    }
    //*/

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

    /// <summary>The game this account was sent into, until the game server removes its player.</summary>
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
            var res = BannerConfiguration.CreateBuilder();
            if (DBGameAccount.Banner == null || DBGameAccount.Banner.Length < 1)
            {
                res = BannerConfiguration.CreateBuilder()
                    .SetBannerShape(189701627)
                    .SetSigilMain(1494901005)
                    .SetSigilAccent(3399297034)
                    .SetPatternColor(1797588777)
                    .SetBackgroundColor(1797588777)
                    .SetSigilColor(2045456409)
                    .SetSigilPlacement(1015980604)
                    .SetPattern(4173846786)
                    .SetUseSigilVariant(true);
                //.SetEpicBanner((uint)StringHashHelper.HashNormal("Banner_Epic_02_Class_Completion"))
                //.SetEpicBanner((uint)StringHashHelper.HashNormal("Banner_Epic_03_PVP_Class_Completion"))
                //.SetEpicBanner((uint)StringHashHelper.HashNormal("Banner_Epic_01_Hardcore"))

                lock (DBGameAccount)
                {
                    SetField(x=>x.Banner = res.Build().ToByteArray());
                }
            }
            else
            {
                res = BannerConfiguration.CreateBuilder(BannerConfiguration.ParseFrom(DBGameAccount.Banner));
            }

            _bannerConfiguration = res.Build();
            return _bannerConfiguration;
        }
        set
        {
            _bannerConfiguration = value;
            lock (DBGameAccount)
            {
                SetField(x=>x.Banner = value.ToByteArray());
            }

            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);
        }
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

    /// <summary>
    /// Selected toon for current account.
    /// </summary>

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
                lock (DBGameAccount)
                {
                    SetField(x => x.LastPlayedHero = null);
                }
                ChangedFields.SetPresenceFieldValue(LastPlayedHeroIdField);
                return;
            }
            if (value.GameAccount.PersistentID != PersistentID) return; //just in case...
            _currentToonId = value.PersistentID;
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
            {
                if (CurrentToon.IsHardcore)
                    DBGameAccount.HardPvPTotalGold = value;
                else
                    DBGameAccount.PvPTotalGold = value;
            }
        }
    }
    /// <summary>The unlocked nodes of the Altar of Rites, a bit each.</summary>
    public int AltarNodes
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardAltarNodes) : GetField(x=>x.AltarNodes);
        set
        {
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
    
    public int LeorikKey
    {
        get => CurrentToon.IsHardcore ? GetField(x=>x.HardLeorikKey) : GetField(x=>x.LeorikKey);
        set
        {
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
            lock (DBGameAccount)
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
                    //.SetChatFontSize(8)
                    .SetRmtPreferredCurrency("USD")
                    .SetRmtLastUsedCurrency("D3_GOLD")
                    .AddAutoJoinChannelsDeprecated("D3_GeneralChat")
                    .Build();

                lock (DBGameAccount)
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
            lock (DBGameAccount)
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
                    //.SetFlags2(0x7FFFFFFF)
                    //.SetActionBindingWorldmap(D3.Client.ActionBinding.CreateBuilder().SetKey1(48).SetKey2(-1).SetKeyModifierFlags1(0).SetKeyModifierFlags2(0).Build())
                    //.SetActionBindingConsole(D3.Client.ActionBinding.CreateBuilder().SetKey1(48).SetKey2(-1).SetKeyModifierFlags1(0).SetKeyModifierFlags2(0).Build())
                    //.SetActionBindingVoiceptt(D3.Client.ActionBinding.CreateBuilder().SetKey1(112).SetKey2(-1).SetKeyModifierFlags1(0).SetKeyModifierFlags2(0).Build())
                    .Build();

                lock (DBGameAccount)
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
            lock (DBGameAccount)
            {
                SetField(x => x.UIPrefs = value.ToByteArray());
            }

            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);
        }
    }

    /// <summary>
    /// Away status
    /// </summary>
    public AwayStatusFlag AwayStatus { get; private set; }

    private List<AchievementUpdateRecord> _achievements = null;
    private List<CriteriaUpdateRecord> _criteria = null;

    private readonly object _achievementsLoadLock = new();

    /// <summary>
    /// The account's achievements, read from the database on first use (and again after being set to null, as at
    /// the next login). Achievement tasks run on other threads, so the lists are loaded under a lock and only
    /// published once filled: a reader racing the load used to get the new, still empty list.
    /// </summary>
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

    /// <summary>Records an earned achievement, replacing an earlier record of it.</summary>
    public void Record(AchievementUpdateRecord record)
    {
        lock (_achievementsLoadLock)
            Achievements = Achievements.Where(a => a.AchievementId != record.AchievementId).Append(record).ToList();
    }

    /// <summary>Records a criteria's progress, replacing its earlier record.</summary>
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
            lock (DBGameAccount)
            {
                SetField(x => x.SeenTutorials = value ?? System.Array.Empty<byte>());
            }
        }
    }

    private ClassInfo GetClassInfo(ToonClass className)
    {
        uint playtime = 0;
        uint highestLevel = 0;
        var _toons = DBSessions.SessionQueryWhere<DBToon>(
            dbi =>
                dbi.DBGameAccount.Id == PersistentID
                && dbi.Class == className && !dbi.ChallengeHero).ToList();
        foreach (var toon in _toons)
        {
            playtime += (uint)toon.TimePlayed;
            if (highestLevel < toon.Level) highestLevel = toon.Level;
        }

        return ClassInfo.CreateBuilder()
            .SetPlaytime(playtime)
            .SetHighestLevel(highestLevel)
            //deprecated //.SetHighestDifficulty(highestDifficulty)
            .Build();
    }

    private uint GetHighestHardcoreLevel()
    {
        uint highestLevel = 0;
        var _toons = DBSessions.SessionQueryWhere<DBToon>(
            dbi =>
                dbi.DBGameAccount.Id == PersistentID
                && dbi.isHardcore == true).ToList();
        foreach (var toon in _toons)
            if (highestLevel < toon.Level)
                highestLevel = toon.Level;
        return highestLevel;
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
            var fallenCount = (uint)ToonManager.GetFallenToonsForGameAccount(this).Count;
            var profile = AccountProfile.CreateBuilder()
                .SetParagonLevel((uint)dbGAcc.ParagonLevel)
                .SetDeprecatedBestLadderParagonLevel((uint)dbGAcc.ParagonLevel)
                .SetParagonLevelHardcore((uint)dbGAcc.ParagonLevelHardcore)
                .SetBloodShardsCollected((uint)dbGAcc.TotalBloodShards)
                .SetSeasonId(1)
                .AddSeasons(1)
                .SetNumFallenHeroes(fallenCount)
                .SetBountiesCompleted((uint)dbGAcc.TotalBounties) // Executed orders
                .SetLootRunsCompleted((uint)dbGAcc.TotalRifts) // Closed by the Nephalemic Portals
                .SetPvpWins(0)
                .SetPvpTakedowns(0)
                .SetPvpDamage(0)
                .SetMonstersKilled(dbGAcc.TotalKilled) // Killed monsters
                .SetElitesKilled(dbGAcc.ElitesKilled) // Special Enemies Killed
                .SetGoldCollected(dbGAcc.TotalGold) // Collected gold
                .SetHardcoreMonstersKilled(dbGAcc.HardTotalKilled)
                .SetHighestHardcoreLevel(GetHighestHardcoreLevel())
                .SetClassBarbarian(GetClassInfo(ToonClass.Barbarian))
                .SetClassCrusader(GetClassInfo(ToonClass.Crusader))
                .SetClassDemonhunter(GetClassInfo(ToonClass.DemonHunter))
                .SetClassMonk(GetClassInfo(ToonClass.Monk))
                .SetClassWitchdoctor(GetClassInfo(ToonClass.WitchDoctor))
                .SetClassWizard(GetClassInfo(ToonClass.Wizard))
                .SetClassNecromancer(GetClassInfo(ToonClass.Necromancer));


            if (dbGAcc.BossProgress is { Length: >= 5 })
            {
                if (dbGAcc.BossProgress[0] != 0xff) profile.SetHighestBossDifficulty1(dbGAcc.BossProgress[0]);
                if (dbGAcc.BossProgress[1] != 0xff) profile.SetHighestBossDifficulty2(dbGAcc.BossProgress[1]);
                if (dbGAcc.BossProgress[2] != 0xff) profile.SetHighestBossDifficulty3(dbGAcc.BossProgress[2]);
                if (dbGAcc.BossProgress[3] != 0xff) profile.SetHighestBossDifficulty4(dbGAcc.BossProgress[3]);
                if (dbGAcc.BossProgress[4] != 0xff) profile.SetHighestBossDifficulty5(dbGAcc.BossProgress[4]);
            }
            foreach (var hero in Toons)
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

    //Platinum
    // public int Platinum
    // {
    //     get
    //     {
    //         if (CurrentToon.IsHardcore) return DBGameAccount.HardPlatinum;
    //
    //         return DBGameAccount.Platinum;
    //     }
    //     set
    //     {
    //         lock (DBGameAccount)
    //         {
    //             if (CurrentToon.IsHardcore)
    //                 DBGameAccount.HardPlatinum = value;
    //             else
    //                 DBGameAccount.Platinum = value;
    //             DBSessions.SessionUpdate(DBGameAccount);
    //         }
    //     }
    // }
    // new version with GetField and SetField:
    public int Platinum
    {
        get
        {
            if (CurrentToon != null && CurrentToon.IsHardcore) return GetField<int>(x => x.HardPlatinum);
            return GetField<int>(x => x.Platinum);
        }
        set
        {
            lock (DBGameAccount)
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
        : base(dbGameAccount.Id)
    {
        //DBGameAccount = dbGameAccount;
        AccountId = dbGameAccount.DBAccount.Id;
        if (dbGameAccount.LastPlayedHero != null)
            _currentToonId = dbGameAccount.LastPlayedHero.Id;
        _lastOnline = dbGameAccount.LastOnline;
        var banner = BannerConfiguration; //just pre-loading it

        const ulong gameAccountHigh =
            (ulong)EntityIdHelper.HighIdType.GameAccountId + 0x0100004433; // + (0x0100004433);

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
                // The bounty criteria, one entry per bounty. Older saves have a copy of this row per bounty (#23):
                // the longest one is the count.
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
                        .SetAchievementId(ach.AchievementId) //74987243307105)
                        .SetCompletion(ach.CompleteTime) //1476016727)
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

    // The client's rich presence fields (BNet, GameAccount, 8), by field id: the status line friends see.
    // Kept so that a friend who subscribes later gets the current line, not only later changes.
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


            //checking last online
            var dbAcc = Owner.DBAccount;

            ChangedFields.SetPresenceFieldValue(GameAccountStatusField);
            ChangedFields.SetPresenceFieldValue(LastOnlineField);
            ChangedFields.SetPresenceFieldValue(BannerConfigurationField);

            //TODO: Remove this set once delegate for set is added to presence field
            //this.Owner.AccountOnlineField.Value = this.Owner.IsOnline;
            //var operation = this.Owner.AccountOnlineField.GetFieldOperation();
            try
            {
                NotifyUpdate();
            }
            catch
            {
            }
            //this.UpdateSubscribers(this.Subscribers, new List<bgs.protocol.presence.v1.FieldOperation>() { operation });
        }
    }

    /// <summary>
    /// GameAccount's flags.
    /// </summary>
    public GameAccountFlags Flags
    {
        get => (GameAccountFlags)DBGameAccount.Flags | GameAccountFlags.HardcoreAdventureModeUnlocked;
        set
        {
            lock (DBGameAccount)
            {
                SetField(x => x.Flags = (int)value);
            }
        }
    }

    /// <summary>
    /// The account digest's completed_solo_rift: the 2.8.0 client keeps Challenge Rifts locked ("locked until you
    /// have completed a solo greater rift") until it is set. Any hero with a solo Greater Rift cleared sets it.
    /// </summary>
    public bool HasCompletedSoloRift =>
        DBSessions.SessionQueryWhere<DBToon>(t => t.DBGameAccount.Id == PersistentID && t.HighestSoloRift > 0).Any();

    public Digest Digest
    {
        get
        {
            var builder = Digest.CreateBuilder().SetVersion(116)
                    // 7447=>99, 7728=> 100, 8801=>102, 8296=>105, 8610=>106, 8815=>106, 8896=>106, 9183=>107
                    .SetBannerConfiguration(BannerConfiguration)
                    //.SetFlags((uint)this.Flags) //1 - Enable Hardcore
                    .SetFlags((uint)114)
                    .SetLastPlayedHeroId(LastPlayedHeroId)
                    .SetRebirthsUsed(0)
                    .SetStashTabsRewardedFromSeasons(1)
                    .SetSeasonId(1)
                    .SetCompletedSoloRift(HasCompletedSoloRift)
                    .SetChallengeRiftAccountData(D3.ChallengeRifts.AccountData.CreateBuilder()
                        // the numbers of the last Challenge Rift whose cache this account earned, and the last it tried
                        .SetLastChallengeRewardEarned((uint)DBGameAccount.ChallengeRewardEarned)
                        .SetLastChallengeTried((uint)DBGameAccount.ChallengeTried)
                    )
                    .AddAltLevels((uint)DBGameAccount.ParagonLevel)
                //.AddAltLevels((uint)this.DBGameAccount.ParagonLevelHardcore)
                ;
            if (Clan != null)
                builder.SetGuildId(Clan.PersistentId);

            return builder.Build();
        }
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
        //for now set it here
        GameAccountStatusField.Value = IsOnline;

        var operationList = new List<FieldOperation>();

        //gameaccount
        //D3,GameAccount,1,0 -> D3.DBAccount.BannerConfiguration
        //D3,GameAccount,2,0 -> ToonId
        //D3,GameAccount,3,0 -> Activity
        //D3,Party,1,0 -> PartyId
        //D3,Party,2,0 -> JoinPermission
        //D3,Hero,1,0 -> Hero Class
        //D3,Hero,2,0 -> Hero's current level
        //D3,Hero,3,0 -> D3.Hero.VisualEquipment
        //D3,Hero,4,0 -> Hero's flags
        //D3,Hero,5,0 -> Hero Name
        //D3,Hero,6,0 -> HighestUnlockedAct
        //D3,Hero,7,0 -> HighestUnlockedDifficulty
        //Bnet,GameAccount,1,0 -> GameAccount Online
        //Bnet,GameAccount,3,0 -> FourCC = "D3"
        //Bnet,GameAccount,4,0 -> Unk Int (0 if GameAccount is Offline)
        //Bnet,GameAccount,5,0 -> BattleTag
        //Bnet,GameAccount,6,0 -> DBAccount.Low + "#1"
        //Bnet,GameAccount,7,0 -> DBAccount.EntityId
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
        /*
        operations.Add(
            FieldOperation.CreateBuilder()
            .SetOperation(FieldOperation.Types.OperationType.SET)
            .SetField(
                Field.CreateBuilder()
                .SetKey(FieldKey.CreateBuilder().SetGroup(4).SetField(3).SetProgram(17459))
                .SetValue(bgs.protocol.Variant.CreateBuilder().SetStringValue("TExt")))
            .Build()
        );
        //*/
        //operations.Add(new StringPresenceField(FieldKeyHelper.Program.D3, FieldKeyHelper.OriginatingClass.Party, 3, 0, "CallToArms").GetFieldOperation());
        //this.Update(operations);
    }

    private Field.Builder DoSet(Field field)
    {
        var operation = FieldOperation.CreateBuilder();

        var returnField = Field.CreateBuilder().SetKey(field.Key);
        if (LoggedInClient == null) return returnField;

        switch ((FieldKeyHelper.Program)field.Key.Program)
        {
            case FieldKeyHelper.Program.D3:
                if (field.Key.Group == 2 && field.Key.Field == 3) //CurrentActivity
                {
                    CurrentActivity = (int)field.Value.IntValue;
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set CurrentActivity to {1}", this, field.Value.IntValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 4) //Unknown bool
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set CurrentActivity to {1}", this, field.Value.BoolValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 6) //Flags
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set Flags to {1}", this, field.Value.UintValue);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 8) //?
                {
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 11) //Version
                {
                    returnField.SetValue(field.Value);
                    Logger.Debug("{0} set Version to {1}", this, field.Value.StringValue);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 1) //PartyId
                {
                    if (field.Value.HasMessageValue) //7727 Sends empty SET instead of a CLEAR -Egris
                    {
                        var channel =
                            ChannelManager.GetChannelByChannelId(
                                bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue));
                        //this.PartyId = EntityId.CreateBuilder().SetIdLow(NewChannelID.Id).SetIdHigh(0x600000000000000).Build();

                        PartyChannelId = bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue);
                        LoggedInClient.CurrentChannel = channel;
                        var c = bgs.protocol.channel.v1.ChannelId.ParseFrom(field.Value.MessageValue);
                        //returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(PartyChannelId.ToByteString()).Build());
                        returnField.SetValue(bgs.protocol.Variant.CreateBuilder()
                            .SetMessageValue(PartyChannelId.ToByteString()).Build());
                        //returnField.SetValue(field.Value);


                        Logger.Debug("{0} set channel to {1}", this, channel);
                    }
                    else
                    {
                        PartyId = null;
                        //if(PartyChannelId != null)
                        //	returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(PartyChannelId.ToByteString()).Build());
                        //else
                        returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(ByteString.Empty)
                            .Build());
                        Logger.Debug("Empty-field: {0}, {1}, {2}", field.Key.Program, field.Key.Group, field.Key.Field);
                    }
                }
                else if (field.Key.Group == 4 && field.Key.Field == 2) //JoinPermission
                {
                    if (ScreenStatus.Screen != field.Value.IntValue)
                    {
                        ScreenStatus = ScreenStatus.CreateBuilder().SetScreen((int)field.Value.IntValue).SetStatus(0)
                            .Build();
                        Logger.Debug("{0} set current screen to {1}.", this, field.Value.IntValue);
                    }

                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 3) //CallToArmsMessage
                {
                    Logger.Debug("CallToArmsMessage: {0}, {1}, {2}", field.Key.Group, field.Key.Field, field.Value);
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 4 && field.Key.Field == 4) //Party IsFull
                {
                    returnField.SetValue(field.Value);
                }
                else if (field.Key.Group == 5 && field.Key.Field == 5) //Game IsPrivate
                {
                    //returnField.SetValue(Variant.CreateBuilder().SetBoolValue(false).Build());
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
                if (field.Key.Group == 2 && field.Key.Field == 2) // SocialStatus
                {
                    AwayStatus = (AwayStatusFlag)field.Value.IntValue;
                    returnField.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue((long)AwayStatus).Build());
                    Logger.Debug("{0} set AwayStatus to {1}.", this, AwayStatus);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 8) // RichPresence
                {
                    returnField.SetValue(field.Value);
                    lock (_richPresence) _richPresence[field.Key.UniqueId] = field;
                    LogRichPresence(field);
                }
                else if (field.Key.Group == 2 && field.Key.Field == 10) // AFK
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

        //We only update subscribers on fields that actually change values.
        return returnField;
    }

    private readonly Dictionary<FieldKey, Field> _clientSetFields = new();

    // One rich presence field: its index is the field id (0 = the line in stream rprs, 0x7000N = a value)
    // and its value a localization key {program, stream, localization_id} that friends' clients look up.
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
                if (queryKey.Group == 2 && queryKey.Field == 1) // Banner configuration
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder()
                            .SetMessageValue(BannerConfigurationField.Value.ToByteString()).Build
                                ());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 2) // Selected hero (HeroId)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(LastPlayedHeroIdMessage.ToByteString())
                        .Build());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 4) //Unknown Bool
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(true).Build());
                }
                else if (queryKey.Group == 2 && queryKey.Field == 8)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(true).Build());
                }
                else if (queryKey.Group == 5 && queryKey.Field is >= 1 and <= 4) // GameSession
                {
                    field.SetValue(GameSessionFields()[(int)queryKey.Field - 1].GetField().Value);
                }
                else if (queryKey.Group == 3 && queryKey.Field == 1) // Hero's class (GbidClass)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.ClassId).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 2) // Hero's current level
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.Level).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 3) // Hero's visible equipment
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder().SetMessageValue(
                            CurrentToon.HeroVisualEquipmentField.Value.ToByteString()).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 4) // Hero's flags (gender and such)
                {
                    field.SetValue(
                        bgs.protocol.Variant.CreateBuilder()
                            .SetIntValue( /*1073741821*/(uint)(CurrentToon.Flags | ToonFlags.AllUnknowns)).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 5) // Toon name
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetStringValue(CurrentToon.Name).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 6) //highest act
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(400).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 7) //highest difficulty
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(9).Build());
                }
                else if (queryKey.Group == 3 && queryKey.Field == 8) // Hero's paragon level
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(CurrentToon.ParagonLevel).Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 1) // Channel ID if the client is online
                {
                    //field.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(PartyChannelId.ToByteString()).Build());
                    if (PartyId != null)
                        field.SetValue(bgs.protocol.Variant.CreateBuilder().SetMessageValue(PartyId.ToByteString())
                            .Build());
                    else field.SetValue(bgs.protocol.Variant.CreateBuilder().Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 2)
                    // Current screen (all known values are just "in-menu"; also see ScreenStatuses sent in ChannelService.UpdateChannelState)
                {
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue(ScreenStatus.Screen).Build());
                }
                else if (queryKey.Group == 4 && queryKey.Field == 4) //Unknown Bool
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
                if (queryKey.Group == 2 && queryKey.Field == 1) //GameAccount Logged in
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetBoolValue(GameAccountStatusField.Value)
                        .Build());
                else if (queryKey.Group == 2 && queryKey.Field == 2) // Away status
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetIntValue((long)AwayStatus).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 3) // Program - always D3
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetFourccValue("D3").Build());
                //field.SetValue(bgs.protocol.Variant.CreateBuilder().SetFourccValue("BNet").Build());
                //BNet = 16974,
                //D3 = 17459,
                //S2 = 21298,
                //WoW = 5730135,
                else if (queryKey.Group == 2 && queryKey.Field == 5) // BattleTag
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetStringValue(Owner.BattleTagRaw).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 7) // DBAccount.EntityId
                    field.SetValue(bgs.protocol.Variant.CreateBuilder().SetEntityIdValue(Owner.BnetEntityId).Build());
                else if (queryKey.Group == 2 && queryKey.Field == 10) // AFK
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

    //TODO: figure out what 1 and 3 represent, or if it is a flag since all observed values are powers of 2 so far /dustinconrad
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