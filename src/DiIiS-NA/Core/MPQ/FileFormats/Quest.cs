using System.Collections.Generic;
using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.Core.MPQ;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Quest)]
    public class Quest : FileFormat
    {
        public Header Header { get; private set; }
        public QuestType QuestType { get; private set; }
        public int NumberOfSteps { get; private set; }
        public int NumberOfCompletionSteps { get; private set; }
        public int I2 { get; private set; }
        public int I3 { get; private set; }
        public int I4 { get; private set; }
        public int I5 { get; private set; }
        public QuestUnassignedStep QuestUnassignedStep { get; private set; }
        public List<QuestStep> QuestSteps { get; private set; }
        public List<QuestCompletionStep> QuestCompletionSteps { get; private set; }
        public int[] SNOs { get; private set; }
        public int WorldSNO { get; private set; }
        public QuestMode QuestMode { get; private set; }
        public BountyData BountyData0 { get; private set; }

        public Quest(IAssetFile file)
        {
            Stream stream = file.Open();

            Header = new Header(stream);

            QuestType = (QuestType)stream.ReadValueS32();
            NumberOfSteps = stream.ReadValueS32();
            NumberOfCompletionSteps = stream.ReadValueS32();
            I2 = stream.ReadValueS32();
            I3 = stream.ReadValueS32();
            I4 = stream.ReadValueS32();
            I5 = stream.ReadValueS32();

            QuestUnassignedStep = new QuestUnassignedStep(stream);
            stream.Position += 8;
            QuestSteps = stream.ReadSerializedData<QuestStep>();
            stream.Position += 8;
            QuestCompletionSteps = stream.ReadSerializedData<QuestCompletionStep>();

            SNOs = new int[18];
            for (int i = 0; i < SNOs.Length; i++)
                SNOs[i] = stream.ReadValueS32();
            WorldSNO = stream.ReadValueS32();
            QuestMode = (QuestMode)stream.ReadValueS32();
            BountyData0 = new BountyData(stream);

            stream.Close();
        }
    }

    public interface IQuestStep
    {
        int ID { get; }
        List<QuestStepObjectiveSet> StepObjectiveSets { get; }
    }

    public class QuestUnassignedStep : IQuestStep
    {
        public int ID { get; private set; }
        public int I0 { get; private set; }
        public List<QuestStepObjectiveSet> StepObjectiveSets { get; private set; }
        public List<QuestStepFailureConditionSet> StepFailureConditionSets { get; private set; }

        public QuestUnassignedStep(Stream stream)
        {

            ID = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            stream.Position += (2 * 4);
            StepObjectiveSets = stream.ReadSerializedData<QuestStepObjectiveSet>();
            stream.Position += (2 * 4);
            StepFailureConditionSets = stream.ReadSerializedData<QuestStepFailureConditionSet>();
        }
    }

    public class QuestStepObjectiveSet : ISerializableData
    {
        public int FollowUpStepID { get; private set; }
        public List<QuestStepObjective> StepObjectives { get; private set; }

        public void Read(Stream stream)
        {
            FollowUpStepID = stream.ReadValueS32();
            stream.Position += (3 * 4);
            StepObjectives = stream.ReadSerializedData<QuestStepObjective>();
        }
    }

    public class QuestStepObjective : ISerializableData
    {
        public int I0 { get; private set; }
        public QuestStepObjectiveType ObjectiveType { get; private set; }
        public int I2 { get; private set; }
        public int CounterTarget { get; private set; }
        public SNOHandle SNOName1 { get; private set; }
        public SNOHandle SNOName2 { get; private set; }
        public int GBID1 { get; private set; }
        public int GBID2 { get; private set; }
        public string Group1Name { get; private set; }
        public string Unknown2 { get; private set; }
        public int I4 { get; private set; }
        public int I5 { get; private set; }
        public int GBIDItemToShow { get; private set; }

        public void Read(Stream stream)
        {
            I0 = stream.ReadValueS32();
            ObjectiveType = (QuestStepObjectiveType)stream.ReadValueS32();
            I2 = stream.ReadValueS32();
            CounterTarget = stream.ReadValueS32();
            SNOName1 = new SNOHandle(stream);
            SNOName2 = new SNOHandle(stream);
            GBID1 = stream.ReadValueS32();
            GBID2 = stream.ReadValueS32();
            stream.Position += 8;
            Group1Name = stream.ReadString(8, true);
            stream.Position += 8;
            Unknown2 = stream.ReadString(8, true);
            I4 = stream.ReadValueS32();
            I5 = stream.ReadValueS32();
            GBIDItemToShow = stream.ReadValueS32();
            stream.Position += 4;
        }
    }

    public class QuestStepFailureConditionSet : ISerializableData
    {
        public List<QuestStepFailureCondition> QuestStepFailureConditions { get; private set; }

        public void Read(Stream stream)
        {
            stream.Position += 8;
            QuestStepFailureConditions = stream.ReadSerializedData<QuestStepFailureCondition>();
        }
    }

    public class QuestStepFailureCondition : ISerializableData
    {
        public QuestStepFailureConditionType ConditionType { get; private set; }
        public int I2 { get; private set; }
        public int I3 { get; private set; }
        public SNOHandle SNOName1 { get; private set; }
        public SNOHandle SNOName2 { get; private set; }
        public int GBID1 { get; private set; }
        public int GBID2 { get; private set; }
        public string Unknown1 { get; private set; }
        public string Unknown2 { get; private set; }

        public void Read(Stream stream)
        {
            ConditionType = (QuestStepFailureConditionType)stream.ReadValueS32();
            I2 = stream.ReadValueS32();
            I3 = stream.ReadValueS32();
            SNOName1 = new SNOHandle(stream);
            SNOName2 = new SNOHandle(stream);
            GBID1 = stream.ReadValueS32();
            GBID2 = stream.ReadValueS32();
            stream.Position += 12;
            Unknown1 = stream.ReadString(8, true);
            stream.Position += 8;
            Unknown2 = stream.ReadString(8, true);
        }
    }

    public class QuestLevelRange
    {
        public int Min { get; private set; }
        public int Max { get; private set; }

        public QuestLevelRange(Stream stream)
        {
            Min = stream.ReadValueS32();
            Max = stream.ReadValueS32();
        }
    }

    public class BountyData
    {
        public ActT ActData { get; set; }
        public BountyType Type { get; set; }
        public int I0 { get; private set; }
        public int LeveAreaSNO0 { get; private set; }
        public int WorldSNO0 { get; private set; }
        public int QuestSNO0 { get; private set; }
        public int WorldSNO1 { get; private set; }
        public int ActorSNO0 { get; private set; }
        public int WorldSNO2 { get; private set; }
        public int LeveAreaSNO1 { get; private set; }
        public int SceneSNO0 { get; private set; }
        public int WorldSNO3 { get; private set; }
        public int LabelsGBID0 { get; private set; }
        public int AdventureSNO0 { get; private set; }
        public int WorldSNO4 { get; private set; }
        public int LeveAreaSNO2 { get; private set; }
        public int EncounterSNO { get; private set; }
        public int SceneSNO1 { get; private set; }
        public int WorldSNO5 { get; private set; }
        public int LabelsGBID1 { get; private set; }
        public int SNO { get; private set; }
        public int BossEncounterSNO { get; private set; }
        public float F0 { get; private set; }

        public BountyData(Stream stream)
        {
            ActData = (ActT)stream.ReadValueS32();
            Type = (BountyType)stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            LeveAreaSNO0 = stream.ReadValueS32();
            WorldSNO0 = stream.ReadValueS32();
            QuestSNO0 = stream.ReadValueS32();
            WorldSNO1 = stream.ReadValueS32();
            ActorSNO0 = stream.ReadValueS32();
            WorldSNO2 = stream.ReadValueS32();
            LeveAreaSNO1 = stream.ReadValueS32();
            SceneSNO0 = stream.ReadValueS32();
            WorldSNO3 = stream.ReadValueS32();
            LabelsGBID0 = stream.ReadValueS32();
            AdventureSNO0 = stream.ReadValueS32();
            WorldSNO4 = stream.ReadValueS32();
            LeveAreaSNO2 = stream.ReadValueS32();
            EncounterSNO = stream.ReadValueS32();
            SceneSNO1 = stream.ReadValueS32();
            WorldSNO5 = stream.ReadValueS32();
            LabelsGBID1 = stream.ReadValueS32();
            SNO = stream.ReadValueS32();
            BossEncounterSNO = stream.ReadValueS32();
            F0 = stream.ReadValueF32();
        }

        public enum ActT
        {
            Invalid = -1,
            A1 = 0,
            A2 = 100,
            A3 = 200,
            A4 = 300,
            A5 = 400,
            OpenWorld = 3000,
            Test = 1000
        }
        public enum Mode
        {
            NoItem = 0,
            SharedRecipe = 1,
            ClassRecipe = 2,
            TreasureClass = 3
        }

        public enum BountyType
        {
            None = -1,
            KillUnique = 0,
            KillBoss = 1,
            CompleteEvent = 2,
            ClearDungeon = 3
        }
    }

    public class QuestStep : ISerializableData, IQuestStep
    {
        public string Name { get; private set; }
        public int ID { get; private set; }
        public int I1 { get; private set; }
        /// <summary>The quest can be started here from the quest menu: only these steps have a menu title and text.</summary>
        public bool IsCheckpoint => (I1 & 1) != 0;
        public Enum1 Enum1 { get; private set; }
        public int[] SNORewardRecipe = new int[7];
        public int SNORewardTreasureClass { get; private set; }

        public int I3 { get; private set; }
        public int I4 { get; private set; }
        public Enum1 Enum2 { get; private set; }
        public int[] SNOReplayRewardRecipe = new int[7];
        public int SNOReplayRewardTreasureClass { get; private set; }

        public int I5 { get; private set; }
        public int I6 { get; private set; }
        public int SNOPowerGranted { get; private set; }
        public int[] SNOWaypointLevelAreas = new int[2];

        public List<QuestStepObjectiveSet> StepObjectiveSets { get; private set; }
        public List<QuestStepBonusObjectiveSet> StepBonusObjectiveSets { get; private set; }
        public List<QuestStepFailureConditionSet> StepFailureConditionSets { get; private set; }

        public void Read(Stream stream)
        {
            Name = stream.ReadString(16, true);
            ID = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
            Enum1 = (Enum1)stream.ReadValueS32();
            for (int i = 0; i < SNORewardRecipe.Length; i++)
                SNORewardRecipe[i] = stream.ReadValueS32();
            SNORewardTreasureClass = stream.ReadValueS32();

            I3 = stream.ReadValueS32();
            I4 = stream.ReadValueS32();
            Enum2 = (Enum1)stream.ReadValueS32();
            for (int i = 0; i < SNOReplayRewardRecipe.Length; i++)
                SNOReplayRewardRecipe[i] = stream.ReadValueS32();
            SNOReplayRewardTreasureClass = stream.ReadValueS32();

            I5 = stream.ReadValueS32();
            I6 = stream.ReadValueS32();
            SNOPowerGranted = stream.ReadValueS32();
            for (int i = 0; i < SNOWaypointLevelAreas.Length; i++)
                SNOWaypointLevelAreas[i] = stream.ReadValueS32();

            stream.Position += 4;
            stream.Position += 8;
            StepObjectiveSets = stream.ReadSerializedData<QuestStepObjectiveSet>();
            stream.Position += 8;
            StepBonusObjectiveSets = stream.ReadSerializedData<QuestStepBonusObjectiveSet>();
            stream.Position += 8;
            StepFailureConditionSets = stream.ReadSerializedData<QuestStepFailureConditionSet>();
        }
    }

    public class QuestStepBonusObjectiveSet : ISerializableData
    {
        public int I1 { get; private set; }
        public int I2 { get; private set; }
        public int I3 { get; private set; }
        public int I4 { get; private set; }
        public int I5 { get; private set; }
        public List<QuestStepObjective> StepBonusObjectives { get; private set; }

        public void Read(Stream stream)
        {

            I1 = stream.ReadValueS32();
            I2 = stream.ReadValueS32();
            I3 = stream.ReadValueS32();
            I4 = stream.ReadValueS32();
            I5 = stream.ReadValueS32();

            stream.Position += 12;
            StepBonusObjectives = stream.ReadSerializedData<QuestStepObjective>();
        }
    }

    public class QuestCompletionStep : ISerializableData, IQuestStep
    {
        public string Unknown { get; private set; }
        public int ID { get; private set; }
        public int I2 { get; private set; }

        public void Read(Stream stream)
        {
            Unknown = stream.ReadString(16, true);
            ID = stream.ReadValueS32();
            I2 = stream.ReadValueS32();
        }

        public List<QuestStepObjectiveSet> StepObjectiveSets
        {
            get { return new List<QuestStepObjectiveSet>(); }
        }
    }

    public enum Enum1
    {
        NoItem = 0,
        SharedRecipe = 1,
        ClassRecipe = 2,
        TreasureClass = 3
    }

    public enum QuestStepFailureConditionType
    {
        MonsterDied = 0,
        PlayerDied = 1,
        ActorDied = 2,
        TimedEventExpired = 3,
        ItemUsed = 4,
        GameFlagSet = 5,
        PlayerFlagSet = 6,
        EventReceived = 7
    }

    public enum QuestStepObjectiveType
    {
        HadConversation = 0,
        PossessItem = 1,
        KillMonster = 2,
        InteractWithActor = 3,
        EnterLevelArea = 4,
        EnterScene = 5,
        EnterWorld = 6,
        EnterTrigger = 7,
        CompleteQuest = 8,
        PlayerFlagSet = 9,
        TimedEventExpired = 10,
        KillGroup = 11,
        GameFlagSet = 12,
        EventReceived = 13,
        MonsterFromGroup = 14,
        MonsterFromFamily = 15,
        KillElite = 16,
        KillAny = 17,
        KillAll = 18
    }

    public enum QuestMode
    {
        None = -1,
        TimedDungeon = 0,
        WaveFight = 1,
        Horde = 2,
        Zapper = 3,
        GoblinHunt = 4
    }

    public enum QuestType
    {
        MainQuest = 0,
        Event = 2,
        Challenge = 4,
        Bounty = 5,
        HoradricQuest = 6,
        SetDungeon = 7,
        SetDungeonBonus = 8,
        SetDungeonMastery = 9,
        SetDungeonTracker = 10
    }
}
