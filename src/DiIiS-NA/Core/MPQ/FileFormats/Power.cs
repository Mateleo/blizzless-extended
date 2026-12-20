using CrystalMpq;
using System.IO;
using Gibbed.IO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using System.Collections.Generic;
using DiIiS_NA.GameServer.Core.Types.TagMap;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Power)]
    public class Power : FileFormat
    {
        public Header Header { get; private set; }
        public string LuaName { get; private set; }
        public PowerDef Powerdef { get; private set; }
        public int I0 { get; private set; }
        public int I1 { get; private set; }
        public string Chararray2 { get; private set; }
        public List<ScriptFormulaDetails> ScriptFormulaDetails = new List<ScriptFormulaDetails>();
        public int i3 { get; private set; }
        public byte[] b0 { get; private set; }
        public int SNOQuestMetaData { get; private set; }

        public string CompiledScript { get; private set; }

        public Power(IAssetFile file)
        {
            var stream = file.Open();
            Header = new Header(stream);
            LuaName = stream.ReadString(64, true);
            stream.Position += 4;
            Powerdef = new PowerDef(stream);
            stream.Position = 824;
            I0 = stream.ReadValueS32();
            I1 = stream.ReadValueS32();
            Chararray2 = stream.ReadString(256, true);
            ScriptFormulaDetails = stream.ReadSerializedData<ScriptFormulaDetails>();
            stream.Position += (2 * 4);
            i3 = stream.ReadValueS32();
            stream.Position += 4;
            CompiledScript = System.Text.Encoding.ASCII.GetString(stream.ReadSerializedByteArray());
            stream.Position += (2 * 4);
            SNOQuestMetaData = stream.ReadValueS32();
            stream.Position += 4;
            stream.Close();

        }
    }

    public class PowerDef
    {
        public TagMap TagMap { get; private set; }
        public TagMap GeneralTagMap { get; private set; }
        public TagMap PVPGeneralTagMap { get; private set; }
        public TagMap ContactTagMap0 { get; private set; }
        public TagMap ContactTagMap1 { get; private set; }
        public TagMap ContactTagMap2 { get; private set; }
        public TagMap ContactTagMap3 { get; private set; }
        public TagMap PVPContactTagMap0 { get; private set; }
        public TagMap PVPContactTagMap1 { get; private set; }
        public TagMap PVPContactTagMap2 { get; private set; }
        public TagMap PVPContactTagMap3 { get; private set; }
        public int I0 { get; private set; }
        public ActorCollisionFlags ActColFlags1 { get; private set; }
        public ActorCollisionFlags ActColFlags2 { get; private set; }
        public List<BuffDef> Buffs = new List<BuffDef>();

        public PowerDef(Stream stream)
        {
            TagMap = stream.ReadSerializedItem<TagMap>();
            stream.Position += (2 * 4);
            GeneralTagMap = stream.ReadSerializedItem<TagMap>();
            stream.Position += (2 * 4);
            PVPGeneralTagMap = stream.ReadSerializedItem<TagMap>();
            stream.Position += (2 * 4);
            ContactTagMap0 = stream.ReadSerializedItem<TagMap>();
            ContactTagMap1 = stream.ReadSerializedItem<TagMap>();
            ContactTagMap2 = stream.ReadSerializedItem<TagMap>();
            ContactTagMap3 = stream.ReadSerializedItem<TagMap>();
            stream.Position += (8 * 4);
            PVPContactTagMap0 = stream.ReadSerializedItem<TagMap>();
            PVPContactTagMap1 = stream.ReadSerializedItem<TagMap>();
            PVPContactTagMap2 = stream.ReadSerializedItem<TagMap>();
            PVPContactTagMap3 = stream.ReadSerializedItem<TagMap>();
            stream.Position += (8 * 4);
            I0 = stream.ReadValueS32();
            ActColFlags1 = new ActorCollisionFlags(stream);
            ActColFlags2 = new ActorCollisionFlags(stream);
            stream.Position += 4;
            for (int i = 0; i < 32; i++)
            {
                Buffs.Add(new BuffDef(stream));
                stream.Position += (2 * 4);
            }
        }

    }

    public class BuffDef
    {
        public List<int> BuffFilterPowers = new List<int>();

        public BuffDef(Stream stream)
        {
            BuffFilterPowers = stream.ReadSerializedInts();
        }
    }
}
