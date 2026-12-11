using System;
using System.Globalization;
using System.IO;
using System.Threading;
using DiIiS_NA.Core.Storage;
using DiIiS_NA.GameServer.Core.Types.SNO;

namespace DiIiS_NA.Core.MPQ
{
    public class MPQAsset : Asset, IAssetFile
    {
        private CascStorage _storage;
        private long _fileSize;

        public IAssetFile MpqFile => _storage != null ? this : null;

        string IAssetFile.Name => @"Base\" + FileName;
        long IAssetFile.Size => _fileSize;
        Stream IAssetFile.Open() => _storage.OpenStream(@"Base\" + FileName);

        internal void SetCascFile(CascStorage storage, long size)
        {
            _storage = storage;
            _fileSize = size;
        }

        protected override bool SourceAvailable
        {
            get { return _storage != null && _fileSize != 0; }
        }

        public MPQAsset(SNOGroup group, Int32 snoId, string name)
            : base(group, snoId, name)
        {

        }

        public override void RunParser()
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture; // Use invariant culture so that we don't hit pitfalls in non en/US systems with different number formats.
            var parsed = ParserFactory != null
                ? ParserFactory(this)
                : (FileFormat)Activator.CreateInstance(Parser, new object[] { this });
            PersistenceManager.LoadPartial(parsed, SNOId.ToString());
            Volatile.Write(ref _data, parsed);
        }
    }
}
