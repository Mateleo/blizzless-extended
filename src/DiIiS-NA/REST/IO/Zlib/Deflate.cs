using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.REST.IO.Zlib
{
    public static partial class ZLib
    {
        #region deflate.h

        private const int LENGTH_CODES = 29;

        private const int LITERALS = 256;

        private const int L_CODES = LITERALS + 1 + LENGTH_CODES;

        private const int D_CODES = 30;

        private const int BL_CODES = 19;

        private const int HEAP_SIZE = 2 * L_CODES + 1;

        private const int MAX_BITS = 15;

        private const int INIT_STATE = 42;
        private const int EXTRA_STATE = 69;
        private const int NAME_STATE = 73;
        private const int COMMENT_STATE = 91;
        private const int HCRC_STATE = 103;
        private const int BUSY_STATE = 113;
        private const int FINISH_STATE = 666;

        struct ct_data
        {
            ushort freq;
            public ushort Freq { get => freq;
                set => freq = value;
            }
            public ushort Code { get => freq;
                set => freq = value;
            }

            ushort dad;
            public ushort Dad { get => dad;
                set => dad = value;
            }
            public ushort Len { get => dad;
                set => dad = value;
            }

            public ct_data(ushort freq, ushort dad)
            {
                this.freq = freq;
                this.dad = dad;
            }

            public ct_data(ct_data data)
            {
                freq = data.freq;
                dad = data.dad;
            }
        }

        struct tree_desc
        {
            public ct_data[] dyn_tree;
            public int max_code;
            public static_tree_desc stat_desc;

            public tree_desc(tree_desc desc)
            {
                dyn_tree = desc.dyn_tree;
                max_code = desc.max_code;
                stat_desc = desc.stat_desc;
            }
        }

        class deflate_state
        {
            public z_stream strm;
            public int status;
            public byte[] pending_buf;
            public uint pending_buf_size;

            public int pending_out;

            public uint pending;
            public int wrap;
            public gz_header gzhead;
            public uint gzindex;
            public byte method;
            public int last_flush;

            public uint w_size;
            public uint w_bits;
            public uint w_mask;

            public byte[] window;

            public uint window_size;

            public ushort[] prev;

            public ushort[] head;

            public uint ins_h;
            public uint hash_size;
            public uint hash_bits;
            public uint hash_mask;

            public uint hash_shift;

            public int block_start;

            public uint match_length;
            public uint prev_match;
            public int match_available;
            public uint strstart;
            public uint match_start;
            public uint lookahead;

            public uint prev_length;

            public uint max_chain_length;

            public uint max_lazy_match;

            public int level;
            public int strategy;

            public uint good_match;

            public int nice_match;

            public ct_data[] dyn_ltree = new ct_data[HEAP_SIZE];
            public ct_data[] dyn_dtree = new ct_data[2 * D_CODES + 1];
            public ct_data[] bl_tree = new ct_data[2 * BL_CODES + 1];

            public tree_desc l_desc = new tree_desc();
            public tree_desc d_desc = new tree_desc();
            public tree_desc bl_desc = new tree_desc();

            public ushort[] bl_count = new ushort[MAX_BITS + 1];

            public int[] heap = new int[2 * L_CODES + 1];
            public int heap_len;
            public int heap_max;

            public byte[] depth = new byte[2 * L_CODES + 1];

            public byte[] l_buf;

            public uint lit_bufsize;

            public uint last_lit;

            public ushort[] d_buf;

            public uint opt_len;
            public uint static_len;
            public uint matches;
            public int last_eob_len;

            public ushort bi_buf;

            public int bi_valid;

            public uint high_water;

            public deflate_state Clone()
            {
                deflate_state ret = (deflate_state)MemberwiseClone();

                ret.dyn_ltree = new ct_data[HEAP_SIZE];
                for (int i = 0; i < HEAP_SIZE; i++) ret.dyn_ltree[i] = new ct_data(dyn_ltree[i]);

                ret.dyn_dtree = new ct_data[2 * D_CODES + 1];
                for (int i = 0; i < (2 * D_CODES + 1); i++) ret.dyn_dtree[i] = new ct_data(dyn_dtree[i]);

                ret.bl_tree = new ct_data[2 * BL_CODES + 1];
                for (int i = 0; i < (2 * BL_CODES + 1); i++) ret.bl_tree[i] = new ct_data(bl_tree[i]);

                ret.bl_count = new ushort[MAX_BITS + 1]; bl_count.CopyTo(ret.bl_count, 0);
                ret.heap = new int[2 * L_CODES + 1]; heap.CopyTo(ret.heap, 0);
                ret.depth = new byte[2 * L_CODES + 1]; depth.CopyTo(ret.depth, 0);

                ret.l_desc = new tree_desc(l_desc);
                ret.d_desc = new tree_desc(d_desc);
                ret.bl_desc = new tree_desc(bl_desc);

                return ret;
            }
        }

        private const int MIN_LOOKAHEAD = MAX_MATCH + MIN_MATCH + 1;

        private const int WIN_INIT = MAX_MATCH;

        #endregion

        private const string deflate_copyright = " deflate 1.2.5 Copyright 1995-2010 Jean-loup Gailly ";

        enum block_state
        {
            need_more,
            block_done,
            finish_started,
            finish_done
        }

        delegate block_state compress_func(deflate_state s, int flush);

        private const int NIL = 0;

        private const int TOO_FAR = 4096;

        struct DeflateConfig
        {
            public ushort good_length;
            public ushort max_lazy;
            public ushort nice_length;
            public ushort max_chain;
            public compress_func func;

            public DeflateConfig(ushort good_length, ushort max_lazy, ushort nice_length, ushort max_chain, compress_func func)
            {
                this.good_length = good_length;
                this.max_lazy = max_lazy;
                this.nice_length = nice_length;
                this.max_chain = max_chain;
                this.func = func;
            }
        }

        static readonly DeflateConfig[] configuration_table = new DeflateConfig[]
        {
			new DeflateConfig( 0,   0,   0,    0, deflate_stored),
			new DeflateConfig( 4,   4,   8,    4, deflate_fast),
			new DeflateConfig( 4,   5,  16,    8, deflate_fast),
            new DeflateConfig( 4,   6,  32,   32, deflate_fast),
            new DeflateConfig( 4,   4,  16,   16, deflate_slow),
			new DeflateConfig( 8,  16,  32,   32, deflate_slow),
            new DeflateConfig( 8,  16, 128,  128, deflate_slow),
            new DeflateConfig( 8,  32, 128,  256, deflate_slow),
            new DeflateConfig(32, 128, 258, 1024, deflate_slow),
            new DeflateConfig(32, 258, 258, 4096, deflate_slow)
		};

        public static int deflateInit(z_stream strm, int level)
        {
            return deflateInit2(strm, level, Z_DEFLATED, MAX_WBITS, DEF_MEM_LEVEL, Z_DEFAULT_STRATEGY);
        }

        public static int deflateInit2(z_stream strm, int level, int method, int windowBits, int memLevel, int strategy)
        {
            if (strm == null) return Z_STREAM_ERROR;
            strm.msg = null;

            if (level == Z_DEFAULT_COMPRESSION) level = 6;

            int wrap = 1;

            if (windowBits < 0)
            {
                wrap = 0;
                windowBits = -windowBits;
            }
            else if (windowBits > 15)
            {
                wrap = 2;
                windowBits -= 16;
            }

            if (memLevel < 1 || memLevel > MAX_MEM_LEVEL || method != Z_DEFLATED || windowBits < 8 || windowBits > 15 || level < 0 || level > 9 ||
                strategy < 0 || strategy > Z_FIXED) return Z_STREAM_ERROR;

            if (windowBits == 8) windowBits = 9;

            deflate_state s;
            try
            {
                s = new deflate_state();
            }
            catch (Exception)
            {
                return Z_MEM_ERROR;
            }

            strm.state = s;
            s.strm = strm;

            s.wrap = wrap;
            s.w_bits = (uint)windowBits;
            s.w_size = 1U << (int)s.w_bits;
            s.w_mask = s.w_size - 1;

            s.hash_bits = (uint)memLevel + 7;
            s.hash_size = 1U << (int)s.hash_bits;
            s.hash_mask = s.hash_size - 1;
            s.hash_shift = (s.hash_bits + MIN_MATCH - 1) / MIN_MATCH;

            try
            {
                s.window = new byte[s.w_size * 2];
                s.prev = new ushort[s.w_size];
                s.head = new ushort[s.hash_size];
                s.high_water = 0;

                s.lit_bufsize = 1U << (memLevel + 6);

                s.pending_buf = new byte[s.lit_bufsize * 4];
                s.pending_buf_size = s.lit_bufsize * 4;

                s.d_buf = new ushort[s.lit_bufsize];
                s.l_buf = new byte[s.lit_bufsize];
            }
            catch (Exception)
            {
                s.status = FINISH_STATE;
                strm.msg = zError(Z_MEM_ERROR);
                deflateEnd(strm);
                return Z_MEM_ERROR;
            }

            s.level = level;
            s.strategy = strategy;
            s.method = (byte)method;

            return deflateReset(strm);
        }

        public static int deflateSetDictionary(z_stream strm, byte[] dictionary, uint dictLength)
        {
            uint length = dictLength;
            uint n;
            uint hash_head = 0;

            if (strm == null || strm.state == null || dictionary == null) return Z_STREAM_ERROR;

            deflate_state s = strm.state as deflate_state;
            if (s == null || s.wrap == 2 || (s.wrap == 1 && s.status != INIT_STATE))
                return Z_STREAM_ERROR;

            if (s.wrap != 0) strm.adler = adler32(strm.adler, dictionary, dictLength);

            if (length < MIN_MATCH) return Z_OK;

            int dictionary_ind = 0;
            if (length > s.w_size)
            {
                length = s.w_size;
                dictionary_ind = (int)(dictLength - length);
            }

            Array.Copy(dictionary, dictionary_ind, s.window, 0, length);

            s.strstart = length;
            s.block_start = (int)length;

            s.ins_h = s.window[0];

            s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[1]) & s.hash_mask;

            for (n = 0; n <= length - MIN_MATCH; n++)
            {
                s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[n + (MIN_MATCH - 1)]) & s.hash_mask;
                hash_head = s.prev[n & s.w_mask] = s.head[s.ins_h];
                s.head[s.ins_h] = (ushort)n;
            }
            if (hash_head != 0) hash_head = 0;
            return Z_OK;
        }

        public static int deflateReset(z_stream strm)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;

            strm.total_in = strm.total_out = 0;
            strm.msg = null;

            deflate_state s = (deflate_state)strm.state;
            s.pending = 0;
            s.pending_out = 0;

            if (s.wrap < 0) s.wrap = -s.wrap;

            s.status = s.wrap != 0 ? INIT_STATE : BUSY_STATE;
            strm.adler = s.wrap == 2 ? crc32(0, null, 0) : adler32(0, null, 0);
            s.last_flush = Z_NO_FLUSH;

            _tr_init(s);
            lm_init(s);

            return Z_OK;
        }

        public static int deflateSetHeader(z_stream strm, gz_header head)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;
            deflate_state s = (deflate_state)strm.state;
            if (s.wrap != 2) return Z_STREAM_ERROR;
            s.gzhead = head;
            return Z_OK;
        }

        public static int deflatePrime(z_stream strm, int bits, int value)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;
            deflate_state s = (deflate_state)strm.state;
            s.bi_valid = bits;
            s.bi_buf = (ushort)(value & ((1 << bits) - 1));
            return Z_OK;
        }

        public static int deflateParams(z_stream strm, int level, int strategy)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;
            deflate_state s = (deflate_state)strm.state;

            if (level == Z_DEFAULT_COMPRESSION) level = 6;
            if (level < 0 || level > 9 || strategy < 0 || strategy > Z_FIXED) return Z_STREAM_ERROR;

            compress_func func = configuration_table[s.level].func;
            int err = Z_OK;

            if ((strategy != s.strategy || func != configuration_table[level].func) && strm.total_in != 0)
                err = deflate(strm, Z_BLOCK);

            if (s.level != level)
            {
                s.level = level;
                s.max_lazy_match = configuration_table[level].max_lazy;
                s.good_match = configuration_table[level].good_length;
                s.nice_match = configuration_table[level].nice_length;
                s.max_chain_length = configuration_table[level].max_chain;
            }

            s.strategy = strategy;
            return err;
        }

        public static int deflateTune(z_stream strm, uint good_length, uint max_lazy, int nice_length, uint max_chain)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;
            deflate_state s = (deflate_state)strm.state;
            s.good_match = good_length;
            s.max_lazy_match = max_lazy;
            s.nice_match = nice_length;
            s.max_chain_length = max_chain;
            return Z_OK;
        }

        public static uint deflateBound(z_stream strm, uint sourceLen)
        {
            uint complen = sourceLen + ((sourceLen + 7) >> 3) + ((sourceLen + 63) >> 6) + 5;

            if (strm == null || strm.state == null) return complen + 6;

            deflate_state s = (deflate_state)strm.state;
            uint wraplen;
            byte[] str;
            switch (s.wrap)
            {
                case 0:
                    wraplen = 0;
                    break;
                case 1:
                    wraplen = (uint)(6 + (s.strstart != 0 ? 4 : 0));
                    break;
                case 2:
                    wraplen = 18;
                    if (s.gzhead != null)
                    {
                        if (s.gzhead.extra != null) wraplen += 2 + s.gzhead.extra_len;
                        str = s.gzhead.name;
                        int str_ind = 0;
                        if (str != null)
                        {
                            do
                            {
                                wraplen++;
                            } while (str[str_ind++] != 0);
                        }
                        str = s.gzhead.comment;
                        if (str != null)
                        {
                            do
                            {
                                wraplen++;
                            } while (str[str_ind++] != 0);
                        }
                        if (s.gzhead.hcrc != 0) wraplen += 2;
                    }
                    break;
                default: wraplen = 6; break;
            }

            if (s.w_bits != 15 || s.hash_bits != 8 + 7) return complen + wraplen;

            return sourceLen + (sourceLen >> 12) + (sourceLen >> 14) + (sourceLen >> 25) + 13 - 6 + wraplen;
        }

        static void putShortMSB(deflate_state s, uint b)
        {
            s.pending_buf[s.pending++] = (byte)(b >> 8);
            s.pending_buf[s.pending++] = (byte)(b & 0xff);
        }

        static void flush_pending(z_stream strm)
        {
            deflate_state s = (deflate_state)strm.state;
            uint len = s.pending;

            if (len > strm.avail_out) len = strm.avail_out;
            if (len == 0) return;

            Array.Copy(s.pending_buf, s.pending_out, strm.out_buf, strm.next_out, len);

            strm.next_out += (int)len;
            s.pending_out += (int)len;
            strm.total_out += len;
            strm.avail_out -= len;
            s.pending -= len;
            if (s.pending == 0) s.pending_out = 0;
        }

        const int PRESET_DICT = 0x20;

        #region deflate

        public static int deflate(z_stream strm, int flush)
        {
            if (strm == null || strm.state == null || flush > Z_BLOCK || flush < 0) return Z_STREAM_ERROR;
            deflate_state s = (deflate_state)strm.state;

            if (strm.out_buf == null || (strm.in_buf == null && strm.avail_in != 0) || (s.status == FINISH_STATE && flush != Z_FINISH))
            {
                strm.msg = zError(Z_STREAM_ERROR);
                return Z_STREAM_ERROR;
            }

            if (strm.avail_out == 0)
            {
                strm.msg = zError(Z_BUF_ERROR);
                return Z_BUF_ERROR;
            }

            s.strm = strm;
            int old_flush = s.last_flush;
            s.last_flush = flush;

            if (s.status == INIT_STATE)
            {
                if (s.wrap == 2)
                {
                    strm.adler = crc32(0, null, 0);
                    s.pending_buf[s.pending++] = 31;
                    s.pending_buf[s.pending++] = 139;
                    s.pending_buf[s.pending++] = 8;
                    if (s.gzhead == null)
                    {
                        s.pending_buf[s.pending++] = 0;

                        s.pending_buf[s.pending++] = 0;
                        s.pending_buf[s.pending++] = 0;
                        s.pending_buf[s.pending++] = 0;
                        s.pending_buf[s.pending++] = 0;

                        s.pending_buf[s.pending++] = (byte)(s.level == 9 ? 2 : (s.strategy >= Z_HUFFMAN_ONLY || s.level < 2 ? 4 : 0));
                        s.pending_buf[s.pending++] = OS_CODE;
                        s.status = BUSY_STATE;
                    }
                    else
                    {
                        s.pending_buf[s.pending++] = (byte)((s.gzhead.text != 0 ? 1 : 0) + (s.gzhead.hcrc != 0 ? 2 : 0) + (s.gzhead.extra == null ? 0 : 4) +
                                    (s.gzhead.name == null ? 0 : 8) + (s.gzhead.comment == null ? 0 : 16));
                        s.pending_buf[s.pending++] = (byte)(s.gzhead.time & 0xff);
                        s.pending_buf[s.pending++] = (byte)((s.gzhead.time >> 8) & 0xff);
                        s.pending_buf[s.pending++] = (byte)((s.gzhead.time >> 16) & 0xff);
                        s.pending_buf[s.pending++] = (byte)((s.gzhead.time >> 24) & 0xff);
                        s.pending_buf[s.pending++] = (byte)(s.level == 9 ? 2 : (s.strategy >= Z_HUFFMAN_ONLY || s.level < 2 ? 4 : 0));
                        s.pending_buf[s.pending++] = (byte)(s.gzhead.os & 0xff);
                        if (s.gzhead.extra != null)
                        {
                            s.pending_buf[s.pending++] = (byte)(s.gzhead.extra_len & 0xff);
                            s.pending_buf[s.pending++] = (byte)((s.gzhead.extra_len >> 8) & 0xff);
                        }
                        if (s.gzhead.hcrc != 0) strm.adler = crc32(strm.adler, s.pending_buf, s.pending);
                        s.gzindex = 0;
                        s.status = EXTRA_STATE;
                    }
                }
                else
                {
                    uint header = (Z_DEFLATED + ((s.w_bits - 8) << 4)) << 8;
                    uint level_flags;

                    if (s.strategy >= Z_HUFFMAN_ONLY || s.level < 2) level_flags = 0;
                    else if (s.level < 6) level_flags = 1;
                    else if (s.level == 6) level_flags = 2;
                    else level_flags = 3;

                    header |= (level_flags << 6);
                    if (s.strstart != 0) header |= PRESET_DICT;
                    header += 31 - (header % 31);

                    s.status = BUSY_STATE;
                    putShortMSB(s, header);

                    if (s.strstart != 0)
                    {
                        putShortMSB(s, (uint)(strm.adler >> 16));
                        putShortMSB(s, (uint)(strm.adler & 0xffff));
                    }
                    strm.adler = adler32(0, null, 0);
                }
            }
            if (s.status == EXTRA_STATE)
            {
                if (s.gzhead.extra != null)
                {
                    uint beg = s.pending;

                    while (s.gzindex < (s.gzhead.extra_len & 0xffff))
                    {
                        if (s.pending == s.pending_buf_size)
                        {
                            if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                            flush_pending(strm);
                            beg = s.pending;
                            if (s.pending == s.pending_buf_size) break;
                        }
                        s.pending_buf[s.pending++] = s.gzhead.extra[s.gzindex];
                        s.gzindex++;
                    }
                    if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                    if (s.gzindex == s.gzhead.extra_len)
                    {
                        s.gzindex = 0;
                        s.status = NAME_STATE;
                    }
                }
                else s.status = NAME_STATE;
            }
            if (s.status == NAME_STATE)
            {
                if (s.gzhead.name != null)
                {
                    uint beg = s.pending;
                    byte val;

                    do
                    {
                        if (s.pending == s.pending_buf_size)
                        {
                            if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                            flush_pending(strm);
                            beg = s.pending;
                            if (s.pending == s.pending_buf_size)
                            {
                                val = 1;
                                break;
                            }
                        }
                        val = s.gzhead.name[s.gzindex++];
                        s.pending_buf[s.pending++] = val;
                    } while (val != 0);
                    if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                    if (val == 0)
                    {
                        s.gzindex = 0;
                        s.status = COMMENT_STATE;
                    }
                }
                else s.status = COMMENT_STATE;
            }
            if (s.status == COMMENT_STATE)
            {
                if (s.gzhead.comment != null)
                {
                    uint beg = s.pending;
                    byte val;

                    do
                    {
                        if (s.pending == s.pending_buf_size)
                        {
                            if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                            flush_pending(strm);
                            beg = s.pending;
                            if (s.pending == s.pending_buf_size)
                            {
                                val = 1;
                                break;
                            }
                        }
                        val = s.gzhead.comment[s.gzindex++];
                        s.pending_buf[s.pending++] = val;
                    } while (val != 0);
                    if (s.gzhead.hcrc != 0 && s.pending > beg) strm.adler = crc32(strm.adler, s.pending_buf, beg, s.pending - beg);
                    if (val == 0) s.status = HCRC_STATE;
                }
                else s.status = HCRC_STATE;
            }
            if (s.status == HCRC_STATE)
            {
                if (s.gzhead.hcrc != 0)
                {
                    if (s.pending + 2 > s.pending_buf_size) flush_pending(strm);
                    if (s.pending + 2 <= s.pending_buf_size)
                    {
                        s.pending_buf[s.pending++] = (byte)(strm.adler & 0xff);
                        s.pending_buf[s.pending++] = (byte)((strm.adler >> 8) & 0xff);
                        strm.adler = crc32(0, null, 0);
                        s.status = BUSY_STATE;
                    }
                }
                else s.status = BUSY_STATE;
            }

            if (s.pending != 0)
            {
                flush_pending(strm);
                if (strm.avail_out == 0)
                {
                    s.last_flush = -1;
                    return Z_OK;
                }

            }
            else if (strm.avail_in == 0 && flush <= old_flush && flush != Z_FINISH)
            {
                strm.msg = zError(Z_BUF_ERROR);
                return Z_BUF_ERROR;
            }

            if (s.status == FINISH_STATE && strm.avail_in != 0)
            {
                strm.msg = zError(Z_BUF_ERROR);
                return Z_BUF_ERROR;
            }

            if (strm.avail_in != 0 || s.lookahead != 0 || (flush != Z_NO_FLUSH && s.status != FINISH_STATE))
            {
                block_state bstate = s.strategy == Z_HUFFMAN_ONLY ? deflate_huff(s, flush) : (s.strategy == Z_RLE ? deflate_rle(s, flush) : configuration_table[s.level].func(s, flush));

                if (bstate == block_state.finish_started || bstate == block_state.finish_done) s.status = FINISH_STATE;
                if (bstate == block_state.need_more || bstate == block_state.finish_started)
                {
                    if (strm.avail_out == 0) s.last_flush = -1;
                    return Z_OK;
                }
                if (bstate == block_state.block_done)
                {
                    if (flush == Z_PARTIAL_FLUSH) _tr_align(s);
                    else if (flush != Z_BLOCK)
                    {
                        _tr_stored_block(s, null, 0, 0);
                        if (flush == Z_FULL_FLUSH)
                        {
                            s.head[s.hash_size - 1] = NIL;

                            for (int i = 0; i < s.hash_size - 1; i++) s.head[i] = 0;

                            if (s.lookahead == 0)
                            {
                                s.strstart = 0;
                                s.block_start = 0;
                            }
                        }
                    }
                    flush_pending(strm);
                    if (strm.avail_out == 0)
                    {
                        s.last_flush = -1;
                        return Z_OK;
                    }
                }
            }

            if (flush != Z_FINISH) return Z_OK;
            if (s.wrap <= 0) return Z_STREAM_END;

            if (s.wrap == 2)
            {
                s.pending_buf[s.pending++] = (byte)(strm.adler & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.adler >> 8) & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.adler >> 16) & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.adler >> 24) & 0xff);
                s.pending_buf[s.pending++] = (byte)(strm.total_in & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.total_in >> 8) & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.total_in >> 16) & 0xff);
                s.pending_buf[s.pending++] = (byte)((strm.total_in >> 24) & 0xff);
            }
            else
            {
                putShortMSB(s, (uint)(strm.adler >> 16));
                putShortMSB(s, (uint)(strm.adler & 0xffff));
            }

            flush_pending(strm);
            if (s.wrap > 0) s.wrap = -s.wrap;
            return s.pending != 0 ? Z_OK : Z_STREAM_END;
        }
        #endregion

        public static int deflateEnd(z_stream strm)
        {
            if (strm == null || strm.state == null) return Z_STREAM_ERROR;

            deflate_state s = (deflate_state)strm.state;
            int status = s.status;
            if (status != INIT_STATE && status != EXTRA_STATE && status != NAME_STATE && status != COMMENT_STATE &&
                status != HCRC_STATE && status != BUSY_STATE && status != FINISH_STATE) return Z_STREAM_ERROR;

            s.pending_buf = s.l_buf = s.window = null;
            s.d_buf = s.head = s.prev = null;

            strm.state = s = null;

            return status == BUSY_STATE ? Z_DATA_ERROR : Z_OK;
        }

        public static int deflateCopy(z_stream dest, z_stream source)
        {
            if (source == null || dest == null || source.state == null) return Z_STREAM_ERROR;

            deflate_state ss = (deflate_state)source.state;

            source.CopyTo(dest);

            deflate_state ds;
            try
            {
                ds = ss.Clone();
            }
            catch (Exception)
            {
                return Z_MEM_ERROR;
            }
            dest.state = ds;
            ds.strm = dest;

            try
            {
                ds.window = new byte[ds.w_size * 2];
                ds.prev = new ushort[ds.w_size];
                ds.head = new ushort[ds.hash_size];
                ds.pending_buf = new byte[ds.lit_bufsize * 4];
                ds.d_buf = new ushort[ds.lit_bufsize];
                ds.l_buf = new byte[ds.lit_bufsize];
            }
            catch (Exception)
            {
                deflateEnd(dest);
                return Z_MEM_ERROR;
            }

            ss.window.CopyTo(ds.window, 0);

            ss.prev.CopyTo(ds.prev, 0);

            ss.head.CopyTo(ds.head, 0);

            ss.pending_buf.CopyTo(ds.pending_buf, 0);
            ss.d_buf.CopyTo(ds.d_buf, 0);
            ss.l_buf.CopyTo(ds.l_buf, 0);

            ds.l_desc.dyn_tree = ds.dyn_ltree;
            ds.d_desc.dyn_tree = ds.dyn_dtree;
            ds.bl_desc.dyn_tree = ds.bl_tree;

            return Z_OK;
        }

        static int read_buf(z_stream strm, byte[] buf, uint size)
        {
            return read_buf(strm, buf, 0, size);
        }

        static int read_buf(z_stream strm, byte[] buf, int buf_ind, uint size)
        {
            uint len = strm.avail_in;

            if (len > size) len = size;
            if (len == 0) return 0;

            strm.avail_in -= len;

            deflate_state s = (deflate_state)strm.state;

            if (s.wrap == 1) strm.adler = adler32(strm.adler, strm.in_buf, (uint)strm.next_in, len);
            else if (s.wrap == 2) strm.adler = crc32(strm.adler, strm.in_buf, strm.next_in, len);

            Array.Copy(strm.in_buf, strm.next_in, buf, buf_ind, len);
            strm.next_in += len;
            strm.total_in += len;

            return (int)len;
        }

        static void lm_init(deflate_state s)
        {
            s.window_size = (uint)2 * s.w_size;

            s.head[s.hash_size - 1] = NIL;

            for (int i = 0; i < (s.hash_size - 1); i++) s.head[i] = 0;

            s.max_lazy_match = configuration_table[s.level].max_lazy;
            s.good_match = configuration_table[s.level].good_length;
            s.nice_match = configuration_table[s.level].nice_length;
            s.max_chain_length = configuration_table[s.level].max_chain;

            s.strstart = 0;
            s.block_start = 0;
            s.lookahead = 0;
            s.match_length = s.prev_length = MIN_MATCH - 1;
            s.match_available = 0;
            s.ins_h = 0;
        }

        static uint longest_match(deflate_state s, uint cur_match)
        {
            uint chain_length = s.max_chain_length;
            byte[] scan = s.window;
            int scan_ind = (int)s.strstart;
            int len;
            int best_len = (int)s.prev_length;
            int nice_match = s.nice_match;
            uint limit = s.strstart > (uint)(s.w_size - MIN_LOOKAHEAD) ? s.strstart - (uint)(s.w_size - MIN_LOOKAHEAD) : NIL;
            ushort[] prev = s.prev;
            uint wmask = s.w_mask;

            int strend_ind = (int)s.strstart + MAX_MATCH;
            byte scan_end1 = scan[scan_ind + best_len - 1];
            byte scan_end = scan[scan_ind + best_len];

            if (s.prev_length >= s.good_match) chain_length >>= 2;

            if ((uint)nice_match > s.lookahead) nice_match = (int)s.lookahead;

            byte[] match = s.window;
            do
            {
                int match_ind = (int)cur_match;

                if (match[match_ind + best_len] != scan_end || match[match_ind + best_len - 1] != scan_end1 ||
                    match[match_ind] != scan[scan_ind] || match[++match_ind] != scan[scan_ind + 1]) continue;

                scan_ind += 2;
                match_ind++;

                do
                {
                } while (scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                         scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                         scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                         scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                         scan_ind < strend_ind);

                len = MAX_MATCH - (int)(strend_ind - scan_ind);
                scan_ind = strend_ind - MAX_MATCH;

                if (len > best_len)
                {
                    s.match_start = cur_match;
                    best_len = len;
                    if (len >= nice_match) break;

                    scan_end1 = scan[scan_ind + best_len - 1];
                    scan_end = scan[scan_ind + best_len];
                }
            } while ((cur_match = prev[cur_match & wmask]) > limit && --chain_length != 0);

            if ((uint)best_len <= s.lookahead) return (uint)best_len;
            return s.lookahead;
        }

        static uint longest_match_fast(deflate_state s, uint cur_match)
        {
            byte[] scan = s.window;
            int scan_ind = (int)s.strstart;
            int strend_ind = (int)s.strstart + MAX_MATCH;

            byte[] match = s.window;
            int match_ind = (int)cur_match;

            if (match[match_ind] != scan[scan_ind] || match[match_ind + 1] != scan[scan_ind + 1]) return MIN_MATCH - 1;

            scan_ind += 2;
            match_ind += 2;

            do
            {
            } while (scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                     scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                     scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                     scan[++scan_ind] == match[++match_ind] && scan[++scan_ind] == match[++match_ind] &&
                     scan_ind < strend_ind);

            int len = MAX_MATCH - (int)(strend_ind - scan_ind);

            if (len < MIN_MATCH) return MIN_MATCH - 1;

            s.match_start = cur_match;
            return (uint)len <= s.lookahead ? (uint)len : s.lookahead;
        }

        static void fill_window(deflate_state s)
        {
            uint n, m;
            uint more;
            uint wsize = s.w_size;

            do
            {
                more = (uint)(s.window_size - (uint)s.lookahead - (uint)s.strstart);

                if (s.strstart >= wsize + s.w_size - MIN_LOOKAHEAD)
                {
                    Array.Copy(s.window, wsize, s.window, 0, wsize);

                    s.match_start -= wsize;
                    s.strstart -= wsize;
                    s.block_start -= (int)wsize;

                    n = s.hash_size;
                    uint p = n;
                    do
                    {
                        m = s.head[--p];
                        s.head[p] = (ushort)(m >= wsize ? m - wsize : NIL);
                    } while ((--n) != 0);

                    n = wsize;
                    p = n;
                    do
                    {
                        m = s.prev[--p];
                        s.prev[p] = (ushort)(m >= wsize ? m - wsize : NIL);
                    } while ((--n) != 0);
                    more += wsize;
                }
                if (s.strm.avail_in == 0) return;

                n = (uint)read_buf(s.strm, s.window, (int)(s.strstart + s.lookahead), more);
                s.lookahead += n;

                if (s.lookahead >= MIN_MATCH)
                {
                    s.ins_h = s.window[s.strstart];
                    s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + 1]) & s.hash_mask;

                }
            } while (s.lookahead < MIN_LOOKAHEAD && s.strm.avail_in != 0);

            if (s.high_water < s.window_size)
            {
                uint curr = s.strstart + s.lookahead;
                uint init;

                if (s.high_water < curr)
                {
                    init = s.window_size - curr;
                    if (init > WIN_INIT) init = WIN_INIT;
                    for (int i = 0; i < init; i++) s.window[curr + i] = 0;
                    s.high_water = curr + init;
                }
                else if (s.high_water < curr + WIN_INIT)
                {
                    init = curr + WIN_INIT - s.high_water;
                    if (init > s.window_size - s.high_water) init = s.window_size - s.high_water;
                    for (int i = 0; i < init; i++) s.window[s.high_water + i] = 0;
                    s.high_water += init;
                }
            }
        }

        static block_state deflate_stored(deflate_state s, int flush)
        {
            uint max_block_size = 0xffff;
            uint max_start;

            if (max_block_size > s.pending_buf_size - 5) max_block_size = s.pending_buf_size - 5;

            for (; ; )
            {
                if (s.lookahead <= 1)
                {

                    fill_window(s);
                    if (s.lookahead == 0 && flush == Z_NO_FLUSH) return block_state.need_more;

                    if (s.lookahead == 0) break;
                }

                s.strstart += s.lookahead;
                s.lookahead = 0;

                max_start = (uint)s.block_start + max_block_size;
                if (s.strstart == 0 || (uint)s.strstart >= max_start)
                {
                    s.lookahead = (uint)(s.strstart - max_start);
                    s.strstart = (uint)max_start;

                    _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                        (uint)((int)s.strstart - s.block_start), 0);
                    s.block_start = (int)s.strstart;
                    flush_pending(s.strm);
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
                if (s.strstart - (uint)s.block_start >= (s.w_size - MIN_LOOKAHEAD))
                {
                    _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                        (uint)((int)s.strstart - s.block_start), 0);
                    s.block_start = (int)s.strstart;
                    flush_pending(s.strm);
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
            }

            _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                (uint)((int)s.strstart - s.block_start), flush == Z_FINISH ? 1 : 0);
            s.block_start = (int)s.strstart;
            flush_pending(s.strm);
            if (s.strm.avail_out == 0) return flush == Z_FINISH ? block_state.finish_started : block_state.need_more;

            return flush == Z_FINISH ? block_state.finish_done : block_state.block_done;
        }

        static block_state deflate_fast(deflate_state s, int flush)
        {
            uint hash_head = NIL;
            int bflush;

            for (; ; )
            {
                if (s.lookahead < MIN_LOOKAHEAD)
                {
                    fill_window(s);
                    if (s.lookahead < MIN_LOOKAHEAD && flush == Z_NO_FLUSH) return block_state.need_more;
                    if (s.lookahead == 0) break;
                }

                hash_head = NIL;
                if (s.lookahead >= MIN_MATCH)
                {
                    s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + (MIN_MATCH - 1)]) & s.hash_mask;
                    hash_head = s.prev[s.strstart & s.w_mask] = s.head[s.ins_h];
                    s.head[s.ins_h] = (ushort)s.strstart;
                }

                if (hash_head != NIL && s.strstart - hash_head <= (s.w_size - MIN_LOOKAHEAD))
                {
                    s.match_length = longest_match_fast(s, hash_head);
                }
                if (s.match_length >= MIN_MATCH)
                {
                    {
                        byte len = (byte)(s.match_length - MIN_MATCH);
                        ushort dist = (ushort)(s.strstart - s.match_start);
                        s.d_buf[s.last_lit] = dist;
                        s.l_buf[s.last_lit++] = len;
                        dist--;
                        s.dyn_ltree[_length_code[len] + LITERALS + 1].Freq++;
                        s.dyn_dtree[(dist < 256 ? _dist_code[dist] : _dist_code[256 + (dist >> 7)])].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? 1 : 0;
                    }

                    s.lookahead -= s.match_length;

                    if (s.match_length <= s.max_lazy_match && s.lookahead >= MIN_MATCH)
                    {
                        s.match_length--;
                        do
                        {
                            s.strstart++;
                            s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + (MIN_MATCH - 1)]) & s.hash_mask;
                            hash_head = s.prev[s.strstart & s.w_mask] = s.head[s.ins_h];
                            s.head[s.ins_h] = (ushort)s.strstart;

                        } while (--s.match_length != 0);
                        s.strstart++;
                    }
                    else
                    {
                        s.strstart += s.match_length;
                        s.match_length = 0;
                        s.ins_h = s.window[s.strstart];
                        s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + 1]) & s.hash_mask;

                    }
                }
                else
                {

                    {
                        byte cc = s.window[s.strstart];
                        s.d_buf[s.last_lit] = 0;
                        s.l_buf[s.last_lit++] = cc;
                        s.dyn_ltree[cc].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? 1 : 0;
                    }

                    s.lookahead--;
                    s.strstart++;
                }

                if (bflush != 0)
                {
                    _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                        (uint)((int)s.strstart - s.block_start), 0);
                    s.block_start = (int)s.strstart;
                    flush_pending(s.strm);
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
            }
            _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                (uint)((int)s.strstart - s.block_start), flush == Z_FINISH ? 1 : 0);
            s.block_start = (int)s.strstart;
            flush_pending(s.strm);
            if (s.strm.avail_out == 0) return flush == Z_FINISH ? block_state.finish_started : block_state.need_more;

            return flush == Z_FINISH ? block_state.finish_done : block_state.block_done;
        }

        static block_state deflate_slow(deflate_state s, int flush)
        {
            uint hash_head = NIL;
            int bflush;

            for (; ; )
            {
                if (s.lookahead < MIN_LOOKAHEAD)
                {
                    fill_window(s);
                    if (s.lookahead < MIN_LOOKAHEAD && flush == Z_NO_FLUSH) return block_state.need_more;
                    if (s.lookahead == 0) break;
                }

                hash_head = NIL;
                if (s.lookahead >= MIN_MATCH)
                {
                    s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + (MIN_MATCH - 1)]) & s.hash_mask;
                    hash_head = s.prev[s.strstart & s.w_mask] = s.head[s.ins_h];
                    s.head[s.ins_h] = (ushort)s.strstart;
                }

                s.prev_length = s.match_length;
                s.prev_match = s.match_start;
                s.match_length = MIN_MATCH - 1;

                if (hash_head != NIL && s.prev_length < s.max_lazy_match && s.strstart - hash_head <= (s.w_size - MIN_LOOKAHEAD))
                {
                    s.match_length = longest_match(s, hash_head);

                    if (s.match_length <= 5 && (s.strategy == Z_FILTERED ||
                        (s.match_length == MIN_MATCH && s.strstart - s.match_start > TOO_FAR)))
                    {
                        s.match_length = MIN_MATCH - 1;
                    }
                }

                if (s.prev_length >= MIN_MATCH && s.match_length <= s.prev_length)
                {
                    uint max_insert = s.strstart + s.lookahead - MIN_MATCH;

                    {
                        byte len = (byte)(s.prev_length - MIN_MATCH);
                        ushort dist = (ushort)(s.strstart - 1 - s.prev_match);
                        s.d_buf[s.last_lit] = dist;
                        s.l_buf[s.last_lit++] = len;
                        dist--;
                        s.dyn_ltree[_length_code[len] + LITERALS + 1].Freq++;
                        s.dyn_dtree[(dist < 256 ? _dist_code[dist] : _dist_code[256 + (dist >> 7)])].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? 1 : 0;
                    }

                    s.lookahead -= s.prev_length - 1;
                    s.prev_length -= 2;
                    do
                    {
                        if (++s.strstart <= max_insert)
                        {
                            s.ins_h = ((s.ins_h << (int)s.hash_shift) ^ s.window[s.strstart + (MIN_MATCH - 1)]) & s.hash_mask;
                            hash_head = s.prev[s.strstart & s.w_mask] = s.head[s.ins_h];
                            s.head[s.ins_h] = (ushort)s.strstart;
                        }
                    } while (--s.prev_length != 0);
                    s.match_available = 0;
                    s.match_length = MIN_MATCH - 1;
                    s.strstart++;

                    if (bflush != 0)
                    {
                        _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                            (uint)((int)s.strstart - s.block_start), 0);
                        s.block_start = (int)s.strstart;
                        flush_pending(s.strm);
                        if (s.strm.avail_out == 0) return block_state.need_more;
                    }
                }
                else if (s.match_available != 0)
                {

                    {
                        byte cc = s.window[s.strstart - 1];
                        s.d_buf[s.last_lit] = 0;
                        s.l_buf[s.last_lit++] = cc;
                        s.dyn_ltree[cc].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? 1 : 0;
                    }

                    if (bflush != 0)
                    {
                        _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                            (uint)((int)s.strstart - s.block_start), 0);
                        s.block_start = (int)s.strstart;
                        flush_pending(s.strm);
                    }
                    s.strstart++;
                    s.lookahead--;
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
                else
                {
                    s.match_available = 1;
                    s.strstart++;
                    s.lookahead--;
                }
            }
            if (s.match_available != 0)
            {

                {
                    byte cc = s.window[s.strstart - 1];
                    s.d_buf[s.last_lit] = 0;
                    s.l_buf[s.last_lit++] = cc;
                    s.dyn_ltree[cc].Freq++;
                    bflush = (s.last_lit == s.lit_bufsize - 1) ? 1 : 0;
                }

                s.match_available = 0;
            }
            _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                (uint)((int)s.strstart - s.block_start), flush == Z_FINISH ? 1 : 0);
            s.block_start = (int)s.strstart;
            flush_pending(s.strm);
            if (s.strm.avail_out == 0) return flush == Z_FINISH ? block_state.finish_started : block_state.need_more;

            return flush == Z_FINISH ? block_state.finish_done : block_state.block_done;
        }

        static block_state deflate_rle(deflate_state s, int flush)
        {
            bool bflush;
            uint prev;
            int scan, strend;

            for (; ; )
            {
                if (s.lookahead < MAX_MATCH)
                {
                    fill_window(s);
                    if (s.lookahead < MAX_MATCH && flush == Z_NO_FLUSH) return block_state.need_more;
                    if (s.lookahead == 0) break;
                }

                s.match_length = 0;
                if (s.lookahead >= MIN_MATCH && s.strstart > 0)
                {
                    scan = (int)(s.strstart - 1);
                    prev = s.window[scan];
                    if (prev == s.window[++scan] && prev == s.window[++scan] && prev == s.window[++scan])
                    {
                        strend = (int)(s.strstart + MAX_MATCH);
                        do
                        {
                        } while (prev == s.window[++scan] && prev == s.window[++scan] &&
                                prev == s.window[++scan] && prev == s.window[++scan] &&
                                prev == s.window[++scan] && prev == s.window[++scan] &&
                                prev == s.window[++scan] && prev == s.window[++scan] &&
                                scan < strend);
                        s.match_length = MAX_MATCH - (uint)(strend - scan);
                        if (s.match_length > s.lookahead) s.match_length = s.lookahead;
                    }
                }

                if (s.match_length >= MIN_MATCH)
                {
                    {
                        byte len = (byte)(s.match_length - MIN_MATCH);
                        ushort dist = 1;
                        s.d_buf[s.last_lit] = dist;
                        s.l_buf[s.last_lit++] = len;
                        dist--;
                        s.dyn_ltree[_length_code[len] + LITERALS + 1].Freq++;
                        s.dyn_dtree[(dist < 256 ? _dist_code[dist] : _dist_code[256 + (dist >> 7)])].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? true : false;
                    }

                    s.lookahead -= s.match_length;
                    s.strstart += s.match_length;
                    s.match_length = 0;
                }
                else
                {
                    {
                        byte cc = s.window[s.strstart];
                        s.d_buf[s.last_lit] = 0;
                        s.l_buf[s.last_lit++] = cc;
                        s.dyn_ltree[cc].Freq++;
                        bflush = (s.last_lit == s.lit_bufsize - 1) ? true : false;
                    }

                    s.lookahead--;
                    s.strstart++;
                }
                if (bflush)
                {
                    _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                        (uint)((int)s.strstart - s.block_start), 0);
                    s.block_start = (int)s.strstart;
                    flush_pending(s.strm);
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
            }

            _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                (uint)((int)s.strstart - s.block_start), flush == Z_FINISH ? 1 : 0);
            s.block_start = (int)s.strstart;
            flush_pending(s.strm);
            if (s.strm.avail_out == 0) return flush == Z_FINISH ? block_state.finish_started : block_state.need_more;

            return flush == Z_FINISH ? block_state.finish_done : block_state.block_done;
        }

        static block_state deflate_huff(deflate_state s, int flush)
        {
            bool bflush;

            for (; ; )
            {
                if (s.lookahead == 0)
                {
                    fill_window(s);
                    if (s.lookahead == 0)
                    {
                        if (flush == Z_NO_FLUSH)
                            return block_state.need_more;
                        break;
                    }
                }

                s.match_length = 0;

                {
                    byte cc = s.window[s.strstart];
                    s.d_buf[s.last_lit] = 0;
                    s.l_buf[s.last_lit++] = cc;
                    s.dyn_ltree[cc].Freq++;
                    bflush = (s.last_lit == s.lit_bufsize - 1) ? true : false;
                }

                s.lookahead--;
                s.strstart++;
                if (bflush)
                {
                    _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                        (uint)((int)s.strstart - s.block_start), 0);
                    s.block_start = (int)s.strstart;
                    flush_pending(s.strm);
                    if (s.strm.avail_out == 0) return block_state.need_more;
                }
            }

            _tr_flush_block(s, s.block_start >= 0 ? s.window : null, s.block_start >= 0 ? s.block_start : 0,
                (uint)((int)s.strstart - s.block_start), flush == Z_FINISH ? 1 : 0);
            s.block_start = (int)s.strstart;
            flush_pending(s.strm);
            if (s.strm.avail_out == 0) return flush == Z_FINISH ? block_state.finish_started : block_state.need_more;

            return flush == Z_FINISH ? block_state.finish_done : block_state.block_done;
        }
    }
}
