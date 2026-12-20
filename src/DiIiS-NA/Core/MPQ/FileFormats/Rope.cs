using CrystalMpq;
using System.IO;
using Gibbed.IO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.Core.MPQ.FileFormats.Types;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Rope)]
    public class Rope : FileFormat
    {
        public Header Header { get; private set; }
        public int I0 { get; private set; }
        public float F0 { get; private set; }

        public Rope(IAssetFile file)
        {
            var stream = file.Open();
            Header = new Header(stream);
            I0 = stream.ReadValueS32();
            F0 = stream.ReadValueF32();

            stream.Close();
        }
    }
}
