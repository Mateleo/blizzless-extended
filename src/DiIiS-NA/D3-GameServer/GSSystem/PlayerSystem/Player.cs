using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.LoginServer.Toons;
using DiIiS_NA.GameServer.ClientSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;

using GameBalance = DiIiS_NA.Core.MPQ.FileFormats.GameBalance;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using System.Threading;
using DiIiS_NA.Core.Storage.AccountDataBase.Entities;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Text;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Player;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Skill;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Quest;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.LoginServer.AccountsSystem;
using System.Drawing;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.GSSystem.SkillsSystem;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields.BlizzLess.Net.GS.Message.Fields;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using Google.ProtocolBuffers;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Waypoint;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Trade;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Inventory;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Connection;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Artisan;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Portal;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Camera;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Pet;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Game;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Hireling;
using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Encounter;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.D3_GameServer.GSSystem.ActorSystem.Implementations.Artisans;
using DiIiS_NA.D3_GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.LoginServer;
using NHibernate.Util;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem;

public class Player : Actor, IMessageConsumer, IUpdateable
{
    private static readonly Logger Logger = LogManager.CreateLogger();

    public GameClient InGameClient { get; set; }

    public int PlayerIndex { get; private set; }

    public int PlayerGroupIndex { get; private set; }

    public ArtisanType? CurrentArtisan { get; set; }

    public Toon Toon { get; private set; }

    public ulong HeroKey => Toon?.PersistentID ?? (ulong)PlayerIndex;

    public float DecreaseUseResourcePercent = 0;
    public int Level { get; private set; }
    public int ParagonLevel { get; private set; }
    public long ExperienceNext { get; private set; }
    public List<Actor> Revived = new() { };

    public bool LevelingBoosted { get; set; }

    public int PreSceneId = -1;
    private int _trickleLevelArea = -1;

    public List<Actor> NecromancerSkeletons = new() { };
    public bool ActiveSkeletons = false;
    private TickTimer _nextSkeleton;

    private TickTimer SkeletonRises() =>
        TickTimer.WaitSeconds(World.Game, new PowerContext { User = this, World = World, PowerSNO = 453801 }.ScriptFormula(12));

    public void LoseSkeleton(Actor skeleton)
    {
        if (!NecromancerSkeletons.Remove(skeleton)) return;
        _nextSkeleton ??= SkeletonRises();
        InGameClient.SendMessage(new PetDetachMessage { PetId = skeleton.DynamicID(this) });
        Followers.Remove(skeleton.GlobalID);
        FreeFollowerIndex(skeleton.SNO);
        if (skeleton.World != null && !skeleton.Dead) skeleton.Destroy();
    }


    public Actor ActiveGolem = null;
    public bool EnableGolem = false;

    public bool IsInPvPWorld
    {
        get => World != null && World.IsPvP;
        set { }
    }

    public SkillSet SkillSet { get; private set; }
    public Armory Armory { get; private set; }

    public Inventory Inventory { get; private set; }

    public int GearScore
    {
        get => Inventory?.GetGearScore() ?? 0;
        private set { }
    }

    public Actor PlayerDirectBanner = null;

    public uint NewDynamicID(uint globalId, int pIndex = -1)
    {
        lock (RevealSync)
        {
            if (pIndex > -1)
                return (uint)pIndex;
            var used = new HashSet<uint>(RevealedObjects.Values);
            for (uint i = 9; i < 4123; i++)
                if (!used.Contains(i))
                    return i;
            return 0;
        }
    }

    public override ActorType ActorType => ActorType.Player;

    public System.Collections.Concurrent.ConcurrentDictionary<uint, uint> RevealedObjects = new();

    internal object RevealSync => InGameClient.Game.RevealSync;

    public ConversationManager Conversations { get; private set; }

    public int SpecialComboIndex = 0;

    public Dictionary<uint, Item> GroundItems { get; private set; }

    public ExpBonusData ExpBonusData { get; private set; }

    public bool EventWeatherEnabled { get; set; }

    public bool BlacksmithUnlocked { get; set; }

    // The unlock is per account, but Haedrig only sets up shop in New Tristram once this campaign has reached that
    // point of A Shattered Crown; a retail hero on an unlocked account finds his spot empty in The Fallen Star (#215).
    public bool HasBlacksmith => InGameClient.Game.CurrentAct == 3000 ||
        BlacksmithUnlocked && (InGameClient.Game.CurrentAct != 0 || InGameClient.Game.QuestManager.HasReachedStep(72221, 35));
    public bool JewelerUnlocked { get; set; }
    public bool MysticUnlocked { get; set; }
    public bool KanaiUnlocked { get; set; }

    internal Dictionary<int, float> CubedPowerValues { get; } = new();

    public float GetLegendaryPowerValue(int powerSno) =>
        Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, powerSno);

    public bool HirelingTemplarUnlocked { get; set; }
    public bool HirelingScoundrelUnlocked { get; set; }
    public bool HirelingEnchantressUnlocked { get; set; }

    public int LastMovementTick = 0;

    public int LastActionTick = 0;

    private int _lastPowerTick = -PowerAnimationTicks;
    private const int PowerAnimationTicks = 60;

    protected override bool IsBusy => base.IsBusy || IsCasting || World.Game.TickCounter - _lastPowerTick < PowerAnimationTicks;

    // The client takes no input from a hero in an animation of reason 5 (0x1401de250), and drops one of reason 12 if they are
    // on the move (0x140776d20).
    protected override int GestureReason => 12;

    public int _spiritGenHit = 0;

    public int _SpiritGeneratorHit
    {
        get => _spiritGenHit;

        set
        {
            _spiritGenHit = value;
            if (SkillSet.HasPassive(315271) && _spiritGenHit >= 3)
            {
                World.BuffManager.AddBuff(this, this, new MythicRhythmBuff());
                _spiritGenHit = 0;
            }
        }
    }

    public InteractiveNPC SelectedNPC { get; set; }

    public Dictionary<uint, ActorSno> Followers { get; private set; }
    private Hireling _activeHireling = null;
    private Hireling _questHireling = null;

    public Hireling ActiveHireling
    {
        get => _activeHireling;
        set
        {
            if (value == null)
            {
                HirelingId = null;
                lock (Toon.DbToon)
                {
                    var dbToon = Toon.DbToon;
                    dbToon.ActiveHireling = null;
                    DbWriteQueue.Update(dbToon);
                }
            }
            else if (value != _activeHireling)
            {
                HirelingId = value.Attributes[GameAttributes.Hireling_Class];
                lock (Toon.DbToon)
                {
                    var dbToon = Toon.DbToon;
                    dbToon.ActiveHireling = value.Attributes[GameAttributes.Hireling_Class];
                    DbWriteQueue.Update(dbToon);
                }
            }

            if (value == _activeHireling && value != null)
                return;

            if (_activeHireling != null) _activeHireling.Dismiss();

            _activeHireling = value;
        }
    }

    public Hireling QuestHireling
    {
        get => _questHireling;
        set
        {
            if (_questHireling != null) _questHireling.Dismiss();
            _questHireling = value;
        }
    }

    public int CurrentWingsPowerId = -1;
    private int _lastResourceUpdateTick;
    private float _CurrentHPValue = -1f;
    private float _CurrentResourceValue = -1f;
    private float _CurrentSecondaryResourceValue = -1f;
    public int GoldCollectedTempCount = 0;
    public int BloodShardsCollectedTempCount = 0;
    float _armorFromItems;

    public PlayerTrade Trade { get; set; }

    public int KilledMonstersTempCount = 0;
    public int KilledSeasonalTempCount = 0;
    public int KilledElitesTempCount = 0;
    public int BuffStreakKill = 0;
    private ushort[] ParagonBonuses;
    public int? HirelingId = null;
    public bool IsCasting = false;
    private Action CastResult = null;
    private Action ConfirmationResult = null;
    private const float SkillChangeCooldownLength = 10f;

    public Player(World world, GameClient client, Toon bnetToon)
        : base(world,
            bnetToon.Gender == 0
                ? (ActorSno)bnetToon.HeroTable.SNOMaleActor
                : (ActorSno)bnetToon.HeroTable.SNOFemaleActor)
    {
        InGameClient = client;
        PlayerIndex = InGameClient.Game.TakeFreePlayerIndex();
        PlayerGroupIndex = InGameClient.Game.PlayerGroupIndexCounter;
        Toon = bnetToon;
        LevelingBoosted = Toon.LevelingBoosted;
        var dbToon = Toon.DbToon;
        HirelingId = dbToon.ActiveHireling;
        GBHandle.Type = (int)ActorType.Player;
        GBHandle.GBID = Toon.ClassId;
        Level = dbToon.Level;
        ParagonLevel = dbToon.ChallengeHero ? ChallengeRifts.HeroParagon : Toon.ParagonLevel;
        ExperienceNext = Toon.ExperienceNext;
        ParagonBonuses = dbToon.ParagonBonuses;
        CurrentWingsPowerId = dbToon.WingsActive;

        Field2 = 0x00000009;
        Scale = ModelScale;
        RotationW = 0.05940768f;
        RotationAxis = new Vector3D(0f, 0f, 0.9982339f);
        Field7 = -1;
        NameSNO = ActorSno.__NONE;
        Field10 = 0x0;
        Dead = false;
        EventWeatherEnabled = false;

        var achievements =
            InGameClient.Game.GameDbSession.SessionQueryWhere<DBAchievements>(dba =>
                dba.DBGameAccount.Id == Toon.GameAccount.PersistentID);

        _questHistory = InGameClient.Game.GameDbSession.SessionQueryWhere<DBQuestHistory>(h => h.DBToon.Id == Toon.PersistentID)
            .GroupBy(h => h.QuestId).ToDictionary(g => g.Key, g => (g.Any(h => h.isCompleted), g.First().QuestStep));

        BlacksmithUnlocked = achievements.Any(dba => dba.AchievementId == 74987243307766);
        JewelerUnlocked = achievements.Any(dba => dba.AchievementId == 74987243307780);
        MysticUnlocked = achievements.Any(dba => dba.AchievementId == 74987247205955);

        KanaiUnlocked = achievements.Where(dba => dba.AchievementId == 74987254626662)
            .SelectMany(x => AchievementSystem.AchievementManager.UnserializeBytes(x.Criteria))
            .Any(x => x == unchecked((uint)74987252674266));

        if (Level >= 70)
            GrantCriteria(74987254853541);

        HirelingTemplarUnlocked = achievements.Any(dba => dba.AchievementId == 74987243307073);
        HirelingScoundrelUnlocked = achievements.Any(dba => dba.AchievementId == 74987243307147);
        HirelingEnchantressUnlocked = achievements.Any(dba => dba.AchievementId == 74987243307145);
        SkillSet = new SkillSet(this, Toon.Class, Toon);
        Armory = new Armory(this);
        GroundItems = new Dictionary<uint, Item>();
        Followers = new Dictionary<uint, ActorSno>();
        Conversations = new ConversationManager(this);
        ExpBonusData = new ExpBonusData(this);
        SelectedNPC = null;

        _lastResourceUpdateTick = World.Game.TickCounter;
        SavePointData = new SavePointData() { snoWorld = -1, SavepointId = -1 };

        if (World.Game.PvP)
            Attributes[GameAttributes.TeamID] = PlayerIndex + 2;
        else
            Attributes[GameAttributes.TeamID] = 2;

        if (!World.Game.NephalemGreater) Attributes[GameAttributes.Banner_Usable] = true;
        SetAllStatsInCorrectOrder();
        if (!World.Game.PvP && Toon.StoneOfPortal)
            EnableStoneOfRecall();

        var lores = UnserializeBytes(Toon.DbToon.Lore);
        var num = 0;
        foreach (var lore in lores)
        {
            LearnedLore.m_snoLoreLearned[num] = lore;
            num++;
        }

        LearnedLore.Count = lores.Count();

        Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
        Attributes.BroadcastChangedIfRevealed();
    }

    #region Attribute Setters

    public void SetAllStatsInCorrectOrder()
    {
        SetAttributesSkills();
        SetAttributesBuffs();
        SetAttributesDamage();
        SetAttributesRessources();
        SetAttributesClassSpecific();
        SetAttributesMovement();
        SetAttributesMisc();
        SetAttributesOther();
        AltarOfRites.Load(this);
        Inventory ??= new Inventory(this);
        SkillSet ??= new SkillSet(this, Toon.Class, Toon);
        Attributes[GameAttributes.FourthKanaisCubeSlotunlocked] = GameModsConfig.Instance.Items.FourthKanaiCubeSlot;
        KanaiCube.ApplyPowers(this);
        SetAttributesByItems();
        SetAttributesByItemProcs();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        SetNewAttributes();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    public void SetAttributesSkills()
    {
        Attributes[GameAttributes.SkillKit] = Toon.HeroTable.SNOSKillKit0;

        Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x00033C40] = 153;
        Attributes[GameAttributes.Buff_Icon_End_Tick0, 0x00033C40] = 3753;
        Attributes[GameAttributes.Buff_Icon_Count0, 0x0006B48E] = 1;
        Attributes[GameAttributes.Buff_Icon_Count0, 0x0004601B] = 1;
        Attributes[GameAttributes.Buff_Icon_Count0, 0x00033C40] = 1;

        Attributes[GameAttributes.Currencies_Discovered] = 0x0011FFF8;

        Attributes[GameAttributes.Skill, 30592] = 1;
        Attributes[GameAttributes.Resource_Degeneration_Prevented] = false;
        Attributes[GameAttributes.Resource_Degeneration_Stop_Point] = 0;
    }

    public void SetAttributesBuffs()
    {
        Attributes[GameAttributes.Buff_Exclusive_Type_Active, 0x33C40] = true;
        Attributes[GameAttributes.Buff_Icon_End_Tick0, 0x00033C40] = 0x000003FB;
        Attributes[GameAttributes.Buff_Icon_Start_Tick0, 0x00033C40] = 0x00000077;
        Attributes[GameAttributes.Buff_Icon_Count0, 0x00033C40] = 1;
        Attributes[GameAttributes.Buff_Exclusive_Type_Active, 0xCE11] = true;
        Attributes[GameAttributes.Buff_Icon_Count0, 0x0000CE11] = 1;
        Attributes[GameAttributes.Buff_Visual_Effect, 0xFFFFF] = true;
        if (CurrentWingsPowerId != -1)
        {
            Attributes[GameAttributes.Buff_Exclusive_Type_Active, CurrentWingsPowerId] = true;
            Attributes[GameAttributes.Power_Buff_0_Visual_Effect_None, CurrentWingsPowerId] = true;
            Attributes[GameAttributes.Buff_Icon_Start_Tick0, CurrentWingsPowerId] = 0;
            Attributes[GameAttributes.Buff_Icon_End_Tick0, CurrentWingsPowerId] = 100;
            Attributes[GameAttributes.Buff_Icon_Count0, CurrentWingsPowerId] = 1;
        }
    }

    public void SetAttributesDamage()
    {
        Attributes[GameAttributes.Primary_Damage_Attribute] = (int)Toon.HeroTable.CoreAttribute + 1;
        Attributes[GameAttributes.Attacks_Per_Second_Percent_Cap] = 4f;
    }

    public void SetAttributesRessources()
    {
        Attributes[GameAttributes.Resource_Type_Primary] = (int)Toon.HeroTable.PrimaryResource + 1;
        Attributes[GameAttributes.Resource_Max, Attributes[GameAttributes.Resource_Type_Primary] - 1] =
            Toon.HeroTable.PrimaryResourceBase;
        Attributes[GameAttributes.Resource_Max_Bonus, Attributes[GameAttributes.Resource_Type_Primary] - 1] = 0;
        Attributes[GameAttributes.Resource_Factor_Level, Attributes[GameAttributes.Resource_Type_Primary] - 1] =
            Toon.HeroTable.PrimaryResourceFactorLevel;
        Attributes[GameAttributes.Resource_Percent, Attributes[GameAttributes.Resource_Type_Primary] - 1] = 0;
        Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Attributes[GameAttributes.Resource_Type_Primary] - 1] =
            Toon.HeroTable.PrimaryResourceRegen;
        Attributes[GameAttributes.Resource_Regen_Stop_Regen] = false;
        // The other classes gather theirs from nothing.
        if (Toon.Class is ToonClass.Necromancer or ToonClass.Wizard or ToonClass.WitchDoctor or ToonClass.DemonHunter)
            Attributes[GameAttributes.Resource_Cur, PrimaryResourceID] = GetMaxResource(PrimaryResourceID);

        if (Toon.HeroTable.SecondaryResource != GameBalance.HeroTable.Resource.None)
        {
            Attributes[GameAttributes.Resource_Type_Secondary] = (int)Toon.HeroTable.SecondaryResource + 1;
            Attributes[GameAttributes.Resource_Max, (int)Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                Toon.HeroTable.SecondaryResourceBase;
            Attributes[GameAttributes.Resource_Max_Bonus, Attributes[GameAttributes.Resource_Type_Secondary] - 1] = 0;
            Attributes[GameAttributes.Resource_Percent, Attributes[GameAttributes.Resource_Type_Secondary] - 1] = 0;
            Attributes[GameAttributes.Resource_Factor_Level,
                    (int)Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                Toon.HeroTable.SecondaryResourceFactorLevel;
            Attributes[GameAttributes.Resource_Cur, (int)Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                GetMaxResource((int)Toon.HeroTable.SecondaryResource + 1);
            Attributes[GameAttributes.Resource_Regen_Per_Second,
                (int)Attributes[GameAttributes.Resource_Type_Secondary] - 1] = Toon.HeroTable.SecondaryResourceRegen;
        }

        Attributes[GameAttributes.Get_Hit_Recovery_Per_Level] = (int)Toon.HeroTable.GetHitRecoveryPerLevel;
        Attributes[GameAttributes.Get_Hit_Recovery_Base] = (int)Toon.HeroTable.GetHitRecoveryBase;

        Attributes[GameAttributes.Get_Hit_Max_Per_Level] = (int)Toon.HeroTable.GetHitMaxPerLevel;
        Attributes[GameAttributes.Get_Hit_Max_Base] = (int)Toon.HeroTable.GetHitMaxBase;
    }

    public void SetAttributesClassSpecific()
    {
        switch (Toon.Class)
        {
            case ToonClass.Barbarian:
                Attributes[GameAttributes.Skill, 30078] = 1;
                Attributes[GameAttributes.Trait, 30078] = 1;
                Attributes[GameAttributes.Buff_Exclusive_Type_Active, 30078] = true;
                Attributes[GameAttributes.Buff_Icon_Count0, 30078] = 1;
                break;
            case ToonClass.DemonHunter:
                break;
            case ToonClass.Crusader:
                Attributes[GameAttributes.Skill, 0x000418F2] = 1;
                Attributes[GameAttributes.Skill, 0x00045CCF] = 1;
                Attributes[GameAttributes.Skill, 0x000564D4] = 1;

                break;
            case ToonClass.Monk:
                Attributes[GameAttributes.Skill, 0x0000CE11] = 1;
                Attributes[GameAttributes.Trait, 0x0000CE11] = 1;
                Attributes[GameAttributes.Buff_Exclusive_Type_Active, 0xCE11] = true;
                Attributes[GameAttributes.Buff_Icon_Count0, 0x0000CE11] = 1;
                break;
            case ToonClass.WitchDoctor:
                break;
            case ToonClass.Wizard:
                break;
        }
    }

    public void SetAttributesMovement()
    {
        Attributes[GameAttributes.Movement_Scalar_Cap] = 3f;
        Attributes[GameAttributes.Movement_Scalar] = 1f;
        Attributes[GameAttributes.Walking_Rate] = Toon.HeroTable.WalkingRate;
        Attributes[GameAttributes.Running_Rate] = Toon.HeroTable.RunningRate;
        Attributes[GameAttributes.Experience_Bonus] = 0f;
        Attributes[GameAttributes.Sprinting_Rate] = Toon.HeroTable.SprintRate * 2;
        Attributes[GameAttributes.Strafing_Rate] = Toon.HeroTable.SprintRate * 2;
    }

    public void SetAttributesMisc()
    {
        Attributes[GameAttributes.Disabled] = true;
        Attributes[GameAttributes.Loading] = true;
        Attributes[GameAttributes.Loading_Player_ACD] = PlayerIndex;
        Attributes[GameAttributes.Invulnerable] = true;
        Attributes[GameAttributes.Hidden] = false;
        Attributes[GameAttributes.Immobolize] = true;
        Attributes[GameAttributes.Untargetable] = true;
        Attributes[GameAttributes.CantStartDisplayedPowers] = true;
        Attributes[GameAttributes.IsContentRestrictedActor] = true;
        Attributes[GameAttributes.Cannot_Dodge] = false;
        Attributes[GameAttributes.Trait, 0x0000CE11] = 1;
        Attributes[GameAttributes.TeamID] = 2;
        Attributes[GameAttributes.Stash_Tabs_Purchased_With_Gold] = 5;
        Attributes[GameAttributes.Stash_Tabs_Rewarded_By_Achievements] = 5;
        Attributes[GameAttributes.Backpack_Slots] = 60;
        Attributes[GameAttributes.General_Cooldown] = 0;
    }

    public void RefreshAttributes()
    {
        SetAttributesByItems();
        SetAttributesByItemProcs();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        Attributes.BroadcastChangedIfRevealed();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    public void SetAttributesByParagon()
    {
        var paragon = PlaysChallengeHero ? ChallengeRifts.HeroParagon : Toon.ParagonLevel;
        var baseParagonPoints = Math.Min(paragon, 800);
        var extraParagonPoints = Math.Max(0, paragon - 800);
        for (var i = 0; i < 4; i++)
        {
            Attributes[GameAttributes.Paragon_Bonus_Points_Available, i] = baseParagonPoints / 4;
            if (i < baseParagonPoints % 4) Attributes[GameAttributes.Paragon_Bonus_Points_Available, i]++;
        }

        Attributes[GameAttributes.Paragon_Bonus_Points_Available, 0] += extraParagonPoints;

        var assigned_bonuses = ParagonBonuses;

        var bonus_ids = ItemGenerator.GetParagonBonusTable(Toon.Class);

        foreach (var bonus in bonus_ids)
        {
            var slot_index = bonus.Category * 4 + bonus.Index - 1;

            Attributes[GameAttributes.Paragon_Bonus_Points_Available, bonus.Category] -= assigned_bonuses[slot_index];

            Attributes[GameAttributes.Paragon_Bonus, bonus.Hash] = assigned_bonuses[slot_index];

            float result;
            if (FormulaScript.Evaluate(bonus.AttributeSpecifiers[0].Formula.ToArray(), new ItemRandomHelper(0),
                    out result, level: Attributes[GameAttributes.Level]))
            {
                if (bonus.AttributeSpecifiers[0].AttributeId == 104)
                {
                    foreach (var damageType in DamageType.AllTypes)
                        Attributes[GameAttributes.Resistance, damageType.AttributeKey] +=
                            result * assigned_bonuses[slot_index];
                }
                else
                {
                    if (GameAttributes.Attributes[bonus.AttributeSpecifiers[0].AttributeId] is GameAttributeF)
                    {
                        var attr = GameAttributes.Attributes[bonus.AttributeSpecifiers[0].AttributeId] as GameAttributeF;
                        if (bonus.AttributeSpecifiers[0].SNOParam != -1)
                            Attributes[attr, bonus.AttributeSpecifiers[0].SNOParam] +=
                                result * assigned_bonuses[slot_index];
                        else
                            Attributes[attr] += result * assigned_bonuses[slot_index];
                    }
                    else if (GameAttributes.Attributes[bonus.AttributeSpecifiers[0].AttributeId] is GameAttributeI)
                    {
                        var attr = GameAttributes.Attributes[bonus.AttributeSpecifiers[0].AttributeId] as GameAttributeI;
                        if (bonus.AttributeSpecifiers[0].SNOParam != -1)
                            Attributes[attr, bonus.AttributeSpecifiers[0].SNOParam] +=
                                (int)(result * assigned_bonuses[slot_index]);
                        else
                            Attributes[attr] += (int)(result * assigned_bonuses[slot_index]);
                    }
                }
            }
        }

        AltarOfRites.Apply(this);
    }

    public float PercHPbeforeChange = 0;

    private float _apsPercentFromItems, _apsBonusFromItems;

    public void SetAttributesByItems()
    {
        const float nonPhysDefault = 0f;
        var MaxHPOld = Attributes[GameAttributes.Hitpoints_Max_Total];
        var PercentOfOld = Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
        PercHPbeforeChange = Attributes[GameAttributes.Hitpoints_Cur] /
                             (Attributes[GameAttributes.Hitpoints_Max_Total] / 100);
        ;

        var damageAttributeMinValues = new Dictionary<DamageType, float[]>
        {
            { DamageType.Physical, new[] { 2f, 2f } },
            { DamageType.Arcane, new[] { nonPhysDefault, nonPhysDefault } },
            { DamageType.Cold, new[] { nonPhysDefault, nonPhysDefault } },
            { DamageType.Fire, new[] { nonPhysDefault, nonPhysDefault } },
            { DamageType.Holy, new[] { nonPhysDefault, nonPhysDefault } },
            { DamageType.Lightning, new[] { nonPhysDefault, nonPhysDefault } },
            { DamageType.Poison, new[] { nonPhysDefault, nonPhysDefault } }
        };

        foreach (var damageType in DamageType.AllTypes)
        {

            Attributes[GameAttributes.Damage_Weapon_Min, damageType.AttributeKey] =
                Math.Max(Inventory.GetItemBonus(GameAttributes.Damage_Weapon_Min_Total, damageType.AttributeKey),
                    damageAttributeMinValues[damageType][0]) +
                Inventory.GetItemBonus(GameAttributes.Damage_Min, damageType.AttributeKey);
            Attributes[GameAttributes.Damage_Weapon_Min, damageType.AttributeKey] -=
                Inventory.AdjustDualWieldMin(damageType);
            Attributes[GameAttributes.Damage_Weapon_Delta, damageType.AttributeKey] =
                Math.Max(Inventory.GetItemBonus(GameAttributes.Damage_Weapon_Delta_Total, damageType.AttributeKey),
                    damageAttributeMinValues[damageType][1]) +
                Inventory.GetItemBonus(GameAttributes.Damage_Delta, damageType.AttributeKey);
            Attributes[GameAttributes.Damage_Weapon_Delta, damageType.AttributeKey] -=
                Inventory.AdjustDualWieldDelta(damageType);

            Attributes[GameAttributes.Damage_Weapon_Bonus_Min, damageType.AttributeKey] = 0f;
            Attributes[GameAttributes.Damage_Weapon_Bonus_Min_X1, damageType.AttributeKey] = 0f;
            Attributes[GameAttributes.Damage_Weapon_Bonus_Delta, damageType.AttributeKey] = 0f;
            Attributes[GameAttributes.Damage_Weapon_Bonus_Delta_X1, damageType.AttributeKey] = 0f;
            Attributes[GameAttributes.Damage_Weapon_Bonus_Flat, damageType.AttributeKey] = 0f;

            Attributes[GameAttributes.Damage_Type_Percent_Bonus, damageType.AttributeKey] =
                Inventory.GetItemBonus(GameAttributes.Damage_Type_Percent_Bonus, damageType.AttributeKey);
            Attributes[GameAttributes.Damage_Dealt_Percent_Bonus, damageType.AttributeKey] =
                Inventory.GetItemBonus(GameAttributes.Damage_Dealt_Percent_Bonus, damageType.AttributeKey);

            Attributes[GameAttributes.Resistance, damageType.AttributeKey] =
                Inventory.GetItemBonus(GameAttributes.Resistance, damageType.AttributeKey);
            Attributes[GameAttributes.Damage_Percent_Reduction_From_Type, damageType.AttributeKey] =
                Inventory.GetItemBonus(GameAttributes.Damage_Percent_Reduction_From_Type, damageType.AttributeKey);
            Attributes[GameAttributes.Amplify_Damage_Type_Percent, damageType.AttributeKey] =
                Inventory.GetItemBonus(GameAttributes.Amplify_Damage_Type_Percent, damageType.AttributeKey);
        }

        for (var i = 0; i < 4; i++)
            Attributes[GameAttributes.Damage_Percent_Bonus_Vs_Monster_Type, i] =
                Inventory.GetItemBonus(GameAttributes.Damage_Percent_Bonus_Vs_Monster_Type, i);

        Attributes[GameAttributes.Resistance_All] = Inventory.GetItemBonus(GameAttributes.Resistance_All);
        Attributes[GameAttributes.Resistance_Percent_All] = Inventory.GetItemBonus(GameAttributes.Resistance_Percent_All);
        Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] =
            Inventory.GetItemBonus(GameAttributes.Damage_Percent_Reduction_From_Melee);
        Attributes[GameAttributes.Damage_Percent_Reduction_From_Ranged] =
            Inventory.GetItemBonus(GameAttributes.Damage_Percent_Reduction_From_Ranged);

        Attributes[GameAttributes.Thorns_Fixed, 0] = Inventory.GetItemBonus(GameAttributes.Thorns_Fixed, 0);

        _armorFromItems = Inventory.GetItemBonus(GameAttributes.Armor_Item_Total);
        Attributes[GameAttributes.Armor_Item] = _armorFromItems;
        Attributes[GameAttributes.Armor_Bonus_Item] = 0;
        Attributes[GameAttributes.Armor_Item_Percent] = 0;
        var allStatsBonus = Inventory.GetItemBonus(GameAttributes.Stats_All_Bonus);
        Attributes[GameAttributes.Strength_Item] = Inventory.GetItemBonus(GameAttributes.Strength_Item);
        Attributes[GameAttributes.Strength_Item] += allStatsBonus;
        Attributes[GameAttributes.Vitality_Item] = Inventory.GetItemBonus(GameAttributes.Vitality_Item);
        Attributes[GameAttributes.Vitality_Item] += allStatsBonus;
        Attributes[GameAttributes.Dexterity_Item] =
            Inventory.GetItemBonus(GameAttributes.Dexterity_Item);
        Attributes[GameAttributes.Dexterity_Item] += allStatsBonus;
        Attributes[GameAttributes.Intelligence_Item] =
            Inventory.GetItemBonus(GameAttributes.Intelligence_Item);
        Attributes[GameAttributes.Intelligence_Item] += allStatsBonus;

        Attributes[GameAttributes.Core_Attributes_From_Item_Bonus_Multiplier] = 1;

        Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus] =
            Inventory.GetItemBonus(GameAttributes.Hitpoints_Max_Percent_Bonus);
        Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Item] =
            Inventory.GetItemBonus(GameAttributes.Hitpoints_Max_Percent_Bonus_Item);
        Attributes[GameAttributes.Hitpoints_Max_Bonus] = Inventory.GetItemBonus(GameAttributes.Hitpoints_Max_Bonus);

        Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] =
            Inventory.GetItemBonus(GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource);

        Attributes[GameAttributes.Attacks_Per_Second] = Inventory.GetAPS();

        var apsPercentItems = Inventory.GetItemBonus(GameAttributes.Attacks_Per_Second_Item_Percent) +
            Inventory.GetItemBonus(GameAttributes.Attacks_Per_Second_Percent);
        Attributes[GameAttributes.Attacks_Per_Second_Percent] += apsPercentItems - _apsPercentFromItems;
        _apsPercentFromItems = apsPercentItems;
        var apsBonusItems = Inventory.GetItemBonus(GameAttributes.Attacks_Per_Second_Item_Bonus);
        Attributes[GameAttributes.Attacks_Per_Second_Bonus] += apsBonusItems - _apsBonusFromItems;
        _apsBonusFromItems = apsBonusItems;
        Attributes[GameAttributes.Attacks_Per_Second_Item] = Inventory.IsDualWielding()
            ? Inventory.GetAPS()
            : Inventory.GetItemBonus(GameAttributes.Attacks_Per_Second_Item);
        var a = Attributes[GameAttributes.Attacks_Per_Second];
        var b = Attributes[GameAttributes.Attacks_Per_Second_Percent];
        var c = Attributes[GameAttributes.Attacks_Per_Second_Bonus];
        var d = Attributes[GameAttributes.Attacks_Per_Second_Item];
        var e = Attributes[GameAttributes.Attacks_Per_Second_Item_CurrentHand];
        var f = Attributes[GameAttributes.Attacks_Per_Second_Item_Bonus];
        var g = Attributes[GameAttributes.Attacks_Per_Second_Percent_Subtotal];
        var h = Attributes[GameAttributes.Attacks_Per_Second_Percent_Cap];
        var j = Attributes[GameAttributes.Attacks_Per_Second_Percent_Uncapped];
        var k = Attributes[GameAttributes.Attacks_Per_Second_Percent_Reduction];
        var o = Attributes[GameAttributes.Attacks_Per_Second_Total];

        if (Attributes[GameAttributes.Attacks_Per_Second_Total] < 1)
            Attributes[GameAttributes.Attacks_Per_Second] = 1.0f;
        Attributes[GameAttributes.Crit_Percent_Bonus_Capped] =
            Inventory.GetItemBonus(GameAttributes.Crit_Percent_Bonus_Capped);
        Attributes[GameAttributes.Weapon_Crit_Chance] = 0.05f + Inventory.GetItemBonus(GameAttributes.Weapon_Crit_Chance);
        Attributes[GameAttributes.Weapon_Crit_Chance_MainHand] = Attributes[GameAttributes.Weapon_Crit_Chance];
        Attributes[GameAttributes.Weapon_Crit_Chance_OffHand] = Attributes[GameAttributes.Weapon_Crit_Chance];
        Attributes[GameAttributes.Crit_Damage_Percent] = Inventory.GetItemBonus(GameAttributes.Crit_Damage_Percent);

        Attributes[GameAttributes.Splash_Damage_Effect_Percent] =
            Inventory.GetItemBonus(GameAttributes.Splash_Damage_Effect_Percent);

        Attributes[GameAttributes.On_Hit_Fear_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Fear_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Fear_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Stun_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Stun_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Stun_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Blind_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Blind_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Blind_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Freeze_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Freeze_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Freeze_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Chill_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Chill_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Chill_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Slow_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Slow_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Slow_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Immobilize_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Immobilize_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Immobilize_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Knockback_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Knockback_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Knockback_Proc_Chance);
        Attributes[GameAttributes.On_Hit_Bleed_Proc_Chance] =
            Inventory.GetItemBonus(GameAttributes.On_Hit_Bleed_Proc_Chance) +
            Inventory.GetItemBonus(GameAttributes.Weapon_On_Hit_Bleed_Proc_Chance);

        Attributes[GameAttributes.Running_Rate] =
            Toon.HeroTable.RunningRate + Inventory.GetItemBonus(GameAttributes.Running_Rate);
        Attributes[GameAttributes.Movement_Scalar_Uncapped_Bonus] =
            Inventory.GetItemBonus(GameAttributes.Movement_Scalar_Uncapped_Bonus);
        Attributes[GameAttributes.Movement_Scalar] = Inventory.GetItemBonus(GameAttributes.Movement_Scalar) + 1.0f;

        Attributes[GameAttributes.Magic_Find] = Inventory.GetMagicFind();
        Attributes[GameAttributes.Gold_Find] = Inventory.GetGoldFind();

        Attributes[GameAttributes.Gold_PickUp_Radius] = 5f + Inventory.GetItemBonus(GameAttributes.Gold_PickUp_Radius);

        Attributes[GameAttributes.Experience_Bonus] = Inventory.GetItemBonus(GameAttributes.Experience_Bonus);
        Attributes[GameAttributes.Experience_Bonus_Percent] =
            Inventory.GetItemBonus(GameAttributes.Experience_Bonus_Percent);

        Attributes[GameAttributes.Resistance_Freeze] = Inventory.GetItemBonus(GameAttributes.Resistance_Freeze);
        Attributes[GameAttributes.Resistance_Penetration] = Inventory.GetItemBonus(GameAttributes.Resistance_Penetration);
        Attributes[GameAttributes.Resistance_Percent] = Inventory.GetItemBonus(GameAttributes.Resistance_Percent);
        Attributes[GameAttributes.Resistance_Root] = Inventory.GetItemBonus(GameAttributes.Resistance_Root);
        Attributes[GameAttributes.Resistance_Stun] = Inventory.GetItemBonus(GameAttributes.Resistance_Stun);
        Attributes[GameAttributes.Resistance_StunRootFreeze] =
            Inventory.GetItemBonus(GameAttributes.Resistance_StunRootFreeze);

        Attributes[GameAttributes.Dodge_Chance_Bonus] = Inventory.GetItemBonus(GameAttributes.Dodge_Chance_Bonus);

        Attributes[GameAttributes.Block_Amount_Item_Min] = Inventory.GetItemBonus(GameAttributes.Block_Amount_Item_Min);
        Attributes[GameAttributes.Block_Amount_Item_Delta] =
            Inventory.GetItemBonus(GameAttributes.Block_Amount_Item_Delta);
        Attributes[GameAttributes.Block_Amount_Bonus_Percent] =
            Inventory.GetItemBonus(GameAttributes.Block_Amount_Bonus_Percent);
        Attributes[GameAttributes.Block_Chance] = Inventory.GetItemBonus(GameAttributes.Block_Chance_Item_Total);

        Attributes[GameAttributes.Power_Cooldown_Reduction_Percent] = 0;
        Attributes[GameAttributes.Health_Globe_Bonus_Health] =
            Inventory.GetItemBonus(GameAttributes.Health_Globe_Bonus_Health);

        Attributes[GameAttributes.Hitpoints_Regen_Per_Second] =
            Inventory.GetItemBonus(GameAttributes.Hitpoints_Regen_Per_Second) + Toon.HeroTable.HPRegen;

        Attributes[GameAttributes.Resource_Cost_Reduction_Percent_All] =
            Inventory.GetItemBonus(GameAttributes.Resource_Cost_Reduction_Percent_All);
        Attributes[GameAttributes.Resource_Cost_Reduction_Percent, (int)Toon.HeroTable.PrimaryResource] =
            Inventory.GetItemBonus(GameAttributes.Resource_Cost_Reduction_Percent, (int)Toon.HeroTable.PrimaryResource);
        Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Toon.HeroTable.PrimaryResource] =
            Toon.HeroTable.PrimaryResourceRegen + Inventory.GetItemBonus(GameAttributes.Resource_Regen_Per_Second,
                (int)Toon.HeroTable.PrimaryResource);
        Attributes[GameAttributes.Resource_Regen_Bonus_Percent, (int)Toon.HeroTable.PrimaryResource] =
            Inventory.GetItemBonus(GameAttributes.Resource_Regen_Bonus_Percent, (int)Toon.HeroTable.PrimaryResource);

        Attributes[GameAttributes.Resource_Cost_Reduction_Percent, (int)Toon.HeroTable.SecondaryResource] =
            Inventory.GetItemBonus(GameAttributes.Resource_Cost_Reduction_Percent,
                (int)Toon.HeroTable.SecondaryResource);
        Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Toon.HeroTable.SecondaryResource] =
            Toon.HeroTable.SecondaryResourceRegen + Inventory.GetItemBonus(GameAttributes.Resource_Regen_Per_Second,
                (int)Toon.HeroTable.SecondaryResource);
        Attributes[GameAttributes.Resource_Regen_Bonus_Percent, (int)Toon.HeroTable.SecondaryResource] =
            Inventory.GetItemBonus(GameAttributes.Resource_Regen_Bonus_Percent, (int)Toon.HeroTable.SecondaryResource);

        Attributes[GameAttributes.Resource_On_Hit] = 0;
        Attributes[GameAttributes.Resource_On_Hit, 0] = Inventory.GetItemBonus(GameAttributes.Resource_On_Hit, 0);
        Attributes[GameAttributes.Resource_On_Crit, 1] = Inventory.GetItemBonus(GameAttributes.Resource_On_Crit, 1);

        Attributes[GameAttributes.Steal_Health_Percent] =
            Inventory.GetItemBonus(GameAttributes.Steal_Health_Percent) * 0.1f;
        Attributes[GameAttributes.Hitpoints_On_Hit] = Inventory.GetItemBonus(GameAttributes.Hitpoints_On_Hit);
        Attributes[GameAttributes.Hitpoints_On_Kill] = Inventory.GetItemBonus(GameAttributes.Hitpoints_On_Kill);
        Attributes[GameAttributes.Damage_Weapon_Percent_Bonus] =
            Inventory.GetItemBonus(GameAttributes.Damage_Weapon_Percent_Bonus);
        Attributes[GameAttributes.Damage_Percent_Bonus_Vs_Elites] =
            Inventory.GetItemBonus(GameAttributes.Damage_Percent_Bonus_Vs_Elites);
        Attributes[GameAttributes.Power_Cooldown_Reduction_Percent] = 0.5f;
        Attributes[GameAttributes.Power_Cooldown_Reduction_Percent_All] =
            Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction_Percent_All);
        Attributes[GameAttributes.Crit_Percent_Bonus_Uncapped] =
            Inventory.GetItemBonus(GameAttributes.Crit_Percent_Bonus_Uncapped);

        switch (Toon.Class)
        {
            case ToonClass.Barbarian:
                Attributes[GameAttributes.Power_Resource_Reduction, 80028] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 80028);
                Attributes[GameAttributes.Power_Resource_Reduction, 70472] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 70472);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 79242] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 79242);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 80263] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 80263);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 78548] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 78548);
                Attributes[GameAttributes.Power_Resource_Reduction, 93885] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 93885);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 86989] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 86989);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 96296] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 96296);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 109342] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 109342);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 159169] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 159169);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 93885] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 93885);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 69979] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 69979);
                break;
            case ToonClass.DemonHunter:
                Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.SecondaryResource] =
                    Inventory.GetItemBonus(GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.SecondaryResource);
                Attributes[GameAttributes.Bow] = Inventory.GetItemBonus(GameAttributes.Bow);
                Attributes[GameAttributes.Crossbow] = Inventory.GetItemBonus(GameAttributes.Crossbow);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 129215] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 129215);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 134209] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 134209);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 77552] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 77552);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 75873] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 75873);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 86610] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 86610);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 131192] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 131192);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 131325] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 131325);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 77649] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 77649);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 134030] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 134030);
                Attributes[GameAttributes.Power_Resource_Reduction, 129214] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 129214);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 75301] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 75301);
                Attributes[GameAttributes.Power_Resource_Reduction, 131366] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 131366);
                Attributes[GameAttributes.Power_Resource_Reduction, 129213] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 129213);
                break;
            case ToonClass.Monk:
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 95940] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 95940);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 96019] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 96019);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 96311] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 96311);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 97328] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 97328);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 96090] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 96090);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 97110] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 97110);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 121442] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 121442);
                Attributes[GameAttributes.Power_Resource_Reduction, 111676] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 111676);
                Attributes[GameAttributes.Power_Resource_Reduction, 223473] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 223473);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 96033] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 96033);
                break;
            case ToonClass.WitchDoctor:
                Attributes[GameAttributes.Power_Resource_Reduction, 105963] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 105963);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 103181] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 103181);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 106465] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 106465);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 83602] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 83602);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 108506] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 108506);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 69866] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 69866);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 69867] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 69867);
                Attributes[GameAttributes.Power_Resource_Reduction, 74003] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 74003);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 70455] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 103181);
                Attributes[GameAttributes.Power_Resource_Reduction, 67567] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 67567);
                Attributes[GameAttributes.Power_Cooldown_Reduction, 134837] =
                    Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction, 134837);
                Attributes[GameAttributes.Power_Cooldown_Reduction, 67600] =
                    Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction, 67600);
                Attributes[GameAttributes.Power_Cooldown_Reduction, 102573] =
                    Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction, 102573);
                Attributes[GameAttributes.Power_Cooldown_Reduction, 30624] =
                    Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction, 30624);
                break;
            case ToonClass.Wizard:
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 30744] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 30744);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 30783] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 30783);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 71548] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 71548);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 1765] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 1765);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 30668] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 30668);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 77113] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 77113);
                Attributes[GameAttributes.Power_Resource_Reduction, 91549] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 91549);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 87525] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 87525);
                Attributes[GameAttributes.Power_Crit_Percent_Bonus, 93395] =
                    Inventory.GetItemBonus(GameAttributes.Power_Crit_Percent_Bonus, 93395);
                Attributes[GameAttributes.Power_Resource_Reduction, 134456] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 134456);
                Attributes[GameAttributes.Power_Resource_Reduction, 30725] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 30725);
                Attributes[GameAttributes.Power_Duration_Increase, 30680] =
                    Inventory.GetItemBonus(GameAttributes.Power_Duration_Increase, 30680);
                Attributes[GameAttributes.Power_Resource_Reduction, 69190] =
                    Inventory.GetItemBonus(GameAttributes.Power_Resource_Reduction, 69190);
                Attributes[GameAttributes.Power_Cooldown_Reduction, 168344] =
                    Inventory.GetItemBonus(GameAttributes.Power_Cooldown_Reduction, 168344);
                Attributes[GameAttributes.Power_Damage_Percent_Bonus, 71548] =
                    Inventory.GetItemBonus(GameAttributes.Power_Damage_Percent_Bonus, 71548);
                break;
        }
    }

    public void UpdatePercentageHP(float percent)
    {
        var m = Attributes[GameAttributes.Hitpoints_Max_Total];
        Attributes[GameAttributes.Hitpoints_Cur] = percent * Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
        Attributes.BroadcastChangedIfRevealed();
    }

    public void UpdatePercentageHP()
    {
    }

    public void SetAttributesByGems()
    {
        Inventory.SetGemBonuses();
        UpdateLegacyOfDreams();
    }

    private static readonly int LegacyOfDreamsGbid = StringHashHelper.HashItemName("Unique_Gem_023_x1");

    public float LegacyOfDreamsDamage { get; private set; } = 1f;
    public float LegacyOfDreamsDamageTaken { get; private set; } = 1f;
    public int? LegacyOfDreamsRank { get; private set; }
    public int LegacyOfDreamsLegendaryItems { get; private set; }
    public int LegacyOfDreamsAncientItems { get; private set; }
    public bool LegacyOfDreamsSetBonusActive { get; private set; }

    private void UpdateLegacyOfDreams()
    {
        LegacyOfDreamsDamage = LegacyOfDreamsDamageTaken = 1f;
        LegacyOfDreamsRank = null;
        LegacyOfDreamsLegendaryItems = LegacyOfDreamsAncientItems = 0;
        LegacyOfDreamsSetBonusActive = false;
        var equipped = Inventory.GetEquippedItems();
        var gem = equipped.SelectMany(item => item.Gems).FirstOrDefault(g => g.GBHandle.GBID == LegacyOfDreamsGbid);
        if (gem == null) return;

        var rank = gem.Attributes[GameAttributes.Jewel_Rank];
        LegacyOfDreamsRank = rank;
        var legendaries = equipped.Where(i => i.Attributes[GameAttributes.Item_Quality_Level] >= 9).ToList();
        LegacyOfDreamsLegendaryItems = legendaries.Count;
        LegacyOfDreamsAncientItems = legendaries.Count(i => i.Attributes[GameAttributes.Ancient_Rank] > 0);
        LegacyOfDreamsSetBonusActive = Inventory.HasSetBonus();
        if (LegacyOfDreamsSetBonusActive) return;
        foreach (var item in legendaries)
        {
            var times = rank >= 25 && item.Attributes[GameAttributes.Ancient_Rank] > 0 ? 2 : 1;
            LegacyOfDreamsDamage += times * 0.0375f * (rank + 1);
            LegacyOfDreamsDamageTaken -= times * 0.02f;
        }
    }

    public void SetAttributesByItemProcs()
    {
        EquippedLegendaryPowers.ApplyStoneOfJordan(this, EquippedLegendaryPowers.Elements(Toon.Class));
        Attributes[GameAttributes.Item_Power_Passive, 248776] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 248776);
        Attributes[GameAttributes.Item_Power_Passive, 248629] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 248629);
        Attributes[GameAttributes.Item_Power_Passive, 247640] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 247640);
        Attributes[GameAttributes.Item_Power_Passive, 249963] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 249963);
        Attributes[GameAttributes.Item_Power_Passive, 249954] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 249954);
        Attributes[GameAttributes.Item_Power_Passive, 246116] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 246116);
        Attributes[GameAttributes.Item_Power_Passive, 247724] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 247724);
        Attributes[GameAttributes.Item_Power_Passive, 245741] =
            Inventory.GetItemBonus(GameAttributes.Item_Power_Passive, 245741);
    }

    public void SetAttributesByItemSets()
    {
        Attributes[GameAttributes.Strength] = Strength;
        Attributes[GameAttributes.Dexterity] = Dexterity;
        Attributes[GameAttributes.Vitality] = Vitality;
        Attributes[GameAttributes.Intelligence] = Intelligence;
        Attributes.BroadcastChangedIfRevealed();

        Inventory.SetItemSetBonuses();
    }

    public void SetAttributesByPassives()
    {
        Attributes[GameAttributes.Damage_Percent_All_From_Skills] = 0;
        Attributes[GameAttributes.Armor_Item] = _armorFromItems;
        Attributes[GameAttributes.Allow_2H_And_Shield] = false;
        Attributes[GameAttributes.Cannot_Dodge] = false;

        foreach (var passiveId in SkillSet.PassiveSkills)
            switch (Toon.Class)
            {
                case ToonClass.Barbarian:
                    switch (passiveId)
                    {
                        case 217819:
                            Attributes[GameAttributes.Armor_Item] += Attributes[GameAttributes.Vitality_Total] * 0.50f;
                            break;
                        case 205228:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] += 20;
                            Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Toon.HeroTable.PrimaryResource] =
                                Attributes[GameAttributes.Resource_Regen_Per_Second,
                                    (int)Toon.HeroTable.PrimaryResource] * 1.1f;
                            Attributes[GameAttributes.Resource_Cur, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceBase + Attributes[GameAttributes.Resource_Max_Bonus,
                                    (int)Toon.HeroTable.PrimaryResource];
                            break;
                        case 205848:
                            Attributes[GameAttributes.Armor_Item] *= 1.25f;
                            break;
                        case 205707:
                            Attributes[GameAttributes.CrowdControl_Reduction] += 0.3f;
                            break;
                        case 206147:
                            var weapon = Inventory.GetEquippedWeapon();
                            if (weapon != null)
                            {
                                var name = weapon.ItemDefinition.Name.ToLower();
                                if (name.Contains("sword") || name.Contains("dagger"))
                                    Attributes[GameAttributes.Damage_Weapon_Percent_Bonus] += 0.08f;
                                else if (name.Contains("axe") || name.Contains("mace"))
                                    Attributes[GameAttributes.Weapon_Crit_Chance] += 0.05f;
                                else if (name.Contains("spear") || name.Contains("polearm"))
                                    Attributes[GameAttributes.Attacks_Per_Second] *= 1.08f;
                                else if (name.Contains("mighty"))
                                    Attributes[GameAttributes.Resource_On_Hit] += 1f;
                            }

                            break;
                    }

                    break;
                case ToonClass.DemonHunter:
                    switch (passiveId)
                    {
                        case 155714:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] += 25;
                            Attributes[GameAttributes.Resource_Cur, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceBase + Attributes[GameAttributes.Resource_Max_Bonus,
                                    (int)Toon.HeroTable.PrimaryResource];
                            break;
                        case 155715:
                            World.BuffManager.RemoveBuffs(this, 155715);
                            World.BuffManager.AddBuff(this, this, new SharpshooterBuff());
                            break;
                        case 324770:
                            World.BuffManager.RemoveBuffs(this, 324770);
                            World.BuffManager.AddBuff(this, this, new AwarenessBuff());
                            break;
                        case 209734:
                            var weapon = Inventory.GetEquippedWeapon();
                            if (weapon != null)
                            {
                                var name = weapon.ItemDefinition.Name.ToLower();
                                if (name.Contains("xbow"))
                                    Attributes[GameAttributes.Crit_Damage_Percent] += 0.5f;
                                if (name.Contains("handxbow"))
                                {
                                    Attributes[GameAttributes.Crit_Percent_Bonus_Uncapped] += 0.05f;
                                }
                                else if (name.Contains("xbow"))
                                {
                                    Attributes[GameAttributes.Resource_Regen_Per_Second,
                                        (int)Toon.HeroTable.PrimaryResource] += 1f;
                                }
                                else if (name.Contains("bow"))
                                {
                                    Attributes[GameAttributes.Damage_Weapon_Percent_Bonus] += 0.08f;
                                    Attributes[GameAttributes.Damage_Percent_All_From_Skills] = 0.08f;
                                }
                            }

                            break;
                        case 155722:
                            Attributes[GameAttributes.Armor_Item] *= 1.1f;
                            Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus] += 0.1f;
                            Attributes[GameAttributes.Resistance_Percent_All] += 0.1f;
                            break;
                    }

                    break;
                case ToonClass.Monk:
                    switch (passiveId)
                    {
                        case 209029:
                            Attributes[GameAttributes.Movement_Scalar_Uncapped_Bonus] += 0.1f;
                            break;
                        case 209027:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] += 100;
                            Attributes[GameAttributes.Resource_Regen_Per_Second, 3] += 2f;
                            break;
                        case 209628:
                            Attributes[GameAttributes.Armor_Item] += Attributes[GameAttributes.Dexterity_Total] * 0.3f;
                            break;
                        case 209622:
                            Attributes[GameAttributes.Dodge_Chance_Bonus] += Math.Min(
                                (Attributes[GameAttributes.Weapon_Crit_Chance] +
                                 Attributes[GameAttributes.Crit_Percent_Bonus_Capped] +
                                 Attributes[GameAttributes.Crit_Percent_Bonus_Uncapped]) * 0.425f, 0.15f);
                            break;
                        case 209104:
                            Attributes[GameAttributes.Power_Cooldown_Reduction_Percent_All] += 0.20f;
                            break;
                        case 209656:
                            var maxResist = Math.Max(
                                Math.Max(
                                    Math.Max(Attributes[GameAttributes.Resistance, DamageType.Physical.AttributeKey],
                                        Attributes[GameAttributes.Resistance, DamageType.Cold.AttributeKey]),
                                    Attributes[GameAttributes.Resistance, DamageType.Fire.AttributeKey]),
                                Math.Max(
                                    Math.Max(Attributes[GameAttributes.Resistance, DamageType.Arcane.AttributeKey],
                                        Attributes[GameAttributes.Resistance, DamageType.Holy.AttributeKey]),
                                    Math.Max(Attributes[GameAttributes.Resistance, DamageType.Lightning.AttributeKey],
                                        Attributes[GameAttributes.Resistance, DamageType.Poison.AttributeKey]))
                            );
                            foreach (var damageType in DamageType.AllTypes)
                                Attributes[GameAttributes.Resistance, damageType.AttributeKey] = maxResist;
                            break;
                        case 209812:
                            if (Item.IsWeapon(Inventory.GetEquippedWeapon()?.ItemType) &&
                                Item.IsWeapon(Inventory.GetEquippedOffHand()?.ItemType))
                                Attributes[GameAttributes.Dodge_Chance_Bonus] += 0.35f;
                            break;
                        case 341559:
                            World.BuffManager.RemoveBuffs(this, 341559);
                            World.BuffManager.AddBuff(this, this, new MomentumCheckBuff());
                            break;
                        case 209813:
                            Attributes[GameAttributes.CrowdControl_Reduction] += 0.25f;
                            break;
                    }

                    break;
                case ToonClass.WitchDoctor:
                    switch (passiveId)
                    {
                        case 208569:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] +=
                                Attributes[GameAttributes.Resource_Max, (int)Toon.HeroTable.PrimaryResource] * 0.2f;
                            Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceRegen + (Toon.HeroTable.PrimaryResourceBase +
                                                                       Attributes[GameAttributes.Resource_Max_Bonus,
                                                                           (int)Toon.HeroTable.PrimaryResource]) / 100;
                            Attributes[GameAttributes.Resource_Cur, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceBase + Attributes[GameAttributes.Resource_Max_Bonus,
                                    (int)Toon.HeroTable.PrimaryResource];
                            break;
                        case 340910:
                            World.BuffManager.RemoveBuffs(this, 340910);
                            World.BuffManager.AddBuff(this, this, new PhysicalAttunementBuff());
                            break;
                        case 208568:
                            Attributes[GameAttributes.Hitpoints_Regen_Per_Second] +=
                                Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
                            break;
                        case 208639:
                            foreach (var minionId in Followers.Keys)
                            {
                                var minion = World.GetActorByGlobalId(minionId);
                                if (minion != null)
                                    minion.Attributes[GameAttributes.Hitpoints_Regen_Per_Second] =
                                        Inventory.GetItemBonus(GameAttributes.Hitpoints_Regen_Per_Second);
                            }

                            break;
                    }

                    break;
                case ToonClass.Wizard:
                    switch (passiveId)
                    {
                        case 208541:
                            World.BuffManager.RemoveBuffs(this, 208541);
                            World.BuffManager.AddBuff(this, this, new GalvanizingBuff());
                            break;
                        case 208473:
                            Attributes[GameAttributes.Power_Cooldown_Reduction_Percent_All] += 0.20f;
                            break;
                        case 208472:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] += 20;
                            Attributes[GameAttributes.Resource_Regen_Per_Second, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceRegen + 2.5f;
                            Attributes[GameAttributes.Resource_Cur, (int)Toon.HeroTable.PrimaryResource] =
                                Toon.HeroTable.PrimaryResourceBase + Attributes[GameAttributes.Resource_Max_Bonus,
                                    (int)Toon.HeroTable.PrimaryResource];
                            break;
                        case 208468:
                            Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += 0.17f;
                            break;
                    }

                    break;
                case ToonClass.Crusader:
                    switch (passiveId)
                    {
                        case 286177:
                            Attributes[GameAttributes.Movement_Scalar_Uncapped_Bonus] -= 0.15f;
                            Attributes[GameAttributes.Allow_2H_And_Shield] = true;
                            break;
                        case 310626:
                            Attributes[GameAttributes.Hitpoints_Regen_Per_Second] +=
                                0.005f * ScriptFormulaEvaluator.BalanceTable("Healing", Attributes[GameAttributes.Level]);
                            break;
                        case 356147:
                            Attributes[GameAttributes.Resource_Max_Bonus, (int)Toon.HeroTable.PrimaryResource] += 30;
                            break;
                        case 310804:
                            Attributes[GameAttributes.Damage_Weapon_Min, 6] *= 1.1f;
                            break;
                        case 356176:
                            World.BuffManager.RemoveBuffs(this, 356176);
                            World.BuffManager.AddBuff(this, this, new DivineFortressBuff());
                            break;
                        case 302500:
                            Attributes[GameAttributes.Cannot_Dodge] = true;
                            Attributes[GameAttributes.Block_Chance] += 0.15f;
                            break;
                        case 310783:
                            Attributes[GameAttributes.Thorns_Fixed, 0] += 87.17f * Attributes[GameAttributes.Level];
                            break;
                        case 311629:
                            World.BuffManager.RemoveBuffs(this, 311629);
                            World.BuffManager.AddBuff(this, this, new FineryBuff());
                            break;
                        case 310640:
                            World.BuffManager.RemoveBuffs(this, 310640);
                            World.BuffManager.AddBuff(this, this, new InsurmountableBuff());
                            break;
                        case 309830:
                            World.BuffManager.RemoveBuffs(this, 309830);
                            World.BuffManager.AddBuff(this, this, new IndestructibleBuff());
                            break;
                        case 356173:
                            World.BuffManager.RemoveBuffs(this, 356173);
                            World.BuffManager.AddBuff(this, this, new RenewalBuff());
                            break;
                        case 356052:
                            World.BuffManager.RemoveBuffs(this, 356052);
                            World.BuffManager.AddBuff(this, this, new ToweringShieldBuff());
                            break;
                    }

                    break;
                case ToonClass.Necromancer:
                    switch (passiveId)
                    {
                        case 470764:
                            Attributes[GameAttributes.Resource_Max_Bonus,
                                Attributes[GameAttributes.Resource_Type_Primary] - 1] += 40;
                            break;
                        case 470725:
                            World.BuffManager.RemoveBuffs(this, 470725);
                            World.BuffManager.AddBuff(this, this, new OnlyOne());
                            break;
                    }

                    break;
            }

        SetAttributesSkillSets();
    }

    public void SetAttributesSkillSets()
    {
        for (var i = 0; i < SkillSet.ActiveSkills.Length; i++)
            if (SkillSet.ActiveSkills[i].snoSkill != -1)
            {
                Attributes[GameAttributes.Skill, SkillSet.ActiveSkills[i].snoSkill] = 1;
                Attributes[GameAttributes.Rune_A, SkillSet.ActiveSkills[i].snoSkill] =
                    SkillSet.ActiveSkills[i].snoRune == 0 ? 1 : 0;
                Attributes[GameAttributes.Rune_B, SkillSet.ActiveSkills[i].snoSkill] =
                    SkillSet.ActiveSkills[i].snoRune == 1 ? 1 : 0;
                Attributes[GameAttributes.Rune_C, SkillSet.ActiveSkills[i].snoSkill] =
                    SkillSet.ActiveSkills[i].snoRune == 2 ? 1 : 0;
                Attributes[GameAttributes.Rune_D, SkillSet.ActiveSkills[i].snoSkill] =
                    SkillSet.ActiveSkills[i].snoRune == 3 ? 1 : 0;
                Attributes[GameAttributes.Rune_E, SkillSet.ActiveSkills[i].snoSkill] =
                    SkillSet.ActiveSkills[i].snoRune == 4 ? 1 : 0;

                var power = PowerLoader.CreateImplementationForPowerSNO(SkillSet.ActiveSkills[i].snoSkill);
                if (power != null && power.EvalTag(PowerKeys.SynergyPower) != -1)
                    World.PowerManager.RunPower(this, power.EvalTag(PowerKeys.SynergyPower));
            }

        for (var i = 0; i < SkillSet.PassiveSkills.Length; ++i)
            if (SkillSet.PassiveSkills[i] != -1)
            {
                Attributes[GameAttributes.Trait, SkillSet.PassiveSkills[i]] = 1;
                Attributes[GameAttributes.Skill, SkillSet.PassiveSkills[i]] = 1;
            }

        if (Toon.Class == ToonClass.Monk)
        {
            Attributes[GameAttributes.PowerBonusAttackRadius, 0x000176C4] = 20f;
            if (Attributes[GameAttributes.Rune_A, 0x00017B56] > 0)
                Attributes[GameAttributes.PowerBonusAttackRadius, 0x00017B56] = 15f;
        }
    }

    public void SetAttributesOther()
    {
        Attributes[GameAttributes.Hit_Chance] = 1f;

        Attributes[GameAttributes.Attacks_Per_Second] = 1.2f;
        Attributes[GameAttributes.Crit_Percent_Cap] = Toon.HeroTable.CritPercentCap;
        Attributes[GameAttributes.Casting_Speed] = 1f;

        Attributes[GameAttributes.Level_Cap] = Program.MAX_LEVEL;
        Attributes[GameAttributes.Level] = Level;
        Attributes[GameAttributes.Alt_Level] = ParagonLevel;
        Attributes[GameAttributes.Highest_Solo_Rift_Level] = Toon.DbToon.HighestSoloRift;
        Attributes[GameAttributes.Highest_Hero_Solo_Rift_Level] = Toon.DbToon.HighestSoloRift;
        Attributes[GameAttributes.Highest_Unlocked_Rift_Level] = Math.Max(13, Toon.DbToon.HighestUnlockedRift);
        if (Level == Program.MAX_LEVEL)
        {
            SetParagonExperience(ExperienceNext);
        }
        else
        {
            Attributes[GameAttributes.Experience_Next_Lo] = (int)(ExperienceNext % uint.MaxValue);
            Attributes[GameAttributes.Experience_Next_Hi] = (int)(ExperienceNext / uint.MaxValue);
        }

        Attributes[GameAttributes.Experience_Granted_Low] = 1000;
        Attributes[GameAttributes.Armor] = Toon.HeroTable.Armor;
        Attributes[GameAttributes.Damage_Min, 0] = Toon.HeroTable.Dmg;

        Attributes[GameAttributes.Strength] = (int)Strength;
        Attributes[GameAttributes.Dexterity] = (int)Dexterity;
        Attributes[GameAttributes.Vitality] = (int)Vitality;
        Attributes[GameAttributes.Intelligence] = (int)Intelligence;
        Attributes[GameAttributes.Core_Attributes_From_Item_Bonus_Multiplier] = 1;

        Attributes[GameAttributes.Hitpoints_Factor_Level] = Toon.HeroTable.HitpointsFactorLevel;

        Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] = (int)1;
        Attributes[GameAttributes.Hitpoints_Factor_Level] = (int)Toon.HeroTable.HitpointsFactorLevel;
        Attributes[GameAttributes.Hitpoints_Factor_Vitality] = LifePerVitality(Level);
        Attributes[GameAttributes.Hitpoints_Max] = (int)Toon.HeroTable.HitpointsMax;

        Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];

        Attributes[GameAttributes.Corpse_Resurrection_Charges] = 3;
        Attributes.BroadcastChangedIfRevealed();
    }

    #endregion

    #region game-message handling & consumers

    public void Consume(GameClient client, GameMessage message)
    {
        if (message is AssignSkillMessage skillMessage) OnAssignActiveSkill(client, skillMessage);
        else if (message is AssignTraitsMessage traitsMessage) OnAssignPassiveSkills(client, traitsMessage);
        else if (message is UnassignSkillMessage unassignSkillMessage) OnUnassignActiveSkill(client, unassignSkillMessage);
        else if (message is SwapSkillsMessage swapSkillsMessage) OnSwapSkills(swapSkillsMessage.SkillIndex, swapSkillsMessage.SkillIndex1);
        else if (message is TargetMessage targetMessage) OnObjectTargeted(client, targetMessage);
        else if (message is ACDClientTranslateMessage translateMessage) OnPlayerMovement(client, translateMessage);
        else if (message is TryWaypointMessage waypointMessage) TeleportToWaypoint(waypointMessage.nWaypoint);
        else if (message is DWordDataMessage { Id: (int)Opcodes.CancelLoopingSkillMessage })
        {
            if (IsCasting) StopCasting();
        }
        else if (message is DWordDataMessage { Id: (int)Opcodes.TeleportToWaypoint } mapWaypointMessage)
            TeleportToWaypoint(mapWaypointMessage.Field0);
        else if (message is TradeMessage tradeMessage) PlayerTrade.Handle(this, tradeMessage);
        else if (message is RequestBuyItemMessage itemMessage) OnRequestBuyItem(client, itemMessage);
        else if (message is RequestSellItemMessage sellItemMessage) OnRequestSellItem(client, sellItemMessage);
        else if (message is GBIDDataMessage { Id: (int)Opcodes.GambleMessage } gambleMessage)
            (SelectedNPC as Kadala)?.OnGamble(this, gambleMessage.Field0);
        else if (message is HirelingRequestLearnSkillMessage learnSkillMessage)
            OnHirelingRequestLearnSkill(client, learnSkillMessage);
        else if (message is HirelingRetrainMessage) OnHirelingRetrainMessage();
        else if (message is HirelingSwapAgreeMessage) OnHirelingSwapAgreeMessage();
        else if (message is PetAwayMessage awayMessage) OnHirelingDismiss(client, awayMessage);
        else if (message is ChangeUsableItemMessage usableItemMessage) OnEquipPotion(client, usableItemMessage);
        else if (message is ArtisanWindowClosedMessage) OnArtisanWindowClosed();
        else if (message is RequestTrainArtisanMessage artisanMessage) TrainArtisan(client, artisanMessage);
        else if (message is RessurectionPlayerMessage playerMessage) OnResurrectOption(client, playerMessage);
        else if (message is PlayerTranslateFacingMessage facingMessage)
            OnTranslateFacing(client, facingMessage);
        else if (message is LoopingAnimationPowerMessage powerMessage)
            OnLoopingAnimationPowerMessage(client, powerMessage);
        else if (message is SecondaryAnimationPowerMessage animationPowerMessage)
            OnSecondaryPowerMessage(client, animationPowerMessage);
        else if (message is MiscPowerMessage miscPowerMessage) OnMiscPowerMessage(client, miscPowerMessage);
        else if (message is RequestBuffCancelMessage cancelMessage) OnRequestBuffCancel(client, cancelMessage);
        else if (message is CancelChanneledSkillMessage channeledSkillMessage)
            OnCancelChanneledSkill(client, channeledSkillMessage);
        else if (message is TutorialShownMessage shownMessage) OnTutorialShown(client, shownMessage);
        else if (message is AcceptConfirmMessage confirmMessage) OnConfirm(client, confirmMessage);
        else if (message is SpendParagonPointsMessage pointsMessage)
            OnSpendParagonPointsMessage(client, pointsMessage);
        else if (message is ResetParagonPointsMessage paragonPointsMessage)
            OnResetParagonPointsMessage(client, paragonPointsMessage);
        else if (message is MailRetrieveMessage retrieveMessage) OnMailRetrieve(client, retrieveMessage);
        else if (message is MailReadMessage readMessage) OnMailRead(client, readMessage);
        else if (message is StashIconStateAssignMessage assignMessage)
            OnStashIconsAssign(client, assignMessage);
        else if (message is TransmuteItemsMessage itemsMessage) TransmuteItemsPlayer(client, itemsMessage);
        else if (message is AssignLegendaryPowerMessage legendaryPowerMessage) KanaiCube.AssignPower(this, legendaryPowerMessage);
        else if (message is RiftStartAcceptedMessage acceptedMessage) OpenNephalem(client, acceptedMessage);
        else if (message is BossEncounterAcceptMessage) InGameClient.Game.AcceptBossEncounter(this);
        else if (message is SimpleMessage { Id: (int)Opcodes.BossJoinDeclinedMessage or (int)Opcodes.BossStartDeclinedMessage }) InGameClient.Game.DeclineBossEncounter(this);
        else if (message is SimpleMessage { Id: (int)Opcodes.BossVoteContinueMessage }) InGameClient.Game.ContinueBossEncounter();
        else if (message is SimpleMessage { Id: (int)Opcodes.BossVoteCancelMessagge }) InGameClient.Game.CancelBossEncounter();
        else if (message is SimpleMessage { Id: (int)Opcodes.RiftStartDeclinedMessageg }) InGameClient.Game.Votes.CloseRiftWindow(this);
        else if (message is BoolDataMessage { Id: (int)Opcodes.RiftJoinAcceptedMessage } riftJoin) InGameClient.Game.Votes.AcceptRift(this, riftJoin.Field0);
        else if (message is SimpleMessage { Id: (int)Opcodes.RiftJoinDeclinedMessage }) InGameClient.Game.Votes.DeclineRift(this);
        else if (message is BoolDataMessage { Id: (int)Opcodes.RiftVoteContinueMessage } riftContinue) InGameClient.Game.Votes.ContinueRift(this, riftContinue.Field0);
        else if (message is SimpleMessage { Id: (int)Opcodes.RiftVoteCancelMessage }) InGameClient.Game.Votes.CancelRift(this);
        else if (message is BoolDataMessage { Id: (int)Opcodes.RiftPaymentAcceptedMessage } riftPayment) InGameClient.Game.Votes.PayRift(this, riftPayment.Field0);
        else if (message is SimpleMessage { Id: (int)Opcodes.SetDungeonAcceptMessage }) InGameClient.Game.SetDungeon.Accept(this);
        else if (message is SimpleMessage { Id: (int)Opcodes.SetDungeonJoinAcceptedMessage }) InGameClient.Game.SetDungeon.Answer(this, true);
        else if (message is SimpleMessage { Id: (int)Opcodes.SetDungeonJoinDeclinedMessage }) InGameClient.Game.SetDungeon.Answer(this, false);
        else if (message is SimpleMessage { Id: (int)Opcodes.SetDungeonVoteContinueMessage }) InGameClient.Game.SetDungeon.Continue(this, true);
        else if (message is SimpleMessage { Id: (int)Opcodes.SetDungeonVoteCancelMessage }) InGameClient.Game.SetDungeon.Continue(this, false);
        else if (message is ActivateNodeMessage activateNode) AltarOfRites.Unlock(this, activateNode);
        else if (message is SimpleMessage { Id: (int)Opcodes.DungeonFinderBossStart }) Rifts.GoToGuardian(this);
        else if (message is SimpleMessage { Id: (int)Opcodes.CloseGreaterRiftMessage }) Rifts.CloseGreaterRift(this);
        else if (message is OpenWorldModeChangeMessage { Id: (int)Opcodes.OpenWorldModeChangeMessageRequest } modeRequest) InGameClient.Game.Modes.Request(this, modeRequest);
        else if (message is SimpleMessage { Id: (int)Opcodes.OpenWorldModeChangeAcceptMessage }) InGameClient.Game.Modes.Accept(this);
        else if (message is SimpleMessage { Id: (int)Opcodes.OpenWorldModeResetRequestMessage }) InGameClient.Game.Modes.Offer(this, OpenWorldModes.GameReset);
        else if (message is PlayerIndexMessage { Id: (int)Opcodes.TryVoteKick } tryKick) InGameClient.Game.Votes.TryKick(this, tryKick.PlayerIndex);
        else if (message is VoteKickMessage { Id: (int)Opcodes.StartVoteKick } startKick) InGameClient.Game.Votes.StartKick(this, startKick.PlayerIndexToKick, startKick.Message);
        else if (message is BoolDataMessage { Id: (int)Opcodes.ClientVoteKickVote } kickVote) InGameClient.Game.Votes.VoteKick(this, kickVote.Field0);
        else if (message is ANNDataMessage { Id: (int)Opcodes.RequestPromoteToPartyGuide } promote) InGameClient.Game.Votes.PromoteGuide(this, promote.ActorID);
        else if (message is ANNDataMessage { Id: (int)Opcodes.RepairMessage } repair) Inventory.RepairItem(repair.ActorID);
        else if (message is SimpleMessage { Id: (int)Opcodes.TriedSalvage }) { }
        else if (message is DeActivateCameraCutsceneMode mode)
            DeactivateCamera(client, mode);
        else if (message is JewelUpgradeMessage upgradeMessage) JewelUpgrade(client, upgradeMessage);
        else if (message is SwitchCosmeticMessage cosmeticMessage) SwitchCosmetic(client, cosmeticMessage);
        else if (message is IntDataMessage { Id: (int)Opcodes.RemoveCosmeticMessage } removeCosmetic) SetCosmetic(removeCosmetic.Field0, -1);
        else if (message is PlayerIndexMessage { Id: (int)Opcodes.TeleportToPlayerMessage } teleportToPlayer)
            TeleportToPlayer(teleportToPlayer.PlayerIndex);
        else if (message is PlayerIndexMessage { Id: (int)Opcodes.InspectStartMessage }) { }
        else if (message is BoolDataMessage { Id: (int)Opcodes.PlayerBusyMessage } busy)
        {
            Attributes[GameAttributes.Busy] = busy.Field0;
            Attributes.BroadcastChangedIfRevealed();
        }
        else if (message is BoolDataMessage { Id: (int)Opcodes.PlayerLorePlayingMessage } lore)
        {
            Attributes[GameAttributes.LorePlaying] = lore.Field0;
            Attributes.BroadcastChangedIfRevealed();
        }
        else if (message is SimpleMessage { Id: (int)Opcodes.NPCInteractCancel }) { }
        else if (message is GenericBlobMessage { Id: (int)Opcodes.AchievementsGetSnapshot } achievementsRequest)
            client.SendMessage(new GenericBlobMessage(Opcodes.AchievementsSnapshot)
            {
                Data = LoginServer.ServicesSystem.Services.GameUtilitiesService.CollectAchivementsSnapshot(
                    client.BnetClient, Google.ProtocolBuffers.ByteString.CopyFrom(achievementsRequest.Data)).ToByteArray()
            });
        else if (message is UpdateBannerMessage updateBanner) UpdateBanner(updateBanner.Data);
        else if (message is ANNDataMessage { Id: (int)Opcodes.NPCTalkRequestMessage } npcTalk) OnNpcPortrait(npcTalk.ActorID, false);
        else if (message is ANNDataMessage { Id: (int)Opcodes.NPCVendorRequestMessage } npcShop) OnNpcPortrait(npcShop.ActorID, true);
        else if (message is ANNDataMessage { Id: (int)Opcodes.TryPortraitDropMessage } portraitDrop) PlayerTrade.RequestFromPortrait(this, portraitDrop.ActorID);
        else if (message is HelperDetachMessage helperDetach) DismissHelper(helperDetach.annHelper);
        else if (message is SNODataMessage { Id: (int)Opcodes.ActTransitionRequestMessagge } actTravel) OnActTransitionRequest(actTravel.Field0);
        else if (message is SNODataMessage { Id: (int)Opcodes.GameEndRequestMessageg }) OnGameEndRequest();
        else if (message is SNODataMessage { Id: (int)Opcodes.SummonVanityPet } vanityPet) OnSummonVanityPet(vanityPet.Field0);
        else if (message is SNODataMessage { Id: (int)Opcodes.ChallengeAcceptMessage } challengeAccept) OnChallengeAccept(challengeAccept.Field0);
        else if (message is BoolDataMessage { Id: (int)Opcodes.RequestSoftPauseStateChangeMessage } softPause) InGameClient.Game.SoftPause(this, softPause.Field0);
        else if (Armory.Consume(message)) { }
        else Logger.Warn("Player {0}: no handler for {1} (opcode {2}).", Toon?.Name, message.GetType().Name, message.Id);
    }

    private void UpdateBanner(byte[] data)
    {
        D3.Account.BannerConfiguration banner;
        try
        {
            banner = D3.GameMessage.SaveBannerConfiguration.ParseFrom(data).Banner;
        }
        catch (InvalidProtocolBufferException)
        {
            try { banner = D3.Account.BannerConfiguration.ParseFrom(data); }
            catch (InvalidProtocolBufferException e)
            {
                Logger.Warn("UpdateBanner: unreadable banner from {0}: {1}", Toon?.Name, e.Message);
                return;
            }
        }

        Toon.GameAccount.BannerConfiguration = banner;
        Toon.GameAccount.NotifyUpdate();
        foreach (var plr in World.Game.Players.Values)
            plr.InGameClient?.SendMessage(GetPlayerBanner());
    }

    public void PlayArrivalAnimation()
    {
        // The client keeps its own hero locked in an action animation sent without a length (#329).
        if (ArrivalAnimation() is { } arrival)
            PlayActionAnimation(arrival, ticksToPlay: DiIiS_NA.Core.MPQ.FileFormats.Anim.TicksOf(arrival));
    }

    private AnimationSno? ArrivalAnimation()
    {
        var start = World?.StartingPoints.FirstOrDefault(point => point.ArrivalAnimationTag > 0 && PowerMath.Distance2D(point.Position, Position) < 5f);
        return start != null && AnimationSet.Animations.TryGetValue(start.ArrivalAnimationTag, out var arrival) ? arrival : null;
    }

    private const int EliteSighted = 355439;
    private const int EliteCalloutCooldown = 60 * 60;
    private readonly HashSet<uint> _sightedElites = new();
    private int _nextEliteCalloutTick;

    // "A foe worth killing!": once per pack, and not again within a minute.
    public void SightElite(Monster elite)
    {
        if (!_sightedElites.Add(elite.GroupId != 0 ? (uint)elite.GroupId : elite.GlobalID)) return;
        var now = World.Game.TickCounter;
        if (now < _nextEliteCalloutTick || !Conversations.StartConversation(EliteSighted)) return;
        _nextEliteCalloutTick = now + EliteCalloutCooldown;
    }

    public void TeleportToPlayer(int playerIndex)
    {
        var target = World?.Game?.Players.Values.FirstOrDefault(p => p.PlayerIndex == playerIndex);
        if (target == null || target == this || target.World == null)
        {
            Logger.Warn("TeleportToPlayer: no player with index {0} for {1}.", playerIndex, Toon?.Name);
            return;
        }
        var game = World.Game;
        if (game.InGreaterRift(target.World) && game.Votes.AskRiftPayment(this, null, playerIndex)) return;
        if (SetDungeonRun.In(target.World) is { } run && !run.Has(this)) return;
        if (!Attributes[GameAttributes.Banner_Usable] && !RiftTeleportPaid) return;
        RiftTeleportPaid = false;

        Logger.Info("{0} teleports to {1}.", Toon?.Name, target.Toon?.Name);
        StartCasting(150, () =>
        {
            var destination = target.PlayerDirectBanner ?? (Actor)target;
            if (destination.World == null) return;
            if (destination.World == World) Teleport(destination.Position);
            else ChangeWorld(destination.World, destination.Position);
        });
    }

    public void SwitchCosmetic(GameClient client, SwitchCosmeticMessage message)
    {
        var slot = CosmeticSlot(message.Field0);
        if (slot == 0)
        {
            Logger.Warn("SwitchCosmetic: {0} is not a cosmetic ({1}).", message.Field0, Toon?.Name);
            return;
        }
        SetCosmetic(slot, message.Field0);
    }

    public static int CosmeticSlot(int gbid)
    {
        var definition = ItemGenerator.GetItemDefinition(gbid);
        if (definition == null) return 0;
        return ItemGroup.FromHash(definition.ItemTypesGBID)?.Name switch
        {
            "CosmeticWings" => 1,
            "CosmeticPennant" => 2,
            "CosmeticPet" => 3,
            "CosmeticPortraitFrame" => 4,
            _ => 0
        };
    }

    public void SetCosmetic(int slot, int gbid)
    {
        switch (slot)
        {
            case 1: Toon.Cosmetic1 = gbid; break;
            case 2: Toon.Cosmetic2 = gbid; break;
            case 3: Toon.Cosmetic3 = gbid; break;
            case 4: Toon.Cosmetic4 = gbid; break;
            default: return;
        }

        var visual = Toon.HeroVisualEquipmentField.Value;
        Toon.HeroVisualEquipmentField.Value = D3.Hero.VisualEquipment.CreateBuilder()
            .AddRangeVisualItem(visual.VisualItemList)
            .AddRangeCosmeticItem(new[] { Toon.Cosmetic1, Toon.Cosmetic2, Toon.Cosmetic3, Toon.Cosmetic4 }
                .Select(g => D3.Hero.VisualCosmeticItem.CreateBuilder().SetGbid(g).Build()))
            .Build();
        Toon.StateChanged();
        Toon.GameAccount.ChangedFields.SetPresenceFieldValue(Toon.HeroVisualEquipmentField);
        Toon.GameAccount.NotifyUpdate();
        Inventory.SendVisualInventory(this);
        if (slot == 4) BroadcastPortraitFrame();
        if (slot >= 3) ApplyCosmetics();
    }

    // Updates the player's trickle with their portrait frame for everyone in the game. The 2.8 client's in-game HUD
    // portrait reads VisualEquipment cosmetic slot 3 and then overwrites it with the player's trickle portrait frame
    // (defaulting to -1 when omitted), so changing slot 4 must send a fresh trickle too.
    public void BroadcastPortraitFrame()
    {
        if (World?.Game == null) return;
        var maxHealth = Attributes[GameAttributes.Hitpoints_Max_Total];
        var healthPct = maxHealth > 0 ? Attributes[GameAttributes.Hitpoints_Cur] / maxHealth : 1f;
        var levelArea = CurrentScene?.Specification.SNOLevelAreas[0] ?? -1;
        foreach (var plr in World.Game.Players.Values)
        {
            if (plr.InGameClient == null) continue;
            if (plr != this && !TryGetDynamicID(plr, out _)) continue;
            plr.InGameClient.SendMessage(new TrickleMessage
            {
                ActorId = DynamicID(plr),
                ActorSNO = (int)SNO,
                WorldLocation = new WorldPlace { WorldID = World.GlobalID, Position = Position },
                PlayerIndex = PlayerIndex,
                LevelAreaSNO = levelArea,
                HealthPercent = healthPct,
                TrickleInfoType = plr == this ? 1 : 0,
                TieredRiftRank = plr == this && World.Game.NephalemGreater ? World.Game.NephalemGreaterLevel + 1 : null,
                gbidPortraitFrame = Toon.Cosmetic4,
            });
        }
    }

    public static ActorSno CosmeticPetActor(int gbid)
    {
        var definition = ItemGenerator.GetItemDefinition(gbid);
        var actor = definition?.Attribute?.FirstOrDefault(a => a.AttributeId == GameAttributes.Cosmetic_Pet_Actor.Id);
        return actor != null && actor.SNOParam > 0 ? (ActorSno)actor.SNOParam : 0;
    }

    public void ApplyCosmetics()
    {
        var petActor = CosmeticPetActor(Toon.Cosmetic3);
        Attributes[GameAttributes.Cosmetic_Portrait_Frame] = Toon.Cosmetic4;
        Attributes[GameAttributes.Current_Cosmetic_Pet] = petActor != 0 ? Toon.Cosmetic3 : -1;
        Attributes.BroadcastChangedIfRevealed();

        if (World == null) return;
        var pet = Followers.Keys.Select(World.GetActorByGlobalId).OfType<CosmeticPet>().FirstOrDefault();
        if (pet != null && pet.SNO == petActor) return;
        if (pet != null) DestroyFollowerById(pet.GlobalID);
        if (petActor != 0)
            new CosmeticPet(World, this, petActor).EnterWorld(Position);
    }

    public void ResetParagonPoints(GameClient client, ResetParagonPointsMessage message)
    {
    }

    public void SpendParagonPoints(GameClient client, SpendParagonPointsMessage message)
    {
    }

    public static int JewelUpgradeChance(int tier, int rank) => (tier - rank) switch
    {
        >= 10 => 100,
        9 => 90,
        8 => 80,
        7 => 70,
        >= 0 => 60,
        -1 => 30,
        -2 => 15,
        -3 => 8,
        -4 => 4,
        -5 => 2,
        >= -15 => 1,
        _ => 0
    };

    public void JewelUpgrade(GameClient client, JewelUpgradeMessage message)
    {
        if (World.Game.NephalemGreaterLevel < 0 ||
            Attributes[GameAttributes.Jewel_Upgrades_Used] >= Attributes[GameAttributes.Jewel_Upgrades_Max] + Attributes[GameAttributes.Jewel_Upgrades_Bonus])
            return;

        bool Matches(Item item) => item.TryGetDynamicID(this, out var id) && id == message.ActorID;
        var socketedIn = Inventory.GetEquippedItems().FirstOrDefault(item => item.Gems.Any(Matches));
        var gem = socketedIn?.Gems.First(Matches) ?? Inventory.GetItemByDynId(this, message.ActorID);
        if (gem == null || !gem.Attributes.Contains(GameAttributes.Jewel_Rank)) return;

        var rank = gem.Attributes[GameAttributes.Jewel_Rank];
        var cap = gem.ItemDefinition.JewelMaxRank;
        if (rank >= (cap > 0 ? cap : 150)) return;
        var success = FastRandom.Instance.Chance(JewelUpgradeChance(World.Game.NephalemGreaterLevel + 1, rank));
        if (success)
        {
            gem.Attributes[GameAttributes.Jewel_Rank]++;
            gem.UpdateLegendaryGemAttributes();
            gem.Attributes.BroadcastChangedIfRevealed();
            if (socketedIn == null)
                gem.SaveAttributes();
            else
            {
                Inventory.SaveSocketedGemRank(socketedIn, gem);
                UpdateLegacyOfDreams();
            }
        }

        Attributes[GameAttributes.Jewel_Upgrades_Used]++;
        Attributes.BroadcastChangedIfRevealed();
        InGameClient.SendMessage(new JewelUpgradeResultsMessage
        {
            ActorID = message.ActorID,
            Field1 = success ? 1 : 0
        });
    }

    private int _offeredFollower;

    // The client only answers yes, so the server remembers who offered to come along.
    public void OfferFollower(int hirelingClass)
    {
        if (World.Game.Players.Count > 1)
        {
            InGameClient.SendMessage(new HirelingNoSwapMessage { NewClass = hirelingClass });
            return;
        }
        _offeredFollower = hirelingClass;
        InGameClient.SendMessage(new HirelingSwapMessage { NewClass = hirelingClass });
    }

    public void OnHirelingSwapAgreeMessage()
    {
        var offered = _offeredFollower;
        _offeredFollower = 0;
        if (World.Game.Players.Count > 1 || Hireling.OfClass(World, offered) is not { } hireling) return;
        hireling.Follow(this, MovementHelpers.Beside(World, Position));
        SelectedNPC = null;
    }

    // The follower a hero left the last game with is still there in the next one.
    public void BringFollowerBack()
    {
        if (World == null || World.Game.PvP || World.Game.Players.Count > 1 || ActiveHireling != null) return;
        Hireling.OfClass(World, HirelingId ?? 0)?.Follow(this, MovementHelpers.Beside(World, Position));
    }

    public static Vector3D RandomDirection(Vector3D position, float minRadius, float maxRadius)
    {
        var angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2);
        var radius = minRadius + (float)FastRandom.Instance.NextDouble() * (maxRadius - minRadius);
        return new Vector3D(position.X + (float)Math.Cos(angle) * radius,
            position.Y + (float)Math.Sin(angle) * radius,
            position.Z);
    }

    public void AwayPet(GameClient client, PetAwayMessage message)
    {
    }

    public void DeactivateCamera(GameClient client, DeActivateCameraCutsceneMode message)
    {
        if (World != null && World.Game.SkipCinematic(World)) return;

        InGameClient.SendMessage(new BoolDataMessage(Opcodes.CameraTriggerFadeToBlackMessage) { Field0 = true });
        InGameClient.SendMessage(new SimpleMessage(Opcodes.CameraSriptedSequenceStopMessage) { });
    }

    public void TransmuteItemsPlayer(GameClient client, TransmuteItemsMessage message) =>
        KanaiCube.Transmute(this, message);

    public static WorldSno NextRiftFirstFloor = WorldSno.__NONE;

    public static int RiftEntryPoint(World world)
    {
        var points = world.StartingPoints;
        if (points.Any(p => p.TargetId == 172)) return 172;
        var entrance = points.FirstOrDefault(p => p.CurrentScene?.SceneSNO.Name.ToLower().Contains("entrance") == true);
        return (entrance ?? points.FirstOrDefault())?.TargetId ?? 172;
    }

    public bool RecordGreaterRift()
    {
        var game = World.Game;
        if (!game.GreaterRiftTimed) return false;
        int tier = game.NephalemGreaterLevel + 1;
        int advance = game.LastTieredRiftTimeout > 600 ? 3 : game.LastTieredRiftTimeout > 300 ? 2 : 1;
        int unlocked = Math.Min(Game.GreaterRiftLevels.Count, tier + advance);
        var hero = Toon.DbToon;
        int prevSoloBest = hero.HighestSoloRift;
        bool solo = game.RiftHeroes.Count(id => id != 0) == 1;
        bool best = solo && tier > prevSoloBest;
        int timeMs = 900 * 1000 - game.LastTieredRiftTimeout * 1000;
        lock (hero)
        {
            if (best || solo && tier == prevSoloBest && timeMs < hero.SoloRiftTimeMs)
            {
                hero.SoloRiftTimeMs = timeMs;
                hero.SoloRiftDate = (int)DateTime.UtcNow.ToUnixTime();
            }
            if (best)
            {
                hero.HighestSoloRift = tier;
                Attributes[GameAttributes.Highest_Solo_Rift_Level] = tier;
                Attributes[GameAttributes.Highest_Hero_Solo_Rift_Level] = tier;
                InGameClient.SendMessage(new PlayerIntValMessage { Field0 = PlayerIndex, Field1 = tier });
            }
            hero.HighestUnlockedRift = Math.Max(Attributes[GameAttributes.Highest_Unlocked_Rift_Level], unlocked);
            Attributes[GameAttributes.Highest_Unlocked_Rift_Level] = hero.HighestUnlockedRift;
            DbWriteQueue.Update(hero);
        }
        if (best && prevSoloBest < 70 && tier >= 70 && !Attributes[GameAttributes.ReceivedPrimalWhenUnlocking])
        {
            Attributes[GameAttributes.ReceivedPrimalWhenUnlocking] = true;
            var prevForced = AffixGenerator.ForcedAncientRank;
            var prevPrimals = AffixGenerator.PrimalsUnlocked;
            AffixGenerator.ForcedAncientRank = 2;
            AffixGenerator.PrimalsUnlocked = true;
            try
            {
                World.SpawnRandomEquip(this, this, forceQuality: 9, forceLevel: 70);
            }
            finally
            {
                AffixGenerator.ForcedAncientRank = prevForced;
                AffixGenerator.PrimalsUnlocked = prevPrimals;
            }
        }
        return best;
    }

    public void SendRiftState()
    {
        var game = World.Game;
        InGameClient.SendMessage(new GameSyncedDataMessage
        {
            SyncedData = new GameSyncedData
            {
                GameSyncedFlags = 6, Act = 3000, InitialMonsterLevel = game.InitialMonsterLevel,
                RandomWeatherSeed = game.WeatherSeed,
                OpenWorldMode = game.Modes.Mode, OpenWorldModeAct = game.Modes.Act, OpenWorldModeParam = game.Modes.Param,
                OpenWorldTransitionTime = game.Modes.TransitionTick ?? 0, OpenWorldDefaultAct = 100, OpenWorldBonusAct = -1,
                RiftOpen = 1, LootRunOpen = game.NephalemGreaterLevel,
                LootRunBossActive = -1, TieredLootRunFailed = game.NephalemGreater && game.ActiveNephalemKilledBoss && !game.GreaterRiftTimed ? 1 : 0,
                TeamWins = new int[2], TeamScore = new int[2], PVPGameResult = new int[2],
                PartyGuideHeroId = game.Votes.GuideHeroId, TiredRiftPaticipatingHeroID = game.RiftHeroes
            }
        });
    }

    public void SendSyncedData()
    {
        if (InGameClient?.Game is not { } game || World == null) return;
        if (game.CurrentAct == 3000) SendRiftState();
        else InGameClient.SendMessage(new GameSyncedDataMessage { SyncedData = game.SyncedData() });
    }

    public bool EmpoweredRift { get; private set; }

    public bool RiftTeleportPaid { get; set; }

    public ulong ChallengeEnteredAs { get; set; }

    private int _travel;

    public int BeginTravel() => Interlocked.Increment(ref _travel);

    public bool IsTravelling(int travel) =>
        travel == Volatile.Read(ref _travel) && InGameClient?.Game is { } game && game.Players.ContainsKey(InGameClient);

    public void OpenNephalem(GameClient client, RiftStartAcceptedMessage message)
    {
        var game = World.Game;
        if (game.ActiveNephalemPortal || game.RiftOpening || game.Modes.Busy || game.Votes.RiftVoteOpen || game.CurrentAct != 3000 ||
            World.GetActorBySNO(ActorSno._x1_openworld_lootrunobelisk_b) == null) return;

        var party = game.Players.Values.ToArray();
        if (message.Field0 >= 0 && party.Length > 1 && GreaterRiftRefusal(message.Field0, party, message.Field1) == null)
            game.Votes.AskRift(this, World, message.Field0, message.Field1);
        else
            OpenRift(World, message.Field0, party, message.Field1 ? new[] { this } : Array.Empty<Player>(), new[] { this });
    }

    public void OpenNephalemRift() =>
        OpenNephalem(InGameClient, new RiftStartAcceptedMessage(Opcodes.RiftStartAcceptedMessage) { Field0 = -1 });

    public void OpenGreaterRift(World townWorld, int tier, Player[] party, ICollection<Player> empowering, Player[] asked) =>
        OpenRift(townWorld, tier, party, empowering, asked);

    private string GreaterRiftRefusal(int tier, Player[] party, bool empowered)
    {
        if (tier < 0 || tier >= Game.GreaterRiftLevels.Count ||
            tier >= Attributes[GameAttributes.Highest_Unlocked_Rift_Level])
            return "That Greater Rift tier is not unlocked yet.";
        if (party.Any(p => p.Level < Program.MAX_LEVEL))
            return "All party members must be level 70 to open a Greater Rift.";
        if (party.Any(p => p.Toon.GameAccount.BigPortalKey <= 0))
            return "All party members need a Greater Rift Keystone.";
        return empowered && !CanEmpower(tier) ? "Not enough gold to empower this Greater Rift." : null;
    }

    private bool CanEmpower(int tier) =>
        Game.GreaterRiftLevels[tier].EmpowerCost is var cost && cost <= Inventory.GetGoldAmount() && (ulong)cost <= Toon.GameAccount.Gold;

    public void JoinGreaterRift(bool empowered = false)
    {
        var game = InGameClient.Game;
        var tier = game.NephalemGreaterLevel;
        game.RiftHeroes[PlayerIndex] = (long)Toon.PersistentID;
        Toon.GameAccount.BigPortalKey--;
        Inventory.UpdateCurrencies();
        Attributes[GameAttributes.Banner_Usable] = false;
        Attributes[GameAttributes.Participating_In_Tiered_Loot_Run] = true;
        Attributes[GameAttributes.In_Tiered_Loot_Run_Level] = tier;
        Attributes[GameAttributes.Tiered_Loot_Run_Death_Count] = 0;
        EmpoweredRift = empowered && CanEmpower(tier);
        Attributes.BroadcastChangedIfRevealed();
        if (EmpoweredRift) Inventory.RemoveGoldAmount(checked((int)Game.GreaterRiftLevels[tier].EmpowerCost));
    }

    public void ShowGreaterRift(int partySize)
    {
        if (InGameClient == null) return;
        InGameClient.SendMessage(new SimpleMessage(Opcodes.RiftStartedMessage));
        InGameClient.SendMessage(new QuestUpdateMessage()
        {
            snoQuest = 337492,
            snoLevelArea = 0x000466E2,
            StepID = -1,
            DisplayButton = true,
            Failed = false
        });
        InGameClient.SendMessage(new QuestCounterMessage()
        {
            snoQuest = 337492,
            snoLevelArea = 0x000466E2,
            StepID = -1,
            Checked = 1,
            Counter = 1
        });
        InGameClient.SendMessage(new QuestUpdateMessage()
        {
            snoQuest = 337492,
            snoLevelArea = 0x000466E2,
            StepID = 13,
            DisplayButton = true,
            Failed = false
        });
        SendRiftState();
        InGameClient.SendMessage(new IntDataMessage(Opcodes.DungeonFinderSeedMessage)
        {
            Field0 = 0x3E0FC64C
        });
        InGameClient.SendMessage(new IntDataMessage(Opcodes.DungeonFinderParticipatingPlayerCount)
        {
            Field0 = partySize
        });
        InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage)
        {
            Field0 = 0
        });
        InGameClient.SendMessage(new SNODataMessage(Opcodes.DungeonFinderSetTimedEvent)
        {
            Field0 = -1
        });
    }

    private void OpenRift(World townWorld, int riftTier, Player[] party, ICollection<Player> empowering, Player[] asked)
    {
        var game = townWorld.Game;
        var newTagMap = new TagMap();
        Actor lootRunObelisk = null;
        var map = WorldSno.__NONE;
        var maps = new WorldSno[]
        {
            WorldSno.x1_lr_tileset_westmarch,
            WorldSno.x1_lr_tileset_fortress_large,
            WorldSno.x1_lr_tileset_zoltruins,
            WorldSno.x1_lr_tileset_hexmaze,
            WorldSno.x1_lr_tileset_icecave,

            WorldSno.x1_lr_tileset_crypt,
            WorldSno.x1_lr_tileset_corruptspire

        };

        maps = maps.Except(game.Players.Values.Select(p => p.World.SNO)).ToArray();
        System.Threading.Tasks.Task<World> FreshFloor(WorldSno sno)
        {
            if (game.WorldExists(sno)) game.RemoveWorld(game.GetWorld(sno));
            return game.PrepareWorldAsync(sno);
        }
        void WhenBuilt(Action<World[]> ready, params System.Threading.Tasks.Task<World>[] floors) =>
            System.Threading.Tasks.Task.WhenAll(floors).ContinueWith(t =>
                game.EnqueueTickAction(() => ready(t.IsCompletedSuccessfully ? t.Result : new World[floors.Length])));
        void AfterObelisk(Action spawn) =>
            System.Threading.Tasks.Task.Delay(3500).ContinueWith(_ => game.EnqueueTickAction(() =>
            {
                game.RiftOpening = false;
                spawn();
            }));
        void ActivateObelisk()
        {
            lootRunObelisk = townWorld.GetActorBySNO(ActorSno._x1_openworld_lootrunobelisk_b);
            lootRunObelisk.PlayAnimation(5, (AnimationSno)lootRunObelisk.AnimationSet.TagMapAnimDefault[AnimationSetKeys.Opening]);
            lootRunObelisk.Attributes[GameAttributes.Team_Override] = 2;
            lootRunObelisk.Attributes[GameAttributes.Untargetable] = true;
            lootRunObelisk.Attributes[GameAttributes.NPC_Is_Operatable] = false;
            lootRunObelisk.Attributes[GameAttributes.Operatable] = false;
            lootRunObelisk.Attributes[GameAttributes.Operatable_Story_Gizmo] = false;
            lootRunObelisk.Attributes[GameAttributes.Disabled] = true;
            lootRunObelisk.Attributes[GameAttributes.Immunity] = true;
            lootRunObelisk.Attributes.BroadcastChangedIfRevealed();

            lootRunObelisk.CollFlags = 0;
            townWorld.BroadcastIfRevealed(plr => new ACDCollFlagsMessage
            {
                ActorID = lootRunObelisk.DynamicID(plr),
                CollFlags = 0
            }, lootRunObelisk);
        }

        game.RiftOpening = true;
        game.RiftState.BeginOpen(riftTier != -1, false);
        switch (riftTier)
        {
            #region Nephalem Rift

            case -1:
                Logger.Debug("Calling Nephalem Portal (Normal)");

                foreach (var oldp in townWorld.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal,
                             ActorSno._x1_openworld_tiered_rifts_portal)) oldp.Destroy();

                map = NextRiftFirstFloor != WorldSno.__NONE ? NextRiftFirstFloor : maps.PickRandom();
                NextRiftFirstFloor = WorldSno.__NONE;
                newTagMap.Add(new TagKeySNO(526850), new TagMapEntry(526850, (int)map, 0));
                newTagMap.Add(new TagKeySNO(526853), new TagMapEntry(526853, 288482, 0));
                game.WorldOfPortalNephalem = map;

                while (true)
                {
                    map = maps.PickRandom();
                    if (map != game.WorldOfPortalNephalem) break;
                }

                game.WorldOfPortalNephalemSec = map;

                WhenBuilt(floors =>
                {
                    var nephalemPWorld = floors[0];
                    var nephalemPWorldS2 = floors[1];
                    if (nephalemPWorld == null || nephalemPWorldS2 == null)
                    {
                        Logger.Warn("Rift floors {0}/{1} could not be generated", game.WorldOfPortalNephalem, game.WorldOfPortalNephalemSec);
                        game.RiftOpening = false;
                        game.RiftState.Reset();
                        return;
                    }
                    newTagMap.Add(new TagKeySNO(526851), new TagMapEntry(526851, RiftEntryPoint(nephalemPWorld), 0));

                    var exitSetted = false;
                    var entranceSetted = false;

                    int PrepareSecondFloor(int wantedTag)
                    {
                        var s2EntranceSetted = false;
                        foreach (var atr in nephalemPWorldS2.Actors.Values)
                            if (atr is Portal portal1)
                            {
                                if (!portal1.CurrentScene.SceneSNO.Name.ToLower().Contains("entrance"))
                                {
                                    portal1.Destroy();
                                }
                                else if (!s2EntranceSetted)
                                {
                                    portal1.Destination.DestLevelAreaSNO = 332339;
                                    portal1.Destination.WorldSNO = (int)WorldSno.x1_tristram_adventure_mode_hub;
                                    portal1.Destination.StartingPointActorTag = 172;
                                    s2EntranceSetted = true;
                                }
                                else
                                {
                                    portal1.Destroy();
                                }
                            }
                            else if (atr is Waypoint)
                            {
                                atr.Destroy();
                            }
                        return nephalemPWorldS2.GetStartingPointById(wantedTag) != null ? wantedTag : RiftEntryPoint(nephalemPWorldS2);
                    }

                    foreach (var actor in nephalemPWorld.Actors.Values)
                        if (actor is Portal actor1)
                        {
                            if (!actor1.CurrentScene.SceneSNO.Name.ToLower().Contains("entrance"))
                            {
                                if (!actor1.CurrentScene.SceneSNO.Name.ToLower().Contains("exit"))
                                {
                                    actor1.Destroy();
                                }
                                else if (!exitSetted)
                                {
                                    actor1.Destination.DestLevelAreaSNO = 288684;
                                    actor1.Destination.WorldSNO = (int)game.WorldOfPortalNephalemSec;
                                    exitSetted = true;
                                    actor1.Destination.StartingPointActorTag = PrepareSecondFloor(actor1.Destination.StartingPointActorTag);
                                }
                                else
                                {
                                    actor1.Destroy();
                                }
                            }
                            else if (!entranceSetted)
                            {
                                actor1.Destination.DestLevelAreaSNO = 332339;
                                actor1.Destination.WorldSNO = (int)WorldSno.x1_tristram_adventure_mode_hub;
                                actor1.Destination.StartingPointActorTag = 24;
                                entranceSetted = true;
                            }
                            else
                            {
                                actor1.Destroy();
                            }
                        }
                        else if (actor is Waypoint)
                        {
                            actor.Destroy();
                        }

                    if (!exitSetted)
                    {
                        var stone = nephalemPWorld.Actors.Values.OfType<DungeonStonePortal>()
                            .FirstOrDefault(a => a.CurrentScene?.SceneSNO.Name.ToLower().Contains("exit") == true)
                            ?? nephalemPWorld.Actors.Values.OfType<DungeonStonePortal>().FirstOrDefault();
                        if (stone != null)
                        {
                            stone.LeadTo(new ResolvedPortalDestination
                            {
                                WorldSNO = (int)game.WorldOfPortalNephalemSec,
                                DestLevelAreaSNO = 288684,
                                StartingPointActorTag = PrepareSecondFloor(-1)
                            });
                            exitSetted = true;
                        }
                        else
                            Logger.Warn("Rift {0} has no way to its second floor", nephalemPWorld.SNO);
                    }

                    ActivateObelisk();
                    var portal = new Portal(townWorld, ActorSno._x1_openworld_lootrunportal, newTagMap);
                    AfterObelisk(() =>
                    {
                        portal.EnterWorld(lootRunObelisk.Position);
                        foreach (var plr in game.Players.Values)
                        {
                            plr.InGameClient.SendMessage(new QuestUpdateMessage()
                            {
                                snoQuest = 0x00052654,
                                snoLevelArea = 0x000466E2,
                                StepID = -1,
                                DisplayButton = true,
                                Failed = false
                            });

                            plr.InGameClient.SendMessage(new QuestCounterMessage()
                            {
                                snoQuest = 0x00052654,
                                snoLevelArea = 0x000466E2,
                                StepID = -1,
                                Checked = 1,
                                Counter = 1
                            });

                            plr.InGameClient.SendMessage(new QuestUpdateMessage()
                            {
                                snoQuest = 0x00052654,
                                snoLevelArea = 0x000466E2,
                                StepID = 1,
                                DisplayButton = true,
                                Failed = false
                            });

                            plr.InGameClient.Game.ActiveNephalemPortal = true;
                            plr.InGameClient.Game.RiftState.FinishOpen(0);
                            plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.RiftStartedMessage));

                            plr.SendRiftState();
                        }
                    });
                }, FreshFloor(game.WorldOfPortalNephalem), FreshFloor(game.WorldOfPortalNephalemSec));

                break;

            #endregion

            #region Greater Rift

            default:
                var tier = riftTier;
                var isEmpowered = empowering.Contains(this);
                void Refuse(string reason)
                {
                    game.RiftOpening = false;
                    game.RiftState.Reset();
                    InGameClient?.SendMessage(new BroadcastTextMessage { Field0 = reason });
                    foreach (var plr in asked) plr.InGameClient?.SendMessage(new SimpleMessage(Opcodes.RiftCanceledMessage));
                }
                if (GreaterRiftRefusal(tier, party, isEmpowered) is { } refusal)
                {
                    Refuse(refusal);
                    return;
                }
                game.NephalemGreaterLevel = tier;
                game.GreaterRiftTimed = false;
                game.UrshiVisited = false;
                game.WorldOfPortalNephalemSec = WorldSno.__NONE;
                game.RiftHeroes = new long[Game.PlayerSlots];
                Logger.Debug("Calling Nephalem Portal (Level: {0}, Empowered: {1})", tier + 1, isEmpowered);
                foreach (var oldp in townWorld.GetActorsBySNO(ActorSno._x1_openworld_lootrunportal,
                             ActorSno._x1_openworld_tiered_rifts_portal)) oldp.Destroy();

                game.ActiveNephalemPortal = true;
                game.NephalemGreater = true;
                game.RiftState.FinishOpen(0);
                map = maps.PickRandom();
                newTagMap.Add(new TagKeySNO(526850), new TagMapEntry(526850, (int)map, 0));
                newTagMap.Add(new TagKeySNO(526853), new TagMapEntry(526853, 288482, 0));
                game.WorldOfPortalNephalem = map;

                WhenBuilt(floors =>
                {
                    var nephalemPWorld = floors[0];
                    party = party.Where(p => p.InGameClient != null && game.Players.ContainsKey(p.InGameClient)).ToArray();
                    var buildRefusal = nephalemPWorld == null || !nephalemPWorld.StartingPoints.Any() || party.Length == 0
                        ? "The Greater Rift could not be opened."
                        : GreaterRiftRefusal(tier, party, isEmpowered);
                    if (buildRefusal != null)
                    {
                        game.ActiveNephalemPortal = game.NephalemGreater = false;
                        game.NephalemGreaterLevel = -1;
                        game.RiftState.Reset();
                        Refuse(buildRefusal);
                        return;
                    }
                    foreach (var member in party) member.JoinGreaterRift(empowering.Contains(member));
                    newTagMap.Add(new TagKeySNO(526851), new TagMapEntry(526851, RiftEntryPoint(nephalemPWorld), 0));
                    var grEntranceSetted = false;
                    foreach (var actor in nephalemPWorld.Actors.Values)
                        if (actor is Portal portal1)
                        {
                            if (!portal1.CurrentScene.SceneSNO.Name.ToLower().Contains("entrance"))
                            {
                                portal1.Destroy();
                            }
                            else if (!grEntranceSetted)
                            {
                                portal1.Destination.DestLevelAreaSNO = 332339;
                                portal1.Destination.WorldSNO = (int)WorldSno.x1_tristram_adventure_mode_hub;
                                portal1.Destination.StartingPointActorTag = 24;
                                grEntranceSetted = true;
                            }
                            else
                            {
                                portal1.Destroy();
                            }
                        }
                        else if (actor is Waypoint)
                        {
                            actor.Destroy();
                        }

                    ActivateObelisk();
                    var portal = new Portal(townWorld, ActorSno._x1_openworld_tiered_rifts_portal, newTagMap);
                    AfterObelisk(() =>
                    {
                        portal.EnterWorld(lootRunObelisk.Position);
                        foreach (var plr in asked.Except(party)) plr.InGameClient?.SendMessage(new SimpleMessage(Opcodes.RiftStartedMessage));
                        foreach (var plr in party) plr.ShowGreaterRift(party.Length);
                    });
                }, FreshFloor(map));

                break;

                #endregion
        }
    }

    private void OnTutorialShown(GameClient client, TutorialShownMessage message)
    {
        var index = ItemGenerator.Tutorials.IndexOf(message.SNOTutorial);
        if (index == -1) return;
        Toon.GameAccount.Change(row =>
        {
            var savedTutorials = row.SeenTutorials ?? Array.Empty<byte>();
            var seenTutorials = new byte[Math.Max(savedTutorials.Length, Math.Max(34, ItemGenerator.Tutorials.Count / 8 + 1))];
            savedTutorials.CopyTo(seenTutorials, 0);
            seenTutorials[index / 8] |= (byte)(1 << (index % 8));
            row.SeenTutorials = seenTutorials;
        });
    }

    private void OnConfirm(GameClient client, AcceptConfirmMessage message)
    {
        if (ConfirmationResult != null)
        {
            ConfirmationResult.Invoke();
            ConfirmationResult = null;
        }
    }

    private void OnSpendParagonPointsMessage(GameClient client, SpendParagonPointsMessage message)
    {
        var bonus = ItemGenerator.GetParagonBonusTable(Toon.Class).FirstOrDefault(b => b.Hash == message.BonusGBID);

        if (bonus == null) return;
        if (message.Amount > Attributes[GameAttributes.Paragon_Bonus_Points_Available, bonus.Category]) return;

        ParagonBonuses[bonus.Category * 4 + bonus.Index - 1] += (ushort)message.Amount;

        var dbToon = Toon.DbToon;
        dbToon.ParagonBonuses = ParagonBonuses;
        World.Game.GameDbSession.SessionUpdate(dbToon);

        SetAttributesByItems();
        SetAttributesByItemProcs();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        Attributes.BroadcastChangedIfRevealed();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    private void OnResetParagonPointsMessage(GameClient client, ResetParagonPointsMessage message)
    {
        var category = message.Field0;
        if (category < 0 || category * 4 >= ParagonBonuses.Length) return;
        for (var i = category * 4; i < category * 4 + 4; i++)
            ParagonBonuses[i] = 0;
        var dbToon = Toon.DbToon;
        dbToon.ParagonBonuses = ParagonBonuses;
        World.Game.GameDbSession.SessionUpdate(dbToon);

        SetAttributesByItems();
        SetAttributesByItemProcs();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        Attributes.BroadcastChangedIfRevealed();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    // Puts the items of the hero's unclaimed mail (the Challenge Rift cache) in its backpack, as claiming the mail
    // does. The 2.8.0 client closes on a MailDigestMessage, so the mail itself is never shown. What does not fit
    // stays in the mail for the next game.
    public void DeliverMailedItems()
    {
        if (World == null) return;
        foreach (var mail in World.Game.GameDbSession.SessionQueryWhere<DBMail>(m =>
                     m.DBToon.Id == Toon.PersistentID && !m.Claimed && m.ItemGBID != -1))
        {
            var definition = ItemGenerator.GetItemDefinition(mail.ItemGBID);
            if (definition == null) continue;
            var item = ItemGenerator.CookFromDefinition(World, definition, -1, true);
            if (!Inventory.HasInventorySpace(item))
            {
                item.Destroy();
                InGameClient.BnetClient?.SendServerWhisper($"{mail.Title}: your reward is waiting. Make room in your backpack and it is yours in your next game.");
                break;
            }
            mail.Claimed = true;
            World.Game.GameDbSession.SessionUpdate(mail);
            Inventory.PickUp(item);
            Logger.Info("{0} received {1} from mail \"{2}\"", Toon.Name, definition.Name, mail.Title);
        }
    }

    private void OnMailRead(GameClient client, MailReadMessage message)
    {
    }

    private void OnMailRetrieve(GameClient client, MailRetrieveMessage message)
    {
        var dbMail = World.Game.GameDbSession.SessionGet<DBMail>((ulong)message.MailId);
        if (dbMail == null || dbMail.DBToon.Id != Toon.PersistentID) return;
        dbMail.Claimed = true;
        World.Game.GameDbSession.SessionUpdate(dbMail);

        if (dbMail.ItemGBID != -1)
            Inventory.PickUp(ItemGenerator.CookFromDefinition(World, ItemGenerator.GetItemDefinition(dbMail.ItemGBID),
                -1, true));

        LoadMailData();
    }

    private void OnStashIconsAssign(GameClient client, StashIconStateAssignMessage message)
    {
        if (message.StashIcons.Length != 4) return;
        Toon.GameAccount.Change(row => row.StashIcons = message.StashIcons);
    }

    public void PlayCutscene(int cutsceneId)
    {
        InGameClient.SendMessage(new PlayCutsceneMessage()
        {
            Index = cutsceneId
        });
    }

    private void OnTranslateFacing(GameClient client, PlayerTranslateFacingMessage message)
    {
        SetFacingRotation(message.Angle);

        World.BroadcastExclusive(plr => new ACDTranslateFacingMessage
        {
            ActorId = DynamicID(plr),
            Angle = message.Angle,
            TurnImmediately = message.TurnImmediately
        }, this);
    }

    private void OnAssignActiveSkill(GameClient client, AssignSkillMessage message)
    {
        if (message.SkillIndex < 0 || message.SkillIndex >= SkillSet.ActiveSkills.Length) return;
        // Skills panel (Elective Mode): picking a skill that is on another button sends only this button's
        // assignment. The real client then expects the skill it replaces on the button the picked one left
        // (a swap), never the same skill on two buttons.
        var other = Array.FindIndex(SkillSet.ActiveSkills, s => s.snoSkill == message.SNOSkill);
        if (message.SNOSkill != -1 && other >= 0 && other != message.SkillIndex)
            OnSwapSkills(message.SkillIndex, other);

        var old_skills = SkillSet.ActiveSkills.Select(s => s.snoSkill).ToList();
        foreach (var skill in old_skills)
        {
            var power = PowerLoader.CreateImplementationForPowerSNO(skill);
            if (power != null && power.EvalTag(PowerKeys.SynergyPower) != -1)
                World.BuffManager.RemoveBuffs(this, power.EvalTag(PowerKeys.SynergyPower));
        }

        var oldSNOSkill = SkillSet.ActiveSkills[message.SkillIndex].snoSkill;
        if (oldSNOSkill != -1 && oldSNOSkill != message.SNOSkill)
        {
            Attributes[GameAttributes.Skill, oldSNOSkill] = 0;
            World.BuffManager.RemoveBuffs(this, oldSNOSkill);

            var rem = Followers.Where(f =>
                         World.GetActorByGlobalId(f.Key) == null ||
                         World.GetActorByGlobalId(f.Key).Attributes[GameAttributes.Summoned_By_SNO] == oldSNOSkill)
                .Select(f => f.Key);
            foreach (var rm in rem)
                DestroyFollowerById(rm);
        }

        Attributes[GameAttributes.Skill, message.SNOSkill] = 1;
        SkillSet.ActiveSkills[message.SkillIndex].snoSkill = message.SNOSkill;
        SkillSet.ActiveSkills[message.SkillIndex].snoRune = message.RuneIndex;
        SkillSet.SwitchUpdateSkills(message.SkillIndex, message.SNOSkill, message.RuneIndex, Toon);
        SetAttributesSkillSets();

        Attributes.BroadcastChangedIfRevealed();
        UpdateHeroState();

        var cooldownskill = SkillSet.ActiveSkills.GetValue(message.SkillIndex);

        if (SkillSet.HasSkill(460757))
            foreach (var skill in SkillSet.ActiveSkills)
                if (skill.snoSkill == 460757)
                    if (skill.snoRune == 3)
                        World.BuffManager.AddBuff(this, this, new P6_Necro_Devour_Aura());
                    else
                        World.BuffManager.RemoveBuffs(this, 474325);

        if (SkillSet.HasSkill(460870))
            foreach (var skill in SkillSet.ActiveSkills)
                if (skill.snoSkill == 460870)
                    if (skill.snoRune == 4)
                        World.BuffManager.AddBuff(this, this, new P6_Necro_Frailty_Aura());
                    else
                        World.BuffManager.RemoveBuffs(this, 473992);

    }

    private void OnAssignPassiveSkills(GameClient client, AssignTraitsMessage message)
    {
        for (var i = 0; i < message.SNOPowers.Length; ++i)
        {
            var oldSNOSkill = SkillSet.PassiveSkills[i];
            if (message.SNOPowers[i] != oldSNOSkill)
            {
                if (oldSNOSkill != -1)
                {
                    World.BuffManager.RemoveAllBuffs(this);
                    Attributes[GameAttributes.Trait, oldSNOSkill] = 0;
                    Attributes[GameAttributes.Skill, oldSNOSkill] = 0;
                }

                if (message.SNOPowers[i] != -1)
                {
                    Attributes[GameAttributes.Trait, message.SNOPowers[i]] = 1;
                    Attributes[GameAttributes.Skill, message.SNOPowers[i]] = 1;
                }

                SkillSet.PassiveSkills[i] = message.SNOPowers[i];
            }
        }

        SkillSet.UpdatePassiveSkills(Toon);

        var skills = SkillSet.ActiveSkills.Select(s => s.snoSkill).ToList();
        foreach (var skill in skills)
            _StartSkillCooldown(skill, SkillChangeCooldownLength);

        SetAttributesByItems();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        SetAttributesSkillSets();
        Inventory.CheckWeapons();
        Attributes.BroadcastChangedIfRevealed();
        UpdateHeroState();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    public void OnSwapSkills(int first, int second)
    {
        var skills = SkillSet.ActiveSkills;
        if (first == second || first < 0 || second < 0 || first >= skills.Length || second >= skills.Length) return;
        (skills[first].snoSkill, skills[second].snoSkill) = (skills[second].snoSkill, skills[first].snoSkill);
        (skills[first].snoRune, skills[second].snoRune) = (skills[second].snoRune, skills[first].snoRune);
        foreach (var index in new[] { first, second })
        {
            SkillSet.HotBarSkills[index].ItemAnn = skills[index].snoRune;
            SkillSet.SwitchUpdateSkills(index, skills[index].snoSkill, skills[index].snoRune, Toon);
        }
        SetAttributesSkillSets();
        Attributes.BroadcastChangedIfRevealed();
        UpdateHeroState();
    }

    private void OnUnassignActiveSkill(GameClient client, UnassignSkillMessage message)
    {
        var oldSNOSkill = SkillSet.ActiveSkills[message.SkillIndex].snoSkill;
        if (oldSNOSkill != -1)
        {
            Attributes[GameAttributes.Skill, oldSNOSkill] = 0;
            World.BuffManager.RemoveBuffs(this, oldSNOSkill);

            var rem = new List<uint>();
            foreach (var fol in Followers.Where(f =>
                         Math.Abs(World.GetActorByGlobalId(f.Key).Attributes[GameAttributes.Summoned_By_SNO] -
                                  oldSNOSkill) < Globals.FLOAT_TOLERANCE))
                rem.Add(fol.Key);
            foreach (var rm in rem)
                DestroyFollowerById(rm);
        }

        SkillSet.ActiveSkills[message.SkillIndex].snoSkill = -1;
        SkillSet.ActiveSkills[message.SkillIndex].snoRune = -1;
        SkillSet.SwitchUpdateSkills(message.SkillIndex, -1, -1, Toon);
        SetAttributesSkillSets();

        Attributes.BroadcastChangedIfRevealed();
        UpdateHeroState();
    }

    public void SetNewAttributes()
    {
        Attributes[GameAttributes.Attacks_Per_Second_Percent] = 0;
        _apsPercentFromItems = 0;
        Attributes[GameAttributes.Attacks_Per_Second_Percent_Uncapped] = 0;
        Attributes[GameAttributes.Attacks_Per_Second_Percent_Reduction] = 0;
        Attributes[GameAttributes.Attacks_Per_Second_Percent_Cap] = 0;
    }

    private void _StartSkillCooldown(int snoPower, float seconds)
    {
        World.BuffManager.AddBuff(this, this,
            new CooldownBuff(snoPower, seconds));
    }

    private void OnObjectTargeted(GameClient client, TargetMessage message)
    {
        if (World?.Game?.HasActiveCinematic(World) == true) return;

        LastActionTick = World.Game.TickCounter;
        if (message.TargetID != 0xffffffff)
            message.TargetID = World.GetGlobalId(this, message.TargetID);

        if (Toon.Class == ToonClass.Crusader)
            if (World.BuffManager.HasBuff<CrusaderSteedCharge.PonyBuff>(this))
                World.BuffManager.RemoveBuffs(this, 243853);

        var powerHandled =
            World.PowerManager.RunPower(this, message.PowerSNO, message.TargetID, message.Place.Position, message);

        if (powerHandled)
            _lastPowerTick = LastActionTick;
        else
        {
            var actor = World.GetActorByGlobalId(message.TargetID);
            if (actor == null || actor is InteractiveNPC && World.EncounterLocks.IsLocked((int)actor.SNO)) return;

#if DEBUG
            Logger.Warn("OnTargetedActor ID: {0}, Name: {1}, NumInWorld: {2}", actor.SNO, actor.Name,
                actor.NumberInWorld);
#else
#endif
            if (actor.GBHandle.Type == 1 && actor.Attributes[GameAttributes.TeamID] == 10)
                ExpBonusData.MonsterAttacked(InGameClient.Game.TickCounter);
            PilotTrace.OnInteract(this, actor);
            actor.OnTargeted(this, message);
            // Talked to on its way, an NPC stops where the client shows it and turns to the hero for a while.
            if (actor is not Monster && actor.Walking) actor.Locomotor.Hold(this, HoldForTalk);
        }

        ExpBonusData.Check(2);
    }

    private const int HoldForTalk = 180;

    private int _hackCounter = 0;

    public bool SpeedCheckDisabled = false;

    public float StrengthMultiplier => ParagonLevel > 0
            ? GameModsConfig.Instance.Player.Multipliers.Strength.Paragon
            : GameModsConfig.Instance.Player.Multipliers.Strength.Normal;
    public float DexterityMultiplier => ParagonLevel > 0
        ? GameModsConfig.Instance.Player.Multipliers.Dexterity.Paragon
        : GameModsConfig.Instance.Player.Multipliers.Dexterity.Normal;

    public float IntelligenceMultiplier => ParagonLevel > 0
        ? GameModsConfig.Instance.Player.Multipliers.Intelligence.Paragon
        : GameModsConfig.Instance.Player.Multipliers.Intelligence.Normal;

    public float VitalityMultiplier => ParagonLevel > 0
        ? GameModsConfig.Instance.Player.Multipliers.Vitality.Paragon
        : GameModsConfig.Instance.Player.Multipliers.Intelligence.Normal;

    public static byte[] StringToByteArray(string hex)
    {
        return Enumerable.Range(0, hex.Length)
            .Where(x => x % 2 == 0)
            .Select(x => Convert.ToByte(hex.Substring(x, 2), 16))
            .ToArray();
    }

    public int i = 0;

    // What quest scripts left for the first hero to walk in this world (Game.AddOnLoadWorldAction).
    public void RunWorldArrivalActions()
    {
        if (World.Game.OnLoadWorldActions.ContainsKey(World.SNO))
        {
            Logger.MethodTrace($"OnLoadWorldActions: {World.SNO}");
            lock (World.Game.OnLoadWorldActions[World.SNO])
            {
                foreach (var action in World.Game.OnLoadWorldActions[World.SNO])
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        Logger.WarnException(ex, "OnLoadWorldActions");
                    }
                }

                World.Game.OnLoadWorldActions[World.SNO].Clear();
            }
        }
    }

    private void OnPlayerMovement(GameClient client, ACDClientTranslateMessage message)
    {
        Attributes.BroadcastChangedIfRevealed();
        var a = GetActorsInRange(15f);

        #region

        #endregion

        if (World == null) return;

        if (Dead)
        {
            World.BroadcastIfRevealed(ACDWorldPositionMessage, this);
            return;
        }

        if (World.Game.Paused || BetweenWorlds) return;

        if (message.MovementSpeed > Attributes[GameAttributes.Running_Rate_Total] * 1.5f && !SpeedCheckDisabled)
        {
            _hackCounter++;
            if (_hackCounter > 5) _hackCounter = 0;
            World.BroadcastIfRevealed(ACDWorldPositionMessage, this);
            return;
        }

        if (message.Position != null)
        {
            if (PowerMath.Distance2D(message.Position, Position) > 300f)
            {
                World.BroadcastIfRevealed(ACDWorldPositionMessage, this);
                InGameClient.SendMessage(new ACDTranslateSyncMessage()
                {
                    ActorId = DynamicID(this),
                    Position = Position
                });
                return;
            }

            Position = message.Position;
        }

        SetFacingRotation(message.Angle);

        if (IsCasting) StopCasting();
        World.BuffManager.RemoveBuffs(this, 298038);

        RevealScenesToPlayer();
        RevealPlayersToPlayer();
        RevealActorsToPlayer();

        World.BroadcastExclusive(plr => new ACDTranslateNormalMessage
        {
            ActorId = DynamicID(plr),
            Position = Position,
            Angle = message.Angle,
            SnapFacing = false,
            MovementSpeed = message.MovementSpeed,
            AnimationTag = message.AnimationTag
        }, this, true);

        foreach (var actor in GetActorsInRange())
            actor.OnPlayerApproaching(this);

        // Act I arrival bark (100913 Player_EnteredGame_Float) has no data reference and fires after the
        // intro cutscene finishes once the hero steps forward on Overlook Road (retail clip 0l4i4s t=3.0 s).
        if (World.SNO == WorldSno.trout_town &&
            World.Game is { CurrentAct: 0, CurrentQuest: 87700, CurrentStep: -1 } arrivalGame &&
            arrivalGame.TryMarkHeroCallout(HeroKey, 100913))
        {
            Conversations.Schedule(100913, 60, () =>
                World?.SNO == WorldSno.trout_town &&
                World.Game is { CurrentQuest: 87700, CurrentStep: -1 },
                source: "code:act1-arrival");
        }

        VacuumPickup();
        RunWorldArrivalActions();

        if (World?.Game == null) return;
        var scene = CurrentScene;
        if (scene == null)
        {
            LastMovementTick = World.Game.TickCounter;
            return;
        }

        if (World.Game.OnLoadSceneActions.ContainsKey(scene.SceneSNO.Id))
        {
            Logger.MethodTrace($"OnLoadSceneActions: {scene.SceneSNO.Id}");

            Logger.MethodTrace(World.SNO.ToString());
            lock (World.Game.OnLoadSceneActions[scene.SceneSNO.Id])
            {
                foreach (var action in World.Game.OnLoadSceneActions[scene.SceneSNO.Id])
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        Logger.WarnException(ex, "OnLoadSceneActions");
                    }
                }

                World.Game.OnLoadSceneActions[scene.SceneSNO.Id].Clear();
            }
        }

        if (scene.SceneSNO.Id != PreSceneId)
        {
            PreSceneId = scene.SceneSNO.Id;
            var levelArea = scene.Specification.SNOLevelAreas[0];
            if (World.Game.QuestProgress.QuestTriggers.ContainsKey(levelArea))
            {
                var trigger = World.Game.QuestProgress.QuestTriggers[levelArea];
                if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
                    try
                    {
                        Logger.MethodTrace($"EnterLevelArea: {levelArea}");
                        trigger.QuestEvent.Execute(World);
                    }
                    catch (Exception e)
                    {
                        Logger.WarnException(e, "questEvent()");
                    }
            }
            if (World.Game.QuestProgress is QuestSystem.ActI act1) act1.HeroReaches(this, levelArea);
            if (levelArea != _trickleLevelArea)
            {
                _trickleLevelArea = levelArea;
                SendOwnTrickle();
            }
            Attributes[GameAttributes.Corpse_Resurrection_Charges] = GameModsConfig.Instance.Health.ResurrectionCharges;

#if DEBUG
            Logger.Warn($"Player Location {Toon.Name}, Scene: {scene.SceneSNO.Name} SNO: {scene.SceneSNO.Id} LevelArea: {scene.Specification.SNOLevelAreas[0]}");
#endif
        }

        LastMovementTick = World.Game.TickCounter;
    }

    public void SendOwnTrickle()
    {
        var levelArea = CurrentScene?.Specification.SNOLevelAreas[0] ?? -1;
        var maxHealth = Attributes[GameAttributes.Hitpoints_Max_Total];
        InGameClient?.SendMessage(new TrickleMessage
        {
            ActorId = DynamicID(this),
            ActorSNO = (int)SNO,
            WorldLocation = new WorldPlace { WorldID = World.GlobalID, Position = Position },
            PlayerIndex = PlayerIndex,
            LevelAreaSNO = levelArea,
            HealthPercent = maxHealth > 0 ? Attributes[GameAttributes.Hitpoints_Cur] / maxHealth : 1f,
            TrickleInfoType = 1,
            TieredRiftRank = World.Game.NephalemGreater ? World.Game.NephalemGreaterLevel + 1 : null,
            gbidPortraitFrame = Toon.Cosmetic4,
        });
    }

    private void OnCancelChanneledSkill(GameClient client, CancelChanneledSkillMessage message)
    {
        World.PowerManager.CancelChanneledSkill(this, message.PowerSNO);
    }

    private void OnRequestBuffCancel(GameClient client, RequestBuffCancelMessage message)
    {
        World.BuffManager.RemoveBuffs(this, message.PowerSNOId);
    }

    private void OnSecondaryPowerMessage(GameClient client, SecondaryAnimationPowerMessage message)
    {
        if (World?.Game?.HasActiveCinematic(World) == true) return;

        var targetId = message.annTarget == -1
            ? uint.MaxValue
            : World.GetGlobalId(this, (uint)message.annTarget);
        World.PowerManager.RunPower(this, message.PowerSNO, targetId);
    }

    private void OnMiscPowerMessage(GameClient client, MiscPowerMessage message)
    {
        if (World?.Game?.HasActiveCinematic(World) == true) return;

        World.PowerManager.RunPower(this, message.PowerSNO);
    }

    private void OnLoopingAnimationPowerMessage(GameClient client, LoopingAnimationPowerMessage message)
    {
        if (World?.Game?.HasActiveCinematic(World) == true) return;

        StartCasting(150, new Action(() =>
        {
            try
            {
                World.PowerManager.RunPower(this, message.snoPower);
            }
            catch
            {
            }
        }), message.snoPower);
    }

    // Puts the hero at a position of a world (another world loads like a portal trip), then runs the arrival
    // triggers a walk in would: the level area's EnterLevelArea quest steps and bounties. Used by !tp and the pilot API.
    public void ArriveAt(World world, Vector3D position)
    {
        if (world != World)
        {
            InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
            ChangeWorld(world, position);
        }
        else
            Teleport(position);

        var proximity = new System.Drawing.RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
        var scenes = World.QuadTree.Query<Scene>(proximity);
        if (scenes.Count == 0) return;
        var scene = scenes.Count == 2 && scenes[1].ParentChunkID != 0xFFFFFFFF ? scenes[1] : scenes[0];
        var levelArea = scene.Specification.SNOLevelAreas[0];
        var game = World.Game;
        foreach (var triggers in new[] { game.QuestProgress.QuestTriggers, game.SideQuestProgress.QuestTriggers,
                     game.SideQuestProgress.GlobalQuestTriggers })
            if (triggers.TryGetValue(levelArea, out var trigger) &&
                trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
                try
                {
                    trigger.QuestEvent.Execute(World);
                }
                catch (Exception e)
                {
                    Logger.WarnException(e, "EnterLevelArea trigger on arrival:");
                }

        foreach (var bounty in game.QuestManager.Bounties)
            bounty.CheckLevelArea(levelArea);
    }

    private void TeleportToWaypoint(int waypointId)
    {
        var game = World.Game;
        var info = game.GetWayPointInfoById(waypointId);
        if (info == null)
        {
            Logger.Warn($"TeleportToWaypoint: no destination for waypoint {waypointId} (null/null)");
            return;
        }

        var travel = BeginTravel();
        game.RunWithWorld((WorldSno)info.SNOWorld, wpWorld =>
        {
            if (!IsTravelling(travel)) return;
            var destination = wpWorld == null ? null : WaypointDestination(wpWorld, waypointId, info.SNOLevelArea);
            if (destination == null)
            {
                Logger.Warn($"TeleportToWaypoint: no destination for waypoint {waypointId} ({(WorldSno)info.SNOWorld}/{info.SNOLevelArea})");
                return;
            }
            Logger.Debug("---Waypoint Debug---");
            var proximity = new RectangleF(destination.X - 1f, destination.Y - 1f, 2f, 2f);
            var scenes = wpWorld.QuadTree.Query<Scene>(proximity);
            if (scenes.Count == 0) return;

            var scene = scenes[0];

            if (scenes.Count == 2)
                if (scenes[1].ParentChunkID != 0xFFFFFFFF)
                    scene = scenes[1];

            var levelArea = scene.Specification.SNOLevelAreas[0];
            Logger.Debug(
                $"TeleportToWaypoint: Id: {waypointId}, WorldId: {wpWorld.SNO}, levelArea: {levelArea}");
            InGameClient.SendMessage(new SimpleMessage(Opcodes.LoadingWarping));
            if (wpWorld == World)
                Teleport(destination);
            else
                ChangeWorld(wpWorld, destination);

            if (World.Game.QuestProgress.QuestTriggers.ContainsKey(levelArea))
            {
                var trigger = World.Game.QuestProgress.QuestTriggers[levelArea];
                if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterLevelArea)
                    try
                    {
                        trigger.QuestEvent.Execute(World);
                    }
                    catch (Exception e)
                    {
                        Logger.WarnException(e, "questEvent()");
                    }
            }

            foreach (var bounty in World.Game.QuestManager.Bounties)
                bounty.CheckLevelArea(levelArea);

            InGameClient.SendMessage(new PortedToWaypointMessage
            {
                PlayerIndex = PlayerIndex,
                LevelAreaSNO = levelArea
            });
            if (game.CurrentAct == 3000)
            {
                var actTown = game.AdventureTownForLevelArea(levelArea);
                if (actTown != WorldSno.__NONE)
                {
                    LastTownWorld = actTown;
                    game.PrepareWorldAsync(actTown);
                }
            }
            SendLastWaypointLevelArea(levelArea);
            Logger.Debug("---Waypoint Debug End---");
        });
    }

    private static Vector3D WaypointDestination(World world, int waypointId, int levelArea)
    {
        var waypoints = world.GetAllWaypoints();
        var waypoint = waypoints.FirstOrDefault(wp => wp.WaypointId == waypointId) ??
                       waypoints.FirstOrDefault(wp => wp.SNOLevelArea == levelArea);
        if (waypoint != null) return waypoint.Position;
        var start = world.StartingPoints.FirstOrDefault(sp => world.QuadTree
            .Query<Scene>(new RectangleF(sp.Position.X - 1f, sp.Position.Y - 1f, 2f, 2f))
            .Any(sc => sc.Specification?.SNOLevelAreas.Contains(levelArea) == true));
        return start?.Position ?? waypoints.FirstOrDefault(wp => wp.WaypointId == -1)?.Position;
    }

    // Tells the client which level area the player last used a waypoint in. The map picks its act from this
    // level area's name, and the 2.8.0 client crashes opening the map if it was never sent.
    // The level area, or -1 for the waypoint in the player's current world.
    public WorldSno LastTownWorld { get; set; } = WorldSno.__NONE;

    public void SendLastWaypointLevelArea(int levelArea = -1)
    {
        if (levelArea == -1)
            levelArea = World?.Actors.Values.OfType<Waypoint>().FirstOrDefault(wp => wp.SNOLevelArea != -1)?.SNOLevelArea
                        ?? CurrentScene?.Specification?.SNOLevelAreas[0] ?? -1;
        if (levelArea == -1) return;

        InGameClient.SendMessage(new LastWaypointLevelAreaDataMessage
        {
            SNOLevelArea = levelArea,
            PlayerIndex = PlayerIndex
        });
    }

    public void RefreshReveal()
    {
        var range = 200f;
        if (InGameClient.Game.CurrentEncounter.Activated)
            range = 360f;

        foreach (var actor in GetActorsInRange(range).Where(actor => actor is not Player))
            actor.Unreveal(this);
        RevealActorsToPlayer();
    }

    private void OnRequestBuyItem(GameClient client, RequestBuyItemMessage requestBuyItemMessage)
    {
        var vendor = SelectedNPC as Vendor;
        if (vendor == null)
            return;
        vendor.OnRequestBuyItem(this, requestBuyItemMessage.ItemId);
    }

    private void OnRequestSellItem(GameClient client, RequestSellItemMessage requestSellItemMessage)
    {
        var vendor = SelectedNPC as Vendor;
        if (vendor == null)
            return;
        vendor.OnRequestSellItem(this, (int)requestSellItemMessage.ItemId);
    }

    private void OnHirelingRetrainMessage()
    {
        if (ActiveHireling == null) return;

        switch (ActiveHireling.Attributes[GameAttributes.Hireling_Class])
        {
            case 1:
                if (ActiveHireling is Templar)
                    (ActiveHireling as Templar).Retrain(this);
                break;
            case 2:
                if (ActiveHireling is Scoundrel)
                    (ActiveHireling as Scoundrel).Retrain(this);
                break;
            case 3:
                if (ActiveHireling is Enchantress)
                    (ActiveHireling as Enchantress).Retrain(this);
                break;
            default:
                return;
        }
    }

    private void OnNpcPortrait(uint dynamicId, bool shop)
    {
        var actor = World?.GetActorByGlobalId(World.GetGlobalId(this, dynamicId));
        if (actor is not InteractiveNPC npc || npc.World != World || npc.Dead ||
            PowerSystem.PowerMath.Distance2D(Position, npc.Position) > NpcPortraitRange)
        {
            Logger.Debug("NpcPortrait: {0} has no NPC {1} in reach.", Toon?.Name, dynamicId);
            return;
        }
        LastActionTick = World.Game.TickCounter;
        if (!shop)
            npc.OnTargeted(this, new TargetMessage { TargetID = npc.GlobalID });
        else if (npc is Vendor vendor)
        {
            SelectedNPC = vendor;
            vendor.OpenShop(this);
        }
        else
            Logger.Debug("NpcPortrait: {0} asked for the shop of {1}, which sells nothing.", Toon?.Name, npc.Name);
    }

    private const float NpcPortraitRange = 60f;

    // The conversations after which the client asks "Do you wish to travel to the next Act?" (its SNO table entry 0x663).
    // Its Ok names the conversation, not an act. Act III ends at a portal instead, and Act V is the last.
    private static (int Act, int Quest, int Step, int NextAct)? ActFarewell(int snoConversation) => snoConversation switch
    {
        177564 => (0, 136656, 8, 100),
        177669 => (100, 57339, 14, 200),
        199726 => (300, 114901, 5, 400),
        _ => null
    };

    private void OnActTransitionRequest(int sno)
    {
        var game = World?.Game;
        if (game == null || game.PvP || ActFarewell(sno) is not { } farewell || game.CurrentAct != farewell.Act ||
            game.CurrentQuest != farewell.Quest || game.CurrentStep != farewell.Step ||
            Conversations.Plays(sno) == 0 || Conversations.IsOpen(sno))
        {
            Logger.Info("ActTransition: {0} cannot travel with SNO {1} (act {2}, quest {3}/{4}).", Toon?.Name, sno,
                game?.CurrentAct, game?.CurrentQuest, game?.CurrentStep);
            return;
        }
        var act = farewell.NextAct;
        if (game.Players.Count > 1 && game.Votes.Guide != this)
        {
            Logger.Debug("ActTransition: {0} is not the party guide.", Toon?.Name);
            return;
        }
        Logger.Info("{0} travels to act {1}.", Toon?.Name, act);
        game.ChangeAct(act);
    }

    // The client asks once the hero confirms the end of the game, after Tyrael's last talk.
    private void OnGameEndRequest() => InGameClient?.SendMessage(new QuitGameMessage
    {
        Reason = World?.Game is { CurrentQuest: 273408, CurrentStep: 7 } ? QuitGameMessage.CampaignEnded : QuitGameMessage.LeftGame
    });

    private void OnSummonVanityPet(int sno)
    {
        var petActor = CosmeticPetActor(Toon.Cosmetic3);
        if (World == null || petActor == 0 || (int)petActor != sno)
        {
            Logger.Debug("SummonVanityPet: {0} does not wear the pet {1}.", Toon?.Name, sno);
            return;
        }
        var pet = Followers.Keys.Select(World.GetActorByGlobalId).OfType<CosmeticPet>().FirstOrDefault();
        if (pet != null) DestroyFollowerById(pet.GlobalID);
        new CosmeticPet(World, this, petActor).EnterWorld(Position);
    }

    // The challenge dialog's Ok (opcode 467) names the challenge SNO the server offered with ChallengeStartMessage
    // (464); its Cancel only closes the dialog and sends nothing. The 2.8.0 client opens that dialog for no Challenge
    // Rift (its mode starts from Game Settings and the hub's obelisk, and the game data has no Challenge SNO), so an
    // accept is taken as the obelisk's click: in the Challenge Hub it starts the week's run (#186); anywhere else
    // there is nothing to accept.
    private void OnChallengeAccept(int sno)
    {
        var game = World?.Game;
        if (game is { IsChallengeRift: true } && World.SNO == WorldSno.weekly_challenge_hub &&
            World.GetActorsBySNO(ActorSno._p2_weeklychallenge_obelisk).FirstOrDefault() is { } obelisk)
        {
            Logger.Debug("ChallengeAccept: {0} starts Challenge Rift {1} (sno {2}).", Toon?.Name, game.Challenge.Number, sno);
            ChallengeRifts.StartRun(this, obelisk);
            return;
        }
        Logger.Debug("ChallengeAccept: {0} has no challenge to accept (sno {1}).", Toon?.Name, sno);
    }

    private void DismissHelper(uint dynamicId)
    {
        var helper = World?.GetActorByGlobalId(World.GetGlobalId(this, dynamicId));
        if (helper == null || helper is CosmeticPet) return;
        if (helper is Hireling hireling && hireling == ActiveHireling)
            ActiveHireling = null;
        else if (Followers.ContainsKey(helper.GlobalID))
            DestroyFollowerById(helper.GlobalID);
    }

    private void OnHirelingDismiss(GameClient client, PetAwayMessage message)
    {
        Logger.MethodTrace(message.ActorID.ToString());
        var petId = World.GetGlobalId(this, message.ActorID);
        var pet = World.GetActorByGlobalId(petId);
        if (pet == null) return;
        if (pet is Hireling)
            ActiveHireling = null;
        else
            DestroyFollowersBySnoId(pet.SNO);
    }

    private void OnHirelingRequestLearnSkill(GameClient client, HirelingRequestLearnSkillMessage message)
    {
        Logger.MethodTrace($"{message.HirelingID} - {message.PowerSNOId}");
        var hireling = World.GetActorByGlobalId(World.GetGlobalId(this, message.HirelingID));
        if (hireling == null) return;
        switch (hireling.Attributes[GameAttributes.Hireling_Class])
        {
            case 1:
                if (hireling is not Templar templar) return;
                templar.SetSkill(this, message.PowerSNOId);
                break;
            case 2:
                if (hireling is not Scoundrel scoundrel) return;
                scoundrel.SetSkill(this, message.PowerSNOId);
                break;
            case 3:
                if (hireling is not Enchantress enchantress) return;
                enchantress.SetSkill(this, message.PowerSNOId);
                break;
            default:
                break;
        }
    }

    private void OnResurrectOption(GameClient client, RessurectionPlayerMessage message)
    {
        Logger.Trace("Resurrect option: {0}", message.Choice);
        switch (message.Choice)
        {
            case 0:
                Revive(Position);
                ChangeWorld(World.Game.StartingWorld, World.Game.StartPosition);
                break;
            case 1:
                Revive(CheckPointPosition);
                break;
            case 2:
                // In a Greater Rift the client enables every revive button only while Corpse_Resurrection_Charges > 0
                // (0x14073e9a0; town is off and checkpoint follows corpse there), so a rift never spends charges (#157).
                var greaterRift = World.Game.InGreaterRift(World);
                if (greaterRift || Attributes[GameAttributes.Corpse_Resurrection_Charges] > 0)
                {
                    Revive(Position);
                    if (!greaterRift) Attributes[GameAttributes.Corpse_Resurrection_Charges]--;
                }

                break;
        }
    }

    private void OnEquipPotion(GameClient client, ChangeUsableItemMessage message)
    {
        var potion = Inventory.GetItemByDynId(this, message.ItemID);
        if (potion == null || !Item.IsPotion(potion.ItemType) || potion.GBHandle.GBID != message.Field1)
        {
            Logger.Warn("{0}: potion button set to an item it doesn't carry ({1}, GBID {2}).", Toon?.Name, message.ItemID, message.Field1);
            return;
        }
        SetPotionButton(potion);
    }

    public void UpdateSavedSkills(Action<DBActiveSkills> change, Action then = null)
    {
        var id = Toon.PersistentID;
        var game = World.Game;
        game.GameDbSession.Enqueue(session =>
        {
            var row = session.Query<DBActiveSkills>().Single(s => s.DBToon.Id == id);
            change(row);
            session.Update(row);
        }, then == null ? null : () => game.EnqueueTickAction(then), typeof(DBActiveSkills));
    }

    public void SetPotionButton(Item potion)
    {
        var gbid = potion?.GBHandle.GBID ?? -1;
        UpdateSavedSkills(row => row.PotionGBID = gbid, () => { if (InGameClient != null && World != null) UpdateHeroState(); });
    }

    private HotbarButtonData PotionButton()
    {
        var bottomless = StringHashHelper.HashItemName("HealthPotionBottomless");
        var gbid = Toon.DbActiveSkills.PotionGBID;
        var potion = Inventory?.GetButtonPotion()
            ?? (gbid == -1 ? null : Inventory?.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == gbid))
            ?? Inventory?.GetBackPackItems().FirstOrDefault(i => i.GBHandle.GBID == bottomless);
        return new HotbarButtonData
        {
            SNOSkill = -1,
            RuneType = -1,
            ItemGBId = potion?.GBHandle.GBID ?? bottomless,
            ItemAnn = potion != null && potion.TryGetDynamicID(this, out var ann) ? (int)ann : -1
        };
    }

    public void ToonStateChanged()
    {
        try
        {
            ClientSystem.GameServer.GSBackend.ToonStateChanged(Toon.PersistentID);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on ToonStateChanged(): ");
        }
    }

    private void OnArtisanWindowClosed()
    {
        CurrentArtisan = null;
    }

    public void SetArtisanLevel(int level)
    {
        if (_artisanTrainHelpers.Count == 0)
            LoadCrafterData();

        foreach (var trainHelper in _artisanTrainHelpers.Values)
        {
            trainHelper.DbRef.Level = Math.Clamp(level, 1, ArtisanTrainHelper.MaxLevel);
            World.Game.GameDbSession.SessionUpdate(trainHelper.DbRef);
        }
    }

    internal int GetArtisanLevel(ArtisanType type)
    {
        if (_artisanTrainHelpers.Count == 0)
            LoadCrafterData();
        return _artisanTrainHelpers.TryGetValue(type, out var trainHelper) ? trainHelper.DbRef.Level : 0;
    }

    internal int? GetArtisanWorkshopIdleTag(ArtisanType type)
    {
        var unlocked = InGameClient.Game.CurrentAct == 3000 || type switch
        {
            ArtisanType.Blacksmith => HasBlacksmith,
            ArtisanType.Jeweler => JewelerUnlocked,
            ArtisanType.Mystic => MysticUnlocked,
            _ => false
        };
        if (!unlocked || !_artisanTrainHelpers.TryGetValue(type, out var trainHelper))
            return null;
        return trainHelper.IdleAnimationTag;
    }

    // The client dresses a station's actors when it creates them, so new crafting data needs them sent again.
    public void RedressArtisanStations()
    {
        LoadCrafterData();
        foreach (var actor in World.Actors.Values.Where(a => a is ArtisanShortcut or ArtisanWorkshop && a.IsRevealedToPlayer(this)).ToArray())
        {
            actor.Unreveal(this);
            actor.Reveal(this);
        }
    }

    public void UpdateArtisanWorkshops()
    {
        foreach (var workshop in World.Actors.Values.OfType<ArtisanWorkshop>())
            workshop.UpdateLook(this);
    }

    private void TrainArtisan(GameClient client, RequestTrainArtisanMessage message)
    {
        if (CurrentArtisan == null || !_artisanTrainHelpers.ContainsKey(CurrentArtisan.Value))
        {
            Logger.Warn("Training for artisan {} is not supported", CurrentArtisan);
            return;
        }

        var trainHelper = _artisanTrainHelpers[CurrentArtisan.Value];
        if (trainHelper.HasMaxLevel)
            return;

        var recipeDefinition = ItemGenerator.GetRecipeDefinition(trainHelper.TrainRecipeName);

        if (Inventory.GetGoldAmount() < recipeDefinition.Gold)
            return;

        var requiredIngredients = recipeDefinition.Ingredients
            .Where(x => x.ItemsGBID > 0 && x.Count > 0)
            .ToList();

        if (requiredIngredients.Any())
        {

            var haveEnoughIngredients = requiredIngredients
                .All(x => Inventory.HaveEnough(x.ItemsGBID, x.Count, this));

            if (!haveEnoughIngredients)
                return;

            var playerAcc = this.InGameClient.BnetClient.Account.GameAccount;

            playerAcc.CraftItem4--;

        }

        Inventory.RemoveGoldAmount(recipeDefinition.Gold);

        trainHelper.DbRef.Level++;
        World.Game.GameDbSession.SessionUpdate(trainHelper.DbRef);

        if (trainHelper.Achievement is not null)
            GrantAchievement(trainHelper.Achievement.Value);

        if (trainHelper.Criteria is not null)
            GrantCriteria(trainHelper.Criteria.Value);

        if (_artisanTrainHelpers.All(x => x.Value.HasMaxLevel))
            GrantCriteria(74987249993545);

        client.SendMessage(new CrafterLevelUpMessage
        {
            Type = trainHelper.Type,
            AnimTag = trainHelper.AnimationTag,
            NewIdle = trainHelper.IdleAnimationTag,
            Level = trainHelper.DbRef.Level
        });

        LoadCrafterData();
    }

    public void UnlockTransmog(int transmogGBID)
    {
        if (_learnedTransmogs.Contains(transmogGBID)) return;
        InGameClient.SendMessage(new UnlockTransmogMessage() { TransmogGBID = transmogGBID });

        Logger.Trace("Learning transmog #{0}", transmogGBID);
        _learnedTransmogs.Add(transmogGBID);
        _mysticData.LearnedRecipes = SerializeBytes(_learnedTransmogs);
        World.Game.GameDbSession.SessionUpdate(_mysticData);

        LoadCrafterData();
    }

    #endregion

    #region update-logic

    private int PreviousLevelArea = -1;

    private List<TickTimer> TimedActions = new();

    public int VaultsDone = 0;
    public int SpikeTrapsKilled = 0;

    public void AddTimedAction(float seconds, Action<int> onTimeout)
    {
        lock (TimedActions)
            TimedActions.Add(TickTimer.WaitSeconds(World.Game, seconds, onTimeout));
    }

    public void MarkActive()
    {
        var game = World?.Game;
        if (game != null) LastActionTick = game.TickCounter;
    }

    private bool _afkDisconnected;

    private int IdleTicks(Game game) => game.TickCounter - Math.Max(LastMovementTick, LastActionTick);

    private bool DisconnectIdle()
    {
        var timeout = GameServerConfig.Instance.AfkTimeoutSeconds;
        var game = InGameClient.Game;
        if (!GameServerConfig.Instance.AfkDisconnect || timeout <= 0 || IdleTicks(game) <= timeout * 60)
            return false;

        // Update() keeps running until the client is actually gone, so kick only once instead of sending the close
        // message on every tick (#116).
        if (_afkDisconnected)
            return true;

        if (game.ActiveNephalemPortal && game.Players.Values.Any(p =>
                p != this && !p._afkDisconnected && p.IdleTicks(game) <= timeout * 60))
            return false;

        _afkDisconnected = true;
        Logger.Warn($"Player $[underline white]${Name}$[/]$ disconnected for being AFK.");
        // QuitGameMessage reason 1 is the client's "removed from the game": it shows that dialog and goes back to the
        // hero menu, still logged in and in its party. CloseGameMessage quit the whole client (#131). The connection
        // closing afterwards removes the player from the game.
        InGameClient.SendMessage(new QuitGameMessage { Reason = QuitGameMessage.RemovedFromGame });
        return true;
    }

    // Picked up gold and shards count in the pack at once, but reach the account only here: every 2 seconds, before any is
    // spent, and on leaving.
    public void SaveCollectedCurrencies()
    {
        int gold = GoldCollectedTempCount, bloodShards = BloodShardsCollectedTempCount;
        if (gold <= 0 && bloodShards <= 0) return;
        Toon.GameAccount.BankCollected(gold, bloodShards, Toon.IsHardcore);
        GoldCollectedTempCount = 0;
        BloodShardsCollectedTempCount = 0;
        if (gold <= 0) return;
        if (InGameClient.Game.IsHardcore)
            Toon.CollectedGoldSeasonal += gold;
        UpdateAchievementCounter(10, (uint)gold);
    }

    // Any write marks an attribute changed, and Update runs every tick: rewriting a 0 sent six attributes to the
    // client 60 times a second.
    private void ClearCharges(int power)
    {
        if (Attributes[GameAttributes.Skill_Charges, power] != 0) Attributes[GameAttributes.Skill_Charges, power] = 0;
    }

    public void Update(int tickCounter)
    {
        if (BetweenWorlds) return;
        if (DisconnectIdle()) return;

        EquippedLegendaryPowers.Update(this);

        if (InGameClient.Game.Every(120) && World != null)
            SaveCollectedCurrencies();

        // Bank the play time every 5 minutes: it was only added on leaving, so a server restart or crash lost the
        // whole session and the hero menu kept showing 0 seconds (#127).
        if (InGameClient.Game.Every(18000) && Toon.LoginTime > 0)
        {
            var now = DateTime.UtcNow.ToUnixTime();
            Toon.TimePlayed += (int)(now - Toon.LoginTime);
            Toon.LoginTime = now;
            if (World != null) SaveStats();
        }

        if (World != null && SkillSet.HasPassive(298038) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new UnwaveringWillBuff());

        if (World != null && SkillSet.HasSkill(312736) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new MonkDashingStrike.DashingStrikeCountBuff());
        else if (!SkillSet.HasSkill(312736))
            ClearCharges(312736);

        if (World != null && SkillSet.HasSkill(129217) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new Sentry.SentryCountBuff());
        else if (!SkillSet.HasSkill(129217))
            ClearCharges(129217);

        if (World != null && SkillSet.HasSkill(75301) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new SpikeTrap.SpikeCountBuff());
        else if (!SkillSet.HasSkill(75301))
            ClearCharges(75301);

        if (World != null && SkillSet.HasSkill(464896) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new BoneSpirit.SpiritCountBuff());
        else if (!SkillSet.HasSkill(464896))
            ClearCharges(464896);

        if (World != null && SkillSet.HasSkillWithRune(454090, 2))
        {
            if (!World.BuffManager.HasBuff<BloodRush.RushCharges>(this)) World.BuffManager.AddBuff(this, this, new BloodRush.RushCharges());
        }
        else
            ClearCharges(454090);

        if (World != null && SkillSet.HasSkill(97435) && InGameClient.Game.TickCounter - LastMovementTick > 90)
            World.BuffManager.AddBuff(this, this, new FuriousCharge.FuriousChargeCountBuff());
        else if (!SkillSet.HasSkill(97435))
            ClearCharges(97435);

        Attributes.BroadcastChangedIfRevealed();
        TickTimer[] due;
        lock (TimedActions)
        {
            due = TimedActions.Where(t => t.TimedOut).ToArray();
            TimedActions.RemoveAll(due.Contains);
        }
        foreach (var timed_action in due)
            timed_action.Update(tickCounter);

        ExpBonusData.Check(0);
        ExpBonusData.Check(1);

        Conversations.Update(World.Game.TickCounter);

        if (World.Game.QuestProgress.QuestTriggers.Values.FirstOrDefault(t => t.Reached != null && t.Reached(this)) is { QuestEvent: { } reached })
            reached.Execute(World);
        World.Game.QuestProgress.HeroMoves(this);

        foreach (var proximityGizmo in GetObjectsInRange<Actor>(20f, true).Where(proximityGizmo => proximityGizmo != null && proximityGizmo.SNO != ActorSno.__NONE))
        {
            if (World.Game.QuestProgress.QuestTriggers.ContainsKey((int)proximityGizmo.SNO) && proximityGizmo.Visible)
            {
                var trigger = World.Game.QuestProgress.QuestTriggers[(int)proximityGizmo.SNO];
                if (trigger.Reached == null && trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger)
                    try
                    {
                        trigger.QuestEvent.Execute(World);
                    }
                    catch (Exception e)
                    {
                        Logger.WarnException(e, "questEvent()");
                    }
            }
            else if (World.Game.SideQuestProgress.QuestTriggers.ContainsKey((int)proximityGizmo.SNO))
            {
                var trigger = World.Game.SideQuestProgress.QuestTriggers[(int)proximityGizmo.SNO];
                if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger)
                {
                    World.Game.SideQuestProgress.UpdateSideCounter((int)proximityGizmo.SNO);
                    if (trigger.Count == World.Game.SideQuestProgress.QuestTriggers[(int)proximityGizmo.SNO].Counter)
                        trigger.QuestEvent.Execute(World);
                }
            }

            if (World.Game.SideQuestProgress.GlobalQuestTriggers.ContainsKey((int)proximityGizmo.SNO) &&
                proximityGizmo.Visible)
            {
                var trigger = World.Game.SideQuestProgress.GlobalQuestTriggers[(int)proximityGizmo.SNO];
                if (trigger.TriggerType == DiIiS_NA.Core.MPQ.FileFormats.QuestStepObjectiveType.EnterTrigger)
                    try
                    {
                        trigger.QuestEvent.Execute(World);
                        World.Game.SideQuestProgress.GlobalQuestTriggers.Remove((int)proximityGizmo.SNO);
                    }
                    catch (Exception e)
                    {
                        Logger.WarnException(e, "questEvent()");
                    }
            }
        }

        _UpdateResources();

        if (IsCasting) UpdateCastState();

        if (InGameClient.Game.Every(60) && World != null)
        {
            var proximity = new RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
            var scenes = World.QuadTree.Query<Scene>(proximity);
            if (scenes.Count == 0) return;
            var scene = scenes[0];
            if (PreviousLevelArea != scene.Specification.SNOLevelAreas[0])
            {
                PreviousLevelArea = scene.Specification.SNOLevelAreas[0];
                World.Game.WorldGenerator.CheckLevelArea(World, PreviousLevelArea, Position);
                if (InGameClient.Game.Every(600))
                    CheckLevelAreaCriteria(PreviousLevelArea);
            }
        }

        if (InGameClient.Game.Every(600) && World != null)
        {
            if (KilledMonstersTempCount != 0)
            {
                Toon.TotalKilled += (ulong)KilledMonstersTempCount;
                var heroKills = Toon.DbToon;
                heroKills.Kills += KilledMonstersTempCount;
                heroKills.ElitesKilled += KilledElitesTempCount;
                World.Game.GameDbSession.SessionUpdate(heroKills);
                KilledMonstersTempCount = 0;

                if (KilledElitesTempCount != 0)
                {
                    Toon.ElitesKilled += (ulong)KilledElitesTempCount;
                    KilledElitesTempCount = 0;
                }

                if (KilledSeasonalTempCount != 0)
                {
                    Toon.SeasonalKills += KilledSeasonalTempCount;
                    KilledSeasonalTempCount = 0;
                }
            }

            CheckAchievementCounters();
        }

        #region Necromancer summons
        var hasActiveSkeletons = false;
        var hasActiveGolem = false;
        foreach (var skill in SkillSet.ActiveSkills)
            if (skill.snoSkill == 453801)
                hasActiveSkeletons = true;
        foreach (var skill in SkillSet.ActiveSkills)
            if (skill.snoSkill == 451537)
            {
                hasActiveGolem = true;
            }

        ActiveSkeletons = hasActiveSkeletons;
        EnableGolem = hasActiveGolem;

        var killer = new PowerContext
        {
            User = this,
            World = World,
            PowerSNO = -1
        };

        if (ActiveSkeletons)
        {
            if (Followers.All(s => s.Value != ActorSno._p6_necro_commandskeletons_a) && NecromancerSkeletons.Any())
            {
                foreach (var skeleton in NecromancerSkeletons)
                {
                    try
                    {
                        InGameClient.SendMessage(new PetDetachMessage()
                        {
                            PetId = skeleton.GlobalID
                        });
                        World.Leave(skeleton);
                    }
                    catch { }
                }

                NecromancerSkeletons.Clear();
                _nextSkeleton = null;
            }
            while (NecromancerSkeletons.Count < 7)
            {
                // Those that fell rise again one by one.
                if (_nextSkeleton != null)
                {
                    if (!_nextSkeleton.TimedOut) break;
                    _nextSkeleton = NecromancerSkeletons.Count < 6 ? SkeletonRises() : null;
                }
                var necromancerSkeleton = new NecromancerSkeleton_A(World, ActorSno._p6_necro_commandskeletons_a, this);
                necromancerSkeleton.Brain.DeActivate();
                necromancerSkeleton.Scale = 1.2f;

                necromancerSkeleton.EnterWorld(PowerContext.RandomDirection(Position, 3f, 8f));
                NecromancerSkeletons.Add(necromancerSkeleton);
                necromancerSkeleton.Brain.Activate();
            }
        }
        else
        {
            foreach (var necromancerSkeleton in NecromancerSkeletons)
            {
                InGameClient.SendMessage(new PetDetachMessage()
                {
                    PetId = necromancerSkeleton.GlobalID
                });
                World.Leave(necromancerSkeleton);
            }

            NecromancerSkeletons.Clear();
        }

        if (EnableGolem || ActiveGolem != null)
        {
            var runeActorSno = RuneSelect(451537, ActorSno._p6_necro_revive_golem, ActorSno._p6_bonegolem,
                ActorSno._p6_bloodgolem, ActorSno._p6_consumefleshgolem, ActorSno._p6_decaygolem,
                ActorSno._p6_icegolem);
            if (ActiveGolem != null)
            {
                if (ActiveGolem.SNO != runeActorSno || !SkillSet.HasSkill(451537))
                {
                    if (ActiveGolem.World != null)
                    {
                        if (!ActiveGolem.IsRevealedToPlayer(this))
                            InGameClient.SendMessage(new PetDetachMessage()
                            {
                                PetId = ActiveGolem.GlobalID
                            });
                        killer.Target = ActiveGolem;
                        (ActiveGolem as Minion).Kill(killer);
                    }

                    ActiveGolem = null;
                }
            }
            else
            {
                if (Attributes[GameAttributes.Power_Cooldown, 451537] > InGameClient.Game.TickCounter)
                {
                }
                else
                {
                    switch (runeActorSno)
                    {
                        case ActorSno._p6_necro_revive_golem:
                            var NGolem = new BaseGolem(World, this);
                            NGolem.Brain.DeActivate();
                            NGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            NGolem.Attributes[GameAttributes.Untargetable] = true;
                            NGolem.EnterWorld(NGolem.Position);

                            NGolem.Attributes[GameAttributes.Untargetable] = false;
                            NGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = NGolem;
                            break;
                        case ActorSno._p6_consumefleshgolem:
                            var CFGolem = new ConsumeFleshGolem(World, this);
                            CFGolem.Brain.DeActivate();
                            CFGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            CFGolem.Attributes[GameAttributes.Untargetable] = true;
                            CFGolem.EnterWorld(CFGolem.Position);

                            CFGolem.Attributes[GameAttributes.Untargetable] = false;
                            CFGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = CFGolem;

                            break;
                        case ActorSno._p6_icegolem:
                            var IGolem = new IceGolem(World, this);
                            IGolem.Brain.DeActivate();
                            IGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            IGolem.Attributes[GameAttributes.Untargetable] = true;
                            IGolem.EnterWorld(IGolem.Position);

                            IGolem.Attributes[GameAttributes.Untargetable] = false;
                            IGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = IGolem;
                            break;
                        case ActorSno._p6_bonegolem:
                            var BGolem = new BoneGolem(World, this);
                            BGolem.Brain.DeActivate();
                            BGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            BGolem.Attributes[GameAttributes.Untargetable] = true;
                            BGolem.EnterWorld(BGolem.Position);

                            BGolem.Attributes[GameAttributes.Untargetable] = false;
                            BGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = BGolem;
                            break;
                        case ActorSno._p6_decaygolem:
                            var DGolem = new DecayGolem(World, this);
                            DGolem.Brain.DeActivate();
                            DGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            DGolem.Attributes[GameAttributes.Untargetable] = true;
                            DGolem.EnterWorld(DGolem.Position);

                            DGolem.Attributes[GameAttributes.Untargetable] = false;
                            DGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = DGolem;
                            break;
                        case ActorSno._p6_bloodgolem:
                            var BlGolem = new BloodGolem(World, this);
                            BlGolem.Brain.DeActivate();
                            BlGolem.Position =
                                RandomDirection(Position, 3f,
                                    8f);
                            BlGolem.Attributes[GameAttributes.Untargetable] = true;
                            BlGolem.EnterWorld(BlGolem.Position);

                            BlGolem.Attributes[GameAttributes.Untargetable] = false;
                            BlGolem.Attributes.BroadcastChangedIfRevealed();
                            ActiveGolem = BlGolem;
                            break;
                    }

                    (ActiveGolem as Minion).Brain.Activate();
                    ActiveGolem.Attributes[GameAttributes.Untargetable] = false;
                    ActiveGolem.Attributes.BroadcastChangedIfRevealed();
                    ActiveGolem.PlayActionAnimation(AnimationSno.p6_bloodgolem_spawn_01);
                }
            }
        }
        else
        {
            if (ActiveGolem != null)
            {
                if (ActiveGolem.World != null)
                    (ActiveGolem as Minion).Kill();
                ActiveGolem = null;
            }
        }

        #endregion
    }

    #endregion

    public T RuneSelect<T>(int powerSno, T none, T runeA, T runeB, T runeC, T runeD, T runeE)
    {
        if (Attributes[GameAttributes.Rune_A, powerSno] > 0) return runeA;
        if (Attributes[GameAttributes.Rune_B, powerSno] > 0) return runeB;
        if (Attributes[GameAttributes.Rune_C, powerSno] > 0) return runeC;
        if (Attributes[GameAttributes.Rune_D, powerSno] > 0) return runeD;
        if (Attributes[GameAttributes.Rune_E, powerSno] > 0) return runeE;
        return none;
    }

    #region enter, leave, reveal handling

    public void RevealScenesToPlayer()
    {
        var scenesAround = World.worldData.DynamicWorld
            ? World.Scenes.LiveValues().ToList()
            : GetScenesInRegion(DefaultQueryProximityLenght * 3);
        var aroundIds = new HashSet<uint>(scenesAround.Count);
        foreach (var scene in scenesAround)
            aroundIds.Add(scene.GlobalID);

        foreach (var scene in scenesAround)
        {
            if (scene.IsRevealedToPlayer(this))
                continue;

            if (scene.Parent !=
                null)
                scene.Parent.Reveal(this);
            else
                scene.Reveal(this);
        }

        foreach (var revealedId in RevealedObjects.Keys.ToArray())
        {
            if (aroundIds.Contains(revealedId)) continue;
            if (!World.Scenes.TryGetValue(revealedId, out var scene)) continue;
            if (scene.Parent != null)
                scene.Parent.Unreveal(this);
            else
                scene.Unreveal(this);
        }
    }

    private static readonly WorldSno[] WholeWorldReveals =
    {
        WorldSno.x1_pand_batteringram,
        WorldSno.gluttony_boss,
        WorldSno.a3dun_hub_adria_tower,
        WorldSno.x1_malthael_boss_arena,
        WorldSno.a1trdun_level05_templar
    };

    private float RevealRange => InGameClient.Game.CurrentEncounter.Activated ? 360f : 200f;

    public bool IsInRevealRange(Actor actor) =>
        actor is not Player && actor.ActorType != ActorType.ClientEffect && actor.ActorType != ActorType.AxeSymbol &&
        actor.ActorType != ActorType.CustomBrain && !IsHubPortalToItself(actor) && World == actor.World && World != null &&
        Position != null && (WholeWorldReveals.Contains(World.SNO) || PowerMath.Distance2D(Position, actor.Position) <= RevealRange);

    private bool IsHubPortalToItself(Actor actor) =>
        actor is Portal portal &&
        (World?.SNO == WorldSno.x1_tristram_adventure_mode_hub && portal.Destination?.WorldSNO == (int)WorldSno.x1_tristram_adventure_mode_hub ||
         World?.SNO == WorldSno.trout_town && portal.Destination is { WorldSNO: (int)WorldSno.trout_town, StartingPointActorTag: 484 });

    public void RevealActorsToPlayer()
    {
        var actorsAround = WholeWorldReveals.Contains(World.SNO) ? World.Actors.LiveValues().ToList() : GetActorsInRange(RevealRange);
        var aroundIds = new HashSet<uint>(actorsAround.Count);
        foreach (var actor in actorsAround)
            aroundIds.Add(actor.GlobalID);

        foreach (var actor in actorsAround)
        {
            if (actor is Player)
                continue;

            if (IsHubPortalToItself(actor)) continue;

            if (actor.ActorType != ActorType.ClientEffect && actor.ActorType != ActorType.AxeSymbol &&
                actor.ActorType != ActorType.CustomBrain) actor.Reveal(this);
        }

        foreach (var revealedId in RevealedObjects.Keys.ToArray())
        {
            if (aroundIds.Contains(revealedId)) continue;
            var actor = World.GetActorByGlobalId(revealedId);
            if (actor == null) continue;
            if (actor is Player && (!World.IsPvP || actor == this))
                continue;

            actor.Unreveal(this);
        }
    }

    public void RevealPlayersToPlayer()
    {
        var actors = GetActorsInRange<Player>(100f);

        foreach (var actor in actors)
        {
            if (actor.IsRevealedToPlayer(this))
                continue;

            actor.Reveal(this);

            if (!IsRevealedToPlayer(actor))
                Reveal(actor);
        }
    }

    public void ReRevealPlayersToPlayer()
    {
        var actors = GetActorsInRange<Player>(100f);

        foreach (var actor in actors)
        {
            if (actor.IsRevealedToPlayer(this))
                actor.Unreveal(this);

            actor.Reveal(this);

            if (!IsRevealedToPlayer(actor))
            {
                Reveal(actor);
            }
            else
            {
                Unreveal(actor);
                Reveal(actor);
            }
        }
    }

    public void ClearDoorAnimations()
    {
        var doors = GetActorsInRange<Door>(100f);
        foreach (var door in doors)
            if (door.IsRevealedToPlayer(this))
                InGameClient.SendMessage(new SetIdleAnimationMessage
                {
                    ActorID = door.DynamicID(this),
                    AnimationSNO = AnimationSetKeys.Open.ID
                });
    }

    private bool _motdSent;
    public override void OnEnter(World world)
    {
        // Entering a world counts as the player having just moved: a player joining a game that is already older
        // than the AFK timeout must not be kicked on their first tick, and the passives that read this tick must
        // not see a huge "time since move" either (#116).
        LastMovementTick = world.Game.TickCounter;

        world.Reveal(this);
        Unreveal(this);

        if (Math.Abs(_CurrentHPValue - -1f) < Globals.FLOAT_TOLERANCE)
            DefaultQueryProximityRadius = 60;

        InGameClient.SendMessage(new EnterWorldMessage()
        {
            EnterPosition = Position,
            WorldID = world.GlobalID,
            WorldSNO = (int)world.ClientSNO,
            PlayerIndex = PlayerIndex,
            EnterLookUsed = true,
            EnterKnownLookOverrides = new EnterKnownLookOverrides { Field0 = new int[] { -1, -1, -1, -1, -1, -1 } }
        });

        switch (world.SNO)
        {
            case WorldSno.x1_westmarch_overlook_d:
                InGameClient.SendMessage(new PlayerSetCameraObserverMessage()
                {
                    Field0 = 309026,
                    Field1 = new WorldPlace() { Position = new Vector3D(), WorldID = 0 }
                });
                break;
            case WorldSno.x1_westm_intro:
                InGameClient.SendMessage(new PlayerSetCameraObserverMessage()
                {
                    Field0 = 1541,
                    Field1 = new WorldPlace() { Position = new Vector3D(), WorldID = 0 }
                });
                break;
        }

        if (Math.Abs(_CurrentHPValue - -1f) < Globals.FLOAT_TOLERANCE)
            AddPercentageHP(100);

        DefaultQueryProximityRadius = 100;

        RevealScenesToPlayer();
        RevealPlayersToPlayer();

        if (!Inventory.Loaded)
        {
            Inventory.LoadFromDB();
            Inventory.LoadStashFromDB();
        }
        else
        {
            Inventory.RefreshInventoryToClient();
        }

        SetAllStatsInCorrectOrder();
        SetAttributesSkillSets();
        if (World.IsPvP)
            DisableStoneOfRecall();
        else
            CheckTownPortal();
        if (world.Game.IsChallengeRift) ChallengeRifts.OnEnterWorld(this, world);

        // Stays unseen until it has loaded and the arrival animation starts, or it stands there before jumping down.
        if (ArrivalAnimation() != null)
            Attributes[GameAttributes.Hidden] = true;

        Reveal(this);

        System.Threading.Tasks.Task.Delay(3).Wait();
        RevealActorsToPlayer();

        if (!_motdSent && LoginServer.LoginServerConfig.Instance.MotdEnabled)
        {
            if (!LoginServerConfig.Instance.MotdEnabledWhenWorldLoads)
                _motdSent = true;
            InGameClient.BnetClient.SendMotd();
        }
    }

    public override void OnTeleport()
    {
        Unreveal(this);
        if (InGameClient.Game.CurrentAct == 3000 && Game.IsAdventureTown(World.SNO))
            LastTownWorld = World.SNO;
        BeforeChangeWorld();
        RevealScenesToPlayer();
        RevealPlayersToPlayer();
        RevealActorsToPlayer();
        Reveal(this);
        AfterChangeWorld();
        if (!Inventory.Loaded)
        {
            Inventory.LoadFromDB();
            Inventory.LoadStashFromDB();
        }
        else
        {
            Inventory.RefreshInventoryToClient();
        }
    }

    public override void OnLeave(World world)
    {
        Conversations.StopAll();

        Toon.HeroVisualEquipmentField.Value = Inventory.GetVisualEquipment();
        Toon.GameAccount.ChangedFields.SetPresenceFieldValue(Toon.HeroVisualEquipmentField);
        Toon.GameAccount.ChangedFields.SetPresenceFieldValue(Toon.HeroLevelField);
        Toon.GameAccount.ChangedFields.SetPresenceFieldValue(Toon.HeroParagonLevelField);
        world.Unreveal(this);
    }

    protected override bool OnReveal(Player player)
    {
        if (!base.OnReveal(player))
            return false;

        if (!World.IsPvP || this == player)
            player.InGameClient.SendMessage(new PlayerEnterKnownMessage()
            {
                PlayerIndex = PlayerIndex,
                ActorId = DynamicID(player)
            });

        Inventory.SendVisualInventory(player);

        if (this == player)
        {
            player.InGameClient.SendMessage(new PlayerActorSetInitialMessage()
            {
                ActorId = DynamicID(player),
                PlayerIndex = PlayerIndex
            });
            Attributes.SendAttribute(player.InGameClient, GameAttributes.Paragon_Bonus_Points_Available);
        }

        if (!base.OnReveal(player))
            Inventory.Reveal(player);

        if (this == player)
            player.InGameClient.SendMessage(new PlayerWarpedMessage()
            {
                WarpReason = 9,
                WarpFadeInSecods = 0f
            });

        if (SkillSet.HasSkill(460757))
            foreach (var skill in SkillSet.ActiveSkills)
                if (skill.snoSkill == 460757)
                    if (skill.snoRune == 3)
                        World.BuffManager.AddBuff(this, this, new P6_Necro_Devour_Aura());
                    else
                        World.BuffManager.RemoveBuffs(this, 474325);

        return true;
    }

    protected override bool OnUnreveal(Player player)
    {
        if (!base.OnUnreveal(player))
            return false;

        Inventory.Unreveal(player);

        return true;
    }

    public Dictionary<Buff, int> AllBuffs = new();

    public bool BetweenWorlds = false;

    public int WorldEntries { get; private set; }

    public override void BeforeChangeWorld()
    {
        Trade?.Cancel(this);
        ClearDoorAnimations();
        World.Game.QuestManager.UnsetBountyMarker(this);
        BetweenWorlds = true;
        AllBuffs = World.BuffManager.GetAllBuffs(this);
        World.BuffManager.RemoveAllBuffs(this);

        InGameClient.SendMessage(new ACDTranslateSyncMessage()
        {
            ActorId = DynamicID(this),
            Position = Position
        });

        SnapshotResourcesForWorldChange();
    }

    public void SnapshotResourcesForWorldChange()
    {
        _CurrentHPValue = Attributes[GameAttributes.Hitpoints_Cur];
        _CurrentResourceValue = Attributes[GameAttributes.Resource_Cur, PrimaryResourceID];
        _CurrentSecondaryResourceValue = SecondaryResourceID >= 0
            ? Attributes[GameAttributes.Resource_Cur, SecondaryResourceID]
            : -1f;
    }

    public void RestoreResourcesAfterWorldChange()
    {
        if (Math.Abs(_CurrentHPValue - -1) > Globals.FLOAT_TOLERANCE)
        {
            Attributes[GameAttributes.Hitpoints_Cur] = _CurrentHPValue;
            if (_CurrentResourceValue >= 0f)
                Attributes[GameAttributes.Resource_Cur, PrimaryResourceID] = _CurrentResourceValue;
            if (SecondaryResourceID >= 0 && _CurrentSecondaryResourceValue >= 0f)
                Attributes[GameAttributes.Resource_Cur, SecondaryResourceID] = _CurrentSecondaryResourceValue;
            Attributes.BroadcastChangedIfRevealed();
            _CurrentHPValue = -1;
            _CurrentResourceValue = -1f;
            _CurrentSecondaryResourceValue = -1f;
        }
    }

    public override void AfterChangeWorld()
    {
        WorldEntries++;
        Inventory.Reveal(this);

        foreach (var buff in AllBuffs)
            World.BuffManager.CopyBuff(this, this, buff.Key, buff.Value);
        AllBuffs.Clear();
        BetweenWorlds = false;

        RestoreResourcesAfterWorldChange();

        World.Game.QuestManager.SetBountyMarker(this);
        World.Game.QuestManager.SetQuestMarkers(this);

    }

    #endregion

    #region hero-state

    public void UpdateHeroState()
    {
        InGameClient.SendMessage(new HeroStateMessage
        {
            State = GetStateData(),
            PlayerIndex = PlayerIndex
        });
    }

    public HeroStateData GetStateData()
    {
        return new HeroStateData()
        {
            LastPlayedAct = 400,
            HighestUnlockedAct = 400,
            PlayedFlags = (int)Toon.Flags,
            PlayerSavedData = GetSavedData(),
            tQuestRewardHistory = QuestRewardHistory.ToArray()
        };
    }

    #endregion

    #region player attribute handling

    public void QueueDeath(bool state)
    {
        InGameClient.SendMessage(new ACDTranslateSyncMessage()
        {
            ActorId = DynamicID(this),
            Position = Position
        });
        Attributes[GameAttributes.QueueDeath] = state;
        Attributes[GameAttributes.Disabled] = state;
        Attributes[GameAttributes.Waiting_To_Accept_Resurrection] = false;
        Attributes[GameAttributes.Invulnerable] = state;
        Attributes[GameAttributes.Immobolize] = state;
        Attributes[GameAttributes.Hidden] = state;
        Attributes[GameAttributes.Untargetable] = state;
        Attributes[GameAttributes.CantStartDisplayedPowers] = state;
        Attributes[GameAttributes.IsContentRestrictedActor] = state;

        if (!AltarOfRites.Has(this, AltarOfRites.LastingPools))
        {
            Attributes[GameAttributes.Rest_Experience_Lo] = 0;
            Attributes[GameAttributes.Rest_Experience_Bonus_Percent] = 0;
        }

        Attributes.BroadcastChangedIfRevealed();
        if (World.Game.PvP) Attributes[GameAttributes.Resurrect_As_Observer] = state;
        Attributes.BroadcastChangedIfRevealed();
    }

    public void Resurrect()
    {
        Attributes[GameAttributes.Waiting_To_Accept_Resurrection] = true;
        Attributes.BroadcastChangedIfRevealed();
    }

    public void Revive(Vector3D spawnPosition)
    {
        if (World == null) return;
        QueueDeath(false);
        Dead = false;
        AddPercentageHP(100);

        World.BroadcastIfRevealed(plr => new SetIdleAnimationMessage
        {
            ActorID = DynamicID(plr),
            AnimationSNO = AnimationSetKeys.IdleDefault.ID
        }, this);

        try
        {
            GetObjectsInRange<Headstone>(100.0f).First(h => h.playerIndex == PlayerIndex).Destroy();
        }
        catch
        {
        }

        Teleport(spawnPosition);
        World.BuffManager.AddBuff(this, this, new ActorGhostedBuff());

        var oldSkills = SkillSet.ActiveSkills.Select(s => s.snoSkill).ToList();
        foreach (var skill in oldSkills)
        {
            var power = PowerLoader.CreateImplementationForPowerSNO(skill);
            if (power != null && power.EvalTag(PowerKeys.SynergyPower) != -1)
                World.BuffManager.RemoveBuffs(this, power.EvalTag(PowerKeys.SynergyPower));
        }

        SetAttributesByItems();
        SetAttributesByItemProcs();
        SetAttributesByGems();
        SetAttributesByItemSets();
        SetAttributesByPassives();
        SetAttributesByParagon();
        SetAttributesSkillSets();

        Attributes[GameAttributes.Resource_Cur, PrimaryResourceID] = 0f;
        if (Toon.Class == ToonClass.DemonHunter)
            Attributes[GameAttributes.Resource_Cur, SecondaryResourceID] = 0f;
        Attributes.BroadcastChangedIfRevealed();

        var skills = SkillSet.ActiveSkills.Select(s => s.snoSkill).ToList();
        var cooldowns = World.BuffManager.GetBuffs<CooldownBuff>(this);
        foreach (var skill in skills)
        {
            var inCooldown = false;
            CooldownBuff skillcd = null;
            foreach (var cooldown in cooldowns)
                if (cooldown.TargetPowerSNO == skill)
                {
                    skillcd = cooldown;
                    inCooldown = true;
                    break;
                }

            if (inCooldown && skillcd != null) skillcd.Extend((int)3 * 60);
            else _StartSkillCooldown(skill, 3f);
        }

        Inventory.RefreshInventoryToClient();
        UpdatePercentageHP(PercHPbeforeChange);
    }

    public float Strength
    {
        get
        {
            var baseStrength = 0.0f;
            var multiplier = StrengthMultiplier;
            baseStrength = Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Strength
            ? Toon.HeroTable.Strength + (Level - 1) * 3
            : Toon.HeroTable.Strength + (Level - 1);

            return baseStrength * multiplier;
        }
    }

    public float TotalStrength =>
        Attributes[GameAttributes.Strength] + Inventory.GetItemBonus(GameAttributes.Strength_Item);

    public float Dexterity
    {
        get
        {
            var multiplier = DexterityMultiplier;
            return Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Dexterity
                ? Toon.HeroTable.Dexterity + (Level - 1) * 3 * multiplier
                : Toon.HeroTable.Dexterity + (Level - 1) * multiplier;
        }
    }

    public float TotalDexterity =>
        Attributes[GameAttributes.Dexterity] + Inventory.GetItemBonus(GameAttributes.Dexterity_Item);

    public float Vitality => Toon.HeroTable.Vitality + (Level - 1) * 2 * (VitalityMultiplier);

    public float TotalVitality =>
        Attributes[GameAttributes.Vitality] + Inventory.GetItemBonus(GameAttributes.Vitality_Item);

    public float Intelligence
    {
        get
        {
            var multiplier = IntelligenceMultiplier;
            return Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Intelligence
                ? Toon.HeroTable.Intelligence + (Level - 1) * 3 * multiplier
                : Toon.HeroTable.Intelligence + (Level - 1) * multiplier;
        }
    }

    public float TotalIntelligence => Attributes[GameAttributes.Intelligence] +
                                      Inventory.GetItemBonus(GameAttributes.Intelligence_Item);

    public float PrimaryAttribute
    {
        get
        {
            if (Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Strength) return TotalStrength;
            if (Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Dexterity) return TotalDexterity;
            if (Toon.HeroTable.CoreAttribute == GameBalance.PrimaryAttribute.Intelligence) return TotalIntelligence;
            return 0f;
        }
    }

    // Dexterity gives armor, and no dodge since patch 2.1.
    public float DodgeChance => Math.Min(Attributes[GameAttributes.Dodge_Chance_Bonus], 0.75f);

    internal static float LifePerVitality(int level)
    {
        var rows = ((GameBalance)MPQStorage.Data.Assets[SNOGroup.GameBalance][19741].Data).Experience;
        return rows[Math.Clamp(level, 1, rows.Count) - 1].LifePerVitality;
    }

    #endregion

    #region saved-data

    private PlayerSavedData GetSavedData()
    {
        var waypoints = GameModsConfig.Instance.Quest.UnlockAllWaypoints ? 0x0000ffff : World.Game.WaypointFlags;
        PlaythroughWatch.OnSavedData(this, waypoints);
        return new PlayerSavedData()
        {
            HotBarButtons = SkillSet.HotBarSkills,
            HotBarButton = PotionButton(),
            SkillSlotEverAssigned = 0x0F,
            PlaytimeTotal = Toon.TimePlayed,
            WaypointFlags = waypoints,
            HirelingData = new HirelingSavedData()
            {
                HirelingInfos = HirelingInfo,
                ActiveHireling = 0x00000000,
                AvailableHirelings = 0x00000004
            },

            TimeLastLevel = 0,
            LearnedLore = LearnedLore,

            ActiveSkills = SkillSet.ActiveSkills,
            snoTraits = SkillSet.PassiveSkills,
            GBIDLegendaryPowers = SkillSet.LegendaryPowers,

            SavePointData = new SavePointData { snoWorld = -1, SavepointId = -1 },
            EventFlags = 0
        };
    }

    public SavePointData SavePointData { get; set; }

    public LearnedLore LearnedLore = new()
    {
        Count = 0x00000000,
        m_snoLoreLearned = new int[512]
        {
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000,
            0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000, 0x00000000
        }
    };

    public void SaveStats()
    {
        var sheet = CharacterSheet.For(this);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var serialized = string.Join(";",
            Attributes[GameAttributes.Strength_Total].ToString("F0", inv),
            Attributes[GameAttributes.Dexterity_Total].ToString("F0", inv),
            Attributes[GameAttributes.Intelligence_Total].ToString("F0", inv),
            Attributes[GameAttributes.Vitality_Total].ToString("F0", inv),
            Attributes[GameAttributes.Armor_Total].ToString("F0", inv),
            sheet.Damage.ToString("F2", inv),
            sheet.Toughness.ToString("F2", inv),
            sheet.Recovery.ToString("F2", inv));
        var dbStats = Toon.DbToon;
        dbStats.Stats = serialized;
        World.Game.GameDbSession.SessionUpdate(dbStats);
    }

    // The hero's campaign as it stood when they joined.
    private readonly Dictionary<int, (bool Completed, int Step)> _questHistory;

    /// <summary>Whether the hero completed this step before this game: a repeat pays the data's smaller reward.</summary>
    public bool HasBeenRewarded(int quest, int step)
    {
        if (!_questHistory.TryGetValue(quest, out var history)) return false;
        if (history.Completed) return true;
        if (!InGameClient.Game.QuestManager.Quests.TryGetValue(quest, out var campaignQuest)) return false;
        var steps = campaignQuest.Steps;
        for (var at = -1; at != history.Step && steps.TryGetValue(at, out var played); at = played.NextStep)
        {
            if (at == step) return true;
            if (played.NextStep == -1) break;
        }
        return false;
    }

    /// <summary>Remembers a completed event or bounty whose data pays less the next time; the campaign saves its own progress.</summary>
    public void RecordEventReward(int quest)
    {
        if (!QuestRewards.PaysLessAgain(quest) || !_questHistory.TryAdd(quest, (true, -1))) return;
        var dbToon = Toon.DbToon;
        // Queued under the lock: ResetCampaignProgress holds it while it writes out the queue and deletes the history.
        lock (dbToon)
            InGameClient.Game.GameDbSession.SessionSave(new DBQuestHistory { DBToon = dbToon, QuestId = quest, QuestStep = -1, isCompleted = true });
    }

    public List<PlayerQuestRewardHistoryEntry> QuestRewardHistory
    {
        get
        {
            var result = new List<PlayerQuestRewardHistoryEntry>();
            var quests = InGameClient.Game.QuestManager.Quests.Where(q => q.Value.Completed).ToList();
            foreach (var quest in quests)
            {
                InGameClient.SendMessage(new QuestUpdateMessage()
                {
                    snoQuest = quest.Key,
                    snoLevelArea = -1,
                    StepID = quest.Value.Steps.Last().Key,
                    DisplayButton = false,
                    Failed = false
                });

                result.Add(new PlayerQuestRewardHistoryEntry()
                {
                    snoQuest = quest.Key,
                    Field1 = 0,
                    Field2 = (PlayerQuestRewardHistoryEntry.Difficulty)InGameClient.Game.Difficulty
                });
            }

            return result;
        }
    }

    private HirelingInfo[] _hirelingInfo = null;

    public HirelingInfo[] HirelingInfo
    {
        get
        {
            if (_hirelingInfo == null)
            {
                _hirelingInfo = new HirelingInfo[4];
                for (var i = 0; i < 4; i++)
                    _hirelingInfo[i] = GetHirelingInfo(i);
            }

            return _hirelingInfo;
        }
        set => _hirelingInfo = value;
    }

    #endregion

    #region cooked messages

    public void StopMoving()
    {
        World.BroadcastIfRevealed(plr => new ACDTranslateNormalMessage
        {
            ActorId = DynamicID(plr),
            Position = Position,
            SnapFacing = false,
            MovementSpeed = 0,
            AnimationTag = -1
        }, this);
    }

    public void CheckBonusSets()
    {
        using var session = DiIiS_NA.Core.Storage.AccountDataBase.SessionProvider.SessionFactory.OpenStatelessSession();
        var sets = session.QueryOver<DBBonusSets>().Where(dbi => dbi.DBAccount.Id == Toon.GameAccount.AccountId).List();
        foreach (var bonusSet in sets)
        {
            if (World.Game.IsHardcore)
            {
                if (bonusSet.ClaimedHardcore) continue;
            }
            else
            {
                if (bonusSet.Claimed) continue;
            }

            if (bonusSet.SetId == 6 && World.Game.IsHardcore) continue;

            if (World.Game.IsHardcore)
            {
                bonusSet.ClaimedHardcore = true;
            }
            else
            {
                bonusSet.Claimed = true;
                bonusSet.ClaimedToon = Toon.DbToon;
            }

            session.Update(bonusSet);
        }
    }

    public HirelingInfo GetHirelingInfo(int type)
    {
        var query = World.Game.GameDbSession
            .SessionQueryWhere<DBHireling>(dbh => dbh.DBToon.Id == Toon.PersistentID && dbh.Class == type).ToList();
        if (query.Count == 0)
        {
            var emptyHireling = new HirelingInfo
            {
                HirelingIndex = type,
                GbidName = 0x0000,
                Dead = false,
                Skill1SNOId = -1,
                Skill2SNOId = -1,
                Skill3SNOId = -1,
                Skill4SNOId = -1,
                annItems = -1
            };
            return emptyHireling;
        }

        return new HirelingInfo
        {
            HirelingIndex = type,
            GbidName = 0x0000,
            Dead = false,
            Skill1SNOId = query.First().Skill1SNOId,
            Skill2SNOId = query.First().Skill2SNOId,
            Skill3SNOId = query.First().Skill3SNOId,
            Skill4SNOId = query.First().Skill4SNOId,
            annItems = -1
        };
    }

    private List<int> Unserialize(string data)
    {
        var parts = data.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        var ret = new List<int>();
        foreach (var part in parts) ret.Add(Convert.ToInt32(part, 10));
        return ret;
    }

    private string Serialize(List<int> data)
    {
        var serialized = "";
        foreach (var id in data)
        {
            serialized += id;
            serialized += ";";
        }

        return serialized;
    }

    private List<int> UnserializeBytes(byte[] data)
    {
        return Enumerable.Range(0, data.Length / 4).Select(i => BitConverter.ToInt32(data, i * 4)).ToList();
    }

    private byte[] SerializeBytes(List<int> data)
    {
        return data.SelectMany(BitConverter.GetBytes).ToArray();
    }

    public void LearnRecipe(ArtisanType? artisan, int recipe)
    {
        Logger.Trace("Learning recipe #{0}, Artisan type: {1}", recipe, artisan);

        switch (artisan)
        {
            case ArtisanType.Blacksmith:
                _learnedBlacksmithRecipes.Add(recipe);
                _blacksmithData.LearnedRecipes = SerializeBytes(_learnedBlacksmithRecipes);
                World.Game.GameDbSession.SessionUpdate(_blacksmithData);
                UpdateAchievementCounter(404, 1, 0);
                break;
            case ArtisanType.Jeweler:
                _learnedJewelerRecipes.Add(recipe);
                _jewelerData.LearnedRecipes = SerializeBytes(_learnedJewelerRecipes);
                World.Game.GameDbSession.SessionUpdate(_jewelerData);
                UpdateAchievementCounter(404, 1, 1);
                break;
        }

        LoadCrafterData();
    }

    public bool RecipeAvailable(GameBalance.RecipeTable recipeDefinition)
    {
        if (recipeDefinition.Flags == 0) return true;
        return _learnedBlacksmithRecipes.Contains(recipeDefinition.Hash) || _learnedJewelerRecipes.Contains(recipeDefinition.Hash);
    }

    public PlayerBannerMessage GetPlayerBanner()
    {
        var playerBanner = D3.GameMessage.PlayerBanner.CreateBuilder()
            .SetPlayerIndex((uint)PlayerIndex)
            .SetBanner(Toon.GameAccount.BannerConfigurationField.Value)
            .Build();

        return new PlayerBannerMessage() { PlayerBanner = playerBanner };
    }

    private List<int> _learnedBlacksmithRecipes = new();
    private List<int> _learnedJewelerRecipes = new();
    private List<int> _learnedTransmogs = new();

    private DBCraft _blacksmithData = null;
    private DBCraft _jewelerData = null;
    private DBCraft _mysticData = null;
    private readonly Dictionary<ArtisanType, ArtisanTrainHelper> _artisanTrainHelpers = new();

    public void LoadCrafterData()
    {
        if (_blacksmithData == null)
        {
            var craft_data =
                World.Game.GameDbSession.SessionQueryWhere<DBCraft>(dbc =>
                    dbc.DBGameAccount.Id == Toon.GameAccount.PersistentID);

            _blacksmithData = craft_data.Single(dbc =>
                dbc.Artisan == "Blacksmith" && dbc.isHardcore == World.Game.IsHardcore &&
                dbc.isSeasoned == World.Game.IsSeasoned);
            _jewelerData = craft_data.Single(dbc =>
                dbc.Artisan == "Jeweler" && dbc.isHardcore == World.Game.IsHardcore &&
                dbc.isSeasoned == World.Game.IsSeasoned);
            _mysticData = craft_data.Single(dbc =>
                dbc.Artisan == "Mystic" && dbc.isHardcore == World.Game.IsHardcore &&
                dbc.isSeasoned == World.Game.IsSeasoned);

            _artisanTrainHelpers[ArtisanType.Blacksmith] =
                new ArtisanTrainHelper(_blacksmithData, ArtisanType.Blacksmith);
            _artisanTrainHelpers[ArtisanType.Jeweler] = new ArtisanTrainHelper(_jewelerData, ArtisanType.Jeweler);
            _artisanTrainHelpers[ArtisanType.Mystic] = new ArtisanTrainHelper(_mysticData, ArtisanType.Mystic);
        }

        var blacksmith = D3.ItemCrafting.CrafterData.CreateBuilder()
            .SetLevel(InGameClient.Game.CurrentAct == 3000
                ? BlacksmithUnlocked == false && _blacksmithData.Level < 1 ? 1 : _blacksmithData.Level
                : _blacksmithData.Level)
            .SetCooldownEnd(0)
            .AddRangeRecipes(UnserializeBytes(_blacksmithData.LearnedRecipes))
            .Build();
        _learnedBlacksmithRecipes = UnserializeBytes(_blacksmithData.LearnedRecipes);
        var jeweler = D3.ItemCrafting.CrafterData.CreateBuilder()
            .SetLevel(InGameClient.Game.CurrentAct == 3000
                ? JewelerUnlocked == false && _jewelerData.Level < 1 ? 1 : _jewelerData.Level
                : _jewelerData.Level)
            .SetCooldownEnd(0)
            .AddRangeRecipes(UnserializeBytes(_jewelerData.LearnedRecipes))
            .Build();
        _learnedJewelerRecipes = UnserializeBytes(_jewelerData.LearnedRecipes);
        var mystic = D3.ItemCrafting.CrafterData.CreateBuilder()
            .SetLevel(InGameClient.Game.CurrentAct == 3000
                ? MysticUnlocked == false && _mysticData.Level < 1 ? 1 : _mysticData.Level
                : _mysticData.Level)
            .SetCooldownEnd(0)
            .Build();

        var transmog = D3.ItemCrafting.CrafterSavedData.CreateBuilder()
            .SetTransmogData(D3.GameBalance.BitPackedGbidArray.CreateBuilder()
                .SetBitfield(ByteString.CopyFrom(_mysticData.LearnedRecipes)))
            .Build();
        _learnedTransmogs = UnserializeBytes(_mysticData.LearnedRecipes);

        // The client dresses the smithy from this data: without it New Tristram shows retail's packed-up station.
        if (HasBlacksmith)
            InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CraftingDataBlacksmithInitialMessage)
            { Data = blacksmith.ToByteArray() });

        if (JewelerUnlocked || InGameClient.Game.CurrentAct == 3000)
            InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CraftingDataJewelerInitialMessage)
            { Data = jeweler.ToByteArray() });

        if (MysticUnlocked || InGameClient.Game.CurrentAct == 3000)
        {
            InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CraftingDataMysticInitialMessage)
            { Data = mystic.ToByteArray() });
            InGameClient.SendMessage(new GenericBlobMessage(Opcodes.CraftingDataTransmogInitialMessage)
            { Data = transmog.ToByteArray() });
        }
    }

    public void LoadCurrencyData()
    {
        Inventory.UpdateCurrencies();
        KanaiCube.LoadPowers(this);
    }

    public void LoadMailData()
    {
        var mailData =
            World.Game.GameDbSession.SessionQueryWhere<DBMail>(dbm =>
                dbm.DBToon.Id == Toon.PersistentID && dbm.Claimed == false);
        var mails = D3.Items.Mails.CreateBuilder();
        foreach (var mail in mailData)
        {
            var mailRow = D3.Items.Mail.CreateBuilder()
                .SetAccountTo(Toon.D3EntityId)
                .SetAccountFrom(Toon.D3EntityId)
                .SetMailId(mail.Id)
                .SetTitle(mail.Title)
                .SetBody(mail.Body);
            if (mail.ItemGBID != -1)
                mailRow.SetAttachments(D3.Items.MailAttachments.CreateBuilder()
                    .SetItems(D3.Items.ItemList.CreateBuilder()
                        .AddItems(D3.Items.SavedItem.CreateBuilder()
                            .SetId(D3.OnlineService.ItemId.CreateBuilder().SetIdLow(0).SetIdHigh(0x3C000002517A294))
                            .SetHirelingClass(0)
                            .SetItemSlot(0)
                            .SetSquareIndex(0)
                            .SetUsedSocketCount(0)
                            .SetGenerator(D3.Items.Generator.CreateBuilder()
                                .SetGbHandle(D3.GameBalance.Handle.CreateBuilder().SetGbid(mail.ItemGBID)
                                    .SetGameBalanceType(2))
                                .SetFlags(2147483647)
                                .SetSeed(0)
                                .SetDurability(0)
                                .SetStackSize(0)
                            )
                        )
                    )
                );
            mails.AddMailsProp(mailRow);
        }

        InGameClient.SendMessage(new MailDigestMessage()
        {
            MailContents = D3.GameMessage.MailContents.CreateBuilder()
                .SetAppendMessages(false)
                .SetMails(mails)
                .Build()
        });
    }

    public void LoadStashIconsData()
    {
        var dbGAcc = Toon.GameAccount.DBGameAccount;
        if (dbGAcc.StashIcons == null) return;

    }

    public void NotifyMaintenance()
    {
        if (GameServer.ClientSystem.GameServer.MaintenanceTime > 0 &&
            GameServer.ClientSystem.GameServer.MaintenanceTime > (int)DateTime.Now.ToUnixTime())
            InGameClient.SendMessage(new LogoutTickTimeMessage()
            {
                Field0 = false,
                Ticks = 0,
                Field2 = 10000,
                Field3 = (GameServer.ClientSystem.GameServer.MaintenanceTime - (int)DateTime.Now.ToUnixTime()) *
                         60
            });
    }

    public void LoadShownTutorials()
    {
        var seenTutorials = Toon.GameAccount.DBGameAccount.SeenTutorials;

        var state = D3.GameMessage.TutorialState.CreateBuilder()
            .SetSeenTutorials(ByteString.CopyFrom(seenTutorials))
            .Build();
        InGameClient.SendMessage(new GenericBlobMessage(Opcodes.TutorialStateMessage) { Data = state.ToByteArray() });
    }

    public bool PlaysChallengeHero => Toon.DbToon.ChallengeHero;

    private System.Collections.Concurrent.ConcurrentDictionary<int, bool> _heardTopics;
    private readonly object _heardTopicsSave = new();

    private System.Collections.Concurrent.ConcurrentDictionary<int, bool> HeardTopics =>
        LazyInitializer.EnsureInitialized(ref _heardTopics, () => new(UnserializeBytes(Toon?.HeardTopics ?? Array.Empty<byte>())
            .Select(sno => KeyValuePair.Create(sno, true))));

    // A topic stays heard in the hero's later games: no asterisk for it, and a grey row (#516).
    public bool HasHeardTopic(int snoConversation) => HeardTopics.ContainsKey(snoConversation);

    public void HearTopic(int snoConversation)
    {
        if (Toon == null || !HeardTopics.TryAdd(snoConversation, true)) return;
        lock (_heardTopicsSave) Toon.HeardTopics = SerializeBytes(HeardTopics.Keys.Order().ToList());
    }

    private readonly List<ulong> _unlockedAchievements = new();
    private readonly List<ulong> _unlockCriteria = new();

    private readonly Dictionary<ulong, uint> _achievementCounters = new();

    public int DodgesInARow { get; set; } = 0;
    public int BlocksInARow { get; set; } = 0;

    public void GrantAchievement(ulong id)
    {
        if (PlaysChallengeHero) return;
        if (_unlockedAchievements.Contains(id)) return;
        if (InGameClient.BnetClient.Account.GameAccount.Achievements.Any(a => a.AchievementId == id && a.Completion != -1)) return;
        if (_unlockedAchievements.Contains(id)) return;
        _unlockedAchievements.Add(id);
        try
        {
            var platinum = PlatinumReward(id) ?? -1;
            InGameClient.SendMessage(new MessageSystem.Message.Definitions.Platinum.PlatinumAchievementAwardedMessage
            {
                CurrentPlatinum = InGameClient.BnetClient.Account.GameAccount.Platinum,
                idAchievement = id,
                PlatinumIncrement = platinum
            });
            if (platinum > 0)
            {
                InGameClient.BnetClient.Account.GameAccount.Platinum += (int)platinum;
                Inventory.UpdateCurrencies();
            }

            ClientSystem.GameServer.GSBackend.GrantAchievement(Toon.GameAccount.PersistentID, id);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on GrantAchievement(): ");
        }
    }

    private static long? PlatinumReward(ulong achievement) =>
        AchievementSystem.AchievementManager.GetAchievementById(achievement).AttributesList
            .Where(attr => attr.Key == "Reward Currency Quantity").Select(attr => (long?)long.Parse(attr.Value)).LastOrDefault();

    // Without the pop-ups: each achievement and each of its rewards holds the screen for about two seconds.
    public (int Count, long Platinum) GrantAchievementsQuietly(IEnumerable<ulong> ids)
    {
        if (PlaysChallengeHero) return (0, 0);
        var account = InGameClient.BnetClient.Account.GameAccount;
        var earned = account.Achievements.Where(a => a.Completion != -1).Select(a => a.AchievementId).Concat(_unlockedAchievements).ToHashSet();
        var missing = ids.Where(id => !earned.Contains(id)).ToList();
        if (missing.Count == 0) return (0, 0);
        _unlockedAchievements.AddRange(missing);
        var platinum = missing.Sum(id => PlatinumReward(id) ?? 0);
        if (platinum > 0)
        {
            account.Platinum += (int)platinum;
            Inventory.UpdateCurrencies();
        }
        ClientSystem.GameServer.GSBackend.GrantAchievements(Toon.GameAccount.PersistentID, missing);
        return (missing.Count, platinum);
    }

    public void AddAchievementCounter(ulong id, uint count)
    {
        if (PlaysChallengeHero) return;
        lock (_achievementCounters)
        {
            if (!_achievementCounters.ContainsKey(id))
                _achievementCounters.Add(id, count);
            else
                _achievementCounters[id] += count;
        }
    }

    public void CheckAchievementCounters()
    {
        lock (_achievementCounters)
        {
            foreach (var counter in _achievementCounters)
            {
                if (counter.Value == 0) continue;
                UpdateSingleAchievementCounter(counter.Key, counter.Value);
            }

            _achievementCounters.Clear();
        }
    }

    public void GrantCriteria(ulong id)
    {
        if (PlaysChallengeHero) return;
        if (_unlockCriteria.Contains(id)) return;
        _unlockCriteria.Add(id);
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.GrantCriteria(Toon.GameAccount.PersistentID, id);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on GrantCriteria(): ");
        }
    }

    public void UpdateQuantity(ulong id, uint counter)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.UpdateQuantity(Toon.GameAccount.PersistentID, id, counter);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on UpdateQuantity(): ");
        }
    }

    public void UpdateAchievementCounter(int type, uint addCounter, int comparand = -1, ulong achiId = 0)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.UpdateAchievementCounter(Toon.GameAccount.PersistentID, type,
                addCounter, comparand, achiId);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on UpdateAchievementCounter(): ");
        }
    }

    public void UpdateSingleAchievementCounter(ulong achievementId, uint addCounter)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.UpdateSingleAchievementCounter(Toon.GameAccount.PersistentID,
                achievementId, addCounter);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on UpdateSingleAchievementCounter(): ");
        }
    }

    public void CheckQuestCriteria(int questId)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.CheckQuestCriteria(Toon.GameAccount.PersistentID, questId,
                World.Game.Players.Count > 1);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckQuestCriteria(): ");
        }
    }

    public void CheckKillMonsterCriteria(ActorSno actorSno, int type)
    {
        if (PlaysChallengeHero) return;
        try
        {
            ClientSystem.GameServer.GSBackend.CheckKillMonsterCriteria(Toon.GameAccount.PersistentID, (int)actorSno,
                type, World.Game.IsHardcore);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckKillMonsterCriteria(): ");
        }
    }

    public void CheckLevelCap()
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.CheckLevelCap(Toon.GameAccount.PersistentID);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckLevelCap(): ");
        }
    }

    public void CheckSalvageItemCriteria(int itemId)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.CheckSalvageItemCriteria(Toon.GameAccount.PersistentID,
                itemId);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckSalvageItemCriteria(): ");
        }
    }

    public void CheckConversationCriteria(int convId)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.CheckConversationCriteria(Toon.GameAccount.PersistentID,
                convId);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckConversationCriteria(): ");
        }
    }

    public void CheckLevelAreaCriteria(int laId)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.CheckLevelAreaCriteria(Toon.GameAccount.PersistentID, laId);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on CheckLevelAreaCriteria(): ");
        }
    }

    public void ParagonLevelUp()
    {
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.ParagonLevelUp(Toon.GameAccount.PersistentID);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on ParagonLevelUp(): ");
        }
    }

    public void UniqueItemIdentified(ulong itemId)
    {
        if (PlaysChallengeHero) return;
        try
        {
            GameServer.ClientSystem.GameServer.GSBackend.UniqueItemIdentified(Toon.GameAccount.PersistentID, itemId);
        }
        catch (Exception e)
        {
            Logger.WarnException(e, "Exception on UniqueItemIdentified(): ");
        }
    }

    public void SetProgress(int act, int difficulty)
    {
        if (act > 400) return;
        var progress = (byte[])Toon.GameAccount.DBGameAccount.BossProgress.Clone();
        if (progress[act / 100] == 0xff || progress[act / 100] < (byte)difficulty)
        {
            progress[act / 100] = (byte)difficulty;
            Toon.GameAccount.Change(row => row.BossProgress = progress);
        }
    }

    public int CastingSnoPower = -1;

    public void StartCasting(int durationTicks, Action result, int skillSno = -1)
    {
        IsCasting = true;
        CastResult = result;
        Attributes[GameAttributes.Looping_Animation_Start_Time] = World.Game.TickCounter;
        Attributes[GameAttributes.Looping_Animation_End_Time] = World.Game.TickCounter + durationTicks;
        CastingSnoPower = skillSno;
        if (CastingSnoPower != -1)
        {
            Attributes[GameAttributes.Buff_Icon_Start_Tick0, CastingSnoPower] = World.Game.TickCounter;
            Attributes[GameAttributes.Buff_Icon_End_Tick0, CastingSnoPower] = World.Game.TickCounter + durationTicks;
            Attributes[GameAttributes.Buff_Icon_Count0, CastingSnoPower] = 1;
            Attributes[GameAttributes.Power_Buff_0_Visual_Effect_None, CastingSnoPower] = true;
        }

        Attributes.BroadcastChangedIfRevealed();
    }

    private const int ChannelAnimationTag = 0x68500;

    public void PlayChannelAnimation(int durationTicks)
    {
        if (AnimationSet != null && AnimationSet.Animations.TryGetValue(ChannelAnimationTag, out var animation))
            PlayActionAnimation(animation, ticksToPlay: durationTicks);
    }

    public void StopCasting()
    {
        IsCasting = false;
        Attributes[GameAttributes.Looping_Animation_Start_Time] = -1;
        Attributes[GameAttributes.Looping_Animation_End_Time] = -1;
        if (CastingSnoPower != -1)
        {
            Attributes[GameAttributes.Buff_Icon_Start_Tick0, CastingSnoPower] = -1;
            Attributes[GameAttributes.Buff_Icon_End_Tick0, CastingSnoPower] = -1;
            Attributes[GameAttributes.Buff_Icon_Count0, CastingSnoPower] = 0;
            Attributes[GameAttributes.Power_Buff_0_Visual_Effect_None, CastingSnoPower] = false;
        }

        Attributes.BroadcastChangedIfRevealed();
    }

    private void UpdateCastState()
    {
        if (Attributes[GameAttributes.Looping_Animation_End_Time] <= World.Game.TickCounter)
        {
            StopCasting();
            CastResult.Invoke();
            CastResult = null;
        }
    }

    public void ShowConfirmation(uint actorId, Action result)
    {
        ConfirmationResult = result;

        InGameClient.SendMessage(new ConfirmMessage()
        {
            ActorID = actorId
        });
    }

    #endregion

    #region generic properties

    public int ClassSno => Toon.Gender == 0 ? Toon.HeroTable.SNOMaleActor : Toon.HeroTable.SNOFemaleActor;

    public int AdditionalLootItems
    {
        get
        {
            if (World.BuffManager.HasBuff<NephalemValorBuff>(this))
                return Math.Max(World.BuffManager.GetFirstBuff<NephalemValorBuff>(this).StackCount - 3, 0);
            else return 0;
        }
    }

    public float ModelScale =>
        Toon.Class switch
        {
            ToonClass.Barbarian => 1.2f,
            ToonClass.Crusader => 1.2f,
            ToonClass.DemonHunter => 1.35f,
            ToonClass.Monk => 1.43f,
            ToonClass.WitchDoctor => 1.1f,
            ToonClass.Wizard => 1.3f,
            _ => 1.43f
        };

    public int PrimaryResourceID => (int)Toon.HeroTable.PrimaryResource;

    public int SecondaryResourceID => (int)Toon.HeroTable.SecondaryResource;

    [Obsolete("Not used anymore. Should it be removed?")]
    public bool IsInTown
    {
        get
        {
            var townAreas = new List<int> { 19947, 168314, 92945, 197101 };
            var proximity = new RectangleF(Position.X - 1f, Position.Y - 1f, 2f, 2f);
            var scenes = World.QuadTree.Query<Scene>(proximity);
            if (scenes.Count == 0) return false;

            var scene = scenes[0];

            if (scenes.Count == 2)
                if (scenes[1].ParentChunkID != 0xFFFFFFFF)
                    scene = scenes[1];

            return townAreas.Contains(scene.Specification.SNOLevelAreas[0]);
        }
    }

    #endregion

    #region experience handling

    private float GetMaxResource(int resourceId)
    {
        if (resourceId == 2) return 0;
        return Math.Max(
            (Attributes[GameAttributes.Resource_Max, resourceId] +
             (Attributes[GameAttributes.Level] - 1) * Attributes[GameAttributes.Resource_Factor_Level, resourceId] +
             Attributes[GameAttributes.Resource_Max_Bonus, resourceId]) *
            (Attributes[GameAttributes.Resource_Max_Percent_Bonus, resourceId] + 1), 0);
    }

    public static readonly List<long> LevelBorders = new()
    {
        0, 280, 2700, 4500, 6600, 9000, 11700, 14000, 16500, 19200, 22100,
        25200, 28500, 32000, 35700, 39600, 43700, 48000, 52500, 57200, 62100,
        67200, 72500, 78000, 83700, 89600, 95700, 102000, 108500, 115200, 122100,
        150000, 157500, 180000, 203500, 228000, 273000, 320000, 369000, 420000, 473000,
        528000, 585000, 644000, 705000, 768000, 833000, 900000, 1453500, 2080000, 3180000,
        4050000, 5005000, 6048000, 7980000, 10092000, 12390000, 14880000, 17019000, 20150000,
        24586000,
        27000000, 29400000, 31900000, 39100000, 46800000, 55000000, 63700000, 72900000, 82600000,
        100000000
    };

    public static readonly List<long> ParagonLevelBorders = new()
    {
    };

    public static void GeneratePLB()
    {
        long previousExp = 7200000;
        ParagonLevelBorders.Add(7200000);
        for (var i = 0; i < 59; i++)
        {
            previousExp += 1440000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 10; i++)
        {
            previousExp += 2880000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 3; i++)
        {
            previousExp += 5040000;
            ParagonLevelBorders.Add(previousExp);
        }

        previousExp += 3660000;
        ParagonLevelBorders.Add(previousExp);
        for (var i = 0; i < 75; i++)
        {
            previousExp += 1020000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 101; i++)
        {
            previousExp += 2040000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 100; i++)
        {
            previousExp += 4080000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 99; i++)
        {
            previousExp += 6120000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 51; i++)
        {
            previousExp += 8160000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 50; i++)
        {
            previousExp += 20400000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 50; i++)
        {
            previousExp += 40800000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 50; i++)
        {
            previousExp += 61200000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 50; i++)
        {
            previousExp += 81600000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 50; i++)
        {
            previousExp += 102000000;
            ParagonLevelBorders.Add(previousExp);
        }

        for (var i = 0; i < 1500; i++)
        {
            previousExp += 122400000;
            ParagonLevelBorders.Add(previousExp);
        }

        long boosterofup = 229500000;
        for (var i = 0; i < 17750; i++)
        {
            boosterofup += 102000;
            previousExp += boosterofup;
            ParagonLevelBorders.Add(previousExp);
        }
    }

    public static int[] LevelUpEffects =
    {
        85186, 85186, 85186, 85186, 85186, 85190, 85190, 85190, 85190, 85190,
        85187, 85187, 85187, 85187, 85187, 85187, 85187, 85187, 85187, 85187,
        85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192,
        85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192,
        85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192, 85192,
        85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194,
        85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194, 85194
    };

    public void AddRestExperience()
    {
        long exp_needed = 0;
        if (Attributes[GameAttributes.Level] == Attributes[GameAttributes.Level_Cap])
            exp_needed = ParagonLevelBorders[Attributes[GameAttributes.Alt_Level]];
        else
            exp_needed = LevelBorders[Attributes[GameAttributes.Level]];

        Attributes[GameAttributes.Rest_Experience_Lo] =
            Math.Min(Attributes[GameAttributes.Rest_Experience_Lo] + (int)(exp_needed / 10), (int)exp_needed);
        Attributes[GameAttributes.Rest_Experience_Bonus_Percent] = 0.25f;
        Attributes.BroadcastChangedIfRevealed();
    }

    private object _XPlock = new();

    private void SetParagonExperience(long remaining)
    {
        ExperienceNext = remaining;
        Attributes[GameAttributes.Alt_Experience_Next_Lo] = unchecked((int)remaining);
        Attributes[GameAttributes.Alt_Experience_Next_Hi] = (int)(remaining >> 32);
    }

    public void UpdateExp(long addedExp)
    {
        lock (_XPlock)
        {
            if (Dead || addedExp <= 0) return;
            long award = addedExp;
            if (World.Game.IsHardcore && Level >= Program.MAX_LEVEL)
                award *= 5;

            if (Attributes[GameAttributes.Rest_Experience_Lo] > 0)
            {
                var multipliedExp = (int)Math.Min(award * Attributes[GameAttributes.Rest_Experience_Bonus_Percent],
                    Attributes[GameAttributes.Rest_Experience_Lo]);
                award += multipliedExp;
                if (!AltarOfRites.Has(this, AltarOfRites.LastingPools)) Attributes[GameAttributes.Rest_Experience_Lo] -= multipliedExp;
            }

            var previousLevel = Level;
            var remaining = ExperienceNext - award;
            var monsterLevel = World.Game.MonsterLevel;
            var leveled = false;
            while (remaining <= 0)
            {
                if (Level >= Program.MAX_LEVEL)
                {
                    if (ParagonLevel + 1 >= ParagonLevelBorders.Count)
                    {
                        remaining = 0;
                        break;
                    }
                    ParagonLevel++;
                    Toon.ParagonLevelUp();
                    ParagonLevelUp();
                    Attributes[GameAttributes.Alt_Level] = ParagonLevel;
                    var category = ParagonLevel > 800 ? 0 : (ParagonLevel - 1) % 4;
                    Attributes[GameAttributes.Paragon_Bonus_Points_Available, category]++;
                    InGameClient.SendMessage(new ParagonLevel()
                    {
                        PlayerIndex = PlayerIndex,
                        Level = ParagonLevel
                    });
                    Conversations.StartConversation(0x0002A777);
                    remaining += ParagonLevelBorders[ParagonLevel];
                    Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
                    Attributes[GameAttributes.Resource_Cur, Attributes[GameAttributes.Resource_Type_Primary] - 1] =
                        Attributes[GameAttributes.Resource_Max_Total, Attributes[GameAttributes.Resource_Type_Primary] - 1];
                    Attributes[GameAttributes.Resource_Cur, Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                        Attributes[GameAttributes.Resource_Max_Total, Attributes[GameAttributes.Resource_Type_Secondary] - 1];
                    Attributes.BroadcastChangedIfRevealed();
                    PlayEffect(Effect.ParagonLevelUp, null, false);
                    World.PowerManager.RunPower(this, 252038);
                    continue;
                }

                Level++;
                leveled = true;
                Attributes[GameAttributes.Level]++;

                Toon.LevelUp();
                if (monsterLevel + 1 == Attributes[GameAttributes.Level])
                    monsterLevel++;

                foreach (var plr in World.Game.Players.Values)
                    plr.InGameClient?.SendMessage(new PlayerLevel()
                    {
                        PlayerIndex = PlayerIndex,
                        Level = Level
                    });

                if (PlayerIndex == 0)
                {
                    InGameClient.Game.InitialMonsterLevel = Level;
                    InGameClient.SendMessage(new GameSyncedDataMessage
                    {
                        SyncedData = new GameSyncedData
                        {
                            GameSyncedFlags = InGameClient.Game.IsSeasoned ? InGameClient.Game.IsHardcore ? 3 : 2 :
                                InGameClient.Game.IsHardcore ? 1 : 0,
                            Act = Math.Min(InGameClient.Game.CurrentAct, 3000),
                            InitialMonsterLevel = InGameClient.Game.InitialMonsterLevel,
                            RandomWeatherSeed = InGameClient.Game.WeatherSeed,
                            OpenWorldMode = InGameClient.Game.Modes.Mode,
                            OpenWorldModeAct = InGameClient.Game.Modes.Act,
                            OpenWorldModeParam = InGameClient.Game.Modes.Param,
                            OpenWorldTransitionTime = InGameClient.Game.Modes.TransitionTick ?? 0,
                            OpenWorldDefaultAct = 100,
                            OpenWorldBonusAct = -1,
                            RiftOpen = 1,
                            LootRunOpen =
                                InGameClient.Game.GameMode == Game.Mode.ChallengeRift
                                    ? 0
                                    : -1,
                            OpenLootRunLevel = 1,
                            LootRunBossDead = 0,
                            HunterPlayerIdx = 0,
                            LootRunBossActive = -1,
                            TieredLootRunFailed = -1,
                            LootRunChallengeCompleted = -1,
                            SetDungeonActive = -1,
                            Pregame = 0,
                            PregameEnd = 0,
                            RoundStart = 0,
                            RoundEnd = 0,
                            PVPGameOver = 0x0,
                            field_v273 = 0x0,
                            TeamWins = new[] { 0x0, 0x0 },
                            TeamScore = new[] { 0x0, 0x0 },
                            PVPGameResult = new[] { 0x0, 0x0 },
                            PartyGuideHeroId = InGameClient.Game.Votes.GuideHeroId,
                            TiredRiftPaticipatingHeroID =
                                new long[] { 0x0, 0x0, 0x0, 0x0 }
                        }
                    });
                }

                Conversations.StartConversation(0x0002A777);

                remaining += Level == Program.MAX_LEVEL ? Toon.ParagonExperienceNext : LevelBorders[Level];
                if (Level < Program.MAX_LEVEL && remaining > 0)
                    Toon.ExperienceNext = remaining;

                Attributes[GameAttributes.Strength] = Strength;
                Attributes[GameAttributes.Intelligence] = Intelligence;
                Attributes[GameAttributes.Vitality] = Vitality;
                Attributes[GameAttributes.Dexterity] = Dexterity;

                Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];

                Attributes[GameAttributes.Resource_Max, Attributes[GameAttributes.Resource_Type_Primary] - 1] =
                    Attributes[GameAttributes.Resource_Max, Attributes[GameAttributes.Resource_Type_Primary] - 1];
                Attributes[GameAttributes.Resource_Max, Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                    Attributes[GameAttributes.Resource_Max, Attributes[GameAttributes.Resource_Type_Secondary] - 1];

                Attributes[GameAttributes.Resource_Cur, Attributes[GameAttributes.Resource_Type_Primary] - 1] =
                    Attributes[GameAttributes.Resource_Max_Total, Attributes[GameAttributes.Resource_Type_Primary] - 1];
                Attributes[GameAttributes.Resource_Cur, Attributes[GameAttributes.Resource_Type_Secondary] - 1] =
                    Attributes[GameAttributes.Resource_Max_Total, Attributes[GameAttributes.Resource_Type_Secondary] - 1];

                Attributes[GameAttributes.Hitpoints_Factor_Vitality] = LifePerVitality(Level);

                Attributes.BroadcastChangedIfRevealed();
                ActiveHireling?.LevelUp(Level);

                PlayEffect(Effect.LevelUp, null, false);
                World.PowerManager.RunPower(this, 85954);

                switch (Level)
                {
                    case 10:
                        GrantAchievement(World.Game.IsHardcore ? (ulong)74987243307034 : (ulong)74987243307105);
                        break;
                    case 20:
                        GrantAchievement(World.Game.IsHardcore ? (ulong)74987243307035 : (ulong)74987243307104);
                        break;
                    case 30:
                        GrantAchievement(World.Game.IsHardcore ? (ulong)74987243307036 : (ulong)74987243307103);
                        break;
                    case 40:
                        GrantAchievement(World.Game.IsHardcore ? (ulong)74987243307037 : (ulong)74987243307102);
                        break;
                    case 50:
                        GrantAchievement(World.Game.IsHardcore ? (ulong)74987243307038 : (ulong)74987243307101);
                        if (World.Game.IsSeasoned)
                            GrantCriteria(74987250038929);
                        break;
                    case 60:
                        if (World.Game.IsHardcore)
                        {
                            GrantAchievement(74987243307039);
                            if (!Toon.GameAccount.Flags.HasFlag(GameAccount.GameAccountFlags.HardcoreTormentUnlocked))
                                Toon.GameAccount.Flags |= GameAccount.GameAccountFlags.HardcoreTormentUnlocked;
                        }
                        else
                        {
                            GrantAchievement(74987243307100);
                            if (!Toon.GameAccount.Flags.HasFlag(GameAccount.GameAccountFlags.TormentUnlocked))
                                Toon.GameAccount.Flags |= GameAccount.GameAccountFlags.TormentUnlocked;
                        }

                        CheckLevelCap();
                        break;
                    case 70:
                        GrantCriteria(74987254853541);
                        break;
                    default:
                        break;
                }
            }

            // One award can cross multiple levels. Refresh stats and world scaling once at the final level.
            var skillsAssigned = leveled && SkillSet != null && SkillSet.AutoAssignUnlockedSkills(previousLevel, Level);
            if (skillsAssigned)
                SetAttributesSkillSets();
            if (leveled)
                SaveStats();
            if (monsterLevel > World.Game.MonsterLevel)
                World.Game.UpdateLevel(monsterLevel);

            if (Level == Program.MAX_LEVEL)
                SetParagonExperience(remaining);
            else
            {
                ExperienceNext = remaining;
                Attributes[GameAttributes.Experience_Next_Lo] = (int)remaining;
            }
            Attributes.BroadcastChangedIfRevealed();
            if (skillsAssigned && InGameClient != null)
                UpdateHeroState();
            Toon.GameAccount.NotifyUpdate();
        }
    }

    #endregion

    #region gold, heath-glob collection

    public void VacuumPickupHealthOrb(float radius = -1)
    {
        if (Math.Abs(radius - -1) < Globals.FLOAT_TOLERANCE)
            radius = Attributes[GameAttributes.Gold_PickUp_Radius];
        var itemList = GetItemsInRange(radius);
        foreach (var item in itemList)
            if (Item.IsHealthGlobe(item.ItemType))
            {
                var playersAffected = GetPlayersInRange(26f);
                foreach (var player in playersAffected)
                {
                    foreach (var targetAffected in playersAffected)
                        player.InGameClient.SendMessage(new PlayEffectMessage()
                        {
                            ActorId = targetAffected.DynamicID(player),
                            Effect = Effect.HealthOrbPickup
                        });

                    player.AddPercentageHP((int)item.Attributes[GameAttributes.Health_Globe_Bonus_Health]);
                    if (AltarOfRites.Has(player, AltarOfRites.GlobeShield))
                        player.World.BuffManager.AddBuff(player, player, new PowerSystem.Implementations.AltarGlobeShieldBuff());
                    if (player.SkillSet.HasPassive(208478))
                        player.World.BuffManager.AddBuff(this, this, new HungryBuff());
                    if (player.SkillSet.HasPassive(208594))
                    {
                        player.GeneratePrimaryResource(player.Attributes[GameAttributes.Resource_Max_Total,
                            (int)player.Toon.HeroTable.PrimaryResource + 1] * 0.1f);
                        player.World.BuffManager.AddBuff(player, player, new GruesomeFeastIntBuff());
                    }

                    if (player.SkillSet.HasPassive(205205))
                        player.AddPercentageHP((int)(item.Attributes[GameAttributes.Health_Globe_Bonus_Health] * 0.5f));
                    if (player.SkillSet.HasPassive(155714))
                    {
                        player.GeneratePrimaryResource(20f);
                        player.GenerateSecondaryResource(2f);
                    }
                }

                item.Destroy();
            }
    }

    public void VacuumPickup()
    {
        var itemList = GetItemsInRange(Attributes[GameAttributes.Gold_PickUp_Radius]);
        AltarOfRites.AddDistantPickups(this, itemList);
        foreach (var item in itemList)
            if (Item.IsGold(item.ItemType))
            {
                if (!GroundItems.ContainsKey(item.GlobalID)) continue;

                InGameClient.SendMessage(new FloatingAmountMessage()
                {
                    Place = new WorldPlace()
                    {
                        Position = Position,
                        WorldID = World.DynamicID(this)
                    },

                    Amount = item.Attributes[GameAttributes.Gold],
                    Type = FloatingAmountMessage.FloatType.Gold
                });
                InGameClient.SendMessage(new PlayEffectMessage()
                {
                    ActorId = DynamicID(this),
                    Effect = Effect.GoldPickup,
                    PlayerId = 0
                });
                PlayEffect(Effect.Sound, 36726);
                Inventory.PickUpGold(item);
                GroundItems.Remove(item.GlobalID);
                item.Destroy();
            }

            else if (Item.IsBloodShard(item.ItemType) || item.ItemDefinition.Name == "HoradricRelic")
            {
                if (!GroundItems.ContainsKey(item.GlobalID)) continue;

                InGameClient.SendMessage(new FloatingAmountMessage()
                {
                    Place = new WorldPlace()
                    {
                        Position = Position,
                        WorldID = World.DynamicID(this)
                    },

                    Amount = item.Attributes[GameAttributes.ItemStackQuantityLo],
                    Type = FloatingAmountMessage.FloatType.BloodStone
                });

                Inventory.PickUpBloodShard(item);
                GroundItems.Remove(item.GlobalID);
                item.Destroy();
            }

            else if (item.ItemDefinition.Name == "Platinum")
            {
                InGameClient.SendMessage(new FloatingAmountMessage()
                {
                    Place = new WorldPlace()
                    {
                        Position = Position,
                        WorldID = World.DynamicID(this)
                    },

                    Amount = item.Attributes[GameAttributes.ItemStackQuantityLo],
                    Type = FloatingAmountMessage.FloatType.Platinum
                });
                PlayEffect(Effect.Sound, 433266);

                Inventory.PickUpPlatinum(item);
                GroundItems.Remove(item.GlobalID);
                item.Destroy();
            }

            else if (item.ItemDefinition.Name == "Crafting_Looted_Reagent_01")
            {
                Toon.GameAccount.CraftItem4++;
                Inventory.UpdateCurrencies();
                item.Destroy();
            }

            else if (Item.IsHealthGlobe(item.ItemType))
            {
                var playersAffected = GetPlayersInRange(26f);
                foreach (var player in playersAffected)
                {
                    foreach (var targetAffected in playersAffected)
                        player.InGameClient.SendMessage(new PlayEffectMessage()
                        {
                            ActorId = targetAffected.DynamicID(player),
                            Effect = Effect.HealthOrbPickup
                        });

                    player.AddPercentageHP((int)item.Attributes[GameAttributes.Health_Globe_Bonus_Health]);
                    if (AltarOfRites.Has(player, AltarOfRites.GlobeShield))
                        player.World.BuffManager.AddBuff(player, player, new PowerSystem.Implementations.AltarGlobeShieldBuff());
                    if (player.SkillSet.HasPassive(208478))
                        player.World.BuffManager.AddBuff(this, this, new HungryBuff());
                    if (player.SkillSet.HasPassive(208594))
                    {
                        player.GeneratePrimaryResource(player.Attributes[GameAttributes.Resource_Max_Total,
                            (int)player.Toon.HeroTable.PrimaryResource + 1] * 0.1f);
                        player.World.BuffManager.AddBuff(player, player, new GruesomeFeastIntBuff());
                    }

                    if (player.SkillSet.HasPassive(205205))
                        player.AddPercentageHP((int)(item.Attributes[GameAttributes.Health_Globe_Bonus_Health] * 0.5f));
                    if (player.SkillSet.HasPassive(155714))
                    {
                        player.GeneratePrimaryResource(20f);
                        player.GenerateSecondaryResource(2f);
                    }
                }

                item.Destroy();
            }

            else if (item.ItemDefinition.Name == "ArcaneGlobe" && Toon.Class == ToonClass.Wizard)
            {
                GeneratePrimaryResource(50f);
                item.Destroy();
            }

            else if (item.ItemDefinition.Name is "p1_normal_rifts_Orb" or "p1_tiered_rifts_Orb")
            {
                if (InGameClient.Game.ActiveNephalemTimer && InGameClient.Game.ActiveNephalemKilledMobs == false)
                {
                    InGameClient.Game.ActiveNephalemProgress += 15f * GameModsConfig.Instance.NephalemRift.ProgressMultiplier;
                    foreach (var plr in InGameClient.Game.Players.Values)
                    {
                        plr.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DunggeonFinderProgressGlyphPickUp)
                        {
                            Field0 = InGameClient.Game.ActiveNephalemProgress
                        });

                        plr.InGameClient.SendMessage(new SimpleMessage(Opcodes.KillCounterRefresh)
                        {
                        });
                        plr.InGameClient.SendMessage(new FloatDataMessage(Opcodes.DungeonFinderProgressMessage)
                        {
                            Field0 = InGameClient.Game.ActiveNephalemProgress
                        });
                    }

                    if (Rifts.ProgressFull(InGameClient.Game)) Rifts.SummonGuardian(World, Position);
                }

                item.Destroy();
            }

            else if (item.ItemDefinition.Name == "PowerGlobe_v2_x1_NoFlippy")
            {
                World.BuffManager.AddBuff(this, this, new NephalemValorBuff());
                item.Destroy();
            }

            else if (Item.IsPotion(item.ItemType))
            {
                if ((!GroundItems.ContainsKey(item.GlobalID) && World.Game.Players.Count > 1) ||
                    !Inventory.HasInventorySpace(item)) continue;
                Inventory.PickUp(item);
            }

        foreach (var skill in SkillSet.ActiveSkills)
            if (skill.snoSkill == 460757 && skill.snoRune == 3)
            {
                var Fleshes =
                    GetActorsInRange<NecromancerFlesh>(15f + Attributes[GameAttributes.Gold_PickUp_Radius] *
                        0.5f);
                foreach (var flesh in Fleshes)
                {
                    InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                    {
                        EffectSNOId = 470480,
                        TargetID = DynamicID(this),
                        ActorID = flesh.DynamicID(this)
                    });
                    flesh.PlayEffectGroup(470482);
                    Attributes[GameAttributes.Resource_Cur, (int)Toon.HeroTable.PrimaryResource] += 11f;
                    Attributes.BroadcastChangedIfRevealed();
                    flesh.Destroy();
                }
            }
    }

    public Actor SpawnNephalemBoss(World world) => SpawnNephalemBoss(world, Position);

    public static Actor SpawnNephalemBoss(World world, Vector3D position)
    {
        var boss = world.SpawnMonster(ActorSnoExtensions.NephalemPortalBosses.PickRandom(), position);
        boss.Attributes[GameAttributes.Bounty_Objective] = true;
        boss.Attributes[GameAttributes.Is_Loot_Run_Boss] = true;
        boss.Attributes.BroadcastChangedIfRevealed();

        foreach (var plr in world.Players.Values)
            plr.InGameClient.SendMessage(new WorldSyncedDataMessage()
            {
                WorldID = world.GlobalID,
                SyncedData = new WorldSyncedData()
                {
                    SnoWeatherOverride = 362462,
                    WeatherIntensityOverride = 0,
                    WeatherIntensityOverrideEnd = 0
                }
            });

        return boss;
    }

    public bool StartConversation(World world, int conversationId)
    {
        foreach (var plr in world.Players)
            plr.Value.Conversations.StartConversation(conversationId);
        return true;
    }

    public void AddPercentageHP(int percentage, bool guidingLight = false)
    {
        var quantity = percentage * Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
        AddHP(quantity, guidingLight);
    }

    public void AddPercentageHP(float percentage, bool guidingLight = false)
    {
        var quantity = percentage * Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
        AddHP(quantity, guidingLight);
    }

    public override void AddHP(float quantity, bool guidingLight = false)
    {
        if (Dead) return;
        switch (quantity)
        {
            case 0:
                return;
            case > 0:
                {
                    if (Attributes[GameAttributes.Hitpoints_Cur] < Attributes[GameAttributes.Hitpoints_Max_Total])
                    {
                        if (Toon.Class == ToonClass.Barbarian)
                            if (SkillSet.HasPassive(205217))
                                quantity += 0.01f * Attributes[GameAttributes.Health_Globe_Bonus_Health];

                        if (guidingLight)
                        {
                            var missingHP =
                                (Attributes[GameAttributes.Hitpoints_Max_Total] - Attributes[GameAttributes.Hitpoints_Cur]) /
                                Attributes[GameAttributes.Hitpoints_Max_Total];
                            if (missingHP > 0.05f)
                                if (!World.BuffManager.HasBuff<GuidingLightBuff>(this))
                                    World.BuffManager.AddBuff(this, this,
                                        new GuidingLightBuff(Math.Min(missingHP, 0.3f),
                                            TickTimer.WaitSeconds(World.Game, 10.0f)));
                        }

                        var before = Attributes[GameAttributes.Hitpoints_Cur];
                        Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(
                            Attributes[GameAttributes.Hitpoints_Cur] + quantity,
                            Attributes[GameAttributes.Hitpoints_Max_Total]);
                        SetDungeonRun.OnLife(this, Attributes[GameAttributes.Hitpoints_Cur] - before);

                        Attributes.BroadcastChangedIfRevealed();
                        InGameClient.SendMessage(new FloatingNumberMessage
                        {
                            ActorID = DynamicID(this),
                            Number = quantity,
                            Type = FloatingNumberMessage.FloatType.Green
                        });
                    }

                    break;
                }
            default:
                SetDungeonRun.OnLife(this, quantity);
                Attributes[GameAttributes.Hitpoints_Cur] = Math.Max(
                    Attributes[GameAttributes.Hitpoints_Cur] + quantity,
                    0);

                Attributes.BroadcastChangedIfRevealed();
                break;
        }
    }

    public void RestoreMana(float quantity, int secs)
    {
        Attributes[GameAttributes.Resource_Regen_Per_Second, 0] += quantity / secs;
        System.Threading.Tasks.Task.Delay(1000 * secs).ContinueWith(t =>
        {
            Attributes[GameAttributes.Resource_Regen_Per_Second, 0] -= quantity / secs;
        });
    }

    #endregion

    #region Resource Generate/Use

    private int _disciplineSpent = 0;
    private int _hatredSpent = 0;
    private int _wrathSpent = 0;

    public void GeneratePrimaryResource(float amount)
    {
        if (Toon.Class == ToonClass.Barbarian)
            if (World.BuffManager.HasBuff<WrathOfTheBerserker.BerserkerBuff>(this))
                World.BuffManager.GetFirstBuff<WrathOfTheBerserker.BerserkerBuff>(this).GainedFury += amount;

        if (Toon.Class == ToonClass.Monk && SkillSet.HasPassive(209812) &&
            Inventory.GetEquippedWeapon()?.ItemType is { } weaponType && Item.Is2H(weaponType))
            amount *= 1.15f;

        ModifyResourceAttribute(PrimaryResourceID, amount);
    }

    public void UsePrimaryResource(float amount, bool tick = false, bool costIsFinal = false)
    {
        if (!costIsFinal)
        {
            amount = Math.Max(
            (amount - Attributes[GameAttributes.Resource_Cost_Reduction_Amount]) * (1f -
                Attributes[GameAttributes.Resource_Cost_Reduction_Percent_Total,
                    (int)Toon.HeroTable.PrimaryResource + 1]), 0);
            amount = amount * (1f - DecreaseUseResourcePercent);
        }
        if (Toon.Class == ToonClass.Crusader)
        {
            _wrathSpent += (int)amount;
            if (!tick && SkillSet.HasPassive(310775))
                AddHP(_wrathSpent * 15f * Attributes[GameAttributes.Level]);

            if (!tick && World.BuffManager.HasBuff<CrusaderLawsOfHope.LawsShieldBuff>(this))
                if (World.BuffManager.GetFirstBuff<CrusaderLawsOfHope.LawsShieldBuff>(this).HealPerWrath)
                    AddHP(_wrathSpent * 15f * Attributes[GameAttributes.Level]);

            if (_wrathSpent >= 20)
                if (!tick && World.BuffManager.HasBuff<CrusaderAkaratChampion.AkaratBuff>(this))
                    World.BuffManager.GetFirstBuff<CrusaderAkaratChampion.AkaratBuff>(this).wrathBlast = true;
        }

        if (Toon.Class == ToonClass.DemonHunter)
        {
            _hatredSpent += (int)amount;

            if (_hatredSpent >= 150 && _disciplineSpent >= 50)
                GrantAchievement(74987243307068);

            AddTimedAction(6f, new Action<int>((q) => _hatredSpent -= (int)amount));
        }

        if (Toon.Class == ToonClass.Barbarian)
        {
            if (SkillSet.HasPassive(105217) && !tick)
                AddHP(amount * 1.93f * Attributes[GameAttributes.Level]);

            if (!tick && World.BuffManager.HasBuff<IgnorePain.IgnorePainBuff>(this))
                if (Attributes[GameAttributes.Rune_E, 79528] > 0)
                    AddHP(amount * 13.76f * Attributes[GameAttributes.Level]);
        }

        if (Toon.Class == ToonClass.Wizard)
            if (World.BuffManager.HasBuff<HungryBuff>(this))
            {
                amount = 0f;
                World.BuffManager.RemoveStackFromBuff(this, World.BuffManager.GetFirstBuff<HungryBuff>(this));
            }

        if (Toon.Class == ToonClass.Monk)
            if (SkillSet.HasPassive(209250))
                AddHP(amount * (50f + Attributes[GameAttributes.Health_Globe_Bonus_Health] * 0.004f));

        if (SkillSet.HasPassive(208628))
            amount *= 1.3f;
        if (SkillSet.HasPassive(208568))
        {
            amount *= 0.9f;
            AddHP(amount * -0.1f);
        }

        if (SkillSet.HasPassive(205398) && Attributes[GameAttributes.Hitpoints_Cur] <
            Attributes[GameAttributes.Hitpoints_Max_Total] * 0.35f)
            amount *= 0.25f;
        SetDungeonRun.OnSpend(this, amount);
        ModifyResourceAttribute(PrimaryResourceID, -amount);
    }

    public void GenerateSecondaryResource(float amount)
    {
        ModifyResourceAttribute(SecondaryResourceID, amount);
    }

    public void UseSecondaryResource(float amount)
    {
        amount = Math.Max(
            (amount - Attributes[GameAttributes.Resource_Cost_Reduction_Amount]) * (1f -
                Attributes[GameAttributes.Resource_Cost_Reduction_Percent_Total, (int)Toon.HeroTable.SecondaryResource]),
            0);

        if (SkillSet.HasPassive(155722))
            amount *= 0.9f;

        if (Toon.Class == ToonClass.DemonHunter)
        {
            _disciplineSpent += (int)amount;

            if (_hatredSpent >= 150 && _disciplineSpent >= 50)
                GrantAchievement(74987243307068);

            AddTimedAction(6f, new Action<int>((q) => _disciplineSpent -= (int)amount));
        }

        ModifyResourceAttribute(SecondaryResourceID, -amount);
    }

    private void ModifyResourceAttribute(int resourceID, float amount)
    {
        if (resourceID == -1 || amount == 0) return;
        var current = Attributes[GameAttributes.Resource_Cur, resourceID];
        if (amount > 0f)
            Attributes[GameAttributes.Resource_Cur, resourceID] = Math.Min(
                Attributes[GameAttributes.Resource_Cur, resourceID] + amount,
                Attributes[GameAttributes.Resource_Max_Total, resourceID]);
        else
            Attributes[GameAttributes.Resource_Cur, resourceID] = Math.Max(
                Attributes[GameAttributes.Resource_Cur, resourceID] + amount,
                0f);

        if (Math.Abs(current - Attributes[GameAttributes.Resource_Cur, resourceID]) < Globals.FLOAT_TOLERANCE) return;

        PilotTrace.OnResource(this, resourceID, current, Attributes[GameAttributes.Resource_Cur, resourceID]);
        Attributes.BroadcastChangedIfRevealed();
    }

    private int _fullFuryFirstTick = 0;
    private int _ArmorFirstTick = 0;

    private void _UpdateResources()
    {
        // will crash client when loading if you try to update resources too early
        if (World == null) return;

        if (InGameClient.Game.Paused) return;

        if (!InGameClient.Game.Every(30)) return;

        if (InGameClient.Game.Every(60))
            LastSecondCasts = 0;

        if (Toon.Class == ToonClass.Barbarian)
        {
            if (Attributes[GameAttributes.Resource_Cur, (int)GameBalance.HeroTable.Resource.Fury] < Attributes[GameAttributes.Resource_Max_Total, (int)GameBalance.HeroTable.Resource.Fury])
                _fullFuryFirstTick = InGameClient.Game.TickCounter;

            if (InGameClient.Game.TickCounter - _fullFuryFirstTick >= 18000)
                GrantAchievement(74987243307047);
        }

        if (Toon.Class == ToonClass.Wizard)
        {
            if (!World.BuffManager.HasBuff<IceArmor.IceArmorBuff>(this) &&
                !World.BuffManager.HasBuff<StormArmor.StormArmorBuff>(this) &&
                !World.BuffManager.HasBuff<EnergyArmor.EnergyArmorBuff>(this))
                _ArmorFirstTick = InGameClient.Game.TickCounter;

            if (InGameClient.Game.TickCounter - _ArmorFirstTick >= 72000)
                GrantAchievement(74987243307588);
        }

        var tickSeconds = 1f / 60f * (InGameClient.Game.TickCounter - _lastResourceUpdateTick);
        _lastResourceUpdateTick = InGameClient.Game.TickCounter;

        GeneratePrimaryResource(Math.Max(
            tickSeconds * Attributes[GameAttributes.Resource_Regen_Total,
                Attributes[GameAttributes.Resource_Type_Primary] - 1], 0));
        GenerateSecondaryResource(Math.Max(
            tickSeconds * Attributes[GameAttributes.Resource_Regen_Total,
                Attributes[GameAttributes.Resource_Type_Secondary] - 1], 0));

        if (Toon.Class == ToonClass.DemonHunter) Brood();
        Regenerate(tickSeconds);

        if (Toon.Class == ToonClass.Barbarian)
            if (SkillSet.HasPassive(205300))
                GeneratePrimaryResource(tickSeconds * 1.80f);
            else
                UsePrimaryResource(tickSeconds * 0.90f, true);
    }

    // Life per Second, as the character sheet shows it. Unlike a heal it puts no number over the hero.
    private void Regenerate(float seconds)
    {
        var life = Attributes[GameAttributes.Hitpoints_Cur];
        var healed = Math.Min(seconds * Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Total],
            Attributes[GameAttributes.Hitpoints_Max_Total] - life);
        if (Dead || World.Game.PvP || healed <= 0) return;

        Attributes[GameAttributes.Hitpoints_Cur] = life + healed;
        SetDungeonRun.OnLife(this, healed);
        Attributes.BroadcastChangedIfRevealed();
    }

    private Vector3D _stoodAt;
    private int _stoodSince;

    // Brooding: one more stack for every second the hero stays where they are.
    private void Brood()
    {
        var now = InGameClient.Game.TickCounter;
        if (_stoodAt == null || PowerMath.Distance2D(_stoodAt, Position) > 0.5f)
        {
            _stoodAt = new Vector3D(Position);
            _stoodSince = now;
        }
        else if (now - _stoodSince >= 60)
        {
            _stoodSince += 60;
            if (SkillSet.HasPassive(210801)) World.BuffManager.AddBuff(this, this, new BroodingBuff());
        }
    }

    #endregion

    #region lore

    public bool HasLore(int loreSNOId)
    {
        return LearnedLore.m_snoLoreLearned.Contains(loreSNOId);
    }

    public void PlayLore(int loreSNOId, bool immediately)
    {
        InGameClient.SendMessage(new LoreMessage
        {
            LoreSNOId = loreSNOId
        });
        if (!HasLore(loreSNOId))
        {
            AddLore(loreSNOId);
            if (MPQStorage.Data.Assets[SNOGroup.Lore].ContainsKey(loreSNOId))
                CheckConversationCriteria(
                    (MPQStorage.Data.Assets[SNOGroup.Lore][loreSNOId].Data as DiIiS_NA.Core.MPQ.FileFormats.Lore)
                    .SNOConversation);
        }
    }

    public void AddLore(int loreSNOId)
    {
        if (LearnedLore.Count < LearnedLore.m_snoLoreLearned.Length)
        {
            LearnedLore.m_snoLoreLearned[LearnedLore.Count] = loreSNOId;
            LearnedLore.Count++;
            UpdateHeroState();
            Logger.Trace("Learning lore #{0}", loreSNOId);
            var dbToon = Toon.DbToon;
            dbToon.Lore = SerializeBytes(LearnedLore.m_snoLoreLearned.Take(LearnedLore.Count).ToList());
            World.Game.GameDbSession.SessionUpdate(dbToon);
        }
    }

    #endregion

    #region StoneOfRecall

    // Live gives the hero the Town Portal with the Skeleton King's crown (72221/54), to go back to Haedrig with, and keeps the
    // button locked until then (Pbs-B7Jci9g, 2953 s). Who has it keeps it, whatever they play next. A hero who is past the crown,
    // or somewhere the crown never comes, needs no lesson.
    private void CheckTownPortal()
    {
        if (!Toon.StoneOfPortal && !IsBeforeTheCrown()) Toon.StoneOfPortal = true;
        if (Toon.StoneOfPortal) EnableStoneOfRecall();
        else DisableStoneOfRecall();
    }

    private bool IsBeforeTheCrown()
    {
        const int shatteredCrown = 72221;
        var game = InGameClient.Game;
        if (game.CurrentAct != 0 || _questHistory.TryGetValue(shatteredCrown, out var history) && history.Completed) return false;
        return game.CurrentQuest is -1 or 87700 or 72095 || game.CurrentQuest == shatteredCrown && game.CurrentStep is not (54 or 17);
    }

    public void LearnTownPortal()
    {
        if (Toon.StoneOfPortal) return;
        Toon.StoneOfPortal = true;
        if (World == null || World.IsPvP) return;
        EnableStoneOfRecall();
        QuestRewards.ShowTownPortal(this);
    }

    public void EnableStoneOfRecall()
    {
        Attributes[GameAttributes.Skill, 0x0002EC66] = 1;
        Attributes.SendChangedMessage(InGameClient);
    }

    public void DisableStoneOfRecall()
    {
        Attributes[GameAttributes.Skill, 0x0002EC66] = 0;
        Attributes.SendChangedMessage(InGameClient);
    }

    #endregion

    #region Minions and Hirelings handling

    const float FollowerJoinRange = 60f;

    public void AddFollower(Actor source)
    {
        if (source == null) return;

        var minion = new Minion(World, source.SNO, this, source.Tags?.Without(MarkerKeys.QuestRange), true);
        minion.SetBrain(new MinionBrain(minion));
        minion.Brain.DeActivate();
        minion.WalkSpeed *= 4;
        // An NPC in sight sets off from where it stands; one brought from elsewhere arrives beside the hero.
        if (source.World == World && source.Visible && !source.Hidden &&
            MovementHelpers.GetDistance(source.Position, Position) < FollowerJoinRange)
        {
            minion.Position = source.Position;
            minion.RotationW = source.RotationW;
            minion.RotationAxis = source.RotationAxis;
        }
        else
            minion.Position = MovementHelpers.Beside(World, Position, angleOffset: Followers.Count * 2.1f);
        minion.Attributes[GameAttributes.TeamID] = Attributes[GameAttributes.TeamID];
        minion.Attributes[GameAttributes.Untargetable] = true;
        minion.Attributes[GameAttributes.No_Damage] = true;
        minion.Attributes[GameAttributes.Invulnerable] = true;
        minion.Attributes[GameAttributes.TeamID] = 2;
        minion.Attributes[GameAttributes.NPC_Is_Escorting] = true;
        minion.Attributes[GameAttributes.Pet_Creator] = PlayerIndex + 1;
        minion.Attributes[GameAttributes.Pet_Owner] = PlayerIndex + 1;
        minion.Attributes[GameAttributes.Pet_Type] = 25;

        minion.Attributes[GameAttributes.Effect_Owner_ANN] = (int)DynamicID(this);
        minion.EnterWorld(minion.Position);
        (minion as Minion).Brain.Activate();

        source.Hidden = true;
        source.SetVisible(false);

        minion.Hidden = false;
        minion.SetVisible(true);

        if (minion.SNO is ActorSno._leah or ActorSno._leah_adriacellar or ActorSno._leah_in_wortham)
        {
            (minion.Brain as MinionBrain).PresetPowers.Clear();
            (minion.Brain as MinionBrain).AddPresetPower(30599);
        }

        if ((Followers.Count >= 6 && ActiveHireling != null) || Followers.Count >= 7)
            if (Toon.Class == ToonClass.WitchDoctor)
                GrantAchievement(74987243307563);
    }

    public bool HaveFollower(ActorSno sno)
    {
        return Followers.ContainsValue(sno);
    }

    public void DestroyFollower(ActorSno sno, bool fades = false)
    {
        if (Followers.ContainsValue(sno))
        {
            var dynId = Followers.Where(x => x.Value == sno).First().Key;
            var actor = World.GetActorByGlobalId(dynId);
            if (fades) actor?.FadeAway();
            if (actor != null)
                actor.Destroy();
            Followers.Remove(dynId);
        }
    }

    public void SetFollowerIndex(ActorSno sno)
    {
        if (!HaveFollower(sno))
            for (var i = 1; i < 8; i++)
                if (!_followerIndexes.ContainsKey(i))
                {
                    _followerIndexes.Add(i, sno);
                    return;
                }
    }

    public void FreeFollowerIndex(ActorSno sno)
    {
        if (!HaveFollower(sno)) _followerIndexes.Remove(FindFollowerIndex(sno));
    }

    private Dictionary<int, ActorSno> _followerIndexes = new();

    public int FindFollowerIndex(ActorSno sno)
    {
        if (HaveFollower(sno))
            return _followerIndexes.FirstOrDefault(i => i.Value == sno).Key;
        return 0;
    }

    public int CountFollowers(ActorSno sno)
    {
        return Followers.Values.Count(f => f == sno);
    }

    public int CountAllFollowers()
    {
        return Followers.Count();
    }

    public void DestroyFollowerById(uint dynId)
    {
        if (Followers.ContainsKey(dynId))
        {
            var actor = World.GetActorByGlobalId(dynId);
            Followers.Remove(dynId);
            if (actor != null)
            {
                FreeFollowerIndex(actor.SNO);
                actor.Destroy();
            }
        }
    }

    public void DestroyFollowersBySnoId(ActorSno sno)
    {
        var fol_list = Followers.Where(f => f.Value == sno).Select(f => f.Key).ToList();
        foreach (var fol in fol_list)
            DestroyFollowerById(fol);
    }

    #endregion

    public void Heal()
    {
        Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max_Total];
        Attributes[GameAttributes.Hitpoints_Total_From_Level] = Attributes[GameAttributes.Hitpoints_Max_Total];
        Attributes.BroadcastChangedIfRevealed();
    }

    public ImmutableArray<Door> GetNearDoors(float distance = 50f)
    {
        var doors = World.GetAllDoors();
        List<Door> doorList = doors.Where(door => door.Position.IsNear(Position, distance)).ToList();
        return doorList.ToImmutableArray();
    }

    public ImmutableArray<Door> OpenNearDoors(float distance = 50f)
    {
        List<Door> openedDoors = new();
        foreach (var door in GetNearDoors(distance))
        {
            openedDoors.Add(door);
            door.Open();
        }

        return openedDoors.ToImmutableArray();
    }
}
