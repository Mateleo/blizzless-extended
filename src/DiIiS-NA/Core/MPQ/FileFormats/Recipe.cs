using CrystalMpq;
using System.IO;
using DiIiS_NA.Core.MPQ.FileFormats.Types;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.Core.MPQ.FileFormats
{
    [FileFormat(SNOGroup.Recipe)]
    public class Recipe : FileFormat
    {
        public Header Header { get; private set; }
        public ItemSpecifierData ItemSpecifierData { get; private set; }

        public Recipe(IAssetFile file)
        {
            var stream = file.Open();
            Header = new Header(stream);
            ItemSpecifierData = new ItemSpecifierData(stream);
            stream.Close();
        }
    }
}
