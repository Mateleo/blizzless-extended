using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.REST.IO.Zlib
{
    public static partial class ZLib
    {
        private const int MAX_MEM_LEVEL = 9;

        private const int MAX_WBITS = 15;
        private const int DEF_WBITS = MAX_WBITS;

        private const int DEF_MEM_LEVEL = 8;

        private const int STORED_BLOCK = 0;
        private const int STATIC_TREES = 1;
        private const int DYN_TREES = 2;

        private const int MIN_MATCH = 3;
        private const int MAX_MATCH = 258;

        public const string ZLIB_VERSION = "1.2.5";
        public const uint ZLIB_VERNUM = 0x1250;

        public class z_stream
        {
            public byte[] in_buf;
            public uint next_in;
            public uint avail_in;
            public uint total_in;

            public byte[] out_buf;
            public int next_out;
            public uint avail_out;
            public uint total_out;

            public string msg;
            public object state;

            public uint adler;

            public void CopyTo(z_stream s)
            {
                s.adler = adler;
                s.avail_in = avail_in;
                s.avail_out = avail_out;
                s.in_buf = in_buf;
                s.msg = msg;
                s.next_in = next_in;
                s.next_out = next_out;
                s.out_buf = out_buf;
                s.state = state;
                s.total_in = total_in;
                s.total_out = total_out;
            }
        }

        public class gz_header
        {
            public int text;
            public uint time;
            public int xflags;
            public int os;
            public byte[] extra;
            public uint extra_len;
            public uint extra_max;
            public byte[] name;
            public uint name_max;
            public byte[] comment;
            public uint comm_max;
            public int hcrc;
            public int done;
        }

        public const int Z_NO_FLUSH = 0;
        public const int Z_PARTIAL_FLUSH = 1;
        public const int Z_SYNC_FLUSH = 2;
        public const int Z_FULL_FLUSH = 3;
        public const int Z_FINISH = 4;
        public const int Z_BLOCK = 5;
        public const int Z_TREES = 6;

        public const int Z_OK = 0;
        public const int Z_STREAM_END = 1;
        public const int Z_NEED_DICT = 2;
        public const int Z_ERRNO = -1;
        public const int Z_STREAM_ERROR = -2;
        public const int Z_DATA_ERROR = -3;
        public const int Z_MEM_ERROR = -4;
        public const int Z_BUF_ERROR = -5;
        public const int Z_VERSION_ERROR = -6;

        public const int Z_NO_COMPRESSION = 0;
        public const int Z_BEST_SPEED = 1;
        public const int Z_BEST_COMPRESSION = 9;
        public const int Z_DEFAULT_COMPRESSION = (-1);

        public const int Z_FILTERED = 1;
        public const int Z_HUFFMAN_ONLY = 2;
        public const int Z_RLE = 3;
        public const int Z_FIXED = 4;
        public const int Z_DEFAULT_STRATEGY = 0;

        public const int Z_DEFLATED = 8;

        public const string zlib_version = ZLIB_VERSION;
    }
}
