using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.REST.IO.Zlib
{
    public static partial class ZLib
    {
        private const int OS_CODE = 0x0b;

        static readonly string[] z_errmsg = new string[9]
        {
            "need dictionary",
			"stream end",
			"",
			"file error",
			"stream error",
			"data error",
			"insufficient memory",
			"buffer error",
			"incompatible version"
		};

        public static string zlibVersion()
        {
            return ZLIB_VERSION;
        }

        public static uint zlibCompileFlags()
        {
            uint flags = 2;
            flags += 1 << 2;

            switch (IntPtr.Size)
            {
                case 4: flags += 1 << 4; break;
                case 8: flags += 2 << 4; break;
                default: flags += 3 << 4; break;
            }

            flags += 1 << 6;

            return flags;
        }

        public static string zError(int err)
        {
            if (err < -6 || err > 2) throw new ArgumentOutOfRangeException("err", "must be -6<=err<=2");

            return z_errmsg[2 - err];
        }
    }
}
