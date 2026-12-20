using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.Core.MPQ;


namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Accolade)]
    public class Accolade : FileFormat
    {
        public Header Header { get; private set; }
        public int I0 { get; private set; }

        public Accolade(IAssetFile file)
        {
            var stream = file.Open();

            Header = new Header(stream);
            I0 = stream.ReadValueS32();

            stream.Close();
        }
    }
}
