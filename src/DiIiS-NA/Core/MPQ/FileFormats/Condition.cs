using CrystalMpq;
using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;
using Gibbed.IO;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Condition)]
    public class Condition : FileFormat
    {
        public Header Header { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }
        public int[] Class { get; private set; }
        public int I2 { get; private set; }
        public int I3 { get; private set; }
        public int I4 { get; private set; }
        public int I5 { get; private set; }
        public LoreSubcondition[] LoreCondition { get; private set; }
        public QuestSubcondition[] QuestCondition { get; private set; }
        public int I6 { get; private set; }
        public int I7 { get; private set; }
        public int I8 { get; private set; }
        public ItemSubcondition[] ItemCondition { get; private set; }

        public int I9 { get; private set; }
        public int I10 { get; private set; }
        public int I11 { get; private set; }
        public int I12 { get; private set; }
        public int I13 { get; private set; }

        public int I14 { get; private set; }
        public int I15 { get; private set; }
        public int I16 { get; private set; }
        public int I17 { get; private set; }
        public int I18 { get; private set; }

        public int I19 { get; private set; }
        public int I20 { get; private set; }

        public int SNOCurrentWorld { get; private set; }
        public int SNOCurrentLevelArea { get; private set; }
        public int SNOQuestRange { get; private set; }
        public FollowerSubcondition FollowerCondition { get; private set; }
        public LabelSubcondition[] LabelCondition { get; private set; }
        public SkillSubcondition[] SkillCondition { get; private set; }

        public int I21 { get; private set; }
        public int I22 { get; private set; }
        public int I23 { get; private set; }
        public int I24 { get; private set; }
        public int I25 { get; private set; }

        public int I26 { get; private set; }
        public int I27 { get; private set; }
        public int I28 { get; private set; }
        public int I29 { get; private set; }

        public MonsterSubcondition[] MonsterCondition { get; private set; }
        public GameFlagSubcondition[] GameFlagCondition { get; private set; }
        public PlayerFlagSubcondition[] PlayerFlagCondition { get; private set; }
        public BuffSubcondition[] BuffSubCondition { get; private set; }

        public int I30 { get; private set; }
        public int I31 { get; private set; }
        public int I32 { get; private set; }

        public Condition(IAssetFile file)
        {
            var stream = file.Open();
            Header = new Header(stream);
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
            Class = new int[7];
            for (int i = 0; i < 7; i++)
                Class[i] = stream.ReadValueS32();

            I2 = stream.ReadValueS32();
            I3 = stream.ReadValueS32();
            I4 = stream.ReadValueS32();
            I5 = stream.ReadValueS32();

            LoreCondition = new LoreSubcondition[3];
            for (int i = 0; i < 3; i++)
                LoreCondition[i] = new LoreSubcondition(stream);

            QuestCondition = new QuestSubcondition[3];
            for (int i = 0; i < 3; i++)
                QuestCondition[i] = new QuestSubcondition(stream);

            I6 = stream.ReadValueS32();
            I7 = stream.ReadValueS32();
            I8 = stream.ReadValueS32();
            ItemCondition = new ItemSubcondition[3];
            for (int i = 0; i < 3; i++)
                ItemCondition[i] = new ItemSubcondition(stream);

            I9 = stream.ReadValueS32();
            I10 = stream.ReadValueS32();
            I11 = stream.ReadValueS32();
            I12 = stream.ReadValueS32();
            I13 = stream.ReadValueS32();

            I14 = stream.ReadValueS32();
            I15 = stream.ReadValueS32();
            I16 = stream.ReadValueS32();
            stream.Position += 4;
            I17 = stream.ReadValueS32();
            I18 = stream.ReadValueS32();

            I19 = stream.ReadValueS32();
            I20 = stream.ReadValueS32();

            SNOCurrentWorld = stream.ReadValueS32();
            SNOCurrentLevelArea = stream.ReadValueS32();
            SNOQuestRange = stream.ReadValueS32();
            FollowerCondition = new FollowerSubcondition(stream);

            LabelCondition = new LabelSubcondition[3];
            for (int i = 0; i < 3; i++)
                LabelCondition[i] = new LabelSubcondition(stream);

            SkillCondition = new SkillSubcondition[3];
            for (int i = 0; i < 3; i++)
                SkillCondition[i] = new SkillSubcondition(stream);

            I21 = stream.ReadValueS32();
            I22 = stream.ReadValueS32();
            I23 = stream.ReadValueS32();
            I24 = stream.ReadValueS32();
            I25 = stream.ReadValueS32();

            I26 = stream.ReadValueS32();
            I27 = stream.ReadValueS32();
            I28 = stream.ReadValueS32();
            I29 = stream.ReadValueS32();

            MonsterCondition = new MonsterSubcondition[15];
            for (int i = 0; i < 15; i++)
                MonsterCondition[i] = new MonsterSubcondition(stream);

            GameFlagCondition = new GameFlagSubcondition[3];
            for (int i = 0; i < 3; i++)
                GameFlagCondition[i] = new GameFlagSubcondition(stream);

            PlayerFlagCondition = new PlayerFlagSubcondition[3];
            for (int i = 0; i < 3; i++)
                PlayerFlagCondition[i] = new PlayerFlagSubcondition(stream);

            BuffSubCondition = new BuffSubcondition[3];
            for (int i = 0; i < 3; i++)
                BuffSubCondition[i] = new BuffSubcondition(stream);

            I30 = stream.ReadValueS32();
            I31 = stream.ReadValueS32();
            I32 = stream.ReadValueS32();

            stream.Close();
        }
    }

    public class LoreSubcondition
    {
        public int SNOLore { get; private set; }
        public int I0 { get; private set; }

        public LoreSubcondition(Stream stream)
        {
            SNOLore = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
        }
    }

    public class QuestSubcondition
    {
        public int SNOQuest { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }
        public int I2 { get; private set; }

        public QuestSubcondition(Stream stream)
        {
            SNOQuest = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
            I2 = stream.ReadValueS32();
        }
    }

    public class ItemSubcondition
    {
        public int ItemGBId { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }
        public int I2 { get; private set; }

        public ItemSubcondition(Stream stream)
        {
            ItemGBId = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
            I2 = stream.ReadValueS32();
        }
    }

    public class FollowerSubcondition
    {
        public FollowerType Type { get; private set; }
        public int I0 { get; private set; }

        public FollowerSubcondition(Stream stream)
        {
            Type = (FollowerType)stream.ReadValueS32();
            I0 = stream.ReadValueS32();
        }
    }

    public class LabelSubcondition
    {
        public int LabelGBId { get; private set; }
        public int I0 { get; private set; }

        public LabelSubcondition(Stream stream)
        {
            LabelGBId = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
        }
    }

    public class SkillSubcondition
    {
        public int SNOSkillPower { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }

        public SkillSubcondition(Stream stream)
        {
            SNOSkillPower = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
        }
    }

    public class MonsterSubcondition
    {
        public int SNOMonsterActor { get; private set; }

        public MonsterSubcondition(Stream stream)
        {
            SNOMonsterActor = stream.ReadValueS32();
        }
    }

    public class GameFlagSubcondition
    {
        public string S0 { get; private set; }

        public GameFlagSubcondition(Stream stream)
        {
            S0 = stream.ReadString(128, true);
        }
    }

    public class PlayerFlagSubcondition
    {
        public string S0 { get; private set; }

        public PlayerFlagSubcondition(Stream stream)
        {
            S0 = stream.ReadString(128, true);
        }
    }

    public class BuffSubcondition
    {
        public int SNOPower { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }

        public BuffSubcondition(Stream stream)
        {
            SNOPower = stream.ReadValueS32();
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
        }
    }

    public enum FollowerType
    {
        None = 0,
        Templar,
        Scoundrel,
        Enchantress,
    }
}
