using CrystalMpq;
using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Weather)]
    public class Weather : FileFormat
    {
        public Header Header { get; private set; }

        public Weather() { }

        public Weather(IAssetFile file)
        {
            var stream = file.Open();

            Header = new Header(stream);

            stream.Close();
        }
    }
}
