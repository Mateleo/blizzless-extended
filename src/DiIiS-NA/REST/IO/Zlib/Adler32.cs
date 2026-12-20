using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.REST.IO.Zlib
{
    public static partial class ZLib
    {
        private const uint BASE = 65521;
        private const uint NMAX = 5552;

        public static uint adler32(uint adler, byte[] buf, uint len)
        {
            return adler32(adler, buf, 0, len);
        }

        public static uint adler32(uint adler, byte[] buf, uint ind, uint len)
        {
            if (buf == null) return 1;

            uint sum2 = (adler >> 16) & 0xffff;
            adler &= 0xffff;

            if (len == 1)
            {
                adler += buf[ind];
                if (adler >= BASE) adler -= BASE;
                sum2 += adler;
                if (sum2 >= BASE) sum2 -= BASE;
                return adler | (sum2 << 16);
            }

            if (len < 16)
            {
                while (len-- != 0)
                {
                    adler += buf[ind++];
                    sum2 += adler;
                }
                if (adler >= BASE) adler -= BASE;
                sum2 %= BASE;
                return adler | (sum2 << 16);
            }

            while (len >= NMAX)
            {
                len -= NMAX;
                uint n = NMAX / 16;
                do
                {
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                } while (--n != 0);

                adler %= BASE;
                sum2 %= BASE;
            }

            if (len != 0)
            {
                while (len >= 16)
                {
                    len -= 16;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                    adler += buf[ind++]; sum2 += adler;
                }

                while (len-- != 0)
                {
                    adler += buf[ind++];
                    sum2 += adler;
                }

                adler %= BASE;
                sum2 %= BASE;
            }

            return adler | (sum2 << 16);
        }

        public static uint adler32_combine_(uint adler1, uint adler2, uint len2)
        {
            uint rem = len2 % BASE;
            uint sum1 = adler1 & 0xffff;
            uint sum2 = (rem * sum1) % BASE;
            sum1 += (adler2 & 0xffff) + BASE - 1;
            sum2 += ((adler1 >> 16) & 0xffff) + ((adler2 >> 16) & 0xffff) + BASE - rem;
            if (sum1 >= BASE) sum1 -= BASE;
            if (sum1 >= BASE) sum1 -= BASE;
            if (sum2 >= (BASE << 1)) sum2 -= (BASE << 1);
            if (sum2 >= BASE) sum2 -= BASE;
            return sum1 | (sum2 << 16);
        }

        public static uint adler32_combine(uint adler1, uint adler2, uint len2)
        {
            return adler32_combine_(adler1, adler2, len2);
        }

        public static uint adler32_combine64(uint adler1, uint adler2, uint len2)
        {
            return adler32_combine_(adler1, adler2, len2);
        }
    }
}
