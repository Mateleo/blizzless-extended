using DiIiS_NA.Core.Logging;
using DiIiS_NA.GameServer.Core.Types.SNO;
using System;
using System.Threading;

namespace DiIiS_NA.Core.MPQ
{
    public abstract class Asset
    {
        public SNOGroup Group { get; private set; }
        public Int32 SNOId { get; private set; }
        public string Name { get; private set; }
        public string FileName => $"{Group}\\{Name}{FileExtensions.Extensions[(int)Group]}";
        public Type Parser { get; set; }
        internal Func<IAssetFile, FileFormat> ParserFactory { get; set; }

        protected FileFormat _data = null;
        private bool _parseFailed;
        protected static readonly Logger Logger = LogManager.CreateLogger("A");

        public FileFormat Data
        {
            get
            {
                var data = Volatile.Read(ref _data);
                if (data == null && !Volatile.Read(ref _parseFailed) && SourceAvailable && Parser != null)
                {
                    lock (this)
                    {
                        data = _data;
                        if (data == null && !_parseFailed)
                        {
                            try
                            {
                                RunParser();
                                data = _data;
                            }
                            catch (Exception e)
                            {
                                Volatile.Write(ref _parseFailed, true); // a bad asset fails the same way every time; don't re-parse it on each access
                                Logger.FatalException(e, "Bad MPQ detected, failed parsing asset: {0}", this.FileName);
                            }
                        }
                    }
                }
                return data;
            }
        }

        protected abstract bool SourceAvailable { get; }


        public Asset(SNOGroup group, Int32 snoId, string name)
        {
            this.Group = group;
            this.SNOId = snoId;
            this.Name = name;
        }

        public abstract void RunParser();
    }
}
